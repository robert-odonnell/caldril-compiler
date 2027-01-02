using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static bool DataEnumeration(Op op) => op is
        { Kind: OpKind.Call, Target: Target.Library { Name: "Object.values" or "Object.entries" },
            Parts: [{ Kind: PartKind.Item }], Detail: null, IsOpen: false, Result: not null } &&
        (op.Relies & ~Relies.AllShown) == Relies.FixedGlobal;

    private static string EnumerationName(Op op) => op.Target switch
    {
        Target.Library { Name: "Object.entries" } => "entries",
        Target.Library { Name: "Object.values" } => "values",
        _ => "keys",
    };

    // spec: CMP-HIL-006(47). The string key of an entry says nothing
    // about what its second slot may hold. Keep the two positions apart.
    private static Ty? ValueSlot(Op op)
    {
        if (ShapeArms(op.Result!.Type) is not [Sequence list]) return null;
        if (op.Target is Target.Library { Name: "Object.values" }) return list.Item;
        return HilShapes.FixedTuple(list.Item) is [var key, var item] && key == Ty.String ? item : null;
    }

    // A dictionary snapshot and a plain input have the same element
    // constraint. Neither a deferred decision nor a guard is a proof.
    private static bool FitsValue(Ty written, Ty place) => place == Ty.Unknown ||
        Proven(Evidence.Assignable(written, place));

    // spec: CMP-HIL-006(46,47). Different callers can supply different
    // hidden fields. The argument is private plain data at every call.
    // Read each present key once, in the order of this particular input.
    private void EnumerateInput(Op op)
    {
        var source = op.Parts[0].Value;
        if (!Direct(op) || !source.TypeOf.Only(Kinds.Object) || LiteralInputs(source, op) is not { } inputs ||
            ValueSlot(op) is not { } item ||
            inputs.Any(view => view.Ordered.Any(field => !FitsValue(field.Type, item)))) return;
        List<Op> steps = [];
        var values = Snapshot(source, op.At, steps);
        steps.Add(ObjectCall(EnumerationName(op), values, op.Result!, op.At));
        Dictionary<Op, Op[]> proposed = new() { [op] = [.. steps] };
        if (op.Held != null) proposed.Add(definitions[op.Held], []);
        Commit(proposed);
    }

    private Operand.Temp Snapshot(Operand source, Place at, List<Op> steps)
    {
        var values = Temp(Properties);
        var keys = Temp(Strings);
        var key = Temp(TypeRef.Textual);
        var item = Temp(Unknown);
        steps.Add(new(OpKind.Object) { Result = values, At = at });
        steps.Add(ObjectCall("keys", source, keys, at));
        steps.Add(new(OpKind.ForEach)
        {
            Name = "of", Item = key, Detail = "<>fields" + key.Id, Operands = [keys],
            Relies = Relies.DeclaredMember, At = at, Regions = [new("body", [
                new(OpKind.ReadAt) { Operands = [source, key], Relies = Relies.PlainMember, Result = item, At = at },
                new(OpKind.WriteAt) { Operands = [values, key, item], Relies = Relies.PlainMember, At = at }])],
        });
        return values;
    }
}
