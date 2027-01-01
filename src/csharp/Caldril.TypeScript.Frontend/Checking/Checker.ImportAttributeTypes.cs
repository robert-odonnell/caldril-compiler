// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/
// checker.go and grammarchecks.go: checkImportAttributesType, checkGrammarImportAttributesType,
// checkImportAttributes, getResolutionModeOverride, ast/ast.go: GetResolutionModeOverride,
// core/compileroptions.go: SupportsImportAttributes, ast/utilities.go: IsExclusivelyTypeOnlyImportOrExport.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Reuse the type built for pattern module resolution.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type? globalImportAttributesTypeChecked;

    private Type CheckedImportAttributesType() =>
        globalImportAttributesTypeChecked ??= GetGlobalType("ImportAttributes", 0, true);

    // The global is required even for an empty attribute list and on
    // type-only declarations. The latter skip only the emit checks.
    private void CheckImportAttributes(Node declaration)
    {
        if (declaration.ModuleAttributesSlot is not { Kind: Kind.ImportAttributes } attributes)
            return;
        var target = CheckedImportAttributesType();
        if (target != emptyObjectType)
            CheckTypeAssignableTo(CheckImportAttributesExpression(attributes),
                GetNullableType(target, TypeFlags.Undefined), attributes, null);
        var typeOnly = declaration.Kind == Kind.ImportType ||
            (declaration.Kind == Kind.ImportDeclaration ? declaration.ImportClauseSlot?.IsTypeOnly == true : declaration.IsTypeOnly);
        var mode = attributes.Children.FirstOrDefault(static a => a.Name()?.Text == "resolution-mode")?.Expression();
        var validMode = mode is not null && IsStringLiteralLike(mode) && mode.Text is "import" or "require";
        if (typeOnly)
        {
            if (!validMode && mode is not null && IsStringLiteralLike(mode))
                GrammarErrorOnNode(mode, Diagnostic.InvalidResolutionMode);
            return;
        }
        if (compilerOptions.GetEmitModuleKind() is not (>= ModuleKind.Node18 and <= ModuleKind.NodeNext or ModuleKind.Preserve or ModuleKind.ESNext))
            GrammarErrorOnNode(attributes, Diagnostic.ImportAttributesModuleKind);
        else if (declaration.ModuleSpecifierSlot is { } specifier && IsStringLiteralLike(specifier) &&
            GetEmitModuleFormatOfFile(GetSourceFileOfNode(specifier)) == ModuleKind.CommonJS)
            GrammarErrorOnNode(attributes, Diagnostic.ImportAttributesInCommonJs);
        else if (validMode)
            GrammarErrorOnNode(attributes, Diagnostic.ResolutionModeRequiresTypeOnlyImport);
    }

    private void CheckImportAttributesType(Node attributes)
    {
        CheckGrammarImportAttributesType(attributes);
        CheckSourceElement(attributes);
        var target = CheckedImportAttributesType();
        if (target != emptyObjectType)
            CheckTypeAssignableTo(GetTypeFromTypeNode(attributes), target, attributes, null);
        if (IsExternalModuleAugmentation(attributes.Parent!))
            Error(attributes, Diagnostic.ImportAttributesOnAugmentation);
    }

    // Like the native checker, report the first grammar problem in each literal.
    // The normal type member check above also runs for malformed attributes.
    private bool CheckGrammarImportAttributesType(Node attributes)
    {
        foreach (var member in attributes.Members())
        {
            if (member.Kind != Kind.PropertySignature)
                return GrammarErrorOnNode(member, Diagnostic.ImportAttributesRequirePropertySignatures);
            if (member.Modifiers()?.FirstOrDefault(static m => m.Kind == Kind.ReadonlyKeyword) is { } modifier)
                return GrammarErrorOnNode(modifier, Diagnostic.ReadonlyImportAttribute);
            if (member.Type() is not { } type)
                return GrammarErrorOnNode(member, Diagnostic.MissingImportAttributeType);
            if (member.PostfixToken()?.Kind == Kind.QuestionToken)
                return GrammarErrorOnNode(member, Diagnostic.OptionalImportAttribute);
            var name = member.Name()!;
            if (!IsStringLiteralLike(name) && !IsIdentifier(name))
                return GrammarErrorOnNode(name, Diagnostic.InvalidImportAttributeName);
            if (name.Text == "resolution-mode")
                return GrammarErrorOnNode(name, Diagnostic.InvalidImportAttributeKey, name.Text);
            if (type is not { Kind: Kind.LiteralType, ExpressionSlot.Kind: Kind.StringLiteral })
                return GrammarErrorOnNode(type, Diagnostic.InvalidImportAttributeType);
        }
        return false;
    }
}
