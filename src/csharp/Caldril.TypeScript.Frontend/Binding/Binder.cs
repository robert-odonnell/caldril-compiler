// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/binder.go:
// ContainerFlags, Binder, BindSourceFile, bindSourceFile, newSymbol, declareSymbol,
// declareSymbolEx, getDeclarationName, getDisplayName, GetSymbolNameForPrivateIdentifier,
// declareModuleMember, declareClassMember, declareSourceFileMember,
// declareSymbolAndAddToSymbolTable, bind, bindPropertyWorker,
// bindSourceFileIfExternalModule, bindSourceFileAsExternalModule, bindImportClause,
// bindExportDeclaration, bindExportAssignment, setExportContextFlag,
// hasExportDeclarations, bindFunctionExpression, bindClassLikeDeclaration,
// bindPropertyOrMethodOrAccessor, bindFunctionOrConstructorType, bindEnumDeclaration,
// bindVariableDeclarationOrBindingElement, bindParameter, bindFunctionDeclaration,
// getInferTypeContainer, bindAnonymousDeclaration, bindBlockScopedDeclaration,
// bindTypeParameter, bindContainer, bindChildren, bindEachChild, bindEach,
// bindEachStatementFunctionsFirst, addToContainerChain, addDeclarationToSymbol,
// SetValueDeclaration, GetContainerFlags, getOptionalSymbolFlagForNode,
// isAssignmentDeclaration, isEffectiveModuleDeclaration. The control flow functions
// are in Binder.Flow.cs, assignments in Binder.Assignments.cs, namespaces and
// ambient modules in Binder.Modules.cs and diagnostics in Binder.Diagnostics.cs.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. TypeScript assignment declarations and strict
// mode diagnostics live in Binder.Assignments.cs and Binder.Diagnostics.cs.
// JS-only binding (CommonJS, constructor assignments, JSDoc aliases) and
// parse-error propagation are outside the clean TypeScript input contract.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

[Flags]
internal enum ContainerFlags
{
    // The current node is not a container, and no container manipulation should happen before
    // recursing into it.
    None = 0,
    // The current node is a container.  It should be set as the current container (and block-
    // container) before recursing into it.  The current node does not have locals.  Examples:
    //
    //      Classes, ObjectLiterals, TypeLiterals, Interfaces...
    IsContainer = 1 << 0,
    // The current node is a block-scoped-container.  It should be set as the current block-
    // container before recursing into it.  Examples:
    //
    //      Blocks (when not parented by functions), Catch clauses, For/For-in/For-of statements...
    IsBlockScopedContainer = 1 << 1,
    // The current node is the container of a control flow path. The current control flow should
    // be saved and restored, and a new control flow initialized within the container.
    IsControlFlowContainer = 1 << 2,
    IsFunctionLike = 1 << 3,
    IsFunctionExpression = 1 << 4,
    HasLocals = 1 << 5,
    IsInterface = 1 << 6,
    IsObjectLiteralOrClassExpressionMethodOrAccessor = 1 << 7,
    IsThisContainer = 1 << 8,
    PropagatesThisKeyword = 1 << 9,
}

internal sealed partial class Binder
{
    private readonly SourceFile file;

    private Node container = null!;
    private Node? thisContainer;
    private Node blockScopeContainer = null!;
    private Node? lastContainer;
    private bool seenThisKeyword;
    private int symbolCount;
    private NodeFlags emitFlags;

    private Binder(SourceFile file) => this.file = file;

    public static void BindSourceFile(SourceFile file)
    {
        // Publish one graph for all consumers, including deferred assignments.
        lock (file.BindLock)
        {
            if (file.IsBound)
                return;
            var binder = new Binder(file);
            binder.Bind(file.AsNode());
            binder.BindDeferredExpandoAssignments();
            file.SymbolCount = binder.symbolCount;
            file.IsBound = true;
        }
    }

    private Symbol NewSymbol(SymbolFlags flags, string name)
    {
        symbolCount++;
        return new Symbol(flags, name);
    }

    /**
     * Declares a Symbol for the node and adds it to symbols. Reports errors for conflicting identifier names.
     * @param symbolTable - The symbol table which node will be added to.
     * @param parent - node's parent declaration.
     * @param node - The declaration to be added to the symbol table
     * @param includes - The SymbolFlags that node has in addition to its declaration type (eg: export, ambient, etc.)
     */
    private Symbol DeclareSymbol(SymbolTable symbolTable, Symbol? parent, Node node, SymbolFlags includes) =>
        DeclareSymbol(symbolTable, parent, node, includes, includes.Exclusions());

    private Symbol DeclareSymbol(SymbolTable symbolTable, Symbol? parent, Node node, SymbolFlags includes, SymbolFlags excludes) =>
        DeclareSymbolEx(symbolTable, parent, node, includes, excludes, isReplaceableByMethod: false, isComputedName: false);

