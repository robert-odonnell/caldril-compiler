// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/binder.go:
// bindExpandoPropertyAssignment, bindDeferredExpandoAssignments,
// bindDeferredExpandoAssignment, addLateBoundAssignmentDeclarationToSymbol,
// getInitializerSymbol, lookupEntity and lookupName.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Object.defineProperty and assignments through
// this, module.exports and exports have special binding only in JavaScript files.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed partial class Binder
{
    private readonly List<(Node Assignment, Node Container, Node BlockScope)> expandoAssignments = [];

    private void BindExpandoPropertyAssignment(Node node)
    {
        if (IsExpandoPropertyAssignment(node))
            expandoAssignments.Add((node, container, blockScopeContainer));
    }

    // Resolve only after all ordinary declarations (including merged namespace
    // members and later declarations) have entered their original scopes.
    private void BindDeferredExpandoAssignments()
    {
        const SymbolFlags flags = SymbolFlags.Property | SymbolFlags.Assignment;
        foreach (var (node, scope, blockScope) in expandoAssignments)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            container = scope;
            blockScopeContainer = blockScope;
            var receiver = node.LeftSlot!.Expression()!;
            var target = LookupEntity(receiver, blockScopeContainer) ?? LookupEntity(receiver, container);
            if (GetInitializerSymbol(target) is not { } symbol)
                continue;
            var exports = SymbolTables.GetExports(symbol);
            if (HasDynamicName(node))
            {
                BindAnonymousDeclaration(node, flags, InternalSymbolName.Computed);
                // The checker can resolve a computed key once its type is known.
                if (exports.Get(InternalSymbolName.AssignmentDeclaration) is not { } assignments)
                {
                    assignments = NewSymbol(SymbolFlags.None, InternalSymbolName.AssignmentDeclaration);
                    exports.Set(InternalSymbolName.AssignmentDeclaration, assignments);
                }
                assignments.AddDeclaration(node);
            }
            else if (exports.Get(GetDeclarationName(node)) is not { } existing || (existing.Flags & SymbolFlags.Assignment) != 0)
            {
                DeclareSymbol(exports, symbol, node, flags);
            }
        }
    }

    private static Symbol? LookupEntity(Node node, Node scope)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsIdentifier(node))
        {
            if (scope.Locals()?.Get(node.Text) is { } local)
                return local.ExportSymbol ?? local;
            return scope.Symbol()?.Exports?.Get(node.Text);
        }
        var owner = LookupEntity(node.Expression()!, scope);
        return GetInitializerSymbol(owner)?.Exports?.Get(node.Name()!.Text);
    }

    // A declared function owns its assignments. For a const-bound function
    // expression or arrow, the properties belong to the initializer's symbol.
    private static Symbol? GetInitializerSymbol(Symbol? symbol) => symbol?.ValueDeclaration switch
    {
        { Kind: Kind.FunctionDeclaration } => symbol,
        { Kind: Kind.VariableDeclaration, Parent: { } list, InitializerSlot: { } initializer }
            when (list.Flags & NodeFlags.Const) != 0 && IsFunctionExpressionOrArrowFunction(initializer) => initializer.Symbol(),
        _ => null,
    };
}
