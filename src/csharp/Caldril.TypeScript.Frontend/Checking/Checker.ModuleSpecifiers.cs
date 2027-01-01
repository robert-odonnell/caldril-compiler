// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/parser/
// references.go (collectExternalModuleReferences), compiler/fileloader.go
// (getModeForUsageLocation), modulespecifiers/specifiers.go (computeModuleSpecifiers)
// modulespecifiers/preferences.go (usesExtensionsOnImports, inferPreference)
// and core/compileroptions.go (GetAllowImportingTsExtensions).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: index the virtual host's resolutions once per referring file.
// No filesystem lookup, package installation or emission.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public bool AllowImportingTsExtensions { get; init; }
    public bool RewriteRelativeImportExtensions { get; init; }
    public bool GetAllowImportingTsExtensions() => AllowImportingTsExtensions || RewriteRelativeImportExtensions;
}

internal sealed partial class Checker
{
    // A host with package metadata can provide a name for indirect references.
    internal Func<SourceFile, SourceFile, Node?, string?>? PackageSpecifier { get; }

    private readonly Dictionary<SourceFile, Dictionary<SourceFile, Node>> writtenSpecifiers = [];
    private readonly HashSet<SourceFile> usesImportExtensions = [];
    private readonly HashSet<SourceFile> usesTypeScriptExtensions = [];

    private bool PreferTypeScriptEnding(SourceFile context, bool? mode) =>
        compilerOptions.GetAllowImportingTsExtensions() &&
        (IsNodeModuleKind ? mode == true :
            usesTypeScriptExtensions.Contains(context) || mode == true && !usesImportExtensions.Contains(context));

    private List<Node> ModuleReferences(SourceFile context)
    {
        // A file of the standard library is the same in every compilation, and nothing changes the list.
        if (context.IsShared) return context.References ??= [.. FindModuleReferences(context)];
        if (!moduleReferences.TryGetValue(context, out var found))
            moduleReferences.Add(context, found = [.. FindModuleReferences(context)]);
        return found;
    }

    private readonly Dictionary<SourceFile, List<Node>> moduleReferences = [];

    private IEnumerable<Node> FindModuleReferences(SourceFile context)
    {
        var dynamicImports = new List<Node>();
        var pending = new Stack<Node>();
        pending.Push(context);
        while (pending.TryPop(out var node))
        {
            ThrowIfCancellationRequested();
            if (IsModuleSpecifierLiteral(node) && node.Text.Length > 0)
            {
                var parent = node.Parent!;
                if (parent.Kind is Kind.CallExpression or Kind.LiteralType)
                    dynamicImports.Add(node);
                else
                {
                    var statement = parent.Kind == Kind.ExternalModuleReference ? parent.Parent! : parent;
                    if (statement.Parent == context ||
                        statement.Parent?.Parent is { Kind: Kind.ModuleDeclaration } module &&
                        IsModuleWithStringLiteralName(module) && !IsExternalModule(context) &&
                        !IsExternalModuleNameRelative(node.Text))
                        yield return node;
                }
            }
            for (var i = node.Children.Count - 1; i >= 0; i--)
                pending.Push(node.Children[i]);
        }
        // Static imports and reexports take precedence over import()
        // calls and type queries, even when the latter appear first.
        foreach (var specifier in dynamicImports)
            yield return specifier;
    }

    private readonly Dictionary<SourceFile, HashSet<string>> collectedSpecifiers = [];

    // parser/references.go collects an augmentation's own module name,
    // but does not descend into its block to collect static imports. A
    // nested reference can reuse a resolution collected elsewhere in
    // this file. A matching path in the host alone is insufficient.
    private bool HasCollectedResolution(Node specifier)
    {
        var statement = specifier.Parent?.Kind == Kind.ExternalModuleReference
            ? specifier.Parent.Parent : specifier.Parent;
        if (statement?.Kind is not (Kind.ImportDeclaration or Kind.ExportDeclaration or Kind.ImportEqualsDeclaration) ||
            statement.Parent?.Parent is not { Kind: Kind.ModuleDeclaration } module ||
            !IsExternalModuleAugmentation(module))
            return true;

        var file = GetSourceFileOfNode(specifier);
        if (!collectedSpecifiers.TryGetValue(file, out var names))
        {
            names = ModuleReferences(file).Select(static n => n.Text).ToHashSet(StringComparer.Ordinal);
            foreach (var declaration in file.Statements())
                if (IsModuleWithStringLiteralName(declaration) && IsExternalModuleAugmentation(declaration))
                    names.Add(declaration.Name()!.Text);
            collectedSpecifiers.Add(file, names);
        }
        return names.Contains(specifier.Text);
    }

    private string? ExistingSpecifier(SourceFile context, SourceFile target, bool? targetMode)
    {
        if (ModuleResolver is not { } resolve)
            return null;

        if (!writtenSpecifiers.TryGetValue(context, out var specifiers))
        {
            var found = new Dictionary<SourceFile, Node>();
            bool? useExtensions = null;
            foreach (var specifier in ModuleReferences(context))
                Add(specifier);
            if (useExtensions == true)
                usesImportExtensions.Add(context);
            writtenSpecifiers.Add(context, specifiers = found);

            void Add(Node literal)
            {
                // Mandatory .mjs and .cjs endings do not indicate a
                // preference for extensions on ordinary imports.
                var ending = Path.GetExtension(literal.Text);
                if (IsExternalModuleNameRelative(literal.Text) && ending is not (".mjs" or ".cjs" or ".mts" or ".cts"))
                {
                    // With TS extensions enabled, a single .ts import
                    // takes precedence over any existing .js imports.
                    if (compilerOptions.GetAllowImportingTsExtensions())
                    {
                        if (ending is ".ts" or ".tsx")
                            usesTypeScriptExtensions.Add(context);
                        else if (ending is ".js" or ".jsx")
                            useExtensions = true;
                    }
                    else
                        useExtensions ??= ending is ".js" or ".jsx" or ".ts" or ".tsx";
                }
                if (resolve(literal) is { } resolved)
                    found.TryAdd(resolved, literal);
            }
        }
        if (!specifiers.TryGetValue(target, out var existing))
            return null;
        if (targetMode is not null)
        {
            var parent = existing.Parent!;
            if (parent.Kind == Kind.LiteralType)
                parent = parent.Parent!;
            var mode = parent.ModuleAttributesSlot?.Children
                .FirstOrDefault(static attribute => attribute.Name()?.Text == "resolution-mode")?.Expression()?.Text;
            var existingMode = mode switch
            {
                "require" => false,
                "import" => true,
                _ => parent.Kind != Kind.ExternalModuleReference && UsesEsmSyntax(existing),
            };
            if (existingMode != targetMode)
                return null;
        }
        return existing.Text;
    }
}
