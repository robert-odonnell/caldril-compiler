// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/utilities.go: module
// instance state (ModuleInstanceState, GetModuleInstanceState, getModuleInstanceState,
// getModuleInstanceStateCached, getModuleInstanceStateWorker,
// getModuleInstanceStateForAliasTarget, pushAncestor, popAncestor), IsInstantiatedModule,
// NodeHasName, IsModuleAugmentationExternal, IsExternalModuleAugmentation,
// IsModuleWithStringLiteralName and Node.PropertyNameOrName; tsc/internal/core/pattern.go:
// Pattern and TryParsePattern.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The visited map is keyed by node rather than node id. The
// JavaScript import kinds (JSImportDeclaration, JSTypeAliasDeclaration) never occur, since
// the profile has no JavaScript files, but are kept where upstream lists them.

namespace Caldril.TypeScript.Frontend.Ast;

internal enum ModuleInstanceState
{
    Unknown,
    NonInstantiated,
    Instantiated,
    ConstEnumOnly,
}

internal readonly record struct Pattern(string Text, int StarIndex)
{
    // A pattern is valid if it has at most one star.
    public bool IsValid() => StarIndex == -1 || StarIndex < Text.Length;
}

internal static partial class Utilities
{
    public static bool IsModuleAugmentationExternal(Node node)
    {
        // external module augmentation is a ambient module declaration that is either:
        // - defined in the top level scope and source file is an external module
        // - defined inside ambient module declaration located in the top level scope and source file not an external module
        switch (node.Parent!.Kind)
        {
            case Kind.SourceFile:
                return IsExternalModule((SourceFile)node.Parent);
            case Kind.ModuleBlock:
                var grandParent = node.Parent.Parent!;
                return IsAmbientModule(grandParent) && IsSourceFile(grandParent.Parent) && !IsExternalModule((SourceFile)grandParent.Parent!);
        }
        return false;
    }

    public static bool IsExternalModuleAugmentation(Node node) => IsAmbientModule(node) && IsModuleAugmentationExternal(node);

    public static bool IsModuleWithStringLiteralName(Node node) => IsModuleDeclaration(node) && node.Name()!.Kind == Kind.StringLiteral;

    // core.TryParsePattern: a pattern with at most one `*`; any other is the invalid zero
    // pattern (empty text, StarIndex 0).
    public static Pattern TryParsePattern(string pattern)
    {
        var starIndex = pattern.IndexOf('*', StringComparison.Ordinal);
        if (starIndex == -1 || pattern.IndexOf('*', starIndex + 1) == -1)
            return new Pattern(pattern, starIndex);
        return new Pattern("", 0);
    }

    // GetModuleInstanceState is used during binding as well as in transformations and tests, and therefore may be invoked
    // with a node that does not yet have its `Parent` pointer set. In this case, an `ancestors` represents a stack of
    // virtual `Parent` pointers that can be used to walk up the tree. Since `getModuleInstanceStateForAliasTarget` may
    // potentially walk up out of the provided `Node`, merely setting the parent pointers for a given `ModuleDeclaration`
    // prior to invoking `GetModuleInstanceState` is not sufficient. It is, however, necessary that the `Parent` pointers
    // for all ancestors of the `Node` provided to `GetModuleInstanceState` have been set.
    public static ModuleInstanceState GetModuleInstanceState(Node node) => GetModuleInstanceState(node, null, null);

    // Push a virtual parent pointer onto `ancestors` and return it.
    private static Ancestors PushAncestor(Ancestors? ancestors, Node parent) => new(parent, ancestors);

    // If a virtual `Parent` exists on the stack, returns the previous stack entry and the virtual `Parent`.
    // Otherwise, we return `nil` and the value of `node.Parent`.
    private static (Ancestors? Remaining, Node? Parent) PopAncestor(Ancestors? ancestors, Node node) =>
        ancestors is null ? (null, node.Parent) : (ancestors.Next, ancestors.Node);

    private sealed record Ancestors(Node Node, Ancestors? Next);

    private static ModuleInstanceState GetModuleInstanceState(Node node, Ancestors? ancestors, Dictionary<Node, ModuleInstanceState>? visited)
    {
        if (node.Body() is { } body)
            return GetModuleInstanceStateCached(body, PushAncestor(ancestors, node), visited);
        return ModuleInstanceState.Instantiated;
    }

