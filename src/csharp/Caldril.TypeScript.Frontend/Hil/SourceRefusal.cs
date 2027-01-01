using Caldril.TypeScript.Frontend.Findings;
using Caldril.Core;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-HIL-001(2). A declaration can be refused before the
// compiler has a function or operation for it.
internal sealed class SourceRefusal(Node? site, string message, ProfileRule? rule = null) : NotSupportedException(message)
{
    internal Node? Site => site;
    internal ProfileRule? Rule => rule;
}

internal sealed partial class HilProject
{
    internal Dictionary<Request, Place> ImportSites { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<(Place At, string Reason), Op?> Missing { get; } = [];

    internal SourceSpan SourceOf(Node? node) =>
        node != null && layout.FileOf(node) != null ? spans.Of(node) : SourceSpan.None;
}
