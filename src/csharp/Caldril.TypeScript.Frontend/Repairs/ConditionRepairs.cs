using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend;

// The repairs of comparisons and conditions that the profile refuses. Each says whether the program means the same
// afterwards; whether it compiles is for RepairSession to find out.
internal static class ConditionRepairs
{
    internal static DiagnosticFix StrictEquality(Node comparison, SourceSpans spans) =>
        new("Compare without converting either value.", [new(spans.Of(comparison.OperatorTokenSlot!), AstQueries.OperatorText(comparison.OperatorTokenSlot!.Kind) + "=")])
        {
            Name = RepairNames.StrictEquality,
        };
}
