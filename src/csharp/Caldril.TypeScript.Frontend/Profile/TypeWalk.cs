using Caldril.Core;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend;

// Profile walks may force new checker instantiations and follow lazy shape members.
// Even a visited set can grow forever on those graphs. Share depth and work across
// nested walks so alternating translation, member lookup and comparison cannot
// restart either limit. Each new root gets a fresh budget. CMP-DRIVER-008(3)
internal readonly struct TypeWalk : IDisposable
{
    internal const int MaximumVisits = 100_000;

    [ThreadStatic] private static int depth;
    [ThreadStatic] private static int visits;
    [ThreadStatic] private static object? root;
    [ThreadStatic] private static Node? location;

    public static TypeWalk Enter(object type, Node? at = null)
    {
        CompilationBudget.Checkpoint();
        if (depth == 0)
        {
            root = type;
            location = at;
            visits = 0;
        }
        Charge();
        if (depth == TypeLimits.Nesting)
            throw Refusal(nesting: true);
        depth++;
        return new TypeWalk();
    }

    internal readonly struct Budget(int depth, int visits, object? root, Node? location) : IDisposable
    {
        public void Dispose() => (TypeWalk.depth, TypeWalk.visits, TypeWalk.root, TypeWalk.location) = (depth, visits, root, location);
    }

    // Work performed by an iterative walk within its entry scope.
    public static void Charge()
    {
        if (++visits > MaximumVisits)
            throw Refusal();
    }

    internal static TypeExpansionException Refusal(bool nesting = false)
    {
        var name = root switch
        {
            CheckerType type => (type.Alias?.Symbol ?? type.Symbol)?.Name ?? "anonymous type",
            Node node => node.Name()?.Text ?? "anonymous type",
            _ => "anonymous type",
        };
        var declaration = root is CheckerType checker
            ? (checker.Alias?.Symbol ?? checker.Symbol)?.Declarations?.FirstOrDefault()
            : null;
        var message = $"The type '{name}' expands without end or exceeds the profile's type expansion limit.";
        if (nesting)
            message = $"Type nesting exceeds the limit of {TypeLimits.Nesting}. {message}";
        return new TypeExpansionException(message, location, declaration, nesting);
    }

    public void Dispose()
    {
        if (--depth == 0)
        {
            root = null;
            location = null;
        }
    }
}

internal sealed class TypeExpansionException(string message, Node? at, Node? declaration, bool nesting) : Exception(message)
{
    public Node? At { get; set; } = at;
    public Node? Declaration { get; } = declaration;
    public bool Nesting { get; } = nesting;
}
