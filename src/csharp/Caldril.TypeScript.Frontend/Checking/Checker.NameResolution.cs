// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// createNameResolverForSuggestion, checkAndReportErrorForInvalidInitializer,
// checkAndReportErrorForMissingPrefix, onFailedToResolveSymbol,
// checkAndReportErrorForUsingTypeAsNamespace, checkAndReportErrorForExportingPrimitiveType,
// isPrimitiveTypeName, checkAndReportErrorForUsingNamespaceAsTypeOrValue,
// checkAndReportErrorForUsingTypeAsValue, isES2015OrLaterConstructorName, maybeMappedType,
// checkAndReportErrorForUsingValueAsType, getSuggestedSymbolForNonexistentSymbol,
// primitiveTypeAliasSuggestions, getSuggestionForSymbolNameLookup, onSuccessfullyResolvedSymbol,
// checkResolvedBlockScopedVariable, isBlockScopedNameDeclaredBeforeUse,
// isUsedInFunctionOrInstanceProperty, isImmediatelyUsedInInitializerOfBlockScopedVariable,
// isSameScopeDescendentOf, isPropertyImmediatelyReferencedWithinDeclaration,
// checkAndReportErrorForExtendingInterface, getEntityNameForExtendingInterface,
// getCannotFindNameDiagnosticForName, isInAmbientOrTypeNode (IsInTypeQuery).
// tsc/internal/binder/nameresolver.go: Resolve (cross-file enum member lookup).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Resolve reports cross-file references through its checker callback.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private NameResolver? suggestionNameResolver;

    private Diagnostic GetCannotFindNameDiagnosticForName(Node node)
    {
        switch (node.Text)
        {
            case "document" or "console":
                return Diagnostic.Cannot_find_name_0_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_include_dom;
            case "$":
                return compilerOptions.UsesWildcardTypes()
                    ? Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_jQuery_Try_npm_i_save_dev_types_Slashjquery
                    : Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_jQuery_Try_npm_i_save_dev_types_Slashjquery_and_then_add_jquery_to_the_types_field_in_your_tsconfig;
            case "beforeEach" or "describe" or "suite" or "it" or "test":
                return compilerOptions.UsesWildcardTypes()
                    ? Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_a_test_runner_Try_npm_i_save_dev_types_Slashjest_or_npm_i_save_dev_types_Slashmocha
                    : Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_a_test_runner_Try_npm_i_save_dev_types_Slashjest_or_npm_i_save_dev_types_Slashmocha_and_then_add_jest_or_mocha_to_the_types_field_in_your_tsconfig;
            case "process" or "require" or "Buffer" or "module" or "NodeJS":
                return compilerOptions.UsesWildcardTypes()
                    ? Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode
                    : Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode_and_then_add_node_to_the_types_field_in_your_tsconfig;
            case "Bun":
                return compilerOptions.UsesWildcardTypes()
                    ? Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_Bun_Try_npm_i_save_dev_types_Slashbun
                    : Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_Bun_Try_npm_i_save_dev_types_Slashbun_and_then_add_bun_to_the_types_field_in_your_tsconfig;
            case "Map" or "Set" or "Promise" or "Symbol" or "WeakMap" or "WeakSet" or "Iterator" or "AsyncIterator" or "SharedArrayBuffer" or "Atomics" or
                "AsyncIterable" or "AsyncIterableIterator" or "AsyncGenerator" or "AsyncGeneratorFunction" or "BigInt" or "Reflect" or "BigInt64Array" or "BigUint64Array":
                return Diagnostic.Cannot_find_name_0_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_1_or_later;
            case "await" when node.Parent is { Kind: Kind.CallExpression }:
                return Diagnostic.Cannot_find_name_0_Did_you_mean_to_write_this_in_an_async_function;
        }
        if (node.Parent?.Kind == Kind.ShorthandPropertyAssignment)
            return Diagnostic.No_value_exists_in_scope_for_the_shorthand_property_0_Either_declare_one_or_provide_an_initializer;
        return Diagnostic.Cannot_find_name_0;
    }

    // ---- failed resolution ----------------------------------------------------------------------

    private void ReportInvalidInitializer(Node? location, string name, Node property, Symbol? result)
    {
        if (result is null && location is not null && CheckAndReportErrorForMissingPrefix(location, name))
            return;
        var message = location is not null && property.Type() is { } type && type.Pos <= location.Pos && location.Pos <= type.End
            ? Diagnostic.MemberTypeReferencesConstructorLocal
            : Diagnostic.InitializerReferencesConstructorLocal;
        Error(location, message, DeclarationNameToString(property.Name()!), name);
    }

    private void OnFailedToResolveSymbol(Node? errorLocation, string name, SymbolFlags meaning, Diagnostic nameNotFoundMessage)
    {
        // The `const` in a `const` assertion (`x as const`) is a syntactic marker, not a real
        // type reference, and must never be resolved or reported as an unresolvable name.
        if (errorLocation?.Parent is { } p && IsConstTypeReference(p) && name == "const")
            return;
        if (errorLocation is not null && (CheckAndReportErrorForMissingPrefix(errorLocation, name) ||
            CheckAndReportErrorForExtendingInterface(errorLocation) ||
            CheckAndReportErrorForUsingTypeAsNamespace(errorLocation, name, meaning) ||
            CheckAndReportErrorForExportingPrimitiveType(errorLocation, name) ||
            CheckAndReportErrorForUsingNamespaceAsTypeOrValue(errorLocation, name, meaning) ||
            CheckAndReportErrorForUsingTypeAsValue(errorLocation, name, meaning) ||
            CheckAndReportErrorForUsingValueAsType(errorLocation, name, meaning)))
            return;
        var declarationName = name;
        if (errorLocation is not null && IsIdentifier(errorLocation) && errorLocation.Text == name)
            declarationName = DeclarationNameToString(errorLocation); // use escape sequences from original file
        // As upstream, prefer the earliest library entry over spelling corrections.
        if (LibraryFeatures.TryGetValue(name, out var features))
        {
            Error(errorLocation, nameNotFoundMessage, declarationName, features[0].Library);
            return;
        }
        // Then spelling suggestions
        var suggestion = GetSuggestedSymbolForNonexistentSymbol(errorLocation, name, meaning);
        if (suggestion is not null && !(suggestion.ValueDeclaration is { } vd && IsAmbientModule(vd) && IsGlobalScopeAugmentation(vd)))
        {
            var suggestionName = SymbolToString(suggestion);
            var message = meaning == SymbolFlags.Namespace ? Diagnostic.Cannot_find_namespace_0_Did_you_mean_1 : Diagnostic.Cannot_find_name_0_Did_you_mean_1;
            var diagnostic = NewDiagnosticForNode(errorLocation, message, declarationName, suggestionName);
            if (suggestion.ValueDeclaration is not null)
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(suggestion.ValueDeclaration, Diagnostic.X_0_is_declared_here, suggestionName));
            AddErrorOrSuggestion(true, diagnostic);
            return;
        }
        // And then fall back to unspecified "not found"
        Error(errorLocation, nameNotFoundMessage, declarationName);
    }

    private bool CheckAndReportErrorForMissingPrefix(Node errorLocation, string name)
    {
        if (!IsIdentifier(errorLocation) || errorLocation.Text != name || IsTypeReferenceIdentifierForMissingPrefix(errorLocation) || IsPartOfTypeQuery(errorLocation))
            return false;
        var container = GetThisContainer(errorLocation, false, false);
        for (var location = container; location.Parent is not null; location = location.Parent)
        {
            if (IsClassLike(location.Parent))
            {
                var classSymbol = GetSymbolOfDeclaration(location.Parent);
                if (classSymbol is null)
                    break;
                // Check to see if a static member exists.
                var constructorType = GetTypeOfSymbol(classSymbol);
                if (GetPropertyOfType(constructorType, name) is not null)
                {
                    Error(errorLocation, Diagnostic.Cannot_find_name_0_Did_you_mean_the_static_member_1_0, name, SymbolToString(classSymbol));
                    return true;
                }
                // No static member is present.
                // Check if we're in an instance method and look for a relevant instance member.
                if (location == container && !IsStatic(location))
                {
                    var instanceType = GetDeclaredTypeOfSymbol(classSymbol).AsInterfaceType()?.ThisType;
                    if (instanceType is not null && GetPropertyOfType(instanceType, name) is not null)
                    {
                        Error(errorLocation, Diagnostic.Cannot_find_name_0_Did_you_mean_the_instance_member_this_0, name);
                        return true;
                    }
                }
            }
        }
        return false;
    }

    // isTypeReferenceIdentifier
    private static bool IsTypeReferenceIdentifierForMissingPrefix(Node node)
    {
        var n = node;
        while (n.Parent is { Kind: Kind.QualifiedName })
            n = n.Parent;
        return n.Parent is { Kind: Kind.TypeReference };
    }

    private bool CheckAndReportErrorForUsingTypeAsNamespace(Node errorLocation, string name, SymbolFlags meaning)
    {
        if (meaning == SymbolFlags.Namespace)
        {
            var symbol = ResolveSymbolForReport(ResolveName(errorLocation, name, SymbolFlags.Type & ~SymbolFlags.Namespace, null, false, false));
            if (symbol is not null)
            {
                var parent = errorLocation.Parent!;
                if (IsQualifiedName(parent))
                {
                    var propName = parent.RightSlot!.Text;
                    var propType = GetPropertyOfType(GetDeclaredTypeOfSymbol(symbol), propName);
                    if (propType is not null)
                    {
                        Error(parent, Diagnostic.Cannot_access_0_1_because_0_is_a_type_but_not_a_namespace_Did_you_mean_to_retrieve_the_type_of_the_property_1_in_0_with_0_1, name, propName);
                        return true;
                    }
                }
                Error(errorLocation, Diagnostic.X_0_only_refers_to_a_type_but_is_being_used_as_a_namespace_here, name);
                return true;
            }
        }
        return false;
    }

    // resolveSymbol: an alias resolves to its target.
    private Symbol? ResolveSymbolForReport(Symbol? symbol) =>
        symbol is not null && (symbol.Flags & SymbolFlags.Alias) != 0 ? ResolveAlias(symbol) : symbol;

    private bool CheckAndReportErrorForExportingPrimitiveType(Node errorLocation, string name)
    {
        if (IsPrimitiveTypeName(name) && errorLocation.Parent?.Kind == Kind.ExportSpecifier)
        {
            Error(errorLocation, Diagnostic.Cannot_export_0_Only_local_declarations_can_be_exported_from_a_module, name);
            return true;
        }
        return false;
    }

    private static bool IsPrimitiveTypeName(string s) => s is "any" or "string" or "number" or "boolean" or "never" or "unknown";

    private bool CheckAndReportErrorForUsingNamespaceAsTypeOrValue(Node errorLocation, string name, SymbolFlags meaning)
    {
        if ((meaning & (SymbolFlags.Value & ~SymbolFlags.Type)) != 0)
        {
            var symbol = ResolveSymbolForReport(ResolveName(errorLocation, name, SymbolFlags.NamespaceModule, null, false, false));
            if (symbol is not null)
            {
                // `export = ns` may legitimately reference a namespace; checkExportAssignment decides
                // whether that is an error, so don't report "cannot use namespace as a value" here.
                if (!(errorLocation.Parent is { Kind: Kind.ExportAssignment } && errorLocation.Parent.Expression() == errorLocation))
                    Error(errorLocation, Diagnostic.Cannot_use_namespace_0_as_a_value, name);
                return true;
            }
        }
        else if ((meaning & (SymbolFlags.Type & ~SymbolFlags.Value)) != 0)
        {
            var symbol = ResolveSymbolForReport(ResolveName(errorLocation, name, SymbolFlags.Module, null, false, false));
            if (symbol is not null)
            {
                Error(errorLocation, Diagnostic.Cannot_use_namespace_0_as_a_type, name);
                return true;
            }
        }
        return false;
    }

    private bool CheckAndReportErrorForUsingTypeAsValue(Node errorLocation, string name, SymbolFlags meaning)
    {
        if ((meaning & SymbolFlags.Value) != 0)
        {
            if (IsPrimitiveTypeName(name))
            {
                var grandparent = errorLocation.Parent?.Parent;
                if (grandparent?.Parent is not null && IsHeritageClause(grandparent))
                {
                    var heritageKind = grandparent.OperatorKind;
                    var containerKind = grandparent.Parent.Kind;
                    if (containerKind == Kind.InterfaceDeclaration && heritageKind == Kind.ExtendsKeyword)
                        Error(errorLocation, Diagnostic.An_interface_cannot_extend_a_primitive_type_like_0_It_can_only_extend_other_named_object_types, name);
                    else if (IsClassLike(grandparent.Parent) && heritageKind == Kind.ExtendsKeyword)
                        Error(errorLocation, Diagnostic.A_class_cannot_extend_a_primitive_type_like_0_Classes_can_only_extend_constructable_values, name);
                    else if (IsClassLike(grandparent.Parent) && heritageKind == Kind.ImplementsKeyword)
                        Error(errorLocation, Diagnostic.A_class_cannot_implement_a_primitive_type_like_0_It_can_only_implement_other_named_object_types, name);
                }
                else
                {
                    Error(errorLocation, Diagnostic.X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here, name);
                }
                return true;
            }
            var symbol = ResolveSymbolForReport(ResolveName(errorLocation, name, SymbolFlags.Type & ~SymbolFlags.Value, null, false, false));
            if (symbol is not null)
            {
                var allFlags = GetSymbolFlags(symbol);
                if ((allFlags & SymbolFlags.Value) == 0)
                {
                    // `export = SomeType` may legitimately reference a type-only name; checkExportAssignment
                    // decides whether that is an error, so don't report "used as a value" here.
                    if (errorLocation.Parent is { Kind: Kind.ExportAssignment } && errorLocation.Parent.Expression() == errorLocation)
                        return true;
                    if (IsES2015OrLaterConstructorName(name))
                        Error(errorLocation, Diagnostic.X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_es2015_or_later, name);
                    else if (MaybeMappedType(errorLocation, symbol))
                        Error(errorLocation, Diagnostic.X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here_Did_you_mean_to_use_1_in_0, name, name == "K" ? "P" : "K");
                    else
                        Error(errorLocation, Diagnostic.X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here, name);
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsES2015OrLaterConstructorName(string s) => s is "Promise" or "Symbol" or "Map" or "WeakMap" or "Set" or "WeakSet";

    private bool MaybeMappedType(Node node, Symbol symbol)
    {
        var n = node.Parent;
        while (n is not null && (IsComputedPropertyName(n) || n.Kind == Kind.PropertySignature))
            n = n.Parent;
        if (n is { Kind: Kind.TypeLiteral } && n.Members().Count == 1)
        {
            var t = GetDeclaredTypeOfSymbol(symbol);
            return (t.Flags & TypeFlags.Union) != 0 && AllTypesAssignableToKind(t, TypeFlags.StringOrNumberLiteral, true);
        }
        return false;
    }

    private bool AllTypesAssignableToKind(Type source, TypeFlags kind, bool strict)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (source.Flags & TypeFlags.Union) != 0
            ? source.Types().All(t => AllTypesAssignableToKind(t, kind, strict))
            : IsTypeAssignableToKindEx(source, kind, strict);
    }

    private bool CheckAndReportErrorForUsingValueAsType(Node errorLocation, string name, SymbolFlags meaning)
    {
        if ((meaning & (SymbolFlags.Type & ~SymbolFlags.Namespace)) != 0)
        {
            var symbol = ResolveSymbolForReport(ResolveName(errorLocation, name, ~SymbolFlags.Type & SymbolFlags.Value, null, false, false));
            if (symbol is not null && (symbol.Flags & SymbolFlags.Namespace) == 0)
            {
                Error(errorLocation, Diagnostic.X_0_refers_to_a_value_but_is_being_used_as_a_type_here_Did_you_mean_typeof_0, name);
                return true;
            }
        }
        return false;
    }

    private bool CheckAndReportErrorForExtendingInterface(Node errorLocation)
    {
        var expression = GetEntityNameForExtendingInterface(errorLocation);
        if (expression is not null && ResolveEntityName(expression, SymbolFlags.Interface, true, false, null) is not null)
        {
            Error(errorLocation, Diagnostic.Cannot_extend_an_interface_0_Did_you_mean_implements, GetTextOfNode(expression));
            return true;
        }
        return false;
    }

    // Climbs up parents to a heritage clause element and returns its entity name.
    private static Node? GetEntityNameForExtendingInterface(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.Identifier or Kind.QualifiedName or Kind.PropertyAccessExpression:
                if (node.Parent is not null)
                    return GetEntityNameForExtendingInterface(node.Parent);
                break;
            case Kind.TypeReference:
                return node.NameSlot;
            case Kind.ExpressionWithTypeArguments:
                if (IsEntityNameExpression(node.Expression()!))
                    return node.Expression();
                break;
        }
        return null;
    }

    // getSuggestedSymbolForNonexistentSymbol: the resolver walk, with a lookup that suggests.
    private Symbol? GetSuggestedSymbolForNonexistentSymbol(Node? location, string outerName, SymbolFlags meaning)
    {
        suggestionNameResolver ??= CreateNameResolver(forSuggestion: true);
        return suggestionNameResolver.Resolve(location, outerName, meaning, false, false);
    }

    private Symbol? GetSuggestionForSymbolNameLookup(SymbolTable symbols, string name, SymbolFlags meaning)
    {
        var symbol = GetSymbol(symbols, name, meaning);
        if (symbol is not null)
            return symbol;
        IEnumerable<Symbol> candidates = symbols.All().Select(static pair => pair.Value);
        if ((meaning & SymbolFlags.GlobalLookup) != 0)
            candidates = candidates.Concat(GetPrimitiveTypeAliasSuggestions(symbols));
        return GetSpellingSuggestionForName(name, candidates, meaning);
    }

    private static readonly (string Primitive, string Builtin)[] PrimitiveTypeAliases =
        [("string", "String"), ("number", "Number"), ("boolean", "Boolean"), ("object", "Object"), ("bigint", "BigInt"), ("symbol", "Symbol")];

    private Dictionary<string, Symbol>? primitiveTypeAliasSuggestions;

    private IEnumerable<Symbol> GetPrimitiveTypeAliasSuggestions(SymbolTable symbols)
    {
        primitiveTypeAliasSuggestions ??= PrimitiveTypeAliases.ToDictionary(static e => e.Builtin, e => NewSymbol(SymbolFlags.TypeAlias | SymbolFlags.Transient, e.Primitive), StringComparer.Ordinal);
        foreach (var (builtin, suggestion) in primitiveTypeAliasSuggestions)
        {
            if (symbols.Get(builtin) is not null)
                yield return suggestion;
        }
    }

    // ---- successful resolution ------------------------------------------------------------------

    private void OnSuccessfullyResolvedSymbol(Node? errorLocation, Symbol result, SymbolFlags meaning, Node? lastLocation, Node? associatedDeclarationForContainingInitializerOrBindingName, bool withinDeferredContext)
    {
        // In a merged script enum, an unqualified member from another file
        // cannot be resolved by a single-file transpiler. An explicit E.A can.
        if (compilerOptions.GetIsolatedModules() && errorLocation is not null &&
            (result.Flags & SymbolFlags.EnumMember) != 0 && result.ValueDeclaration is { } member &&
            lastLocation?.Parent is { Kind: Kind.EnumDeclaration } owner && (owner.Flags & NodeFlags.Ambient) == 0 &&
            GetSourceFileOfNode(owner) != GetSourceFileOfNode(member))
            Error(errorLocation, Diagnostic.Cannot_access_0_from_another_file_without_qualification_when_1_is_enabled_Use_2_instead,
                result.Name, GetIsolatedModulesLikeFlagName(), owner.Name()!.Text + "." + result.Name);
        // Only check for block-scoped variable if we have an error location and are looking for the
        // name with variable meaning
        if (errorLocation is not null && ((meaning & SymbolFlags.BlockScopedVariable) != 0 ||
            (meaning & (SymbolFlags.Class | SymbolFlags.Enum)) != 0 && (meaning & SymbolFlags.Value) == SymbolFlags.Value))
        {
            var exportOrLocalSymbol = GetExportSymbolOfValueSymbolIfExported(result)!;
            if ((exportOrLocalSymbol.Flags & (SymbolFlags.BlockScopedVariable | SymbolFlags.Class | SymbolFlags.Enum)) != 0)
                CheckResolvedBlockScopedVariable(exportOrLocalSymbol, errorLocation);
        }
        if (errorLocation is not null && lastLocation is SourceFile file && IsExternalOrCommonJSModule(file) &&
            (meaning & SymbolFlags.Value) == SymbolFlags.Value && (errorLocation.Flags & NodeFlags.JSDoc) == 0)
            CheckUmdGlobalAccess(errorLocation, result);
        if (errorLocation is not null && (meaning & SymbolFlags.Value) != 0 &&
            IsNonLocalAlias(result, SymbolFlags.Value))
            CheckTypeOnlyAliasUse(errorLocation, result);
        // If we're in a parameter initializer or binding name, we can't reference the values of the parameter whose initializer we're within or parameters to the right
        if (errorLocation is not null && associatedDeclarationForContainingInitializerOrBindingName is not null && !withinDeferredContext && (meaning & SymbolFlags.Value) == SymbolFlags.Value)
        {
            var candidate = GetMergedSymbol(GetLateBoundSymbol(result))!;
            var root = GetRootDeclaration(associatedDeclarationForContainingInitializerOrBindingName);
            // A parameter initializer or binding pattern initializer within a parameter cannot refer to itself
            if (candidate == GetSymbolOfDeclaration(associatedDeclarationForContainingInitializerOrBindingName))
            {
                Error(errorLocation, Diagnostic.Parameter_0_cannot_reference_itself, DeclarationNameToString(associatedDeclarationForContainingInitializerOrBindingName.Name()));
            }
            else if (candidate.ValueDeclaration is not null && candidate.ValueDeclaration.Pos > associatedDeclarationForContainingInitializerOrBindingName.Pos &&
                root.Parent?.Locals() is { } locals && GetSymbol(locals, candidate.Name, meaning) == candidate)
            {
                Error(errorLocation, Diagnostic.Parameter_0_cannot_reference_identifier_1_declared_after_it,
                    DeclarationNameToString(associatedDeclarationForContainingInitializerOrBindingName.Name()), DeclarationNameToString(errorLocation));
            }
        }
        CheckImportShadowingGlobalValue(result, meaning, lastLocation);
    }

    private void CheckResolvedBlockScopedVariable(Symbol result, Node errorLocation)
    {
        if ((result.Flags & (SymbolFlags.Function | SymbolFlags.FunctionScopedVariable | SymbolFlags.Assignment)) != 0 && (result.Flags & SymbolFlags.Class) != 0)
        {
            // constructor functions aren't block scoped
            return;
        }
        // Block-scoped variables cannot be used before their definition
        var declaration = (result.Declarations ?? []).FirstOrDefault(static d => IsBlockOrCatchScoped(d) || IsClassLike(d) || IsEnumDeclaration(d));
        if (declaration is null)
            return;
        if ((declaration.Flags & NodeFlags.Ambient) == 0 && !IsBlockScopedNameDeclaredBeforeUse(declaration, errorLocation))
        {
            CheckerDiagnostic? diagnostic = null;
            var declarationName = DeclarationNameToString(GetNameOfDeclaration(declaration));
            if ((result.Flags & SymbolFlags.BlockScopedVariable) != 0)
                diagnostic = Error(errorLocation, Diagnostic.Block_scoped_variable_0_used_before_its_declaration, declarationName);
            else if ((result.Flags & SymbolFlags.Class) != 0)
                diagnostic = Error(errorLocation, Diagnostic.Class_0_used_before_its_declaration, declarationName);
            else if ((result.Flags & SymbolFlags.RegularEnum) != 0 ||
                (result.Flags & SymbolFlags.ConstEnum) != 0 && compilerOptions.GetIsolatedModules())
                diagnostic = Error(errorLocation, Diagnostic.Enum_0_used_before_its_declaration, declarationName);
            diagnostic?.AddRelatedInfo(CreateDiagnosticForNode(declaration, Diagnostic.X_0_is_declared_here, declarationName));
        }
    }

    private bool IsBlockScopedNameDeclaredBeforeUse(Node declaration, Node usage)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var declarationFile = GetSourceFileOfNode(declaration);
        var useFile = GetSourceFileOfNode(usage);
        var declContainer = GetEnclosingBlockScopeContainer(declaration);
        if (declarationFile != useFile)
        {
            // nodes are in different files and order cannot be determined
            return true;
        }
        // deferred usage in a type context is always OK regardless of the usage position:
        if (IsPartOfTypeQuery(usage) || IsInAmbientOrTypeNode(usage))
            return true;
        if (declaration.Pos <= usage.Pos && !(declaration.Kind == Kind.PropertyDeclaration && IsThisProperty(usage.Parent!) && declaration.Initializer() is null &&
            declaration.PostfixToken() is not { Kind: Kind.ExclamationToken }))
        {
            // declaration is before usage
            if (declaration.Kind == Kind.BindingElement)
            {
                // still might be illegal if declaration and usage are both binding elements (eg var [a = b, b = b] = [1, 2])
                var errorBindingElement = FindAncestor(usage, static n => n.Kind == Kind.BindingElement);
                if (errorBindingElement is not null)
                    return FindAncestor(errorBindingElement, IsBindingElement) != FindAncestor(declaration, IsBindingElement) || declaration.Pos < errorBindingElement.Pos;
                // or it might be illegal if usage happens before parent variable is declared (eg var [a] = a)
                return IsBlockScopedNameDeclaredBeforeUse(FindAncestor(declaration, static n => n.Kind == Kind.VariableDeclaration)!, usage);
            }
            if (declaration.Kind == Kind.VariableDeclaration)
            {
                // still might be illegal if usage is in the initializer of the variable declaration (eg var a = a)
                return !IsImmediatelyUsedInInitializerOfBlockScopedVariable(declaration, usage, declContainer);
            }
            if (IsClassLike(declaration))
            {
                // Computed keys and standard decorators run while the class is uninitialized.
                // A closure in a decorator can defer the read, unless invoked immediately.
                var container = usage;
                while (container is not null && container != declaration)
                {
                    if (IsComputedPropertyName(container) && container.Parent?.Parent == declaration)
                        return false;
                    if (!compilerOptions.ExperimentalDecorators && container.Kind == Kind.Decorator &&
                        (container.Parent == declaration ||
                         container.Parent is { Kind: Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyDeclaration } member &&
                            member.Parent == declaration ||
                         container.Parent is { Kind: Kind.Parameter } parameter && parameter.Parent?.Parent == declaration))
                    {
                        for (var n = usage; n != container; n = n.Parent!)
                            if (IsFunctionLike(n) && GetImmediatelyInvokedFunctionExpression(n) is null)
                                return true;
                        return false;
                    }
                    container = container.Parent;
                }
                return true;
            }
            if (declaration.Kind == Kind.PropertyDeclaration)
            {
                // still might be illegal if a self-referencing property initializer (eg private x = this.x)
                return !IsPropertyImmediatelyReferencedWithinDeclaration(declaration, usage, false);
            }
            if (IsParameterPropertyDeclaration(declaration, declaration.Parent!))
            {
                // foo = this.bar is illegal in emitStandardClassFields when bar is a parameter property
                return !(EmitStandardClassFields && GetContainingClass(declaration) == GetContainingClass(usage) && IsUsedInFunctionOrInstanceProperty(usage, declaration, declContainer));
            }
            return true;
        }
        // declaration is after usage, but it can still be legal if usage is deferred:
        // 1. inside an export specifier
        // 2. inside a function
        // 3. inside an instance property initializer, a reference to a non-instance property
        //    (except when emitStandardClassFields: true and the reference is to a parameter property)
        // 4. inside a static property initializer, a reference to a static method in the same class
        // 5. inside a TS export= declaration (since we will move the export statement during emit to avoid TDZ)
        if (usage.Parent?.Kind == Kind.ExportSpecifier || usage.Parent is { Kind: Kind.ExportAssignment, IsExportEquals: true })
        {
            // export specifiers do not use the variable, they only make it available for use
            return true;
        }
        // When resolving symbols for exports, the `usage` location passed in can be the export site directly
        if (usage is { Kind: Kind.ExportAssignment, IsExportEquals: true })
            return true;
        if (IsUsedInFunctionOrInstanceProperty(usage, declaration, declContainer))
        {
            if (EmitStandardClassFields && GetContainingClass(declaration) is not null &&
                (declaration.Kind == Kind.PropertyDeclaration || IsParameterPropertyDeclaration(declaration, declaration.Parent!)))
                return !IsPropertyImmediatelyReferencedWithinDeclaration(declaration, usage, true);
            return true;
        }
        return false;
    }

    // ast.GetEnclosingBlockScopeContainer
    internal static Node? GetEnclosingBlockScopeContainer(Node node) =>
        FindAncestor(node.Parent, static current => IsBlockScope(current, current.Parent));

    // ast.IsBlockScope
    private static bool IsBlockScope(Node node, Node? parentNode)
    {
        switch (node.Kind)
        {
            case Kind.SourceFile or Kind.CaseBlock or Kind.CatchClause or Kind.ModuleDeclaration or Kind.ForStatement or Kind.ForInStatement or
                Kind.ForOfStatement or Kind.Constructor or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or
                Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration:
                return true;
            case Kind.Block:
                // function block is not considered block-scope container
                // see comment in binder.ts: bind(...), case for SyntaxKind.Block
                return !IsFunctionLikeOrClassStaticBlock(parentNode);
        }
        return false;
    }

    private static bool IsFunctionLikeOrClassStaticBlock(Node? node) => node is not null && (IsFunctionLike(node) || IsClassStaticBlockDeclaration(node));

    private bool IsUsedInFunctionOrInstanceProperty(Node usage, Node declaration, Node? declContainer)
    {
        for (var current = usage; current is not null; current = current.Parent)
        {
            if (current == declContainer)
                return false;
            if (IsFunctionLike(current))
            {
                if (GetImmediatelyInvokedFunctionExpression(current) is null)
                    return true;
                continue;
            }
            if (IsClassStaticBlockDeclaration(current))
            {
                if (declaration.Pos < usage.Pos)
                    return true;
                continue;
            }
            if (current.Parent is { Kind: Kind.PropertyDeclaration } propertyDeclaration && propertyDeclaration.Initializer() == current)
            {
                if (IsStatic(propertyDeclaration))
                {
                    if (declaration.Kind == Kind.MethodDeclaration)
                        return true;
                    if (declaration.Kind == Kind.PropertyDeclaration &&
                        GetContainingClass(usage) == GetContainingClass(declaration) &&
                        IsPropertyInitializedInStaticBlocks(declaration, current))
                        return true;
                }
                else
                {
                    var isDeclarationInstanceProperty = declaration.Kind == Kind.PropertyDeclaration && !IsStatic(declaration);
                    if (!isDeclarationInstanceProperty || GetContainingClass(usage) != GetContainingClass(declaration))
                        return true;
                }
            }
            // A method's body is deferred, its decorator expressions are not.
            // Continue at the class, skipping the decorated method or parameter.
            if (current.Parent is { Kind: Kind.Decorator } decorator && decorator.Expression() == current)
            {
                if (decorator.Parent is { Kind: Kind.Parameter } parameter)
                    current = parameter.Parent!;
                else if (decorator.Parent is { Kind: Kind.MethodDeclaration } method)
                    current = method;
            }
        }
        return false;
    }

    private static bool IsImmediatelyUsedInInitializerOfBlockScopedVariable(Node declaration, Node usage, Node? declContainer)
    {
        switch (declaration.Parent!.Parent!.Kind)
        {
            case Kind.VariableStatement or Kind.ForStatement or Kind.ForOfStatement:
                // variable statement/for/for-of statement case,
                // use site should not be inside variable declaration (initializer of declaration or binding element)
                if (IsSameScopeDescendentOf(usage, declaration, declContainer))
                    return true;
                break;
        }
        // ForIn/ForOf case - use site should not be used in expression part
        var grandparent = declaration.Parent.Parent;
        return IsForInOrOfStatement(grandparent) && IsSameScopeDescendentOf(usage, grandparent.Expression(), declContainer);
    }

    // Starting from 'initial' node walk up the parent chain until 'stopAt' node is reached.
    // If at any point current node is equal to 'parent' node - return true.
    // If current node is an IIFE, continue walking up.
    // Return false if 'stopAt' node is reached or isFunctionLike(current) === true.
    private static bool IsSameScopeDescendentOf(Node initial, Node? parent, Node? stopAt)
    {
        if (parent is null)
            return false;
        for (var n = initial; n is not null; n = n.Parent)
        {
            if (n == parent)
                return true;
            if (n == stopAt || IsFunctionLike(n) && (GetImmediatelyInvokedFunctionExpression(n) is null || (GetFunctionFlags(n) & FunctionFlags.AsyncGenerator) != 0))
                return false;
        }
        return false;
    }

    // isPropertyImmediatelyReferencedWithinDeclaration is used for detecting ES-standard class field use-before-def errors
    private static bool IsPropertyImmediatelyReferencedWithinDeclaration(Node declaration, Node usage, bool stopAtAnyPropertyDeclaration)
    {
        // always legal if usage is after declaration
        if (usage.End > declaration.End)
            return false;
        // still might be legal if usage is deferred (e.g. x: any = () => this.x)
        // otherwise illegal if immediately referenced within the declaration (e.g. x: any = this.x)
        for (var node = usage; node is not null && node != declaration; node = node.Parent)
        {
            switch (node.Kind)
            {
                case Kind.ArrowFunction:
                    return false;
                case Kind.PropertyDeclaration:
                    // even when stopping at any property declaration, they need to come from the same class
                    return stopAtAnyPropertyDeclaration &&
                        (declaration.Kind == Kind.PropertyDeclaration && node.Parent == declaration.Parent ||
                         IsParameterPropertyDeclaration(declaration, declaration.Parent!) && node.Parent == declaration.Parent!.Parent);
                case Kind.Block:
                    if (node.Parent!.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor)
                        return false;
                    break;
            }
        }
        return true;
    }
}