    private Symbol DeclareSymbolEx(SymbolTable symbolTable, Symbol? parent, Node node, SymbolFlags includes, SymbolFlags excludes,
        bool isReplaceableByMethod, bool isComputedName)
    {
        System.Diagnostics.Debug.Assert(isComputedName || !HasDynamicName(node));
        var isDefaultExport = HasSyntacticModifier(node, ModifierFlags.Default) ||
            IsExportSpecifier(node) && ModuleExportNameIsDefault(node.Name()!);
        // The exported symbol for an export default function/class node is always named "default"
        string name;
        if (isComputedName)
            name = InternalSymbolName.Computed;
        else if (isDefaultExport && parent is not null)
            name = InternalSymbolName.Default;
        else
            name = GetDeclarationName(node);
        Symbol? symbol;
        if (name == InternalSymbolName.Missing)
        {
            symbol = NewSymbol(SymbolFlags.None, InternalSymbolName.Missing);
        }
        else
        {
            // Check and see if the symbol table already has a symbol with this name.  If not,
            // create a new symbol with this name and add it to the table.  Note that we don't
            // give the new symbol any flags *yet*.  This ensures that it will not conflict
            // with the 'excludes' flags we pass in.
            //
            // If we do get an existing symbol, see if it conflicts with the new symbol we're
            // creating.  For example, a 'var' symbol and a 'class' symbol will conflict within
            // the same symbol table.  If we have a conflict, report the issue on each
            // declaration we have for this symbol, and then create a new symbol for this
            // declaration.
            //
            // Note that when properties declared in Javascript constructors
            // (marked by isReplaceableByMethod) conflict with another symbol, the property loses.
            // Always. This allows the common Javascript pattern of overwriting a prototype method
            // with an bound instance method of the same type: `this.method = this.method.bind(this)`
            //
            // If we created a new symbol, either because we didn't have a symbol with this name
            // in the symbol table, or we conflicted with an existing symbol, then just add this
            // node as the sole declaration of the new symbol.
            //
            // Otherwise, we'll be merging into a compatible existing symbol (for example when
            // you have multiple 'vars' with the same name in the same container).  In this case
            // just add this node into the declarations list of the symbol.
            symbol = symbolTable.Get(name);
            if (symbol is null)
            {
                symbol = NewSymbol(SymbolFlags.None, name);
                symbolTable.Set(name, symbol);
                if (isReplaceableByMethod)
                    symbol.Flags |= SymbolFlags.ReplaceableByMethod;
            }
            else if (isReplaceableByMethod && (symbol.Flags & SymbolFlags.ReplaceableByMethod) == 0)
            {
                // A symbol already exists, so don't add this as a declaration.
                return symbol;
            }
            else if ((symbol.Flags & excludes) != 0)
            {
                if ((symbol.Flags & SymbolFlags.ReplaceableByMethod) != 0)
                {
                    // Javascript constructor-declared symbols can be discarded in favor of
                    // prototype symbols like methods.
                    symbol = NewSymbol(SymbolFlags.None, name);
                    symbolTable.Set(name, symbol);
                }
                else if (!((includes & SymbolFlags.Variable) != 0 && (symbol.Flags & SymbolFlags.Assignment) != 0 ||
                    (includes & SymbolFlags.Assignment) != 0 && (symbol.Flags & SymbolFlags.Variable) != 0))
                {
                    ReportDeclarationConflict(node, symbol, includes, isDefaultExport);
                    // When get or set accessor conflicts with a non-accessor or an accessor of a different kind, we mark
                    // the symbol as a full accessor such that all subsequent declarations are considered conflicting. This
                    // for example ensures that a get accessor followed by a non-accessor followed by a set accessor with the
                    // same name are all marked as duplicates.
                    if ((symbol.Flags & SymbolFlags.Accessor) != 0 && (symbol.Flags & SymbolFlags.Accessor) != (includes & SymbolFlags.Accessor))
                        symbol.Flags |= SymbolFlags.Accessor;
                    symbol = NewSymbol(SymbolFlags.None, name);
                }
            }
        }
        AddDeclarationToSymbol(symbol, node, includes);
        if (symbol.Parent is null)
            symbol.Parent = parent;
        else if (symbol.Parent != parent)
            throw new InvalidOperationException("Existing symbol parent should match new one");
        return symbol;
    }

