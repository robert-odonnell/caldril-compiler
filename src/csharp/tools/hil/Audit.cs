using System.Collections.Immutable;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Hil;
using Function = Caldril.Hil.Function;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.Tools.Hil;

// Looks for a value that is used at a type it need not have, with nothing in
// the compiled code to find out. A callback can change a variable that a test
// narrowed. The compiler then checks the value where it is read, or leaves that
// to a later use. The audit follows each value whose check was left out through
// variables, objects, lists, calls and results, over the whole program, and
// reports each use at a narrower type that has no check of its own.
//
// It follows the HIL and the recorded checks, not the reasoning of the lowering,
// so a mistake in that reasoning can show. It does not follow a value into the
// standard library, across a promise or an iterator, or past a write that the
// program makes through a key it works out.
//
// The same walk finds the checks that are not needed. It leaves out every test
// and follows each value that is checked for a change. Where no use needs the
// narrower type, the check can only stop a program that is right.
// spec: CMP-HIL-005(3,4)
internal sealed class Audit
{
    internal sealed record Finding(Place From, Place At, string Use, string Holds, string Expected);

    // What a place can hold beside a value of its own type.
    private abstract record Item;
    private sealed record Loose(Op Origin, TypeRef Holds) : Item;
    private sealed record Made(Op Site) : Item;
    private sealed record Code(Function Function) : Item;

    private readonly Dictionary<object, HashSet<Item>> held = [];
    private readonly Dictionary<Function, Variable[]> receivers = [];
    private readonly Dictionary<Op, (Op Owner, Region Region)> owners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(Function, int), Op> producers = [];
    private readonly Dictionary<Op, HashSet<string>> members = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Finding> findings = [];
    private readonly List<(Function Function, Op Op, Test Made)> steps = [];
    private bool changed;
    // Where a value goes that is not followed further. Null when looking for missing checks.
    private HashSet<Op>? lost;

    // A test of the kind lets another text or number of that kind through.
    private enum Test { None, Kind, Exact }

    // `checks` gives what an operation tests at run time, or null for one that was not compiled.
    internal static IReadOnlyList<Finding> Run(IEnumerable<(Function Function, Op Op)> program,
        Func<Op, IReadOnlyList<Visualization.RuntimeCheck>?> checks)
    {
        var audit = new Audit();
        audit.Walk(program, checks);
        return [.. audit.findings.OrderBy(f => f.At.File, StringComparer.Ordinal).ThenBy(f => f.At.Start)];
    }

    // A check that no use needs. It is not Certain where the value goes on to code that is not followed.
    internal sealed record Needless(Place At, string Holds, string Expected, bool Certain);

    internal static IReadOnlyList<Needless> Unneeded(IReadOnlyList<(Function Function, Op Op)> program,
        Func<Op, IReadOnlyList<Visualization.RuntimeCheck>?> checks)
    {
        var suspects = program.Select(pair => pair.Op).Where(op => op.Result != null && op.From != null && op.Relies.HasFlag(Relies.Unchanged) &&
            checks(op)?.Any(check => check.Message.Contains("Unchanged for", StringComparison.Ordinal)) == true).ToArray();
        if (suspects.Length == 0) return [];
        var audit = new Audit { lost = [] };
        audit.Walk(program, op => checks(op) == null ? null : []);
        var needed = audit.findings.Select(finding => finding.From).ToHashSet();
        return [.. suspects.Where(op => !needed.Contains(op.At)).Select(op =>
            new Needless(op.At, op.From!.Text, op.Result!.Type.Text, !audit.lost.Contains(op))).Distinct()];
    }

    private void Walk(IEnumerable<(Function Function, Op Op)> program, Func<Op, IReadOnlyList<Visualization.RuntimeCheck>?> checks)
    {
        var audit = this;
        foreach (var (function, op) in program)
        {
            foreach (var region in op.Regions)
                foreach (var inner in region.Body) audit.owners[inner] = (op, region);
            if (op.Uses.OfType<Operand.Named>().Select(name => name.Variable).Append(op.Variable)
                .FirstOrDefault(v => v?.Kind == VariableKind.This) is { } self &&
                !audit.receivers.GetValueOrDefault(self.Owner, []).Contains(self))
                audit.receivers[self.Owner] = [.. audit.receivers.GetValueOrDefault(self.Owner, []), self];
            if (op.Result is { } result) audit.producers[(function, result.Id)] = op;
            if (checks(op) is not { } made) continue;
            // Whether a variable has its first value says nothing about the value.
            var tests = made.Where(c => c.Trap is "TypeMismatch" or "NullDeref" &&
                !c.Message.Contains("FirstValue", StringComparison.Ordinal)).ToArray();
            audit.steps.Add((function, op, tests.Any(c => c.Message.Contains("Unchanged for", StringComparison.Ordinal) ||
                c.Message.Contains("expected a value of type", StringComparison.Ordinal)) ? Test.Exact
                : tests.Length != 0 || Unwraps(made) ? Test.Kind : Test.None));
        }
        // Values only accumulate, so this ends. A cycle through a generic
        // structure adds nothing new once each site is known.
        do
        {
            audit.changed = false;
            foreach (var (function, op, test) in audit.steps) audit.Follow(function, op, test);
        } while (audit.changed);
    }

