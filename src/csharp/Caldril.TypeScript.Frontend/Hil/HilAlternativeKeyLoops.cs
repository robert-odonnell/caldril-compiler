using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private readonly HashSet<Op> keyLoops = [];
    private readonly HashSet<Op> keyReads = [];

    // spec: CMP-HIL-006(43). There is no enumerable inherited data on
    // ordinary records, dictionaries or arrays in this profile. Explicit
    // prototypes have a separate proof, and dynamic hooks remain refusals.
    private void IndexKeyLoop(Op loop)
    {
        if (loop is not { Name: "in", IsOpen: false, Relies: Relies.AllShown, Item: { } item,
                Operands: [var source], Regions: [{ Body: [_, ..] body }] } ||
            !source.TypeOf.Only(Kinds.Object | Kinds.Array) || !item.Type.Only(Kinds.String) ||
            source.TypeOf.Shape?.Value.Arms.All(t => t is View or Sequence) != true ||
            !Bans.Refusals(loop, level).Any()) return;
        keyLoops.Add(loop);

        // The entry test proves just this receiver and this iteration's key.
        // Stop before any call, branch or write that might invalidate either.
        Variable? binding = null;
        HashSet<Operand> keys = [item];
        foreach (var step in body)
        {
            switch (step)
            {
                case { Kind: OpKind.Declare or OpKind.Global }: break;
                case { Kind: OpKind.Store, Variable: { } local, Operands: [var value] }
                    when binding == null && value == item:
                    binding = local;
                    keys.Add(new Operand.Named(local));
                    break;
                case { Kind: OpKind.Load, Variable: { } variable, Result: { } saved }:
                    if (variable == binding) keys.Add(saved);
                    break;
                case { Kind: OpKind.ReadAt, Operands: [var target, var key], IsOpen: false, Held: null, From: null,
                        Detail: null or HilBuilder.OrAbsent } when target == source && keys.Contains(key) &&
                    (step.Relies & ~(Relies.PlainMember | Relies.KeyPresent | Relies.InRange)) == 0:
                    keyReads.Add(step);
                    // A getter could run code before a second read.
                    return;
                default: return;
            }
        }
    }

    // The input has already been evaluated once. Take the key snapshot
    // before entering the loop and skip keys removed before their turn.
    private void KeyLoops()
    {
        foreach (var loop in keyLoops)
        {
            if (changes.ContainsKey(loop)) continue;
            var source = loop.Operands[0];
            var keys = Temp(Strings);
            changes.Add(loop, [new(OpKind.Call)
            {
                Name = "keys", Target = new Target.Library("Object.keys"), Operands = [new Operand.Outside("Object")],
                Parts = [new(PartKind.Item, null, source)], Result = keys, Relies = Relies.FixedGlobal, At = loop.At,
            }, EachKey(loop, keys)]);
            var present = Temp(TypeRef.Boolean);
            GuardTurn(changes, loop, new(OpKind.Call)
            {
                Name = "hasOwn", Target = new Target.Library("Object.hasOwn"), Operands = [new Operand.Outside("Object")],
                Parts = [new(PartKind.Item, null, source), new(PartKind.Item, null, loop.Item!)],
                Result = present, Relies = Relies.FixedGlobal, At = loop.At,
            });
        }
        foreach (var read in keyReads)
        {
            if (changes.ContainsKey(read)) continue;
            var receiver = read.Operands[0];
            var key = read.Operands[1];
            List<Op> steps = [];
            if (receiver.TypeOf.Only(Kinds.Array))
            {
                // Array iteration exposes a string. Only the indexed
                // access uses its numeric value, never the user binding.
                var index = Temp(Number);
                steps.Add(Convert("Number", key, index, read.At));
                key = index;
            }
            steps.Add(new(OpKind.ReadAt) { Operands = [receiver, key], Relies = read.Relies & Relies.PlainMember,
                Detail = read.Detail, Result = read.Result, At = read.At });
            changes.Add(read, [.. steps]);
        }
    }

    private static Op EachKey(Op loop, Operand keys) => new(OpKind.ForEach)
    {
        Name = "of", Operands = [keys], Item = loop.Item, Detail = loop.Detail,
        Regions = loop.Regions, Relies = Relies.DeclaredMember, At = loop.At,
    };

    private static void GuardTurn(Dictionary<Op, Op[]> proposed, Op loop, Op check)
    {
        var first = loop.Regions[0].Body[0];
        proposed[first] = [check, new(OpKind.If) { Operands = [check.Result!], At = loop.At,
            Regions = [new("then", []), new("else", [new(OpKind.Continue) { Name = loop.Detail, At = loop.At }])] },
            .. proposed.GetValueOrDefault(first) ?? [first]];
    }
}
