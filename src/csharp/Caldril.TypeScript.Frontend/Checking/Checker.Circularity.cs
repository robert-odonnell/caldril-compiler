using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // Record only terminal failures of resolution. A recursive reference that
    // can be deferred, or a speculative lookup that re-enters the resolution
    // stack, need not be an error. Keep the first failure even if diagnostic
    // production was suppressed or its result was never published.
    private (Node? Site, string Construct)? unresolvedCircularType;
    internal (Node? Site, string Construct)? UnresolvedCircularType => unresolvedCircularType;
    private bool requireResolvedTypes;

    private void RecordCircularTypeFailure(Node? site, string construct)
    {
        unresolvedCircularType ??= (site ?? currentNode, construct);
        if (requireResolvedTypes)
            throw new UnresolvedCircularTypeException(site ?? currentNode, construct);
    }

    // Type queries are lazy. The same invariant must hold both at entry to
    // lowering and when a later question forces a previously deferred type.
    internal void RequireResolvedTypes()
    {
        requireResolvedTypes = true;
        if (unresolvedCircularType is { } failure)
            throw new UnresolvedCircularTypeException(failure.Site, failure.Construct);
    }
}

internal sealed class UnresolvedCircularTypeException(Node? site, string construct)
    : InvalidOperationException($"lowering encountered unresolved circular {construct}")
{
    internal Node? Site { get; } = site;
}