    // The VM's cast to a scalar refuses every other value.
    private static bool Unwraps(IReadOnlyList<Visualization.RuntimeCheck> made) =>
        made.Where(c => c.Kind == "Cast").ToArray() is [{ Message: "Number" or "String" or "Boolean" or "BigInt" }];

    private void Follow(Function function, Op op, Test test)
    {
        if (op.Result is { } result && op.Relies.HasFlag(Relies.Unchanged) && op.From is { } from &&
            After(new(op, from), result.Type) is { } source) Add((function, result.Id), source);
        switch (op.Kind)
        {
            case OpKind.Load when op.Variable is { } variable: Gives(Of(function, new Operand.Named(variable))); break;
            case OpKind.Store when op.Variable is { } variable && op.Operands is [var value, ..]:
                // An inferred constant only names the value again.
                Pass(value, variable, variable is { IsInferred: true, Kind: VariableKind.Const } ? null : variable.Type, "store in " + variable.Name);
                break;
            case OpKind.Object or OpKind.Array when op.Result != null:
                var made = new Made(op);
                Add((function, op.Result.Id), made);
                for (int i = 0; i < op.Parts.Count; i++)
                {
                    var part = op.Parts[i];
                    if (part.Kind is PartKind.Item or PartKind.Member)
                        Pass(part.Value, (op, part.Name ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)), null, "");
                    else if (part.Kind != PartKind.Spread) Lose(part.Value);
                    else if (part.Kind == PartKind.Spread)
                        foreach (var site in Sites(part.Value))
                            foreach (var (name, items) in Fields(site)) AddAll((op, op.Kind == OpKind.Array ? "*" : name), items);
                }
                break;
            case OpKind.Read or OpKind.ReadAt or OpKind.ReadAccessor when op.Operands is [var target, ..]:
                Requires(target, "read a member of it");
                foreach (var site in Sites(target))
                    foreach (var (name, items) in Fields(site))
                        if (Named(op) is not { } wanted || name == wanted || name == "*") Gives(items);
                break;
            case OpKind.Write or OpKind.WriteAt when op.Operands is [var target, ..] && op.Operands.Count > 1:
                foreach (var site in Sites(target)) Pass(op.Operands[^1], (site, Named(op) ?? "*"), null, "");
                break;
            case OpKind.Call or OpKind.New or OpKind.CallSuper: Call(); break;
            case OpKind.Function when op.Function is { } code && op.Result != null: Gives([new Code(code)]); break;
            case OpKind.Give when op.Operands is [var given] && Joins(op) is { Result: { } joined } join:
                foreach (var item in Of(function, given))
                    if (Without(function, op, given, item) is { } left && (left is Loose loose ? After(loose, joined.Type) : left) is { } joins)
                        Add((function, joined.Id), joins);
                break;
            case OpKind.Return when op.Operands is [var returned]:
                // The promise or the iterator is what a caller gets, not this value.
                if (!function.IsAsync && !function.IsGenerator) Pass(returned, function, function.Result, "return it");
                else Lose(returned);
                break;
            case OpKind.Binary:
                if (op.Name == "+" && op.Operands.Any(o => o.TypeOf.Only(Kinds.String))) break;
                foreach (var side in op.Operands) Requires(side, $"use it with {op.Name}");
                break;
            case OpKind.Unary when op.Operands is [var side]: Requires(side, $"use it with {op.Name}"); break;
            // These ask about a value, whatever it is.
            case OpKind.Same or OpKind.LooselySame or OpKind.Absent or OpKind.Missing or OpKind.Truth or OpKind.TypeOf or OpKind.Text
                or OpKind.Declare or OpKind.If: break;
            default:
                foreach (var used in op.Uses) Lose(used);
                break;
        }

