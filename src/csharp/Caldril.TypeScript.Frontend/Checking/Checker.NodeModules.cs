// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// resolveExternalModule and getSuggestedImportExtension, ast/ast.go:
// GetResolutionModeOverride, compiler/fileloader.go: getModeForUsageLocation,
// and core/compileroptions.go: GetModuleResolutionKind.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: file existence is an optional query on the in-memory analysis host.
// A suggestion neither supplies a missing resolution nor changes the module graph.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public string? ModuleResolution { get; init; }
    public bool? ResolveJsonModule { get; init; }

    public bool GetResolveJsonModule() => ResolveJsonModule ??
        (GetEmitModuleKind() is ModuleKind.Node20 or ModuleKind.NodeNext || GetModuleResolutionKind() == "bundler");

    public string GetModuleResolutionKind() => ModuleResolution?.ToLowerInvariant() switch
    {
        "node16" => "node16",
        "nodenext" => "nodenext",
        "bundler" => "bundler",
        _ => GetEmitModuleKind() switch
        {
            ModuleKind.Node16 or ModuleKind.Node18 or ModuleKind.Node20 => "node16",
            ModuleKind.NodeNext => "nodenext",
            _ => "bundler",
        },
    };
}

internal sealed partial class Checker
{
    private readonly Func<Node, string, bool>? relativeFileExists;

    internal static bool? ResolutionModeOverride(Node? host)
    {
        var mode = host?.ModuleAttributesSlot?.Children
            .FirstOrDefault(static attribute => attribute.Name()?.Text == "resolution-mode")?.Expression();
        if (mode is null || !IsStringLiteralLike(mode))
            return null;
        return mode.Text switch { "import" => true, "require" => false, _ => null };
    }

    private void CheckSynchronousNodeImport(Node specifier, SourceFile target)
    {
        // Node20 and NodeNext allow require(ESM). Node16 and Node18
        // reject synchronous imports even though resolution succeeded.
        if (compilerOptions.GetEmitModuleKind() is not (ModuleKind.Node16 or ModuleKind.Node18) ||
            ImpliedEsmFormat(target) != true)
            return;
        var importEquals = FindAncestor(specifier, static node => node.Kind == Kind.ImportEqualsDeclaration) is not null;
        if (!importEquals && (ImpliedEsmFormat(GetSourceFileOfNode(specifier)) != false ||
            FindAncestor(specifier, IsImportCall) is not null))
            return;
        var host = FindAncestor(specifier, static node =>
            node.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration or Kind.ImportType);
        if (ResolutionModeOverride(host) is not null)
            return;
        var diagnostic = importEquals ? Diagnostic.ImportEqualsEsm : host switch
        {
            { Kind: Kind.ImportDeclaration, ImportClauseSlot.IsTypeOnly: true } => Diagnostic.TypeOnlyImportEsm,
            { Kind: Kind.ImportType } => Diagnostic.ImportTypeEsm,
            _ => Diagnostic.SynchronousImportEsm,
        };
        Error(specifier, diagnostic, specifier.Text);
    }

    private void ReportMissingModule(Node specifier)
    {
        var name = specifier.Text;
        if (!compilerOptions.GetResolveJsonModule() && name.Length > 5 && name.EndsWith(".json", StringComparison.Ordinal))
        {
            Error(specifier, Diagnostic.UnresolvedJsonModule, name);
            return;
        }
        if (compilerOptions.GetModuleResolutionKind() != "bundler" && IsExtensionlessRelativePath(name) &&
            IsEsmResolution(specifier))
        {
            if (name[^1] is not ('/' or '\\') && GetSuggestedImportExtension(specifier) is { } extension)
                Error(specifier, Diagnostic.SuggestImportExtension, name + extension);
            else
                Error(specifier, Diagnostic.MissingImportExtension);
            return;
        }
        Error(specifier, MissingModuleDiagnostic(specifier, compilerOptions.UsesWildcardTypes()), name);
    }

    private bool IsEsmResolution(Node specifier)
    {
        var parent = specifier.Parent;
        if (parent?.Kind == Kind.LiteralType)
            parent = parent.Parent;
        if ((parent?.Kind == Kind.ImportType || parent?.IsTypeOnly == true || parent?.ImportClauseSlot?.IsTypeOnly == true)
            && ResolutionModeOverride(parent) is { } mode)
            return mode;
        return parent is not ({ Kind: Kind.ExternalModuleReference } or { Kind: Kind.CallExpression, ExpressionSlot.Text: "require" }) &&
            UsesEsmSyntax(specifier);
    }

    private static bool IsExtensionlessRelativePath(string name)
    {
        // tspath.PathIsRelative excludes absolute paths. HasExtension
        // ignores trailing separators and counts even a leading dot.
        if (name is not (['.', '/' or '\\', ..] or ['.', '.', '/' or '\\', ..]))
            return false;
        var path = name.AsSpan();
        if (path[^1] is '/' or '\\')
            path = path[..^1];
        return !path[(path.LastIndexOfAny('/', '\\') + 1)..].Contains('.');
    }

    private string? GetSuggestedImportExtension(Node specifier)
    {
        if (relativeFileExists is null)
            return null;
        if (relativeFileExists(specifier, ".mts")) return ".mjs";
        if (relativeFileExists(specifier, ".ts")) return ".js";
        if (relativeFileExists(specifier, ".cts")) return ".cjs";
        if (relativeFileExists(specifier, ".mjs")) return ".mjs";
        if (relativeFileExists(specifier, ".js")) return ".js";
        if (relativeFileExists(specifier, ".cjs")) return ".cjs";
        if (relativeFileExists(specifier, ".tsx"))
            return string.Equals(compilerOptions.Jsx, "preserve", StringComparison.OrdinalIgnoreCase) ? ".jsx" : ".js";
        if (relativeFileExists(specifier, ".jsx")) return ".jsx";
        if (relativeFileExists(specifier, ".json")) return ".json";
        return null;
    }
}
