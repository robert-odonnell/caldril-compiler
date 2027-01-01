// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkImportCallExpression, checkImportMetaProperty, getTypeFromImportTypeNode,
// resolveExternalModule, errorOnImplicitAnyModule, getVerbatimModuleSyntaxErrorMessage,
// grammarchecks.go: checkGrammarImportCallExpression, utilities.go: isSideEffectImport,
// getSuggestedImportSource, ast/utilities.go: IsEmittableImport,
// and tsc/internal/module/util.go: GetResolutionDiagnostic.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Resolve against the supplied program and module settings.
// Explicit export assignments resolve within that program. No filesystem access.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public bool AllowArbitraryExtensions { get; init; }
    public bool? NoUncheckedSideEffectImports { get; init; }
}

internal sealed record ModuleHost(
    Func<Node, SourceFile?> Resolve,
    Func<SourceFile, string?>? PackageJsonType = null,
    Func<SourceFile, SourceFile, Node?, string?>? PackageSpecifier = null,
    Func<Node, string?>? UncheckedJavaScriptResolver = null,
    Func<Node, string, bool>? RelativeFileExists = null,
    Func<SourceFile, string, bool, bool>? ResolvesTypeReference = null);

internal sealed partial class Checker
{
    // A host can resolve a JS implementation without including that file in
    // the bound program. Keep that outcome distinct from a missing module.
    internal Func<Node, string?>? UncheckedJavaScriptResolver { get; }

    // resolveExternalModule reports the spelling even if lookup succeeds.
    // Keep resolving to preserve the imported declarations and alias targets.
    private void CheckTypeDeclarationImport(Node specifier)
    {
        const string prefix = "@types/";
        if (specifier.Text.StartsWith(prefix, StringComparison.Ordinal))
            Error(specifier, Diagnostic.CannotImportTypeDeclarationFiles, specifier.Text[prefix.Length..], specifier.Text);
    }

    internal Symbol? ResolveImportModule(Node specifier, bool reportErrors = true)
    {
        if (!IsStringLiteralLike(specifier))
            return null;
        if (specifier.Parent?.ImportClauseSlot is { } clause &&
            (clause.OperatorKind == Kind.SourceKeyword || IsInvalidDeferredImport(clause)))
            return null;
        // resolveExternalModuleNameWorker skips both forms of source-phase import.
        if (specifier.Parent is { } parent && IsSourcePhaseImportCall(parent))
            return null;

        var checkSpecifier = reportErrors && (!IsSideEffectImportSpecifier(specifier) || compilerOptions.NoUncheckedSideEffectImports != false);
        if (checkSpecifier)
            CheckTypeDeclarationImport(specifier);

        var ambient = globals.Get("\"" + specifier.Text + "\"");
        var file = ambient is null && HasCollectedResolution(specifier) ? ModuleResolver?.Invoke(specifier) : null;
        if (file is not null && !CheckResolvedExtension(specifier, file, checkSpecifier))
            return null;
        if (checkSpecifier && file?.Symbol() is not null)
            CheckSynchronousNodeImport(specifier, file);
        if (TryResolvePatternAmbientModule(specifier, GetMergedSymbol(ambient ?? file?.Symbol())) is { } resolved)
            return resolved;
        if (reportErrors)
        {
            var sideEffect = IsSideEffectImportSpecifier(specifier);
            // checkImportDeclaration checks bare imports unless the
            // caller explicitly opts out. Named imports still need a target.
            if (sideEffect && compilerOptions.NoUncheckedSideEffectImports == false)
                return null;
            if (file is not null)
            {
                // A bare import may execute a global script. Only an import
                // that requests a module needs a symbol for that file.
                if (!sideEffect)
                    Error(specifier, Diagnostic.File_0_is_not_a_module, file.FileName);
            }
            else if (UncheckedJavaScriptResolver?.Invoke(specifier) is { } path)
            {
                if (!sideEffect)
                    ErrorOrSuggestion(noImplicitAny, specifier, Diagnostic.MissingModuleDeclarationFile, specifier.Text, path);
            }
            else
                ReportMissingModule(specifier);
        }
        return null;
    }