    private static ModuleInstanceState GetModuleInstanceStateCached(Node node, Ancestors? ancestors, Dictionary<Node, ModuleInstanceState>? visited)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        visited ??= [];
        if (visited.TryGetValue(node, out var cached))
            return cached != ModuleInstanceState.Unknown ? cached : ModuleInstanceState.NonInstantiated;
        visited[node] = ModuleInstanceState.Unknown;
        var result = GetModuleInstanceStateWorker(node, ancestors, visited);
        visited[node] = result;
        return result;
    }

    private static ModuleInstanceState GetModuleInstanceStateWorker(Node node, Ancestors? ancestors, Dictionary<Node, ModuleInstanceState> visited)
    {
        // A module is uninstantiated if it contains only
        switch (node.Kind)
        {
            case Kind.InterfaceDeclaration:
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
                return ModuleInstanceState.NonInstantiated;
            case Kind.EnumDeclaration:
                if (IsEnumConst(node))
                    return ModuleInstanceState.ConstEnumOnly;
                break;
            case Kind.ImportDeclaration:
            case Kind.JSImportDeclaration:
            case Kind.ImportEqualsDeclaration:
                if (!HasSyntacticModifier(node, ModifierFlags.Export))
                    return ModuleInstanceState.NonInstantiated;
                break;
            case Kind.ExportDeclaration:
                if (node.ModuleSpecifierSlot is null && node.ExportClauseSlot is { Kind: Kind.NamedExports } exportClause)
                {
                    var state = ModuleInstanceState.NonInstantiated;
                    ancestors = PushAncestor(ancestors, node);
                    ancestors = PushAncestor(ancestors, exportClause);
                    foreach (var specifier in exportClause.ElementsList ?? [])
                    {
                        var specifierState = GetModuleInstanceStateForAliasTarget(specifier, ancestors, visited);
                        if (specifierState > state)
                            state = specifierState;
                        if (state == ModuleInstanceState.Instantiated)
                            return state;
                    }
                    return state;
                }
                break;
            case Kind.ModuleBlock:
            {
                var state = ModuleInstanceState.NonInstantiated;
                ancestors = PushAncestor(ancestors, node);
                foreach (var n in node.Children)
                {
                    var childState = GetModuleInstanceStateCached(n, ancestors, visited);
                    switch (childState)
                    {
                        case ModuleInstanceState.NonInstantiated:
                            continue;
                        case ModuleInstanceState.ConstEnumOnly:
                            state = ModuleInstanceState.ConstEnumOnly;
                            continue;
                        case ModuleInstanceState.Instantiated:
                            return ModuleInstanceState.Instantiated;
                        default:
                            throw new InvalidOperationException("Unhandled case in getModuleInstanceStateWorker");
                    }
                }
                return state;
            }
            case Kind.ModuleDeclaration:
                return GetModuleInstanceState(node, ancestors, visited);
        }
        return ModuleInstanceState.Instantiated;
    }

    private static ModuleInstanceState GetModuleInstanceStateForAliasTarget(Node node, Ancestors? ancestors, Dictionary<Node, ModuleInstanceState> visited)
    {
        var name = node.PropertyName() ?? node.Name()!;   // PropertyNameOrName
        if (name.Kind != Kind.Identifier)
        {
            // Skip for invalid syntax like this: export { "x" }
            return ModuleInstanceState.Instantiated;
        }
        for (var (rest, p) = PopAncestor(ancestors, node); p is not null; (rest, p) = PopAncestor(rest, p))
        {
            if (IsBlock(p) || IsModuleBlock(p) || IsSourceFile(p))
            {
                var found = ModuleInstanceState.Unknown;
                var statementsAncestors = PushAncestor(rest, p);
                foreach (var statement in p.Statements())
                {
                    if (NodeHasName(statement, name))
                    {
                        var state = GetModuleInstanceStateCached(statement, statementsAncestors, visited);
                        if (found == ModuleInstanceState.Unknown || state > found)
                            found = state;
                        if (found == ModuleInstanceState.Instantiated)
                            return found;
                        if (statement.Kind == Kind.ImportEqualsDeclaration)
                        {
                            // Treat re-exports of import aliases as instantiated since they're ambiguous. This is consistent
                            // with `export import x = mod.x` being treated as instantiated:
                            //   import x = mod.x;
                            //   export { x };
                            found = ModuleInstanceState.Instantiated;
                        }
                    }
                }
                if (found != ModuleInstanceState.Unknown)
                    return found;
            }
        }
        // Couldn't locate, assume could refer to a value
        return ModuleInstanceState.Instantiated;
    }

    public static bool IsInstantiatedModule(Node node, bool preserveConstEnums)
    {
        var moduleState = GetModuleInstanceState(node);
        return moduleState == ModuleInstanceState.Instantiated ||
            preserveConstEnums && moduleState == ModuleInstanceState.ConstEnumOnly;
    }

    public static bool NodeHasName(Node statement, Node id)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var name = statement.Name();
        if (name is not null)
            return IsIdentifier(name) && name.Text == id.Text;
        if (IsVariableStatement(statement))
        {
            var declarations = statement.DeclarationListSlot!.DeclarationsList ?? [];
            return declarations.Any(d => NodeHasName(d, id));
        }
        return false;
    }
}
