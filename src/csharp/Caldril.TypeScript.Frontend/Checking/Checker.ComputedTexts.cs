using System.Text;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

// The language checker keeps TypeScript's literal types. The HIL profile
// reports a disagreement with run-time casing at its source location.
internal sealed partial class Checker
{
    internal sealed record ComputedText(Node? At, string Operand, string Text, string RunTime);

    private readonly HashSet<ComputedText> computedTexts = [];

    // A case mapping the checker, with Unicode 15.1 and its own final sigma, gives otherwise than the runtime.
    internal IEnumerable<ComputedText> CaseMappings => computedTexts;

    private void RecordCaseMapping(string text, string mapped, bool upper, bool initialOnly)
    {
        if (!Ascii.IsValid(text) && UnicodeCase.Map(text, upper, initialOnly) is var runTime && runTime != mapped)
            computedTexts.Add(new(currentNode, text, mapped, runTime));
    }
}