    // An explicit declaration path can never supply a runtime import.
    // Only a declaration-level type modifier erases the whole edge.
    private void CheckImportPath(Node specifier)
    {
        var path = specifier.Text;
        var extension = Path.GetExtension(path);
        if (extension is not (".ts" or ".mts" or ".cts" or ".tsx") ||
            FindAncestor(specifier, static n => n.Kind switch
            {
                Kind.ImportDeclaration => n.ImportClauseSlot is { IsTypeOnly: false },
                Kind.ExportDeclaration or Kind.ImportEqualsDeclaration => !n.IsTypeOnly,
                Kind.CallExpression => IsImportCall(n),
                _ => false,
            }) is null)
            return;
        var allowed = compilerOptions.GetAllowImportingTsExtensions();
        var stem = path[..^extension.Length];
        if (extension != ".tsx" && stem.EndsWith(".d", StringComparison.Ordinal))
        {
            var suggested = stem[..^2];
            if (compilerOptions.GetEmitModuleKind() is >= ModuleKind.ES2015 and <= ModuleKind.ESNext ||
                IsNodeModuleKind && UsesEsmSyntax(specifier))
                suggested += allowed ? extension : extension switch { ".mts" => ".mjs", ".cts" => ".cjs", _ => ".js" };
            Error(specifier, Diagnostic.ImportDeclarationFileAsValue, suggested);
        }
        else if (!allowed && !GetSourceFileOfNode(specifier).IsDeclarationFile)
            Error(specifier, Diagnostic.ImportTypeScriptExtension, extension);
    }

    // A TSX target remains available for type queries even after TS6142.
    // For arbitrary extensions only a declaration file can consume the
    // corresponding .d.<extension>.ts without allowArbitraryExtensions.
    private bool CheckResolvedExtension(Node specifier, SourceFile file, bool reportErrors)
    {
        if (!reportErrors)
            return true;
        CheckImportPath(specifier);
        // checkExportDeclaration resolves named exports one binding at a
        // time. An empty re-export has no binding to check. An empty import
        // still resolves the module in checkImportDeclaration.
        if (specifier.Parent?.ExportClauseSlot is { Kind: Kind.NamedExports, ElementsList: null or [] })
            return true;
        if (string.IsNullOrEmpty(compilerOptions.Jsx) && Path.GetExtension(file.FileName) is ".tsx" or ".jsx")
            Error(specifier, Diagnostic.MissingJsxOption, specifier.Text, file.FileName);
        var extension = Path.GetExtension(specifier.Text);
        if (!compilerOptions.AllowArbitraryExtensions && extension.Length > 1 &&
            extension is not (".ts" or ".tsx" or ".mts" or ".cts" or ".js" or ".jsx" or ".cjs" or ".mjs") &&
            file.FileName.EndsWith(".d" + extension + ".ts", StringComparison.Ordinal) &&
            !GetSourceFileOfNode(specifier).IsDeclarationFile)
        {
            Error(specifier, Diagnostic.MissingArbitraryExtensionOption, specifier.Text, file.FileName);
            return false;
        }
        return true;
    }

    private static bool IsSideEffectImportSpecifier(Node specifier) =>
        specifier.Parent is { Kind: Kind.ImportDeclaration, ImportClauseSlot: null };

    internal static Diagnostic MissingModuleDiagnostic(Node specifier, bool wildcardTypes = false)
    {
        if (IsSideEffectImportSpecifier(specifier))
            return Diagnostic.MissingSideEffectImport;
        if (specifier.Kind == Kind.StringLiteral && IsNodeCoreModule(specifier.Text))
            return wildcardTypes
                ? Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode
                : Diagnostic.Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode_and_then_add_node_to_the_types_field_in_your_tsconfig;
        return Diagnostic.Cannot_find_module_0_or_its_corresponding_type_declarations;
    }

    private static bool IsImportCall(Node node) =>
        node.Kind == Kind.CallExpression && node.Expression() is { Kind: Kind.ImportKeyword } or
            { Kind: Kind.MetaProperty, OperatorKind: Kind.ImportKeyword, NameSlot.Text: "source" or "defer" };

    private static bool IsSourcePhaseImportCall(Node node) =>
        node.Kind == Kind.CallExpression &&
        node.Expression() is { Kind: Kind.MetaProperty, OperatorKind: Kind.ImportKeyword, NameSlot.Text: "source" };

    private static Diagnostic GetVerbatimModuleSyntaxErrorMessage(Node node) =>
        Path.GetExtension(GetSourceFileOfNode(node).FileName) is ".cts" or ".cjs"
            ? Diagnostic.VerbatimCommonJsSyntax
            : Diagnostic.VerbatimCommonJsPackageSyntax;