        void Call()
        {
            if (op.Kind == OpKind.Call && op.Operands is [var receiver, ..] && op.Target is not Target.One) Requires(receiver, "call a method of it");
            if (op.Kind == OpKind.New && op.Result != null) Add((function, op.Result.Id), new Made(op));
            var all = Called().ToArray();
            if (all.Length == 0 && op.Target is not Target.Library { Name: "String" or "JSON.stringify" or "Console.log" or "Console.error" or
                "Console.warn" or "Console.info" or "Console.debug" })
                foreach (var used in op.Uses) Lose(used);
            foreach (var called in all)
            {
                foreach (var self in receivers.GetValueOrDefault(called, []))
                    if (op.Kind == OpKind.New) Add(self, new Made(op));
                    else if (op.Kind == OpKind.CallSuper)
                        foreach (var own in receivers.GetValueOrDefault(function, [])) AddAll(self, Items(own));
                    else if (op.Operands is [var target, ..]) AddAll(self, Of(function, target).Where(item => item is Made));
                for (int i = 0; i < op.Parts.Count && i < called.Parameters.Count; i++)
                {
                    // A position after a spread is not known.
                    if (op.Parts[i].Kind != PartKind.Item || called.Parameters[i].IsRest)
                    {
                        foreach (var part in op.Parts.Skip(i)) Lose(part.Value);
                        break;
                    }
                    Pass(op.Parts[i].Value, called.Parameters[i], called.Parameters[i].Type, $"pass it as {called.Parameters[i].Name}");
                }
                if (op.Kind == OpKind.Call && !called.IsAsync && !called.IsGenerator) Gives(Items(called));
            }
        }

        // The value, and what an object or a list holds, goes where it is not followed.
        void Lose(Operand value)
        {
            if (lost == null) return;
            var seen = new HashSet<Op>(ReferenceEqualityComparer.Instance);
            var left = new Stack<Item>(Of(function, value));
            while (left.TryPop(out var item))
                if (item is Loose loose) lost.Add(loose.Origin);
                else if (item is Made made && seen.Add(made.Site))
                    foreach (var (_, items) in Fields(made.Site))
                        foreach (var inner in items) left.Push(inner);
        }

        IEnumerable<Function> Called() => op.Target switch
        {
            Target.One one => [one.Function],
            Target.OneOf many => many.Functions,
            Target.Value value => Of(function, value.Held).OfType<Code>().Select(code => code.Function).ToArray(),
            _ => [],
        };

        IEnumerable<Op> Sites(Operand value) => Of(function, value).OfType<Made>().Select(item => item.Site).ToArray();

        // What is left of a value that need not be of the type, once this step has tested it.
        Loose? After(Loose loose, TypeRef type)
        {
            if (test == Test.Exact || Fits(loose.Holds, type)) return null;
            if (test == Test.None) return loose;
            if (loose.Holds.Shape is not { } shape) return null;
            var arms = shape.Value.Arms.Where(arm => arm is Atom atom && (KindOf(atom) & type.Kinds) != 0).ToArray();
            if (arms.Length == 0) return null;
            var holds = new TypeRef(string.Join(" | ", arms.Select(arm => arm.ToString())), loose.Holds.Kinds & type.Kinds) { Shape = new(() => Ty.Or(arms)) };
            return Fits(holds, type) ? null : new(loose.Origin, holds);
        }

        void Gives(IEnumerable<Item> items)
        {
            if (op.Result is not { } to) return;
            foreach (var item in items.ToArray())
                // The program tested this read itself, and the value is one that the place may hold.
                if (lost != null && item is Loose held && op.From is { } declared && Fits(held.Holds, declared)) continue;
                else if ((item is Loose loose ? After(loose, to.Type) : item) is { } left) Add((function, to.Id), left);
        }

        void Pass(Operand value, object to, TypeRef? expected, string use)
        {
            // A type that the program wrote says what the members must be.
            if (lost != null && expected?.Shape is { } wanted && to is not (Function or Variable { IsInferred: true }))
                foreach (var made in Of(function, value).OfType<Made>().ToArray())
                    Members(made, wanted.Value, use, []);
            foreach (var item in Of(function, value).ToArray())
                if (item is not Loose loose) Add(to, item);
                // With no type to hold it against, the value goes on as it is.
                else if (expected is not { IsOpen: false }) { if (test != Test.Exact) Add(to, item); }
                else if (After(loose, expected) is { } left) Report(left, expected, use);
        }

        void Members(Made made, Ty type, string use, HashSet<(Op, Ty)> seen)
        {
            if (!seen.Add((made.Site, type)) || seen.Count > 1000) return;
            foreach (var arm in type.Arms)
            {
                var shown = arm is Reference named ? named.Unfold() : arm;
                foreach (var (name, items) in Fields(made.Site))
                {
                    if ((shown is Sequence list ? list.Item : (shown as View)?.Ordered.FirstOrDefault(m => m.Key.ToString() == name)?.Type) is not { } member) continue;
                    foreach (var item in items.ToArray())
                        if (item is Made inner) Members(inner, member, use, seen);
                        else if (item is Loose loose && !Accepts(member, loose.Holds)) Report(loose, new(member.ToString()!, loose.Holds.Kinds), use);
                }
            }
        }

