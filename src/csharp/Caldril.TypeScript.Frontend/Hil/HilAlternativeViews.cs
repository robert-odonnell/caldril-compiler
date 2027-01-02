using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(48). A typed assertion gives no evidence about
    // a field. Use the source view or the actual arguments to the function.
    private bool TypedAlias(Op op) =>
        op is { Kind: OpKind.Claim or OpKind.View, Operands: [{ TypeOf.Kinds: Kinds.Object }],
            Result.Type.Kinds: Kinds.Object, IsOpen: false, Held: null } &&
        Bans.Refusals(op, level).Any(b => b.Name is "an object said to be one that nothing tells" or
            "one object, written as another type" or "one object, two writable types" or
            "a required member as an optional one");

    private bool ReadOnlyAlias(Op op) => TypedAlias(op) &&
        AllUses(op.Result!, [], (value, reader) => ReadsData(reader, value));

    private void TypedFields(Op alias)
    {
        var source = alias.Operands[0];
        if (source is not (Operand.Temp or Operand.Named { Variable.Changes: false }) ||
            source.TypeOf.Shape?.Value is not { } original ||
            original.Arms.Any(arm => arm is not View { ClassName: null })) return;
        // An inferred result can describe only the visible part of a
        // spread. Only a proof of the actual input can establish absence.
        var visible = Ty.Or(original.Arms.Select(Visible));
        Dictionary<Op, Op[]> proposed = new() { [alias] = [] };
        // Delay following arguments until a use needs more than the
        // declared fields. A shared writable view cannot use that proof.
        List<View>? actual = null;
        if (FollowBindings(alias.Result!, source, proposed, Replace))
        {
            Commit(proposed);
            return;
        }

        if (alias.Kind == OpKind.View && Bans.Refusals(alias, level).Any(b => b.Name == "one object, written as another type"))
            PrivateParameter(source);

        // If the object itself leaves the function, every member of the
        // requested view must be valid, including its writable positions.
        if (alias.Kind == OpKind.Claim && (actual ?? LiteralInputs(source, alias)) is { } inputs &&
            ShapeArms(alias.Result!.Type) is [View { ClassName: null } expected] &&
            inputs.All(input => Proven(Evidence.Assignable(input, expected))))
            changes.Add(alias, [new(OpKind.Narrow) { Operands = [source], From = source.TypeOf,
                Result = alias.Result, At = alias.At }]);

        bool Replace(Operand value, Operand receiver, Op use)
        {
            if (use.IsOpen || use.Held != null && !Direct(use) || use.Detail != null || use.Class != null) return false;
            switch (use)
            {
                case { Kind: OpKind.Read, Operands: [var from], Name: { } name, Relies: Relies.PlainMember,
                    Result: { } field } when from == value && OwnName(name):
                    if (field.Type.Shape?.Value is not { } expected || !field.Type.Only(Kinds.Primitive)) return false;
                    if (Proven(Evidence.Readable(visible, name, expected)))
                        return proposed.TryAdd(use, [new(OpKind.Read) { Operands = [receiver], Name = name,
                            Relies = Relies.PlainMember, Result = field, At = use.At }]);
                    if (actual == null && (alias.Kind != OpKind.Claim || !ReadOnlyAlias(alias))) return false;
                    if ((actual ??= LiteralInputs(source, alias)) is not { } records) return false;
                    var result = records.All(row => Proven(Evidence.Readable(row, name, expected))) ? field : Temp(Unknown);
                    if (result != field && !Observe(field, result, proposed)) return false;
                    return proposed.TryAdd(use, [new(OpKind.ReadAt) { Operands = [receiver, Key(name)],
                        Relies = Relies.PlainMember, Result = result, At = use.At }]);

                // A shared view must use its original contract. The storage
                // type alone can have lost a type parameter or refinement.
                case { Kind: OpKind.Write, Operands: [var target, var item], Name: { } name,
                    Relies: Relies.PlainMember } when alias.Kind == OpKind.Claim && target == value && OwnName(name) &&
                    item.TypeOf.Only(Kinds.Primitive) && Proven(Evidence.Writable(original, name, HilShapes.StoredType(item))):
                    return proposed.TryAdd(use, [new(OpKind.Write) { Operands = [receiver, item], Name = name,
                        Relies = Relies.PlainMember, At = use.At }]);

                case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.keys" }, Relies: Relies.FixedGlobal,
                    Parts: [{ Kind: PartKind.Item } input], Result: { } keys } when input.Value == value:
                    if (use.Held != null && !proposed.TryAdd(definitions[use.Held], [])) return false;
                    return proposed.TryAdd(use, [ObjectCall("keys", receiver, keys, use.At)]);

                case { Kind: OpKind.Same or OpKind.TypeOf or OpKind.Absent or OpKind.Missing }:
                    return ObserveUse(value, receiver, use, proposed);
                default: return false;
            }
        }
    }

    // spec: CMP-HIL-006(22,49). A helper may own the whole argument.
    // Its caller must have no remaining alias, even across another turn
    // of a loop. Check the callee's entire use graph before replacing it.
    private void PrivateParameter(Operand value)
    {
        var remaining = definitions.Count;
        while (remaining-- > 0 && value is Operand.Named name && Private(name.Variable) &&
            definitions.GetValueOrDefault(value) is { Kind: OpKind.Store, Operands: [var nextValue] })
            value = nextValue;
        if (value is not Operand.Named { Variable.Kind: VariableKind.Parameter } ||
            !value.TypeOf.Only(Kinds.Object) || function.IsAsync ||
            LiteralInputs(value, null) is not [var first, ..] inputs ||
            !inputs.All(row => row.Ordered.SequenceEqual(first.Ordered))) return;

        List<Op> steps = [];
        Dictionary<string, Part> fields = new(StringComparer.Ordinal);
        if (!LoadFields(value, first, function.At, steps, fields)) return;
        var literal = new Op(OpKind.Object) { Parts = [.. fields.Values], Result = Temp(value.TypeOf), At = function.At };
        TryObject(literal, before: steps, parameter: value);
    }
}