    private bool CheckGrammarImportCallExpression(Node node, List<Node> arguments)
    {
        var module = compilerOptions.GetEmitModuleKind();
        if (compilerOptions.VerbatimModuleSyntax == true && module == ModuleKind.CommonJS)
            return GrammarErrorOnNode(node, GetVerbatimModuleSyntaxErrorMessage(node));

        if (IsSourcePhaseImportCall(node))
        {
            if (!SupportsSourcePhaseImports(module))
                return GrammarErrorOnNode(node, Diagnostic.SourcePhaseImportModule);
            if (node.QuestionDotToken() is { } token)
                return GrammarErrorOnNode(token, Diagnostic.OptionalSourcePhaseImport);
        }
        else if (node.Expression() is { Kind: Kind.MetaProperty, NameSlot.Text: "defer" })
        {
            if (!SupportsDeferredImports(module))
                return GrammarErrorOnNode(node, Diagnostic.DeferredImportModule);
        }
        else if (module == ModuleKind.ES2015)
            return GrammarErrorOnNode(node, Diagnostic.DynamicImportModule);

        if (node.TypeArgumentsList is not null)
            return GrammarErrorOnNode(node, Diagnostic.This_use_of_import_is_invalid_import_calls_can_be_written_but_they_must_have_parentheses_and_cannot_have_type_arguments);

        // Dynamic import accepts options and trailing commas starting at Node16.
        // This differs from static import attributes, which require Node18.
        if (module is not (>= ModuleKind.Node16 and <= ModuleKind.NodeNext or ModuleKind.ESNext or ModuleKind.Preserve))
        {
            if (arguments is [.., var last])
            {
                var text = GetSourceFileOfNode(node).SourceText;
                var comma = ErrorRanges.SkipTrivia(text, last.End);
                if (comma < node.End && comma < text.Length && text[comma] == ',')
                    GrammarErrorAtPos(node, comma, 1, Diagnostic.Trailing_comma_not_allowed);
            }
            if (arguments.Count > 1)
                return GrammarErrorOnNode(arguments[1], Diagnostic.DynamicImportOptionsModule);
        }
        if (arguments.Count is 0 or > 2)
            return GrammarErrorOnNode(node, Diagnostic.Dynamic_imports_can_only_accept_a_module_specifier_and_an_optional_set_of_attributes_as_arguments);
        return arguments.FirstOrDefault(static arg => arg.Kind == Kind.SpreadElement) is { } spread &&
            GrammarErrorOnNode(spread, Diagnostic.Argument_of_dynamic_import_cannot_be_spread_element);
    }

    private Type? globalImportCallOptionsTypeChecked;

    private Type CheckImportCallExpression(Node node)
    {
        var arguments = node.ArgumentsList ?? [];
        CheckGrammarImportCallExpression(node, arguments);
        if (arguments.Count == 0)
            return CreatePromiseReturnType(node, AnyType);
        var specifier = arguments[0];
        var specifierType = CheckExpressionCached(specifier);
        for (var i = 1; i < arguments.Count; i++)
        {
            var argumentType = CheckExpressionCached(arguments[i]);
            if (i == 1)
            {
                var options = globalImportCallOptionsTypeChecked ??= GetGlobalType("ImportCallOptions", 0, true);
                if (options != emptyObjectType)
                    CheckTypeAssignableTo(argumentType, GetNullableType(options, TypeFlags.Undefined), arguments[i], null);
            }
            if (i == 1 && arguments[i] is { Kind: Kind.ObjectLiteralExpression, PropertiesList: { } properties } &&
                properties.FirstOrDefault(static p => p is { Kind: Kind.PropertyAssignment, NameSlot: { Kind: Kind.Identifier, Text: "assert" } }) is { } assertion)
                Error(assertion.Name(), Diagnostic.Import_assertions_have_been_replaced_by_import_attributes_Use_with_instead_of_assert);
        }
        if ((specifierType.Flags & TypeFlags.Nullable) != 0 || !IsTypeAssignableTo(specifierType, StringType))
            Error(specifier, Diagnostic.Dynamic_import_s_specifier_must_be_of_type_string_but_here_has_type_0, TypeToString(specifierType));
        if (IsSourcePhaseImportCall(node))
            return CreatePromiseReturnType(node, GetGlobalType("AbstractModuleSource", 0, true));
        var module = ResolveImportModule(specifier);
        if (module is not null &&
            ResolveExternalModuleSymbol(module, dontResolveAlias: true) is { } symbol)
            return CreatePromiseReturnType(node, GetTypeWithSyntheticDefaultImportType(GetTypeOfSymbol(symbol), symbol, module, specifier));
        return CreatePromiseReturnType(node, module is null ? AnyType : GetTypeOfSymbol(module));
    }

