// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkVariableLikeDeclaration and grammarchecks.go: checkGrammarVariableDeclarationList,
// checkGrammarAwaitOrAwaitUsing.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: both checker paths use the protocols available in the selected declarations.
// The shared await grammar checks are in Checker.AwaitGrammar.cs.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // checker.go resolves each required protocol on first use. An await
    // using declaration needs both globals even if the first one is absent.
    private Type? globalDisposableType;
    private Type? globalAsyncDisposableType;

    private void CheckDisposableInitializer(Node declaration, Node initializer, Type initializerType)
    {
        var disposable = globalDisposableType ??= GetGlobalType("Disposable", 0, true);
        var awaited = (declaration.Parent!.Flags & NodeFlags.BlockScoped) == NodeFlags.AwaitUsing;
        if (awaited)
        {
            var asyncDisposable = globalAsyncDisposableType ??= GetGlobalType("AsyncDisposable", 0, true);
            if (asyncDisposable != emptyObjectType && disposable != emptyObjectType)
                CheckTypeAssignableTo(WidenTypeForVariableLikeDeclaration(initializerType, declaration, false),
                    GetUnionType([asyncDisposable, disposable, NullType, UndefinedType]), initializer,
                    Diagnostic.InvalidAwaitUsingInitializer);
            return;
        }

        if (disposable == emptyObjectType)
            return;
        var widened = WidenTypeForVariableLikeDeclaration(initializerType, declaration, false);
        List<CheckerDiagnostic> diagnostics = [];
        if (!CheckTypeAssignableToEx(widened, GetUnionType([disposable, NullType, UndefinedType]), initializer,
            Diagnostic.InvalidUsingInitializer, diagnostics)
            && diagnostics.Count > 0)
        {
            var asyncDisposable = globalAsyncDisposableType ??= GetGlobalType("AsyncDisposable", 0, true);
            if (asyncDisposable != emptyObjectType && IsTypeAssignableTo(widened, GetUnionType([asyncDisposable, NullType, UndefinedType])))
                diagnostics[0].AddMessageChain(CheckerDiagnostic.CreateChain(null, Diagnostic.SuggestAwaitUsing));
            AddDiagnostic(diagnostics[0]);
        }
    }

    private bool CheckGrammarUsingList(Node list)
    {
        var awaited = (list.Flags & NodeFlags.BlockScoped) == NodeFlags.AwaitUsing;
        if (list.Parent!.Kind == Kind.ForInStatement)
            return GrammarErrorOnNode(list, awaited
                ? Diagnostic.AwaitUsingInForIn
                : Diagnostic.UsingInForIn);
        if ((list.Flags & NodeFlags.Ambient) != 0)
            return GrammarErrorOnNode(list, awaited
                ? Diagnostic.AmbientAwaitUsing
                : Diagnostic.AmbientUsing);
        if (list.Parent.Kind == Kind.VariableStatement && list.Parent.Parent?.Kind is Kind.CaseClause or Kind.DefaultClause)
            return GrammarErrorOnNode(list, awaited
                ? Diagnostic.AwaitUsingInCaseClause
                : Diagnostic.UsingInCaseClause);
        return awaited && CheckGrammarAwaitOrAwaitUsing(list);
    }
}
