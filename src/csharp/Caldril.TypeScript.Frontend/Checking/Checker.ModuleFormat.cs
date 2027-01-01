// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/core/
// {options_generated,compileroptions}.go (ModuleKind, GetEmitModuleKind),
// ast/utilities.go (GetEmitModuleFormatOfFileWorker), checker/checker.go
// (checkCollisionWithRequireExportsInGeneratedCode, checkCollisionWithGlobalObjectInGeneratedCode,
// needCollisionCheckForIdentifier, checkImportEqualsDeclaration, checkExportAssignment),
// and checker/grammarchecks.go (checkGrammarForEsModuleMarkerInBindingName).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: the host supplies the module option as text and package metadata separately.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum ModuleKind
{
    None = 0,
    CommonJS = 1,
    AMD = 2,
    UMD = 3,
    System = 4,
    ES2015 = 5,
    ES2020 = 6,
    ES2022 = 7,
    ESNext = 99,
    Node16 = 100,
    Node18 = 101,
    Node20 = 102,
    NodeNext = 199,
    Preserve = 200,
}

public sealed partial record CompilerOptions
{
    public bool NoEmit { get; init; }

    internal ModuleKind GetEmitModuleKind() => Module?.Trim().ToLowerInvariant() switch
    {
        "commonjs" => ModuleKind.CommonJS,
        "amd" => ModuleKind.AMD,
        "umd" => ModuleKind.UMD,
        "system" => ModuleKind.System,
        "es6" or "es2015" => ModuleKind.ES2015,
        "es2020" => ModuleKind.ES2020,
        "es2022" => ModuleKind.ES2022,
        "esnext" => ModuleKind.ESNext,
        "node16" => ModuleKind.Node16,
        "node18" => ModuleKind.Node18,
        "node20" => ModuleKind.Node20,
        "nodenext" => ModuleKind.NodeNext,
        "preserve" => ModuleKind.Preserve,
        _ => GetEmitScriptTarget() switch
        {
            ScriptTarget.ESNext => ModuleKind.ESNext,
            >= ScriptTarget.ES2022 => ModuleKind.ES2022,
            >= ScriptTarget.ES2020 => ModuleKind.ES2020,
            >= ScriptTarget.ES2015 => ModuleKind.ES2015,
            _ => ModuleKind.CommonJS,
        },
    };
}

internal sealed partial class Checker
{
    internal bool NoEmit => compilerOptions.NoEmit;

    internal ModuleKind GetEmitModuleFormatOfFile(SourceFile file) => ImpliedEsmFormat(file) switch
    {
        true => ModuleKind.ESNext,
        false => ModuleKind.CommonJS,
        null => compilerOptions.GetEmitModuleKind(),
    };

    private void CheckModuleNameCollision(Node node, Node name)
    {
        if (name.Text is not ("require" or "exports" or "Object") || name.Text == "Object" && IsClassLike(node))
            return;
        if ((node.Flags & NodeFlags.Ambient) != 0 || node.Kind is Kind.PropertyDeclaration or Kind.PropertySignature or
            Kind.MethodDeclaration or Kind.MethodSignature or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyAssignment)
            return;
        if (node.IsTypeOnly || node.Kind == Kind.ImportSpecifier && node.Parent?.Parent?.IsTypeOnly == true ||
            node.Kind == Kind.ModuleDeclaration && GetModuleInstanceState(node) != ModuleInstanceState.Instantiated)
            return;
        if (GetDeclarationContainer(node) is not SourceFile file || !IsExternalOrCommonJSModule(file))
            return;
        var format = GetEmitModuleFormatOfFile(file);
        if (name.Text == "Object" ? format == ModuleKind.CommonJS : format < ModuleKind.ES2015)
        {
            var text = DeclarationNameToString(name);
            ErrorSkippedOnNoEmit(name, Diagnostic.ModuleNameCollision, text, text);
        }
    }

    private void CheckEsModuleMarker(Node declaration)
    {
        if (declaration.Parent?.Parent is not { } statement || (statement.Flags & NodeFlags.Ambient) != 0 ||
            !HasSyntacticModifier(statement, ModifierFlags.Export))
            return;
        var file = GetSourceFileOfNode(declaration);
        if (GetEmitModuleFormatOfFile(file) >= ModuleKind.System || HasParseDiagnostics(file))
            return;
        // The pinned grammar check descends through the first named
        // binding, skipping holes in an array pattern.
        var name = declaration.Name();
        while (IsBindingPattern(name))
            name = name!.ElementsList?.FirstOrDefault(static e => e.Name() is not null)?.Name();
        if (name is { Kind: Kind.Identifier, Text: "__esModule" })
            ErrorSkippedOnNoEmit(name, Diagnostic.ReservedEsModuleMarker);
    }

    private void CheckImportAssignmentFormat(Node node)
    {
        if (!node.IsTypeOnly && (node.Flags & NodeFlags.Ambient) == 0 &&
            compilerOptions.GetEmitModuleKind() is >= ModuleKind.ES2015 and <= ModuleKind.ESNext)
            GrammarErrorOnNode(node, Diagnostic.ImportAssignmentInEsm);
    }

    private void CheckExportAssignmentFormat(Node node)
    {
        var module = compilerOptions.GetEmitModuleKind();
        var ambient = (node.Flags & NodeFlags.Ambient) != 0;
        if (module >= ModuleKind.ES2015 && module != ModuleKind.Preserve)
        {
            var esm = ImpliedEsmFormat(GetSourceFileOfNode(node));
            if (ambient ? esm == true : esm != false)
                GrammarErrorOnNode(node, Diagnostic.ExportAssignmentInEsm);
        }
        else if (module == ModuleKind.System && !ambient)
            GrammarErrorOnNode(node, Diagnostic.ExportAssignmentInSystem);
    }
}
