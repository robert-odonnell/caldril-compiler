// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/grammarchecks.go:
// checkGrammarAwaitOrAwaitUsing and checkGrammarForInOrForOfStatement.
// tsc/internal/core/compileroptions.go: GetEmitModuleKind.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Share the top-level options check across all three forms.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private bool CheckGrammarAwaitOrAwaitUsing(Node node)
    {
        var expression = node.Kind == Kind.AwaitExpression;
        var container = GetContainingFunctionOrClassStaticBlock(node);
        var error = false;
        if (container is { Kind: Kind.ClassStaticBlockDeclaration })
        {
            Error(node, expression
                ? Diagnostic.AwaitInStaticBlock
                : Diagnostic.AwaitUsingInStaticBlock);
            error = true;
        }
        else if ((node.Flags & NodeFlags.AwaitContext) == 0)
        {
            var file = GetSourceFileOfNode(node);
            if (IsInTopLevelContext(node))
                error = CheckTopLevelAwait(node);
            else if (!HasParseDiagnostics(file))
            {
                var (start, end) = ErrorRanges.GetRangeOfTokenAtPosition(file, node.Pos);
                var diagnostic = CheckerDiagnostic.Create(file, start, end, expression
                    ? Diagnostic.AwaitOutsideAsyncContext
                    : Diagnostic.AwaitUsingOutsideAsyncContext);
                if (container is not null && container.Kind != Kind.Constructor && !HasSyntacticModifier(container, ModifierFlags.Async))
                    diagnostic.AddRelatedInfo(CreateDiagnosticForNode(container, Diagnostic.Did_you_mean_to_mark_this_function_as_async));
                AddDiagnostic(diagnostic);
                error = true;
            }
        }
        if (expression && IsInParameterInitializerBeforeContainingFunction(node))
        {
            Error(node, Diagnostic.AwaitInParameterInitializer);
            error = true;
        }
        return error;
    }

    private bool CheckTopLevelAwait(Node node)
    {
        var file = GetSourceFileOfNode(node);
        if (HasParseDiagnostics(file))
            return false;
        var error = false;
        if (!IsExternalModule(file))
        {
            error = GrammarErrorOnFirstToken(node, node.Kind switch
            {
                Kind.AwaitKeyword => Diagnostic.ForAwaitInScript,
                Kind.VariableDeclarationList => Diagnostic.AwaitUsingInScript,
                _ => Diagnostic.AwaitInScript,
            });
        }
        if (IsNodeModuleKind && ImpliedEsmFormat(file) == false)
            return GrammarErrorOnFirstToken(node, Diagnostic.TopLevelAwaitInCommonJs);
        var target = compilerOptions.GetEmitScriptTarget();
        var allowsAwait = compilerOptions.Module?.ToLowerInvariant() switch
        {
            null or "" or "none" => target >= ScriptTarget.ES2022,
            "es2022" or "esnext" or "preserve" or "system" => true,
            _ => IsNodeModuleKind,
        };
        if (allowsAwait && target >= ScriptTarget.ES2017)
            return error;
        return GrammarErrorOnFirstToken(node, node.Kind switch
        {
            Kind.AwaitKeyword => Diagnostic.TopLevelForAwaitOptions,
            Kind.VariableDeclarationList => Diagnostic.TopLevelAwaitUsingOptions,
            _ => Diagnostic.TopLevelAwaitOptions,
        });
    }
}
