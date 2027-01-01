using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Diagnostic = Caldril.Diagnostics.Diagnostic;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    private readonly List<Diagnostic> readWarnings = [];

    internal void MissingTest(Node operand, string message) =>
        readWarnings.Add(new Diagnostic(DiagnosticCode.IndexFallbackWarning, DiagnosticSeverity.Warning, spans.Of(operand), message, []));

    internal static Node Outside(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression } parent) node = parent;
        return node;
    }

    internal static bool TestsElement(Node operand)
    {
        if ((SkipParentheses(operand).Flags & NodeFlags.OptionalChain) != 0) return false;
        if (operand.Parent is { Kind: Kind.ArrowFunction }) return true;
        while (operand.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.AmpersandAmpersandToken or Kind.BarBarToken } join &&
            join.RightSlot == operand)
            operand = Outside(join);
        return operand.Parent is { Kind: Kind.BinaryExpression,
            OperatorTokenSlot.Kind: Kind.AmpersandAmpersandToken or Kind.AmpersandAmpersandEqualsToken } test && test.LeftSlot == operand;
    }

    // spec: CMP-HIL-005(1). HIL can see through a temporary to an absence-aware consumer.
    private readonly HashSet<SourceSpan> optionalTests = [];

    internal void OptionalRead(Node read)
    {
        var operand = HilProject.Outside(read);
        if (HilProject.TestsElement(operand))
            optionalTests.Add(spans.Of(operand));
    }

    // spec: CMP-SOURCE-006(2,5), CMP-SOURCE-007(2). A refusal takes precedence even past the error limit.
    internal DiagnosticSnapshot Diagnostics(DiagnosticSnapshot analysis, DiagnosticBag diagnostics, List<Diagnostic> uses)
    {
        var result = diagnostics.Freeze();
        if (!analysis.Items.IsEmpty)
            result = DiagnosticSnapshot.Combine([analysis, result]);
        var extra = readWarnings;
        if (extra.Count == 0 && !result.Items.Any(static item => item.Severity == DiagnosticSeverity.Warning))
            return result;

        var seen = new HashSet<(DiagnosticCode, SourceSpan)>();
        var items = result.Items.Concat(extra);
        return TypeScriptCompiler.InSourceOrder(result with
        {
            Items = [.. items.Where(item => item.Severity != DiagnosticSeverity.Warning ||
                (item.Code != DiagnosticCode.IndexFallbackWarning || !optionalTests.Contains(item.Span)) &&
                seen.Add((item.Code, item.Span)) && !uses.Any(issue => SameUse(item.Span, issue.Span)))],
        });

        static bool SameUse(SourceSpan warning, SourceSpan error) =>
            warning.Source == error.Source && warning.Start <= error.Start && warning.End >= error.End;
    }
}

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-005(1,6,7). Settled has excluded consumers that accept undefined.
    private void RequiredRead(HilProject project, Node read, Relies relies, Checking.Type receiver)
    {
        var operand = HilProject.Outside(read);
        if (!HilProject.TestsElement(operand) || operand.Parent is { Kind: Ast.Kind.ArrowFunction } arrow && !IsArrayPredicate(arrow))
            return;
        var type = TypeAt(read);
        if ((type.Flags & TypeFlags.BooleanLike) != 0 || !checker.HasTypeFacts(type, Checking.TypeFacts.Truthy) ||
            checker.HasTypeFacts(type, Checking.TypeFacts.Falsy))
            return;
        if ((relies & Relies.KeyPresent) != 0)
            project.MissingTest(operand, "A missing key traps before this test, so the test never fails. Declare the value type as 'T | undefined', or test the key first with 'Object.hasOwn(dictionary, key)'.");
        else if (checker.IsArrayType(receiver))
            project.MissingTest(operand, "An out-of-bounds index traps before this test, so the test never fails. For a nonnegative integer index, use '.at(index)', whose type includes undefined.");
    }

    private bool IsArrayPredicate(Node arrow) =>
        HilProject.Outside(arrow) is { Parent: { Kind: Kind.CallExpression, ArgumentsList: [var first, ..],
            ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "filter" or "some" or "every" or "find" or "findLast" or "findIndex" or "findLastIndex" } } call } argument &&
        first == argument && checker.GetResolvedSignature(call, CheckMode.Normal)?.Declaration is { } declaration &&
        LibraryDeclaration(declaration) && declaration.Parent?.Name()?.Text.EndsWith("Array", StringComparison.Ordinal) == true;
}