        static bool Accepts(Ty place, TypeRef holds) =>
            place.Arms.Any(arm => arm is not Atom) || holds.Shape?.Value is not { } value ||
            value.Arms.All(arm => place.Arms.Any(other => other == arm || arm is Atom one && other is Atom { Literal: null } wide && wide.Tag == one.Tag));

        void Requires(Operand value, string use)
        {
            foreach (var loose in Of(function, value).OfType<Loose>().ToArray())
                if (After(loose, value.TypeOf) is { } left) Report(left, value.TypeOf, use);
        }

        void Report(Loose loose, TypeRef expected, string use) =>
            findings.Add(new(loose.Origin.At, op.At, use, loose.Holds.Text, expected.Text));
    }

    private static Kinds KindOf(Atom atom) => atom == Ty.Null ? Kinds.Null : atom == Ty.Undefined ? Kinds.Undefined
        : atom.Tag == Ty.String.Tag ? Kinds.String : atom.Tag == Ty.Number.Tag ? Kinds.Number
        : atom.Tag == Ty.Boolean.Tag ? Kinds.Boolean : atom.Tag == Ty.BigInt.Tag ? Kinds.BigInt : Kinds.None;

    private Op? Joins(Op give) => owners.TryGetValue(give, out var owner) ? owner.Owner : null;

    // `v ?? w` and `v || w` give v only where it is there.
    private Item? Without(Function function, Op give, Operand given, Item item)
    {
        if (item is not Loose loose || owners[give] is not { Owner: { Kind: OpKind.If, Operands: [Operand.Temp test] }, Region: var region } ||
            producers.GetValueOrDefault((function, test.Id)) is not { Kind: OpKind.Absent or OpKind.Truth, Operands: [var operand] } tested || operand != given ||
            region.Role != (tested.Kind == OpKind.Truth ? "then" : "else")) return item;
        var kinds = loose.Holds.Kinds & ~Kinds.Absent;
        if (loose.Holds.Shape is not { } shape || kinds == Kinds.None) return null;
        var left = shape.Value.Arms.Where(arm => arm != Ty.Null && arm != Ty.Undefined).ToArray();
        return new Loose(loose.Origin, new(loose.Holds.Text + " that is present", kinds) { Shape = new(() => Ty.Or(left)) });
    }

    private static string? Named(Op op) => op.Kind is OpKind.Read or OpKind.Write or OpKind.ReadAccessor ? op.Name
        : op.Operands is [_, Operand.Constant key, ..] ? key.Text.Trim('"') : null;

    private (string Name, HashSet<Item> Items)[] Fields(Op site) =>
        members.GetValueOrDefault(site, []).Select(name => (name, held[(site, name)])).ToArray();

    private HashSet<Item> Items(object place) => held.TryGetValue(place, out var items) ? items : [];

    private HashSet<Item> Of(Function function, Operand value) => value switch
    {
        Operand.Temp temp => Items((function, temp.Id)),
        Operand.Named name => Items(name.Variable),
        Operand.Code code => [new Code(code.Function)],
        _ => [],
    };

    private void Add(object place, Item item)
    {
        if (!held.TryGetValue(place, out var items)) held[place] = items = [];
        if (place is (Op site, string name))
        {
            if (!members.TryGetValue(site, out var names)) members[site] = names = [];
            names.Add(name);
        }
        // Two refinements of one value differ only in their type object.
        if (item is Loose loose && items.OfType<Loose>().Any(other => other.Origin == loose.Origin && other.Holds == loose.Holds)) return;
        changed |= items.Add(item);
    }

    private void AddAll(object place, IEnumerable<Item> items)
    {
        foreach (var item in items.ToArray()) Add(place, item);
    }

    // Whether every value of the one type is one of the other.
    private static bool Fits(TypeRef from, TypeRef to)
    {
        if (to.IsOpen || from == to) return true;
        if (from.IsOpen || (from.Kinds & ~to.Kinds) != 0) return false;
        // The kinds say nothing about which text or number it is.
        if (from.Shape?.Value is not { } source || to.Shape?.Value is not { } target) return true;
        return source.Arms.All(arm => arm is not Atom atom || target.Arms.Any(other => other == arm ||
            other is Atom { Literal: null } wide && wide.Tag == atom.Tag ||
            arm == Ty.Boolean && to.Kinds.HasFlag(Kinds.Boolean)));
    }
}
