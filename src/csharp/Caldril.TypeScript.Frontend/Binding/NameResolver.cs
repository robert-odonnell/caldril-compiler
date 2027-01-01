// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/nameresolver.go:
// NameResolver, Resolve, useOuterVariableScopeInParameter, requiresScopeChange,
// requiresScopeChangeWorker, getSymbolOfDeclaration, lookup, argumentsSymbol,
// GetLocalSymbolForExportDefault, isExportDefaultSymbol, isTypeParameterSymbolDeclaredInContainer.
// getIsDeferredContext, isSelfReferenceLocation, and the inputs of the checker's OnSuccessfullyResolvedSymbol callback
// (lastLocation, associatedDeclarationForContainingInitializerOrBindingName,
// withinDeferredContext), which the resolver records for the checker to read after Resolve.
// The checker calls the callbacks after Resolve and supplies the target-specific lowering flags.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. JavaScript file and JSDoc comment scopes are outside the TypeScript resolver.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed class NameResolver
{
    public Func<Node, Symbol?>? GetSymbolOfDeclarationHook { get; init; }

    public SymbolTable Globals { get; init; } = new();

    public Symbol? ArgumentsSymbol { get; set; }

    public Action<Symbol, SymbolFlags>? SymbolReferenced { get; init; }
    public Func<SymbolTable, string, SymbolFlags, Symbol?>? Lookup { get; init; }

    // The state of the last Resolve, which the checker's OnSuccessfullyResolvedSymbol reads
    // (upstream passes it to the callback): the last location visited, the parameter or binding
    // element whose initializer or binding name contains the location, and whether the lookup
    // went through a deferred context.
    public Node? LastLocation { get; private set; }

    public Node? AssociatedDeclarationForContainingInitializerOrBindingName { get; private set; }

    public bool WithinDeferredContext { get; private set; }

    // Whether the last Resolve failed at a class type parameter referenced from a static member.
    public bool StaticMemberReferencesTypeParameter { get; private set; }

    // With downlevel fields a reference in an instance property can be
    // captured by a constructor local even if the name resolves outside it.
    public bool DownlevelClassFields { get; init; }
    public bool DownlevelOptionalChainsAndCoalescing { get; init; }
    public bool DownlevelObjectRestInParameters { get; init; }
    private readonly Dictionary<Node, bool> requiresScopeChange = [];
    public Node? PropertyWithInvalidInitializer { get; private set; }

    public Symbol? Resolve(Node? location, string name, SymbolFlags meaning, bool isUse, bool excludeGlobals)
    {
        Symbol? result = null;
        Node? lastLocation = null;
        Node? lastSelfReferenceLocation = null;
        Node? associatedDeclarationForContainingInitializerOrBindingName = null;
        Node? propertyWithInvalidInitializer = null;
        var withinDeferredContext = false;
        StaticMemberReferencesTypeParameter = false;
        PropertyWithInvalidInitializer = null;
        var nameIsConst = name == "const";
        while (location is not null)
        {
            if (nameIsConst && IsConstAssertion(location))
            {
                // `const` in an `as const` has no symbol, but issues no error because there is no *actual* lookup of the type
                // (it refers to the constant type of the expression instead)
                return null;
            }
            if (IsModuleOrEnumDeclaration(location) && lastLocation is not null && location.Name() == lastLocation)
            {
                // If lastLocation is the name of a namespace or enum, skip the parent since it will have is own locals that could
                // conflict.
                lastLocation = location;
                location = location.Parent!;
            }
            // The ambient module's attribute type is written outside its body.
            // Neither locals nor exports declared in the body are in scope there.
            var isModuleAttributes = location.Kind == Kind.ModuleDeclaration &&
                location.ModuleAttributesSlot is { } attributes && attributes == lastLocation;
            var locals = location.Locals();
            // Locals of a source file are not in scope (because they get merged into the global symbol table)
            if (locals is not null && !IsGlobalSourceFile(location))
            {
                result = LookupSymbol(locals, name, meaning);
                if (result is not null)
                {
                    var useResult = true;
                    if (isModuleAttributes)
                        useResult = false;
                    else if (IsFunctionLike(location) && lastLocation is not null && lastLocation != location.Body())
                    {
                        // symbol lookup restrictions for function-like declarations
                        // - Type parameters of a function are in scope in the entire function declaration, including the parameter
                        //   list and return type. However, local types are only in scope in the function body.
                        // - parameters are only in the scope of function body
                        // This restriction does not apply to JSDoc comment types because they are parented
                        // at a higher level than type parameters would normally be
                        if ((meaning & result.Flags & SymbolFlags.Type) != 0)
                        {
                            // type parameters are visible in parameter list, return type and type parameter list.
                            // Synthetic fake scopes are added for signatures so type parameters are accessible from them.
                            useResult = (result.Flags & SymbolFlags.TypeParameter) != 0 &&
                                ((lastLocation.Flags & NodeFlags.Synthesized) != 0 ||
                                 lastLocation == location.Type() ||
                                 lastLocation.Kind == Kind.Parameter ||
                                 lastLocation.Kind == Kind.TypeParameter);
                        }
                        if ((meaning & result.Flags & (SymbolFlags.Variable | SymbolFlags.Function)) != 0)
                        {
                            // Expressions inside parameters use the outer scope for declarations in the function body.
                            if (UseOuterVariableScopeInParameter(result, location, lastLocation))
                            {
                                useResult = false;
                            }
                            else if ((result.Flags & SymbolFlags.FunctionScopedVariable) != 0)
                            {
                                // parameters are visible only inside function body, parameter list and return type
                                // technically for parameter list case here we might mix parameters and variables declared in function,
                                // however it is detected separately when checking initializers of parameters
                                // to make sure that they reference no variables declared after them.
                                useResult = lastLocation.Kind == Kind.Parameter ||
                                    (lastLocation.Flags & NodeFlags.Synthesized) != 0 ||
                                    lastLocation == location.Type() && FindAncestor(result.ValueDeclaration, IsParameterDeclaration) is not null;
                            }
                        }
                    }
                    else if (location.Kind == Kind.ConditionalType)
                    {
                        // A type parameter declared using 'infer T' in a conditional type is visible only in
                        // the true branch of the conditional type.
                        useResult = lastLocation == location.TrueTypeSlot;
                    }
                    if (useResult)
                        break;
                    result = null;
                }
            }
            withinDeferredContext = withinDeferredContext || GetIsDeferredContext(location, lastLocation);
            var found = false;
            switch (location.Kind)
            {
                case Kind.SourceFile:
                case Kind.ModuleDeclaration:
                {
                    if (isModuleAttributes || location is SourceFile sourceFile && !IsExternalOrCommonJSModule(sourceFile))
                        break;
                    var moduleSymbol = GetSymbolOfDeclaration(location);
                    if (moduleSymbol is null)
                        break;
                    var moduleExports = moduleSymbol.Exports ?? new SymbolTable();
                    if (IsSourceFile(location) || IsModuleDeclaration(location) && (location.Flags & NodeFlags.Ambient) != 0 && !IsGlobalScopeAugmentation(location))
                    {
                        // It's an external module. First see if the module has an export default and if the local
                        // name of that export default matches.
                        result = moduleExports.Get(InternalSymbolName.Default);
                        if (result is not null)
                        {
                            var localSymbol = GetLocalSymbolForExportDefault(result);
                            if (localSymbol is not null && (result.Flags & meaning) != 0 && localSymbol.Name == name)
                            {
                                found = true;
                                break;
                            }
                            result = null;
                        }
                        // Because of module/namespace merging, a module's exports are in scope,
                        // yet we never want to treat an export specifier as putting a member in scope.
                        // Therefore, if the name we find is purely an export specifier, it is not actually considered in scope.
                        // Two things to note about this:
                        //     1. We have to check this without calling getSymbol. The problem with calling getSymbol
                        //        on an export specifier is that it might find the export specifier itself, and try to
                        //        resolve it as an alias. This will cause the checker to consider the export specifier
                        //        a circular alias reference when it might not be.
                        //     2. We check === SymbolFlags.Alias in order to check that the symbol is *purely*
                        //        an alias. If we used &, we'd be throwing out symbols that have non alias aspects,
                        //        which is not the desired behavior.
                        var moduleExport = moduleExports.Get(name);
                        if (moduleExport is not null && moduleExport.Flags == SymbolFlags.Alias &&
                            (GetDeclarationOfKind(moduleExport, Kind.ExportSpecifier) is not null || GetDeclarationOfKind(moduleExport, Kind.NamespaceExport) is not null))
                            break;
                    }
                    if (name != InternalSymbolName.Default)
                    {
                        result = LookupSymbol(moduleExports, name, meaning & SymbolFlags.ModuleMember);
                        if (result is not null)
                            found = true;
                    }
                    break;
                }
                case Kind.EnumDeclaration:
                {
                    var enumSymbol = GetSymbolOfDeclaration(location);
                    if (enumSymbol is null)
                        break;
                    result = LookupSymbol(enumSymbol.Exports ?? new SymbolTable(), name, meaning & SymbolFlags.EnumMember);
                    if (result is not null)
                        found = true;   // OnSuccessfullyResolvedSymbol checks cross-file enum references.
                    break;
                }
                case Kind.PropertyDeclaration:
                    if (DownlevelClassFields && !IsStatic(location) &&
                        FindConstructorDeclaration(location.Parent!)?.Locals() is { } constructorLocals &&
                        LookupSymbol(constructorLocals, name, meaning & SymbolFlags.Value) is not null)
                        propertyWithInvalidInitializer = location;
                    break;
                case Kind.ClassDeclaration:
                case Kind.ClassExpression:
                case Kind.InterfaceDeclaration:
                {
                    result = LookupSymbol(GetSymbolOfDeclaration(location)!.Members ?? new SymbolTable(), name, meaning & SymbolFlags.Type);
                    if (result is not null)
                    {
                        if (!IsTypeParameterSymbolDeclaredInContainer(result, location))
                        {
                            // ignore type parameters not declared in this container
                            result = null;
                            break;
                        }
                        if (lastLocation is not null && IsStatic(lastLocation))
                        {
                            // TypeScript 1.0 spec (April 2014): 3.4.1
                            // The scope of a type parameter extends over the entire declaration with which the type
                            // parameter list is associated, with the exception of static member declarations in classes.
                            // (The checker reports Static_members_cannot_reference_class_type_parameters when it asked
                            // with a message: StaticMemberReferencesTypeParameter.)
                            StaticMemberReferencesTypeParameter = true;
                            return null;
                        }
                        found = true;
                        break;
                    }
                    if (IsClassExpression(location) && (meaning & SymbolFlags.Class) != 0)
                    {
                        var className = location.Name();
                        if (className is not null && name == className.Text)
                        {
                            result = location.Symbol();
                            found = true;
                        }
                    }
                    break;
                }
                case Kind.ExpressionWithTypeArguments:
                    if (lastLocation == location.Expression() && IsHeritageClause(location.Parent) && location.Parent!.OperatorKind == Kind.ExtendsKeyword)
                    {
                        var heritageContainer = location.Parent.Parent!;
                        if (IsClassLike(heritageContainer))
                        {
                            result = LookupSymbol(GetSymbolOfDeclaration(heritageContainer)!.Members ?? new SymbolTable(), name, meaning & SymbolFlags.Type);
                            if (result is not null)
                                return null;   // Base class expressions cannot reference class type parameters
                        }
                    }
                    break;
                // It is not legal to reference a class's own type parameters from a computed property name that
                // belongs to the class. For example:
                //
                //   function foo<T>() { return '' }
                //   class C<T> { // <-- Class's own type parameter T
                //       [foo<T>()]() { } // <-- Reference to T from class's own computed property
                //   }
                case Kind.ComputedPropertyName:
                {
                    var grandparent = location.Parent!.Parent!;
                    if (IsClassLike(grandparent) || IsInterfaceDeclaration(grandparent))
                    {
                        // A reference to this grandparent's type parameters would be an error
                        result = LookupSymbol(GetSymbolOfDeclaration(grandparent)!.Members ?? new SymbolTable(), name, meaning & SymbolFlags.Type);
                        if (result is not null)
                            return null;
                    }
                    break;
                }
                case Kind.MethodDeclaration:
                case Kind.Constructor:
                case Kind.GetAccessor:
                case Kind.SetAccessor:
                case Kind.FunctionDeclaration:
                    if ((meaning & SymbolFlags.Variable) != 0 && name == "arguments")
                    {
                        result = GetArgumentsSymbol();
                        found = true;
                    }
                    break;
                case Kind.FunctionExpression:
                    if ((meaning & SymbolFlags.Variable) != 0 && name == "arguments")
                    {
                        result = GetArgumentsSymbol();
                        found = true;
                        break;
                    }
                    if ((meaning & SymbolFlags.Function) != 0)
                    {
                        var functionName = location.Name();
                        if (functionName is not null && name == functionName.Text)
                        {
                            result = location.Symbol();
                            found = true;
                        }
                    }
                    break;
                case Kind.Decorator:
                    // A parameter or member decorator is evaluated at class scope.
                    // A class decorator is evaluated outside the class, so the
                    // class's type parameters cannot shadow outer declarations.
                    if (location.Parent is { Kind: Kind.Parameter } parameter)
                        location = parameter;
                    if (location.Parent is { } target && (IsClassElement(target) || IsClassDeclaration(target)))
                        location = target;
                    break;
                case Kind.Parameter:
                    if (lastLocation is not null && (lastLocation == location.Initializer() || lastLocation == location.Name() && IsBindingPattern(lastLocation)))
                        associatedDeclarationForContainingInitializerOrBindingName ??= location;
                    break;
                case Kind.BindingElement:
                    if (lastLocation is not null && (lastLocation == location.Initializer() || lastLocation == location.Name() && IsBindingPattern(lastLocation)))
                    {
                        if (IsPartOfParameterDeclaration(location) && associatedDeclarationForContainingInitializerOrBindingName is null)
                            associatedDeclarationForContainingInitializerOrBindingName = location;
                    }
                    break;
                case Kind.InferType:
                    if ((meaning & SymbolFlags.TypeParameter) != 0)
                    {
                        var parameterName = location.TypeParameterSlot!.Name();
                        if (parameterName is not null && name == parameterName.Text)
                        {
                            result = location.TypeParameterSlot.Symbol();
                            found = true;
                        }
                    }
                    break;
                case Kind.ExportSpecifier:
                    if (lastLocation is not null && lastLocation == location.PropertyName() && location.Parent!.Parent!.ModuleSpecifierSlot is not null)
                        location = location.Parent.Parent.Parent!;
                    break;
            }
            if (found)
                break;
            if (IsSelfReferenceLocation(location, lastLocation))
                lastSelfReferenceLocation = location;
            lastLocation = location;
            location = location.Parent;
        }
        // References from a declaration to itself do not make that declaration used.
        if (isUse && result is not null && (lastSelfReferenceLocation is null || result != lastSelfReferenceLocation.Symbol()))
            SymbolReferenced?.Invoke(result, meaning);
        LastLocation = lastLocation;
        AssociatedDeclarationForContainingInitializerOrBindingName = associatedDeclarationForContainingInitializerOrBindingName;
        WithinDeferredContext = withinDeferredContext;
        if (result is null && !excludeGlobals)
            result = LookupSymbol(Globals, name, meaning | SymbolFlags.GlobalLookup);
        PropertyWithInvalidInitializer = propertyWithInvalidInitializer;
        return result;
    }

    private static bool IsSelfReferenceLocation(Node node, Node? lastLocation) => node.Kind switch
    {
        Kind.Parameter => lastLocation is not null && lastLocation == node.Name(),
        Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.InterfaceDeclaration or Kind.EnumDeclaration or
            Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.ModuleDeclaration => true,
        _ => false,
    };

    // getIsDeferredContext
    private static bool GetIsDeferredContext(Node location, Node? lastLocation)
    {
        if (location.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression))
        {
            // initializers in instance property declaration of class like entities are executed in constructor and thus deferred
            // A name is evaluated within the enclosing scope - so it shouldn't count as deferred
            return location.Kind == Kind.TypeQuery ||
                (IsFunctionLikeDeclaration(location) || location.Kind == Kind.PropertyDeclaration && !IsStatic(location)) &&
                (lastLocation is null || lastLocation != location.Name());
        }
        if (lastLocation is not null && lastLocation == location.Name())
            return false;
        // generator functions and async functions are not inlined in control flow when immediately invoked
        if (location.AsteriskTokenSlot is not null || HasSyntacticModifier(location, ModifierFlags.Async))
            return true;
        return GetImmediatelyInvokedFunctionExpression(location) is null;
    }

    private bool UseOuterVariableScopeInParameter(Symbol result, Node location, Node lastLocation)
    {
        if (IsParameterDeclaration(lastLocation))
        {
            var body = location.Body();
            if (body is not null && result.ValueDeclaration is { } valueDeclaration && valueDeclaration.Pos >= body.Pos && valueDeclaration.End <= body.End)
            {
                // check for several cases where we introduce temporaries that require moving the name/initializer of the parameter to the body
                // - static field in a class expression
                // - optional chaining pre-es2020
                // - nullish coalesce pre-es2020
                // - spread assignment in binding pattern pre-es2017
                if (!requiresScopeChange.TryGetValue(location, out var declarationRequiresScopeChange))
                    requiresScopeChange[location] = declarationRequiresScopeChange = location.Parameters().Any(RequiresScopeChange);
                return !declarationRequiresScopeChange;
            }
        }
        return false;
    }

    private bool RequiresScopeChange(Node node) =>
        RequiresScopeChangeWorker(node.Name()!) || node.Initializer() is { } initializer && RequiresScopeChangeWorker(initializer);

    private bool RequiresScopeChangeWorker(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ArrowFunction:
            case Kind.FunctionExpression:
            case Kind.FunctionDeclaration:
            case Kind.Constructor:
                return false;
            case Kind.MethodDeclaration:
            case Kind.GetAccessor:
            case Kind.SetAccessor:
            case Kind.PropertyAssignment:
                return RequiresScopeChangeWorker(node.Name()!);
            case Kind.PropertyDeclaration:
                if (HasStaticModifier(node))
                    return DownlevelClassFields;
                return RequiresScopeChangeWorker(node.Name()!);
            default:
                if (IsNullishCoalesce(node) || IsOptionalChain(node))
                    return DownlevelOptionalChainsAndCoalescing;
                if (IsBindingElement(node) && node.DotDotDotTokenSlot is not null && IsObjectBindingPattern(node.Parent))
                    return DownlevelObjectRestInParameters;
                if (IsTypeNode(node))
                    return false;
                return node.Children.Any(RequiresScopeChangeWorker);
        }
    }

    private Symbol? GetSymbolOfDeclaration(Node node) =>
        GetSymbolOfDeclarationHook is { } hook ? hook(node) : node.Symbol();   // Default implementation does not support merged symbols

    private Symbol? LookupSymbol(SymbolTable symbols, string name, SymbolFlags meaning)
    {
        if (Lookup is { } lookup)
            return lookup(symbols, name, meaning);
        // Default implementation does not support following aliases or merged symbols
        if (meaning != 0 && symbols.Get(name) is { } symbol && (symbol.Flags & meaning) != 0)
            return symbol;
        return null;
    }

    private Symbol GetArgumentsSymbol() =>
        // Default implementation synthesizes a transient symbol for `arguments`
        ArgumentsSymbol ??= new Symbol(SymbolFlags.Property | SymbolFlags.Transient, "arguments");

    public static Symbol? GetLocalSymbolForExportDefault(Symbol symbol)
    {
        if (!IsExportDefaultSymbol(symbol) || symbol.Declarations is not { Count: > 0 })
            return null;
        foreach (var declaration in symbol.Declarations)
        {
            if (declaration.LocalSymbol() is { } localSymbol)
                return localSymbol;
        }
        return null;
    }

    private static bool IsExportDefaultSymbol(Symbol symbol) =>
        symbol.Declarations is { Count: > 0 } declarations && HasSyntacticModifier(declarations[0], ModifierFlags.Default);

    private static bool IsTypeParameterSymbolDeclaredInContainer(Symbol symbol, Node container) =>
        (symbol.Declarations ?? []).Any(declaration => declaration.Kind == Kind.TypeParameter && declaration.Parent == container);
}