    // Should not be called on a declaration with a computed property name,
    // unless it is a well known Symbol.
    private static string GetDeclarationName(Node node)
    {
        if (IsExportAssignment(node))
            return node.IsExportEquals ? InternalSymbolName.ExportEquals : InternalSymbolName.Default;
        var name = GetNameOfDeclaration(node);
        if (name is not null)
        {
            if (IsAmbientModule(node))
            {
                var moduleName = name.Text;
                if (IsGlobalScopeAugmentation(node))
                    return InternalSymbolName.Global;
                if (TryParsePattern(moduleName) is var pattern && pattern.IsValid() && pattern.StarIndex >= 0)
                {
                    if (node.ModuleAttributesSlot is { } attributes)
                        return InternalSymbolName.Prefix + "\"" + moduleName + "\"pattern@" + attributes.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                return "\"" + moduleName + "\"";
            }
            if (IsPrivateIdentifier(name))
            {
                // containingClass exists because private names only allowed inside classes
                var containingClass = GetContainingClass(node);
                if (containingClass is null)
                {
                    // we can get here in cases where there is already a parse error.
                    return InternalSymbolName.Missing;
                }
                return GetSymbolNameForPrivateIdentifier(containingClass.Symbol()!, name.Text);
            }
            if (IsPropertyNameLiteral(name) || name.Kind == Kind.JsxNamespacedName)
                return name.Text;
            if (IsComputedPropertyName(name))
            {
                var nameExpression = name.Expression()!;
                // treat computed property names where expression is string/numeric literal as just string/numeric literal
                if (IsStringOrNumericLiteralLike(nameExpression))
                    return nameExpression.Text;
                if (IsSignedNumericLiteral(nameExpression))
                    return (nameExpression.OperatorKind == Kind.MinusToken ? "-" : "+") + nameExpression.Expression()!.Text;
                throw new InvalidOperationException("Only computed properties with literal names have declaration names");
            }
            return InternalSymbolName.Missing;
        }
        return node.Kind switch
        {
            Kind.Constructor => InternalSymbolName.Constructor,
            Kind.FunctionType or Kind.CallSignature => InternalSymbolName.Call,
            Kind.ConstructorType or Kind.ConstructSignature => InternalSymbolName.New,
            Kind.IndexSignature => InternalSymbolName.Index,
            Kind.ExportDeclaration => InternalSymbolName.ExportStar,
            Kind.SourceFile or Kind.BinaryExpression => InternalSymbolName.ExportEquals,
            _ => InternalSymbolName.Missing,
        };
    }

    private string GetDisplayName(Node node)
    {
        if (node.Name() is { } nameNode)
            return DeclarationNameText(nameNode);
        var name = GetDeclarationName(node);
        return name != InternalSymbolName.Missing ? name : "(Missing)";
    }

    public static string GetSymbolNameForPrivateIdentifier(Symbol containingClassSymbol, string description) =>
        InternalSymbolName.Prefix + "#" + containingClassSymbol.Id + "@" + description;

    private Symbol DeclareModuleMember(Node node, SymbolFlags symbolFlags, SymbolFlags symbolExcludes)
    {
        var container = this.container;
        var hasExportModifier = (GetCombinedModifierFlags(node) & ModifierFlags.Export) != 0;
        if ((symbolFlags & SymbolFlags.Alias) != 0)
        {
            if (node.Kind == Kind.ExportSpecifier || node.Kind == Kind.ImportEqualsDeclaration && hasExportModifier)
                return DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
            return DeclareSymbol(SymbolTables.GetLocals(container), null /*parent*/, node, symbolFlags, symbolExcludes);
        }
        // Exported module members are given 2 symbols: A local symbol that is classified with an ExportValue flag,
        // and an associated export symbol with all the correct flags set on it. There are 2 main reasons:
        //
        //   1. We treat locals and exports of the same name as mutually exclusive within a container.
        //      That means the binder will issue a Duplicate Identifier error if you mix locals and exports
        //      with the same name in the same container.
        //      TODO: Make this a more specific error and decouple it from the exclusion logic.
        //   2. When we checkIdentifier in the checker, we set its resolved symbol to the local symbol,
        //      but return the export symbol (by calling getExportSymbolOfValueSymbolIfExported). That way
        //      when the emitter comes back to it, it knows not to qualify the name if it was found in a containing scope.
        //
        // NOTE: Nested ambient modules always should go to to 'locals' table to prevent their automatic merge
        //       during global merging in the checker. Why? The only case when ambient module is permitted inside another module is module augmentation
        //       and this case is specially handled. Module augmentations should only be merged with original module definition
        //       and should never be merged directly with other augmentation, and the latter case would be possible if automatic merge is allowed.
        if (!IsAmbientModule(node) && (hasExportModifier || (container.Flags & NodeFlags.ExportContext) != 0))
        {
            if (!container.IsLocalsContainer() || HasSyntacticModifier(node, ModifierFlags.Default) && GetDeclarationName(node) == InternalSymbolName.Missing)
            {
                // No local symbol for an unnamed default!
                return DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
            }
            var exportKind = (symbolFlags & SymbolFlags.Value) != 0 ? SymbolFlags.ExportValue : SymbolFlags.None;
            var local = DeclareSymbol(SymbolTables.GetLocals(container), null /*parent*/, node, exportKind, symbolExcludes);
            local.ExportSymbol = DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
            node.LocalSymbolSlot = local;
            return local;
        }
        return DeclareSymbol(SymbolTables.GetLocals(container), null /*parent*/, node, symbolFlags, symbolExcludes);
    }

    private Symbol DeclareClassMember(Node node, SymbolFlags symbolFlags, SymbolFlags symbolExcludes)
    {
        if (IsStatic(node))
            return DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
        return DeclareSymbol(SymbolTables.GetMembers(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
    }

    private Symbol DeclareSourceFileMember(Node node, SymbolFlags symbolFlags, SymbolFlags symbolExcludes)
    {
        if (IsExternalModule(file))
            return DeclareModuleMember(node, symbolFlags, symbolExcludes);
        return DeclareSymbol(SymbolTables.GetLocals(file.AsNode()), null /*parent*/, node, symbolFlags, symbolExcludes);
    }

    private Symbol DeclareSymbolAndAddToSymbolTable(Node node, SymbolFlags symbolFlags) =>
        DeclareSymbolAndAddToSymbolTable(node, symbolFlags, symbolFlags.Exclusions());

    private Symbol DeclareSymbolAndAddToSymbolTable(Node node, SymbolFlags symbolFlags, SymbolFlags symbolExcludes)
    {
        switch (container.Kind)
        {
            case Kind.ModuleDeclaration:
                return DeclareModuleMember(node, symbolFlags, symbolExcludes);
            case Kind.SourceFile:
                return DeclareSourceFileMember(node, symbolFlags, symbolExcludes);
            case Kind.ClassExpression:
            case Kind.ClassDeclaration:
                return DeclareClassMember(node, symbolFlags, symbolExcludes);
            case Kind.EnumDeclaration:
                return DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
            case Kind.TypeLiteral:
            case Kind.ObjectLiteralExpression:
            case Kind.InterfaceDeclaration:
            case Kind.JsxAttributes:
                return DeclareSymbol(SymbolTables.GetMembers(container.Symbol()!), container.Symbol(), node, symbolFlags, symbolExcludes);
            case Kind.FunctionType:
            case Kind.ConstructorType:
            case Kind.CallSignature:
            case Kind.ConstructSignature:
            case Kind.IndexSignature:
            case Kind.MethodDeclaration:
            case Kind.MethodSignature:
            case Kind.Constructor:
            case Kind.GetAccessor:
            case Kind.SetAccessor:
            case Kind.FunctionDeclaration:
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
            case Kind.ClassStaticBlockDeclaration:
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
            case Kind.MappedType:
                return DeclareSymbol(SymbolTables.GetLocals(container), null /*parent*/, node, symbolFlags, symbolExcludes);
        }
        throw new InvalidOperationException("Unhandled case in declareSymbolAndAddToSymbolTable");
    }

    private void Bind(Node? node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node is null)
            return;
        BindDeclaration(node);
        // Then we recurse into the children of the node to bind them as well. For certain
        // symbols we do specialized work when we recurse. For example, we'll keep track of
        // the current 'container' node when it changes. This helps us know which symbol table
        // a local should go into for example. Since terminal nodes are known not to have
        // children, as an optimization we don't process those.
        if (node.Kind > Kind.LastToken)
        {
            var containerFlags = GetContainerFlags(node);
            if (containerFlags == ContainerFlags.None)
                BindChildren(node);
            else
                BindContainer(node, containerFlags);
            // A function held back by a local is created after its whole declaration list.
            if (node.Kind == Kind.VariableStatement)
                node.DeclarationListSlot!.CreationFlow = currentFlow;
        }
    }

    private void BindDeclaration(Node node)
    {
        CheckStrictMode(node);
        if (!file.IsDeclarationFile && (node.Flags & NodeFlags.Ambient) == 0 && IsAsyncFunction(node))
            emitFlags |= NodeFlags.HasAsyncFunctions;
        // Block-local functions can be created at block or case entry.
        if (node.Kind is Kind.Block or Kind.CaseClause or Kind.DefaultClause)
            node.CreationFlow = node.Kind == Kind.Block && currentFlow == unreachableFlow ? null : currentFlow;
        // First we bind declaration nodes to a symbol if possible. We'll both create a symbol
        // and then potentially add the symbol to an appropriate symbol table. Possible
        // destination symbol tables are:
        //
        //  1) The 'exports' table of the current container's symbol.
        //  2) The 'members' table of the current container's symbol.
        //  3) The 'locals' table of the current container.
        //
        // However, not all symbols will end up in any of these tables. 'Anonymous' symbols
        // (like TypeLiterals for example) will not be put in any table.
        switch (node.Kind)
        {
            case Kind.Identifier:
                node.FlowNode = currentFlow;
                break;
            case Kind.ThisKeyword:
            case Kind.SuperKeyword:
                if (node.Kind == Kind.ThisKeyword)
                    seenThisKeyword = true;
                node.FlowNode = currentFlow;
                break;
            case Kind.QualifiedName:
                if (currentFlow is not null && IsPartOfTypeQuery(node))
                    node.FlowNode = currentFlow;
                break;
            case Kind.MetaProperty:
                node.FlowNode = currentFlow;
                break;
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                if (currentFlow is not null && IsNarrowableReference(node))
                    SetFlowNode(node, currentFlow);
                break;
            case Kind.BinaryExpression:
                BindExpandoPropertyAssignment(node);
                break;
            case Kind.ThisType:
                seenThisKeyword = true;
                break;
            case Kind.TypeParameter:
                BindTypeParameter(node);
                break;
            case Kind.Parameter:
                BindParameter(node);
                break;
            case Kind.VariableDeclaration:
                BindVariableDeclarationOrBindingElement(node);
                break;
            case Kind.BindingElement:
                node.FlowNode = currentFlow;
                BindVariableDeclarationOrBindingElement(node);
                break;
            case Kind.PropertyDeclaration:
            case Kind.PropertySignature:
                BindPropertyWorker(node);
                break;
            case Kind.PropertyAssignment:
            case Kind.ShorthandPropertyAssignment:
                BindPropertyOrMethodOrAccessor(node, SymbolFlags.Property);
                break;
            case Kind.EnumMember:
                BindPropertyOrMethodOrAccessor(node, SymbolFlags.EnumMember);
                break;
            case Kind.CallSignature:
            case Kind.ConstructSignature:
            case Kind.IndexSignature:
                DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.Signature);
                break;
            case Kind.MethodDeclaration:
            case Kind.MethodSignature:
                BindPropertyOrMethodOrAccessor(node, SymbolFlags.Method | GetOptionalSymbolFlagForNode(node));
                break;
            case Kind.FunctionDeclaration:
                BindFunctionDeclaration(node);
                break;
            case Kind.Constructor:
                DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.Constructor);
                break;
            case Kind.GetAccessor:
                BindPropertyOrMethodOrAccessor(node, SymbolFlags.GetAccessor);
                break;
            case Kind.SetAccessor:
                BindPropertyOrMethodOrAccessor(node, SymbolFlags.SetAccessor);
                break;
            case Kind.FunctionType:
            case Kind.ConstructorType:
                BindFunctionOrConstructorType(node);
                break;
            case Kind.TypeLiteral:
            case Kind.MappedType:
                BindAnonymousDeclaration(node, SymbolFlags.TypeLiteral, InternalSymbolName.Type);
                break;
            case Kind.JsxAttributes:
                BindAnonymousDeclaration(node, SymbolFlags.ObjectLiteral, InternalSymbolName.JSXAttributes);
                break;
            case Kind.JsxAttribute:
                DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.Property);
                break;
            case Kind.ObjectLiteralExpression:
                BindAnonymousDeclaration(node, SymbolFlags.ObjectLiteral, InternalSymbolName.Object);
                break;
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
                BindFunctionExpression(node);
                break;
            case Kind.ClassExpression:
            case Kind.ClassDeclaration:
                BindClassLikeDeclaration(node);
                break;
            case Kind.InterfaceDeclaration:
                BindBlockScopedDeclaration(node, SymbolFlags.Interface);
                break;
            // CallExpression: JS assignment declarations and CommonJS indicators (not in the profile).
            case Kind.TypeAliasDeclaration:
                BindBlockScopedDeclaration(node, SymbolFlags.TypeAlias);
                break;
            case Kind.EnumDeclaration:
                BindEnumDeclaration(node);
                break;
            case Kind.ModuleDeclaration:
                BindModuleDeclaration(node);
                break;
            case Kind.ImportEqualsDeclaration:
            case Kind.NamespaceImport:
            case Kind.ImportSpecifier:
            case Kind.ExportSpecifier:
                DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.Alias);
                break;
            case Kind.NamespaceExportDeclaration:
                BindNamespaceExportDeclaration(node);
                break;
            case Kind.ImportClause:
                BindImportClause(node);
                break;
            case Kind.ExportDeclaration:
                BindExportDeclaration(node);
                break;
            case Kind.ExportAssignment:
                BindExportAssignment(node);
                break;
            case Kind.SourceFile:
                BindSourceFileIfExternalModule();
                break;
        }
    }

    private void BindPropertyWorker(Node node)
    {
        var isAutoAccessor = IsAutoAccessorPropertyDeclaration(node);
        var includes = isAutoAccessor ? SymbolFlags.Accessor : SymbolFlags.Property;
        BindPropertyOrMethodOrAccessor(node, includes | GetOptionalSymbolFlagForNode(node));
    }

    private void BindSourceFileIfExternalModule()
    {
        SetExportContextFlag(file.AsNode());
        if (IsExternalOrCommonJSModule(file))
            BindSourceFileAsExternalModule();
        else if ((file.Flags & NodeFlags.JsonFile) != 0)
        {
            BindSourceFileAsExternalModule();
            // JSON has an implicit module.exports assignment. Keep the
            // module symbol on the file itself, as the native binder does.
            var module = file.Symbol()!;
            DeclareSymbol(SymbolTables.GetExports(module), module, file, SymbolFlags.Property, SymbolFlags.All);
            file.SymbolSlot = module;
        }
    }

    private void BindSourceFileAsExternalModule() =>
        BindAnonymousDeclaration(file.AsNode(), SymbolFlags.ValueModule, "\"" + RemoveFileExtension(file.FileName) + "\"");

    private static string RemoveFileExtension(string fileName)
    {
        foreach (var extension in new[] { ".d.ts", ".d.mts", ".d.cts", ".ts", ".tsx", ".mts", ".cts", ".js", ".jsx", ".mjs", ".cjs", ".json" })
        {
            if (fileName.EndsWith(extension, StringComparison.Ordinal))
                return fileName[..^extension.Length];
        }
        return fileName;
    }

    private void BindImportClause(Node node)
    {
        if (node.Name() is not null)
            DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.Alias);
    }

    private void BindExportDeclaration(Node node)
    {
        if (container.Symbol() is null)
        {
            // Export * in some sort of block construct
            BindAnonymousDeclaration(node, SymbolFlags.ExportStar, GetDeclarationName(node));
        }
        else if (node.ExportClauseSlot is null)
        {
            // All export * declarations are collected in an __export symbol
            DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, SymbolFlags.ExportStar);
        }
        else if (IsNamespaceExport(node.ExportClauseSlot))
        {
            DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node.ExportClauseSlot, SymbolFlags.Alias);
        }
    }

    private void BindExportAssignment(Node node)
    {
        if (container.Symbol() is null && IsExportAssignment(node))
        {
            // Incorrect export assignment in some sort of block construct
            BindAnonymousDeclaration(node, SymbolFlags.Value, GetDeclarationName(node));
        }
        else
        {
            // If there is an `export default x;` alias declaration, can't `export default` anything else.
            // (In contrast, you can still have `export default function f() {}` and `export default interface I {}`.)
            var flags = ExpressionIsAlias(node.Expression()!) ? SymbolFlags.Alias : SymbolFlags.Property;
            var symbol = DeclareSymbol(SymbolTables.GetExports(container.Symbol()!), container.Symbol(), node, flags, SymbolFlags.All);
            if (node.IsExportEquals)
            {
                // Ensure export assignments have a ValueDeclaration set.
                SetValueDeclaration(symbol, node);
            }
        }
    }

    private static void SetExportContextFlag(Node node)
    {
        // A declaration source file or ambient module declaration that contains no export declarations (but possibly regular
        // declarations with export modifiers) is an export context in which declarations are implicitly exported.
        if ((node.Flags & NodeFlags.Ambient) != 0 && !HasExportDeclarations(node))
            node.Flags |= NodeFlags.ExportContext;
        else
            node.Flags &= ~NodeFlags.ExportContext;
    }

    private static bool HasExportDeclarations(Node node)
    {
        IReadOnlyList<Node> statements = [];
        switch (node.Kind)
        {
            case Kind.SourceFile:
                statements = node.Statements();
                break;
            case Kind.ModuleDeclaration:
                if (node.Body() is { } body && IsModuleBlock(body))
                    statements = body.Statements();
                break;
        }
        return statements.Any(static s => IsExportDeclaration(s) || IsExportAssignment(s));
    }

    private void BindFunctionExpression(Node node)
    {
        SetFlowNode(node, currentFlow);
        var bindingName = InternalSymbolName.Function;
        if (IsFunctionExpression(node) && node.Name() is { } name)
            bindingName = name.Text;
        BindAnonymousDeclaration(node, SymbolFlags.Function, bindingName);
    }

    private void BindClassLikeDeclaration(Node node)
    {
        var name = node.Name();
        switch (node.Kind)
        {
            case Kind.ClassDeclaration:
                BindBlockScopedDeclaration(node, SymbolFlags.Class);
                break;
            case Kind.ClassExpression:
                // The capture check needs the evaluation point even for anonymous classes.
                node.CreationFlow = currentFlow;
                BindAnonymousDeclaration(node, SymbolFlags.Class, name is not null ? name.Text : InternalSymbolName.Class);
                break;
        }
        var symbol = node.Symbol()!;
        // TypeScript 1.0 spec (April 2014): 8.4
        // Every class automatically contains a static property member named 'prototype', the
        // type of which is an instantiation of the class type with type Any supplied as a type
        // argument for each type parameter. It is an error to explicitly declare a static
        // property member with the name 'prototype'.
        //
        // Note: we check for this here because this class may be merging into a module.  The
        // module might have an exported variable called 'prototype'.  We can't allow that as
        // that would clash with the built-in 'prototype' for the class.
        var prototypeSymbol = NewSymbol(SymbolFlags.Property | SymbolFlags.Prototype, "prototype");
        var symbolExport = SymbolTables.GetExports(symbol).Get(prototypeSymbol.Name);
        if (symbolExport is not null)
            ErrorOnNode(symbolExport.Declarations![0], Checking.Diagnostic.Duplicate_identifier_0, prototypeSymbol.Name);
        SymbolTables.GetExports(symbol).Set(prototypeSymbol.Name, prototypeSymbol);
        prototypeSymbol.Parent = symbol;
    }

    private void BindPropertyOrMethodOrAccessor(Node node, SymbolFlags symbolFlags)
    {
        if (currentFlow is not null && IsObjectLiteralOrClassExpressionMethodOrAccessor(node))
            SetFlowNode(node, currentFlow);
        if (HasDynamicName(node))
            BindAnonymousDeclaration(node, symbolFlags, InternalSymbolName.Computed);
        else if ((symbolFlags & SymbolFlags.Method) != 0 && IsObjectLiteralMethod(node))
            DeclareSymbolAndAddToSymbolTable(node, symbolFlags, SymbolFlags.Value); // No overloads in object literals.
        else
            DeclareSymbolAndAddToSymbolTable(node, symbolFlags);
    }

    private void BindFunctionOrConstructorType(Node node)
    {
        // For a given function symbol "<...>(...) => T" we want to generate a symbol identical
        // to the one we would get for: { <...>(...): T }
        //
        // We do that by making an anonymous type literal symbol, and then setting the function
        // symbol as its sole member. To the rest of the system, this symbol will be indistinguishable
        // from an actual type literal symbol you would have gotten had you used the long form.
        var symbol = NewSymbol(SymbolFlags.Signature, GetDeclarationName(node));
        AddDeclarationToSymbol(symbol, node, SymbolFlags.Signature);
        var typeLiteralSymbol = NewSymbol(SymbolFlags.TypeLiteral, InternalSymbolName.Type);
        AddDeclarationToSymbol(typeLiteralSymbol, node, SymbolFlags.TypeLiteral);
        typeLiteralSymbol.Members = new SymbolTable();
        typeLiteralSymbol.Members.Set(symbol.Name, symbol);
    }

    private void BindEnumDeclaration(Node node)
    {
        if (IsEnumConst(node))
            BindBlockScopedDeclaration(node, SymbolFlags.ConstEnum);
        else
            BindBlockScopedDeclaration(node, SymbolFlags.RegularEnum);
    }

    private void BindVariableDeclarationOrBindingElement(Node node)
    {
        if (node.Name() is { } name && !IsBindingPattern(name))
        {
            // JS: IsVariableDeclarationInitializedToRequire is not in the profile.
            if (IsBlockOrCatchScoped(node))
            {
                BindBlockScopedDeclaration(node, SymbolFlags.BlockScopedVariable);
            }
            else if (IsPartOfParameterDeclaration(node))
            {
                DeclareParameterName(node);
            }
            else
            {
                DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.FunctionScopedVariable);
            }
        }
    }

    // Both a plain parameter and a name in a destructured parameter reject
    // duplicates, even though they share the symbol kind of a var declaration.
    private void DeclareParameterName(Node node) =>
        DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.FunctionScopedVariable, SymbolFlags.ParameterExcludes);

    private void BindParameter(Node node)
    {
        if (IsBindingPattern(node.Name()))
        {
            var index = node.Parent!.Parameters().ToList().IndexOf(node);
            BindAnonymousDeclaration(node, SymbolFlags.FunctionScopedVariable, "__" + index);
        }
        else
        {
            DeclareParameterName(node);
        }
        // If this is a property-parameter, then also declare the property symbol into the
        // containing class.
        if (IsParameterPropertyDeclaration(node, node.Parent!))
        {
            var classDeclaration = node.Parent!.Parent!;
            var flags = SymbolFlags.Property | (node.QuestionTokenSlot is not null ? SymbolFlags.Optional : SymbolFlags.None);
            DeclareSymbol(SymbolTables.GetMembers(classDeclaration.Symbol()!), classDeclaration.Symbol(), node, flags);
        }
    }

    private void BindFunctionDeclaration(Node node)
    {
        BindBlockScopedDeclaration(node, SymbolFlags.Function);
    }

    private static Node? GetInferTypeContainer(Node node)
    {
        var extendsType = FindAncestor(node, static n => n.Parent is { } parent && IsConditionalTypeNode(parent) && parent.ExtendsTypeSlot == n);
        return extendsType?.Parent;
    }

    private void BindAnonymousDeclaration(Node node, SymbolFlags symbolFlags, string name)
    {
        var symbol = NewSymbol(symbolFlags, name);
        if ((symbolFlags & (SymbolFlags.EnumMember | SymbolFlags.ClassMember)) != 0)
            symbol.Parent = container.Symbol();
        AddDeclarationToSymbol(symbol, node, symbolFlags);
    }

    private void BindBlockScopedDeclaration(Node node, SymbolFlags symbolFlags)
    {
        var symbolExcludes = symbolFlags.Exclusions();
        switch (blockScopeContainer.Kind)
        {
            case Kind.ModuleDeclaration:
                DeclareModuleMember(node, symbolFlags, symbolExcludes);
                break;
            case Kind.SourceFile when IsExternalOrCommonJSModule(file):
                DeclareModuleMember(node, symbolFlags, symbolExcludes);
                break;
            default:
                DeclareSymbol(SymbolTables.GetLocals(blockScopeContainer), null /*parent*/, node, symbolFlags, symbolExcludes);
                break;
        }
    }

    private void BindTypeParameter(Node node)
    {
        if (node.Parent!.Kind == Kind.InferType)
        {
            var inferContainer = GetInferTypeContainer(node.Parent);
            if (inferContainer is not null)
                DeclareSymbol(SymbolTables.GetLocals(inferContainer), null /*parent*/, node, SymbolFlags.TypeParameter);
            else
                BindAnonymousDeclaration(node, SymbolFlags.TypeParameter, GetDeclarationName(node));
        }
        else
        {
            DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.TypeParameter);
        }
    }

    private void BindContainer(Node node, ContainerFlags containerFlags)
    {
        // Before we recurse into a node's children, we first save the existing parent, container
        // and block-container.  Then after we pop out of processing the children, we restore
        // these saved values.
        var outer = (container, thisContainer, blockScopeContainer);
        // Depending on what kind of node this is, we may have to adjust the current container
        // and block-container.   If the current node is a container, then it is automatically
        // considered the current block-container as well.  Also, for containers that we know
        // may contain locals, we eagerly initialize the .locals field. We do this because
        // it's highly likely that the .locals will be needed to place some child in (for example,
        // a parameter, or variable declaration).
        //
        // However, we do not proactively create the .locals for block-containers because it's
        // totally normal and common for block-containers to never actually have a block-scoped
        // variable in them.  We don't want to end up allocating an object for every 'block' we
        // run into when most of them won't be necessary.
        if ((containerFlags & ContainerFlags.IsContainer) != 0)
        {
            container = node;
            blockScopeContainer = node;
            if ((containerFlags & ContainerFlags.HasLocals) != 0)
                AddToContainerChain(node);
        }
        else if ((containerFlags & ContainerFlags.IsBlockScopedContainer) != 0)
        {
            blockScopeContainer = node;
            AddToContainerChain(node);
        }
        if ((containerFlags & ContainerFlags.IsThisContainer) != 0)
            thisContainer = node;
        var tracksThis = (containerFlags & (ContainerFlags.IsControlFlowContainer | ContainerFlags.IsInterface)) != 0;
        var outerSeenThis = seenThisKeyword;
        if (tracksThis)
            seenThisKeyword = false;
        if ((containerFlags & ContainerFlags.IsControlFlowContainer) != 0)
        {
            var saveCurrentFlow = currentFlow;
            var outerTargets = (currentBreakTarget, currentContinueTarget, currentReturnTarget, currentExceptionTarget, activeLabelList, hasExplicitReturn);
            var isImmediatelyInvoked = (containerFlags & ContainerFlags.IsFunctionExpression) != 0 &&
                !HasSyntacticModifier(node, ModifierFlags.Async) &&
                !IsGeneratorFunctionExpression(node) &&
                GetImmediatelyInvokedFunctionExpression(node) is not null || node.Kind == Kind.ClassStaticBlockDeclaration;
            // A non-async, non-generator IIFE is considered part of the containing control flow. Return statements behave
            // similarly to break statements that exit to a label just past the statement body.
            if (!isImmediatelyInvoked)
            {
                var flowStart = NewFlowNode(FlowFlags.Start);
                currentFlow = flowStart;
                if ((containerFlags & (ContainerFlags.IsFunctionExpression | ContainerFlags.IsObjectLiteralOrClassExpressionMethodOrAccessor)) != 0)
                    flowStart.Node = node;
            }
            // We create a return control flow graph for IIFEs and constructors. For constructors
            // we use the return control flow graph in strict property initialization checks.
            currentReturnTarget = isImmediatelyInvoked || node.Kind == Kind.Constructor ? NewFlowNode(FlowFlags.BranchLabel) : null;
            currentExceptionTarget = null;
            currentBreakTarget = null;
            currentContinueTarget = null;
            activeLabelList = null;
            hasExplicitReturn = false;
            BindChildren(node);
            // Reset flags (for incremental scenarios)
            node.Flags &= ~NodeFlags.ReachabilityAndEmitFlags;
            if ((currentFlow!.Flags & FlowFlags.Unreachable) == 0 && (containerFlags & ContainerFlags.IsFunctionLike) != 0)
            {
                var bodyData = node.BodyData();
                if (bodyData is not null && NodeIsPresent(bodyData.Body()))
                {
                    if (currentFlow.Canonical != unreachableFlow)
                    {
                        node.Flags |= NodeFlags.HasImplicitReturn;
                        if (hasExplicitReturn)
                            node.Flags |= NodeFlags.HasExplicitReturn;
                    }
                    bodyData.EndFlowNode = currentFlow;
                }
            }
            if (node.Kind == Kind.SourceFile)
                node.Flags |= emitFlags;
            if (currentReturnTarget is not null)
            {
                AddAntecedent(currentReturnTarget, currentFlow);
                currentFlow = FinishFlowLabel(currentReturnTarget);
                if (node.Kind is Kind.Constructor or Kind.ClassStaticBlockDeclaration)
                    SetReturnFlowNode(node, currentFlow);
            }
            if (!isImmediatelyInvoked)
                currentFlow = saveCurrentFlow;
            (currentBreakTarget, currentContinueTarget, currentReturnTarget, currentExceptionTarget, activeLabelList, hasExplicitReturn) = outerTargets;
        }
        else
        {
            BindChildren(node);
        }
        if (tracksThis)
        {
            // ContainsThis overlaps HasExtendedUnicodeEscape on identifiers,
            // so reset it only on containers that own this flag.
            if (seenThisKeyword)
                node.Flags |= NodeFlags.ContainsThis;
            else
                node.Flags &= ~NodeFlags.ContainsThis;
            seenThisKeyword = outerSeenThis || seenThisKeyword && (containerFlags & ContainerFlags.PropagatesThisKeyword) != 0;
        }
        if (node is SourceFile source && IsExternalOrCommonJSModule(source) || IsAmbientModule(node))
            BindCommonJSTypeExports(node.Symbol()!);
        (container, thisContainer, blockScopeContainer) = outer;
    }

    private void BindChildren(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var saveInAssignmentPattern = inAssignmentPattern;
        // Most nodes aren't valid in an assignment pattern, so we clear the value here
        // and set it before we descend into nodes that could actually be part of an assignment pattern.
        inAssignmentPattern = false;

        if (currentFlow == unreachableFlow)
        {
            if (node.FlowNodeData() is { } flowNodeData)
                flowNodeData.FlowNode = null;
            if (IsPotentiallyExecutableNode(node))
                node.Flags |= NodeFlags.Unreachable;
            if (node.Kind == Kind.BinaryExpression)
                BindBinaryOperands(node, unreachable: true);
            else
                BindEachChild(node);
            inAssignmentPattern = saveInAssignmentPattern;
            return;
        }

        // Some statements have no ordinary predecessor but have a
        // short-circuit edge. Retain that edge without changing the pin.
        if (currentFlow?.Canonical == unreachableFlow && IsPotentiallyExecutableNode(node))
            node.Flags |= NodeFlags.Unreachable;
        if (Kind.FirstStatement <= node.Kind && node.Kind <= Kind.LastStatement)
        {
            if (node.FlowNodeData() is { } flowNodeData)
                flowNodeData.FlowNode = currentFlow;
        }

        switch (node.Kind)
        {
            case Kind.WhileStatement:
                BindWhileStatement(node);
                break;
            case Kind.DoStatement:
                BindDoStatement(node);
                break;
            case Kind.ForStatement:
                BindForStatement(node);
                break;
            case Kind.ForInStatement:
            case Kind.ForOfStatement:
                BindForInOrForOfStatement(node);
                break;
            case Kind.IfStatement:
                BindIfStatement(node);
                break;
            case Kind.ReturnStatement:
                BindReturnStatement(node);
                break;
            case Kind.ThrowStatement:
                BindThrowStatement(node);
                break;
            case Kind.BreakStatement:
                BindBreakStatement(node);
                break;
            case Kind.ContinueStatement:
                BindContinueStatement(node);
                break;
            case Kind.TryStatement:
                BindTryStatement(node);
                break;
            case Kind.SwitchStatement:
                BindSwitchStatement(node);
                break;
            case Kind.CaseBlock:
                BindCaseBlock(node);
                break;
            case Kind.CaseClause:
            case Kind.DefaultClause:
                BindCaseOrDefaultClause(node);
                break;
            case Kind.ExpressionStatement:
                BindExpressionStatement(node);
                break;
            case Kind.LabeledStatement:
                BindLabeledStatement(node);
                break;
            case Kind.PrefixUnaryExpression:
            case Kind.PostfixUnaryExpression:
                BindUnaryExpressionFlow(node);
                break;
            case Kind.BinaryExpression:
                if (IsDestructuringAssignment(node))
                {
                    // Carry over whether we are in an assignment pattern to
                    // binary expressions that could actually be an initializer
                    inAssignmentPattern = saveInAssignmentPattern;
                    BindDestructuringAssignmentFlow(node);
                    return;
                }
                BindBinaryExpressionFlow(node);
                break;
            case Kind.DeleteExpression:
                BindDeleteExpressionFlow(node);
                break;
            case Kind.ConditionalExpression:
                BindConditionalExpressionFlow(node);
                break;
            case Kind.VariableDeclaration:
                BindVariableDeclarationFlow(node);
                break;
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
            case Kind.NonNullExpression:
                BindAccessExpressionFlow(node);
                break;
            case Kind.CallExpression:
                BindCallExpressionFlow(node);
                break;
            case Kind.SourceFile:
                BindEachStatementFunctionsFirst(node.Statements());
                Bind(file.EndOfFileToken);
                break;
            case Kind.Block:
            case Kind.ModuleBlock:
                BindEachStatementFunctionsFirst(node.Statements());
                break;
            case Kind.BindingElement:
                BindBindingElementFlow(node);
                break;
            case Kind.Parameter:
                BindParameterFlow(node);
                break;
            case Kind.ShorthandPropertyAssignment:
                foreach (var child in node.Children)
                {
                    if (child == node.ObjectAssignmentInitializerSlot)
                        BindInitializer(child, assignmentTarget: true);
                    else
                        Bind(child);
                }
                break;
            case Kind.ObjectLiteralExpression:
            case Kind.ArrayLiteralExpression:
            case Kind.PropertyAssignment:
            case Kind.SpreadElement:
                inAssignmentPattern = saveInAssignmentPattern;
                BindEachChild(node);
                break;
            default:
                BindEachChild(node);
                break;
        }
        inAssignmentPattern = saveInAssignmentPattern;
    }

    private void BindEachChild(Node node)
    {
        foreach (var child in node.Children)
            Bind(child);
    }

    private void BindEach(IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
            Bind(node);
    }

    private void BindEachStatementFunctionsFirst(IReadOnlyList<Node> statements)
    {
        BindEach(statements.Where(static node => node.Kind == Kind.FunctionDeclaration));
        BindEach(statements.Where(static node => node.Kind != Kind.FunctionDeclaration));
    }

    private void AddToContainerChain(Node next)
    {
        if (lastContainer is not null)
            lastContainer.NextContainer = next;
        lastContainer = next;
    }

    private static void AddDeclarationToSymbol(Symbol symbol, Node node, SymbolFlags symbolFlags)
    {
        symbol.Flags |= symbolFlags;
        node.SymbolSlot = symbol;
        if (symbol.Declarations is null || !symbol.Declarations.Contains(node))
            symbol.AddDeclaration(node);
        // On merge of const enum module with class or function, reset const enum only flag (namespaces will already recalculate)
        if ((symbol.Flags & SymbolFlags.ConstEnumOnlyModule) != 0 && (symbol.Flags & (SymbolFlags.Function | SymbolFlags.Class | SymbolFlags.RegularEnum)) != 0)
            symbol.Flags &= ~SymbolFlags.ConstEnumOnlyModule;
        if ((symbolFlags & SymbolFlags.Value) != 0)
            SetValueDeclaration(symbol, node);
    }

    public static void SetValueDeclaration(Symbol symbol, Node node)
    {
        var valueDeclaration = symbol.ValueDeclaration;
        if (valueDeclaration is null ||
            IsAssignmentDeclaration(valueDeclaration) && !IsAssignmentDeclaration(node) ||
            valueDeclaration.Kind != node.Kind && IsEffectiveModuleDeclaration(valueDeclaration))
        {
            // Non-assignment declarations take precedence over assignment declarations and
            // non-namespace declarations take precedence over namespace declarations.
            symbol.ValueDeclaration = node;
        }
    }

    public static ContainerFlags GetContainerFlags(Node node)
    {
        switch (node.Kind)
        {
            case Kind.ClassExpression:
            case Kind.ClassDeclaration:
            case Kind.EnumDeclaration:
            case Kind.ObjectLiteralExpression:
            case Kind.TypeLiteral:
            case Kind.JsxAttributes:
                return ContainerFlags.IsContainer;
            case Kind.InterfaceDeclaration:
                return ContainerFlags.IsContainer | ContainerFlags.IsInterface;
            case Kind.ModuleDeclaration:
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
            case Kind.MappedType:
            case Kind.IndexSignature:
                return ContainerFlags.IsContainer | ContainerFlags.HasLocals;
            case Kind.SourceFile:
                return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals;
            case Kind.GetAccessor:
            case Kind.SetAccessor:
            case Kind.MethodDeclaration:
                if (IsObjectLiteralOrClassExpressionMethodOrAccessor(node))
                {
                    return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals | ContainerFlags.IsFunctionLike |
                        ContainerFlags.IsObjectLiteralOrClassExpressionMethodOrAccessor | ContainerFlags.IsThisContainer;
                }
                goto case Kind.Constructor;
            case Kind.Constructor:
            case Kind.FunctionDeclaration:
            case Kind.ClassStaticBlockDeclaration:
                return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals | ContainerFlags.IsFunctionLike | ContainerFlags.IsThisContainer;
            case Kind.MethodSignature:
            case Kind.CallSignature:
            case Kind.FunctionType:
            case Kind.ConstructSignature:
            case Kind.ConstructorType:
                return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals | ContainerFlags.IsFunctionLike | ContainerFlags.PropagatesThisKeyword;
            case Kind.FunctionExpression:
                return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals | ContainerFlags.IsFunctionLike | ContainerFlags.IsFunctionExpression | ContainerFlags.IsThisContainer;
            case Kind.ArrowFunction:
                return ContainerFlags.IsContainer | ContainerFlags.IsControlFlowContainer | ContainerFlags.HasLocals | ContainerFlags.IsFunctionLike | ContainerFlags.IsFunctionExpression | ContainerFlags.PropagatesThisKeyword;
            case Kind.ModuleBlock:
                return ContainerFlags.IsControlFlowContainer;
            case Kind.PropertyDeclaration:
                return node.Initializer() is not null ? ContainerFlags.IsControlFlowContainer | ContainerFlags.IsThisContainer : ContainerFlags.None;
            case Kind.CatchClause:
            case Kind.ForStatement:
            case Kind.ForInStatement:
            case Kind.ForOfStatement:
            case Kind.CaseBlock:
                return ContainerFlags.IsBlockScopedContainer | ContainerFlags.HasLocals;
            case Kind.Block:
                if (IsFunctionLike(node.Parent) || IsClassStaticBlockDeclaration(node.Parent))
                    return ContainerFlags.None;
                return ContainerFlags.IsBlockScopedContainer | ContainerFlags.HasLocals;
        }
        return ContainerFlags.None;
    }

    private static SymbolFlags GetOptionalSymbolFlagForNode(Node node) =>
        node.PostfixToken() is { Kind: Kind.QuestionToken } ? SymbolFlags.Optional : SymbolFlags.None;

    private static bool IsAssignmentDeclaration(Node declaration) =>
        IsBinaryExpression(declaration) || declaration.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression ||
        IsIdentifier(declaration) || IsCallExpression(declaration);

    private static bool IsEffectiveModuleDeclaration(Node node) => IsModuleDeclaration(node) || IsIdentifier(node);
}
