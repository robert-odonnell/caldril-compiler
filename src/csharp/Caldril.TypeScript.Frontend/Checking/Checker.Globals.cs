// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// initializeChecker, onSuccessfullyResolvedSymbol and getTargetOfNamespaceExportDeclaration,
// tsc/internal/parser/references.go: collectModuleReferences (global augmentations).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The host supplies module scopes.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public bool AllowUmdGlobalAccess { get; init; }
}

internal sealed partial class Checker
{
    private List<Symbol> InitializeGlobalSymbols()
    {
        var ambientModules = new List<Symbol>();
        foreach (var file in files)
        {
            if (!IsExternalOrCommonJSModule(file))
            {
                var locals = file.Locals();
                if (locals?.Get("globalThis")?.Declarations is { } declarations)
                    foreach (var declaration in declarations)
                        Error(declaration, Diagnostic.Declaration_name_conflicts_with_built_in_global_identifier_0, "globalThis");

                foreach (var (_, symbol) in locals?.All() ?? [])
                {
                    if ((symbol.Flags & SymbolFlags.Module) != 0 &&
                        symbol.Declarations is [var first, ..] && IsModuleWithStringLiteralName(first))
                        ambientModules.Add(symbol);
                    else
                        MergeGlobalSymbol(symbol);
                }
            }

            // A second version of a UMD dependency may export the same
            // namespace. Only the first declaration supplies the global alias.
            if (file.Symbol() is not null && file.GlobalExports is { } exports)
                foreach (var (name, symbol) in exports.All())
                    if (globals.Get(name) is null)
                        globals.Set(name, symbol);
        }
        return ambientModules;
    }

    // In a script, global augmentations are visible when directly inside a
    // top-level ambient external module. Its exports can provide global types
    // (e.g. JSX or Array) even before resolving any imports from that module.
    private IEnumerable<Node> GetGlobalAugmentations()
    {
        foreach (var file in files)
        {
            if (IsExternalModule(file))
            {
                foreach (var statement in file.Statements().Where(IsGlobalScopeAugmentation))
                    yield return statement;
            }
            else
            {
                foreach (var statement in file.Statements())
                    if (IsModuleWithStringLiteralName(statement) && (statement.Flags & NodeFlags.Ambient) != 0 &&
                        statement.Body() is { } body)
                        foreach (var child in body.Statements().Where(IsGlobalScopeAugmentation))
                            yield return child;
            }
        }
    }

    private void CheckUmdGlobalAccess(Node location, Symbol symbol)
    {
        if (GetMergedSymbol(symbol)?.Declarations is { Count: > 0 } declarations &&
            declarations.All(static d => d.Kind == Kind.NamespaceExportDeclaration || d is SourceFile { GlobalExports: not null }))
            ErrorOrSuggestion(!compilerOptions.AllowUmdGlobalAccess, location, Diagnostic.Umd_global_in_module, symbol.Name);
    }
}
