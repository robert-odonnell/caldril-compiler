// Ported from microsoft/TypeScript 502a981, tsc/internal/checker/{checker,grammarchecks}.go
// (checkModuleExportName, checkGrammarTypeOnlyNamedImportsOrExports, checkGrammarJsxName,
// checkGrammarBigIntLiteral), ast/utilities.go (IsPlainJSFile) and core/compileroptions.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. File kinds come from the in-memory source paths.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private bool CheckGrammarTypeOnlyNamedImportsOrExports(Node bindings)
    {
        foreach (var specifier in bindings.ElementsList ?? [])
            if (specifier.IsTypeOnly)
                return GrammarErrorOnFirstToken(specifier, specifier.Kind == Kind.ImportSpecifier
                    ? Diagnostic.TypeModifierOnTypeOnlyImport
                    : Diagnostic.TypeModifierOnTypeOnlyExport);
        return false;
    }

    private void CheckModuleExportName(Node? name, bool allowStringLiteral)
    {
        if (name is not { Kind: Kind.StringLiteral })
            return;
        if (!allowStringLiteral)
            GrammarErrorOnNode(name, Diagnostic.IdentifierExpected);
        else if (compilerOptions.GetEmitModuleKind() is ModuleKind.ES2015 or ModuleKind.ES2020 &&
            !GetSourceFileOfNode(name).IsDeclarationFile)
            GrammarErrorOnNode(name, Diagnostic.StringLiteralModuleNameTarget);
    }

    private void CheckGrammarBigIntLiteral(Node node)
    {
        if (node.Parent is { Kind: Kind.LiteralType } or { Kind: Kind.PrefixUnaryExpression, Parent.Kind: Kind.LiteralType })
            return;
        if ((node.Flags & NodeFlags.Ambient) == 0 && compilerOptions.GetEmitScriptTarget() < ScriptTarget.ES2020)
            GrammarErrorOnNode(node, Diagnostic.BigIntRequiresES2020);
    }

    private void CheckGrammarJsxName(Node tag)
    {
        if (tag.Kind == Kind.PropertyAccessExpression && tag.Expression() is { Kind: Kind.JsxNamespacedName } name)
            GrammarErrorOnNode(name, Diagnostic.JsxNamespaceInPropertyAccess);
        if (tag.Kind == Kind.JsxNamespacedName && compilerOptions.Jsx is "react" or "react-jsx" or "react-jsxdev" &&
            tag.LeftSlot is { Text: var prefix } && prefix is not [>= 'a' and <= 'z', ..] && !prefix.Contains('-'))
            GrammarErrorOnNode(tag, Diagnostic.ReactComponentWithNamespace);
    }

    private bool VerbatimCommonJsExport(Node node) =>
        compilerOptions.VerbatimModuleSyntax == true && node.Parent is SourceFile file &&
        GetEmitModuleFormatOfFile(file) == ModuleKind.CommonJS;

    private static bool IsJavaScriptSource(SourceFile file) =>
        (file.Flags & NodeFlags.JavaScriptFile) != 0 ||
        Path.GetExtension(file.FileName).ToLowerInvariant() is ".js" or ".jsx" or ".mjs" or ".cjs";

    private bool IsPlainJsFile(SourceFile file)
    {
        if (compilerOptions.CheckJs is not null || !IsJavaScriptSource(file))
            return false;
        var text = file.SourceText;
        var start = text.StartsWith("#!", StringComparison.Ordinal) ? text.AsSpan().IndexOfAny("\r\n\u2028\u2029") : 0;
        return start < 0 || ProgramDiagnostics.LeadingCheckDirective(text, start) is null;
    }
}