    private Type CheckImportMetaProperty(Node node)
    {
        var name = node.Name()!;
        var callee = node.Parent is { Kind: Kind.CallExpression } call && call.Expression() == node;
        if (name.Text is "source" or "defer")
        {
            if (!callee)
                GrammarErrorAtPos(node, node.End, 0, Diagnostic.X_0_expected, "(");
            return ErrorType;
        }
        if (name.Text != "meta")
        {
            if (callee)
                GrammarErrorOnNode(name, Diagnostic.X_0_is_not_a_valid_meta_property_for_keyword_import_Did_you_mean_meta_defer_or_source, name.Text);
            else
                GrammarErrorOnNode(name, Diagnostic.InvalidMetaProperty, name.Text, "import", "meta");
        }
        var module = compilerOptions.GetEmitModuleKind();
        if (module is >= ModuleKind.Node16 and <= ModuleKind.NodeNext)
        {
            if (ImpliedEsmFormat(GetSourceFileOfNode(node)) != true)
                Error(node, Diagnostic.CommonJsImportMeta);
        }
        else if (module < ModuleKind.ES2020 && module != ModuleKind.System)
            Error(node, Diagnostic.ImportMetaModuleKind);
        return name.Text == "meta" ? GetGlobalType("ImportMeta", 0, false) : ErrorType;
    }

    private Type GetTypeFromImportTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is not null)
            return links.ResolvedType;
        // Break cycles in which looking up a qualifier reaches this import again.
        links.ResolvedType = ErrorType;
        resolvedSymbols.Set(node.Id, unknownSymbol);
        if (node.Type() is not { Kind: Kind.LiteralType, ExpressionSlot: { } literal } || !IsStringLiteralLike(literal))
        {
            Error(node.Type(), Diagnostic.String_literal_expected);
            return ErrorType;
        }
        var module = ResolveImportModule(literal);
        if (ResolveExternalModuleSymbol(module, false) is not { } current)
            return ErrorType;
        var meaning = node.IsTypeOf ? SymbolFlags.Value : SymbolFlags.Type;
        if (node.Name() is { } qualifier)
        {
            var chain = new Stack<Node>();
            while (qualifier.Kind == Kind.QualifiedName)
            {
                chain.Push(qualifier.RightSlot!);
                qualifier = qualifier.LeftSlot!;
            }
            chain.Push(qualifier);
            while (chain.TryPop(out var name))
            {
                var ns = GetResolvedTarget(current) ?? unknownSymbol;
                var next = node.IsTypeOf
                    ? GetPropertyOfTypeEx(GetTypeOfSymbol(ns), name.Text, false, true)
                    : GetSymbol(GetExportsOfSymbol(ns), name.Text, chain.Count == 0 ? meaning : SymbolFlags.Namespace);
                // Supplemental types exported alongside export = belong to the module,
                // not the assigned object. Only the first qualifier can name one.
                if (next is null && !node.IsTypeOf && name == qualifier &&
                    module?.Exports?.Get(InternalSymbolName.ExportEquals) is not null)
                    next = GetSymbol(GetExportsOfSymbol(module), name.Text, chain.Count == 0 ? meaning : SymbolFlags.Namespace);
                if (next is null)
                {
                    Error(name, Diagnostic.Namespace_0_has_no_exported_member_1, SymbolToString(current), name.Text);
                    return ErrorType;
                }
                resolvedSymbols.Set(name.Id, next);
                if (name.Parent!.RightSlot == name)
                    resolvedSymbols.Set(name.Parent.Id, next);
                current = next;
            }
        }
        else if ((GetSymbolFlags(current) & meaning) == 0)
        {
            Error(node, node.IsTypeOf ? Diagnostic.Module_0_does_not_refer_to_a_value_but_is_used_as_a_value_here :
                Diagnostic.Module_0_does_not_refer_to_a_type_but_is_used_as_a_type_here_Did_you_mean_typeof_import_0, literal.Text);
            return ErrorType;
        }
        var symbol = ResolveSymbol(current) ?? unknownSymbol;
        resolvedSymbols.Set(node.Id, symbol);
        return links.ResolvedType = node.IsTypeOf
            ? GetInstantiationExpressionType(GetTypeOfSymbol(current), node)
            : GetTypeReferenceType(node, symbol);
    }

    private static Node? ImportTypeOfQualifier(Node name)
    {
        if (name.Kind is not (Kind.Identifier or Kind.QualifiedName))
            return null;
        while (name.Parent?.Kind == Kind.QualifiedName)
            name = name.Parent;
        return name.Parent is { Kind: Kind.ImportType } import && import.Name() == name ? import : null;
    }
}
