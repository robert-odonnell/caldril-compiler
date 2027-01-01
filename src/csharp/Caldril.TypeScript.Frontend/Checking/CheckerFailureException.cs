using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

// The ported checker failed while answering a question about Node.
internal sealed class CheckerFailureException(Node node, Exception inner)
    : Exception($"the checker failed ({inner.GetType().Name}: {inner.Message})", inner)
{
    public Node Node { get; } = node;

    // The error of TypeScript's that a completed check should have found, where that is the failure.
    // The internal error is shown where TypeScript would show this one.
    public CheckerDiagnostic? Late { get; private init; }

    internal static CheckerFailureException FoundLate(CheckerDiagnostic late, SourceFile program) =>
        new(late.Node ?? late.File ?? program, new InvalidOperationException(
            $"TypeScript found an error after the program's check was complete, in {late.File?.FileName ?? "no file"} (TS{late.Code}: {late.Message})."))
        { Late = late };
}
