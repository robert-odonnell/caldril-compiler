using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    // spec: TS-PATTERN-004(4). The checker merges from the right
    // to find the winning type. An own key gets its position on
    // its first write, even when another part replaces its value.
    private List<Member> InCopyOrder(List<Member> fields, Node literal, IEnumerable<Node> parts)
    {
        // spec: TS-PATTERN-025(4). The destination can accept later
        // writes of a different primitive than the field we copy.
        if (checker.GetContextualTypeOf(literal) is { } context)
        {
            for (var i = 0; i < fields.Count; ++i)
            {
                var field = fields[i];
                if (checker.GetPropertyOfType(context, field.Key.Name) is { } property &&
                    checker.GetTypeOfSymbol(property) is var place && (place.Flags & TypeFlags.Union) != 0 &&
                    Of(place).Arms.All(static arm => arm is Atom))
                    fields[i] = field with { Type = Of(place) };
            }
        }

        Dictionary<string, int> positions = new(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (part.Kind == Kind.SpreadAssignment)
            {
                foreach (var type in Objects(typeAt(part.ExpressionSlot!)))
                    foreach (var member in checker.GetPropertiesOf(type))
                        positions.TryAdd(member.Name, positions.Count);
            }
            else if (part.NameSlot is { Kind: Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral } name)
                positions.TryAdd(name.Text, positions.Count);
            else return fields;
        }
        return [.. fields.OrderBy(field => positions.GetValueOrDefault(field.Key.Name, int.MaxValue))];
    }
}
