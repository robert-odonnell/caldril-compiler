using System.Collections.Concurrent;
using System.Text;

namespace Caldril.Tools.Productions;

internal enum SymbolKind { Token, Rule, Nothing, Part, End }

internal readonly record struct Symbol(SymbolKind Kind, int Id);

// What a production has as a child: a rule, or a token as ~kind, by what the parser took it for and by what it was read as.
internal readonly record struct Piece(int Id, int Physical, int Start, int End);

// Which way through its production a node was read: the alternatives and the parts whose symbols are its children, each
// with the children it covers. The parser reports some of its choices, not all, and some by the name of the production
// around them, so that is only asked where the children fit more than one way.
// An expression rule without an operator leaves its operand in its place, which `operands` has.
internal sealed class Shapes(IReadOnlyDictionary<int, IReadOnlyList<IReadOnlyList<Symbol>>> productions, IReadOnlySet<int> expressions, IReadOnlySet<int> operands)
{
    internal readonly record struct Taken(int Rule, int Alternative, int From, int To);

    private sealed record Rest(Symbol Symbol, Rest? Next);

    private readonly ConcurrentDictionary<string, IReadOnlyList<Taken>?> known = [];

    // Null where no way through the rule gives these children.
    internal IReadOnlyList<Taken>? Of(int rule, IReadOnlyList<Piece> children, IReadOnlyList<(int Rule, int Alternative)> seen)
    {
        if (children.Count > 12) return Any(rule, children, seen);
        var key = new StringBuilder().Append((char)rule);
        foreach (var child in children) key.Append((char)(child.Id & 0xffff)).Append((char)(child.Physical & 0xffff));
        key.Append('￿');
        foreach (var (one, alternative) in seen) key.Append((char)one).Append((char)(alternative & 0xffff));
        return known.GetOrAdd(key.ToString(), static (_, at) => at.Shapes.Any(at.Rule, at.Children, at.Seen), (Shapes: this, Rule: rule, Children: children, Seen: seen));
    }

    // The generator writes some small rules into the one around them, without a node of their own: the expressions of a
    // `for`. That is only looked for where nothing else fits.
    private List<Taken>? Any(int rule, IReadOnlyList<Piece> children, IReadOnlyList<(int Rule, int Alternative)> seen) => Find(rule, children, seen, false) ?? Find(rule, children, seen, true);

    private List<Taken>? Find(int rule, IReadOnlyList<Piece> children, IReadOnlyList<(int Rule, int Alternative)> seen, bool isWithin)
    {
        var path = new List<Taken>();
        return Part(rule, null, 0) ? path : null;

        bool Part(int part, Rest? next, int at)
        {
            var alternatives = productions[part];
            var order = Enumerable.Range(0, alternatives.Count);
            if (alternatives.Count > 1 && seen.Count > 0) order = order.OrderByDescending(alternative => seen.Contains((part, alternative)));
            foreach (var alternative in order)
            {
                var (index, symbols) = (path.Count, alternatives[alternative]);
                path.Add(new(part, alternative, at, at));
                var rest = next;
                // A loop is a part that ends in itself. What it covers is one turn.
                var isLoop = symbols.Count > 0 && symbols[^1] is { Kind: SymbolKind.Part } last && last.Id == part;
                if (isLoop) rest = new(symbols[^1], rest);
                rest = new(new(SymbolKind.End, index), rest);
                for (var i = symbols.Count - (isLoop ? 2 : 1); i >= 0; i--) rest = new(symbols[i], rest);
                if (Go(rest, at)) return true;
                path.RemoveRange(index, path.Count - index);
            }
            return false;
        }

        bool Go(Rest? rest, int at)
        {
            for (; rest is not null; rest = rest.Next)
                switch (rest.Symbol.Kind)
                {
                    case SymbolKind.Nothing: break;
                    case SymbolKind.End: path[rest.Symbol.Id] = path[rest.Symbol.Id] with { To = at }; break;
                    case SymbolKind.Part: return Part(rest.Symbol.Id, rest.Next, at);
                    default:
                        if (at >= children.Count || children[at].Id != rest.Symbol.Id && children[at].Physical != rest.Symbol.Id && !(expressions.Contains(rest.Symbol.Id) && operands.Contains(children[at].Id)))
                            return isWithin && rest.Symbol.Kind == SymbolKind.Rule && !expressions.Contains(rest.Symbol.Id) && path.Count < 64 && Part(rest.Symbol.Id, rest.Next, at);
                        at++;
                        break;
                }
            return at == children.Count;
        }
    }
}
