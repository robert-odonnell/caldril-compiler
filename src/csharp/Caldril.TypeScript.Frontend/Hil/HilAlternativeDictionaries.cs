using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using TypeFlags = Caldril.TypeScript.Frontend.Checking.TypeFlags;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    internal bool StringDictionary(Type source) =>
        Proves(source, type => checker.GetIndexInfosOf(source) is [{ IsReadonly: false, KeyType: var key, ValueType: var item }] &&
            key == checker.StringType && (item.Flags & TypeFlags.AnyOrUnknown) != 0 &&
            type.Arms.ToArray() is [View { ClassName: null, Ordered: [], Tail: { Kind: TailKind.Dictionary,
                Writable: true, Value: var value }, Facts.Exclusions.Count: 0 }] && value == Ty.Unknown);
}

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(53). Keep the real dictionary. A named view is
    // neither new storage nor evidence that a key exists or has its type.
    private void DictionaryFields(HilShapes.ViewCheck check, Operand source, Operand.Temp alias)
    {
        if (!check.Shapes.StringDictionary(check.Source) ||
            !check.Shapes.Proves(check.Target, type => type.Arms.ToArray() is [View row] &&
                DataType(row) && row.Ordered.All(m => m.Optional))) return;
        var written = new ScalarWrites();
        if (!DictionaryInputs(source, check.Step, written)) return;
        List<(Op Read, Operand Receiver)> reads = [];
        Dictionary<Op, Op[]> proposed = new() { [check.Step] = [] };
        if (!FollowBindings(alias, source, proposed, Replace)) return;
        foreach (var (read, receiver) in reads)
        {
            var name = read.Name!;
            var field = read.Result!;
            if (field.Type.Shape?.Value is not { } expected) return;
            var possible = written.At(name, expected);
            var actual = field;
            var supplied = read.From != null && (dictionaryFacts ??= DictionaryFacts()).TryGetValue(read, out var fact)
                ? fact.Refine(possible) : Ty.Or(possible, Ty.Undefined);
            if (!FitsValue(supplied, expected))
            {
                actual = Temp(Unknown);
                if (!FollowBindings(field, actual, proposed, ObserveField)) return;
            }
            // A proved optional type already carries absence. Reserve the
            // raw representation for observations with no narrower proof.
            if (!proposed.TryAdd(read, [new(OpKind.ReadAt) { Operands = [receiver, Key(name)],
                Detail = actual == field ? null : HilBuilder.OrAbsent, Relies = Relies.PlainMember,
                Result = actual, At = read.At }])) return;
        }
        Commit(proposed);

        bool Replace(Operand value, Operand receiver, Op use)
        {
            if (use.IsOpen || use.Detail != null || use.Class != null || use.Held != null && !Direct(use)) return false;
            switch (use)
            {
                case { Kind: OpKind.Write, Name: { } key, Operands: [var to, var item], Relies: Relies.PlainMember }
                    when to == value && DictionaryStore(written, receiver, key, item):
                    return proposed.TryAdd(use, [new(OpKind.WriteAt) { Operands = [receiver, Key(key), item],
                        Relies = Relies.PlainMember, At = use.At }]);
                case { Kind: OpKind.Read, Name: { } key, Operands: [var from], Relies: Relies.PlainMember,
                    Result: { } result } when from == value && OwnName(key) && result.Type.Only(Kinds.Primitive):
                    reads.Add((use, receiver));
                    return true;
                case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.keys" }, Relies: Relies.FixedGlobal,
                    Parts: [{ Kind: PartKind.Item } input], Result: { } keys } when input.Value == value:
                    if (use.Held != null && !proposed.TryAdd(definitions[use.Held], [])) return false;
                    return proposed.TryAdd(use, [ObjectCall("keys", receiver, keys, use.At)]);
                default: return false;
            }
        }

        bool ObserveField(Operand field, Operand raw, Op use)
        {
            if (use is { Kind: OpKind.Call, Target: Target.Library { Name: "String" }, Relies: Relies.FixedGlobal,
                Parts: [{ Kind: PartKind.Item } part], Operands: [], Result: { } result, Held: null, Detail: null,
                IsOpen: false } && part.Value == field)
                return proposed.TryAdd(use, [Convert("String", raw, result, use.At)]);
            return ObserveUse(field, raw, use, proposed);
        }
    }

    private static bool DictionaryStore(ScalarWrites writes, Operand receiver, string key, Operand value)
    {
        if (!OwnName(key) || !value.TypeOf.Only(Kinds.Primitive) ||
            receiver.TypeOf.Shape?.Value is not { } destination) return false;
        var stored = HilShapes.StoredType(value);
        if (!ScalarType(stored) || !Proven(Evidence.Writable(destination, key, stored))) return false;
        writes.Include(key, stored);
        return true;
    }

    // spec: CMP-HIL-006(53). A store or a test proves something about
    // the next read of this key. Allow no intervening operation. Only
    // open the type of a stored value when it belongs to this table.
    private readonly record struct EntryFact(Operand? Stored = null, Ty? Tested = null)
    {
        internal Ty Refine(Ty possible) => Stored != null ? HilShapes.StoredType(Stored)
            : Tested ?? Ty.Or(possible.Arms.Where(t => t != Ty.Undefined));
    }

    private Dictionary<Op, EntryFact>? dictionaryFacts;

    private Dictionary<Op, EntryFact> DictionaryFacts()
    {
        Dictionary<Op, EntryFact> facts = [];
        Stack<List<Op>> blocks = new([function.Body]);
        while (blocks.TryPop(out var code))
        {
            for (var i = 0; i < code.Count; ++i)
            {
                CompilationBudget.Checkpoint();
                var op = code[i];
                foreach (var region in op.Regions) blocks.Push(region.Body);
                if (op is { Kind: OpKind.Write, Operands: [_, var item], Relies: Relies.PlainMember } &&
                    i + 1 < code.Count && SameKey(op, code[i + 1]))
                    facts[code[i + 1]] = new(Stored: item);
                if (i < 2 || op is not { Kind: OpKind.If, Operands: [var test], Regions: [var yes, ..] } ||
                    code[i - 1] is not { Result: { } condition } compare || condition != test) continue;
                var first = code[i - 2];
                Ty? tested = null;
                if (i >= 3 && first is { Kind: OpKind.TypeOf, Operands: [var inspected], Result: { } kind } &&
                    code[i - 3].Result == inspected && compare is { Kind: OpKind.Same, Name: "===" or "!==",
                        Operands: [var subject, Operand.Constant { Kinds: Kinds.String } label] } && subject == kind)
                {
                    tested = label.Text switch
                    {
                        "\"string\"" => Ty.String, "\"number\"" => Ty.Number, "\"boolean\"" => Ty.Boolean,
                        "\"bigint\"" => Ty.BigInt, "\"symbol\"" => Ty.Symbol, _ => null,
                    };
                    first = code[i - 3];
                }
                if (first is not { Kind: OpKind.Read, Operands: [_], Relies: Relies.PlainMember,
                    Result: { } field }) continue;

                bool present;
                if (tested != null) present = compare.Name == "===";
                else if (compare is { Kind: OpKind.Truth, Operands: [var value] } && value == field)
                    present = true;
                else if (compare is { Kind: OpKind.Same, Name: "===" or "!==", Operands: [var a, var b] } &&
                    (a == field && b == Operand.Undefined || b == field && a == Operand.Undefined))
                    present = compare.Name == "!==";
                else continue;
                var branch = present ? yes : op.Regions.ElementAtOrDefault(1);
                var nextRead = branch?.Body.FirstOrDefault();
                if (branch == null && yes.Body.LastOrDefault()?.Kind is OpKind.Return or OpKind.Throw)
                    nextRead = code.ElementAtOrDefault(i + 1);
                if (nextRead != null && SameKey(first, nextRead)) facts[nextRead] = new(Tested: tested);
            }
        }
        return facts;

        static bool SameKey(Op before, Op next) => next is { Kind: OpKind.Read, Operands: [var receiver],
            Relies: Relies.PlainMember, From: not null } && receiver == before.Operands[0] && next.Name == before.Name;
    }

    // A string index signature alone can describe a fixed record, or
    // a dictionary with narrower entries. Follow the inputs to their
    // allocations before treating a named property as a dictionary key.
    private bool DictionaryInputs(Operand source, Op view, ScalarWrites written)
    {
        var remaining = 2048;
        var allocations = 0;
        HashSet<(HilAlternatives Plan, Operand Value)> tables = [];
        HashSet<(Op Use, Operand Value)> edges = [(view, source)];
        Queue<(HilAlternatives Plan, Operand Value)> pending = [];
        pending.Enqueue((this, source));
        while (pending.TryDequeue(out var input))
        {
            CompilationBudget.Checkpoint();
            var (plan, value) = input;
            if (!tables.Add(input)) continue;
            if (--remaining < 0 || !Table(value)) return false;
            if (value is Operand.Named { Variable: { Kind: VariableKind.Parameter, Changes: false,
                IsCaptured: false, IsRest: false } parameter })
            {
                var slot = plan.Owner.Parameters.IndexOf(parameter);
                if (slot < 0 || plan.Owner.ParameterSteps != 0 || plan.Owner.SharesArguments || plan.usesArguments ||
                    plan.DirectCalls() is not { Count: > 0 } calls || calls.Count > remaining) return false;
                foreach (var (caller, call) in calls)
                {
                    if (call.Parts.Count <= slot || caller.changes.ContainsKey(call) ||
                        call.Parts.Count(p => p.Value == call.Parts[slot].Value) != 1) return false;
                    edges.Add((call, call.Parts[slot].Value));
                    pending.Enqueue((caller, call.Parts[slot].Value));
                }
                continue;
            }
            if (!plan.definitions.TryGetValue(value, out var definition) || plan.changes.ContainsKey(definition)) return false;
            switch (definition)
            {
                case { Kind: OpKind.Store, Operands: [var initial], Variable: { } local, Relies: Relies.None }
                    when plan.Private(local):
                    edges.Add((definition, initial));
                    pending.Enqueue((plan, initial));
                    break;
                case { Kind: OpKind.Object, Relies: Relies.None, IsOpen: false, Detail: null }:
                    foreach (var part in definition.Parts)
                        if (--remaining < 0 || part is not { Kind: PartKind.Member, Name: { } key, Key: null } ||
                            !DictionaryStore(written, value, key, part.Value)) return false;
                    ++allocations;
                    break;
                case { Kind: OpKind.Read, Name: { } key, Operands: [Operand.Named { Variable.Kind: VariableKind.This }],
                    Relies: Relies.PlainMember, Class: null, Detail: null }:
                    if (!Field(plan, key)) return false;
                    break;
                default: return false;
            }
        }
        if (allocations == 0) return false;

        foreach (var (plan, table) in tables)
        {
            if (!plan.uses.TryGetValue(table, out var readers)) continue;
            foreach (var use in readers)
            {
                CompilationBudget.Checkpoint();
                if (--remaining < 0 || plan.changes.ContainsKey(use)) return false;
                if (edges.Contains((use, table))) continue;
                if (use.IsOpen || use.Detail != null || use.Class != null) return false;
                switch (use)
                {
                    case { Kind: OpKind.Truth or OpKind.TypeOf or OpKind.Same or OpKind.Missing or OpKind.Absent,
                        Relies: Relies.None }: break;
                    case { Kind: OpKind.WriteAt, Operands: [var to, var index, var item], Relies: Relies.PlainMember }
                        when to == table && KnownKeys(index) is { } names && names.Length <= remaining:
                        remaining -= names.Length;
                        if (!names.All(key => DictionaryStore(written, table, key, item))) return false;
                        break;
                    case { Kind: OpKind.Write, Name: { } key, Operands: [var to, var item], Relies: Relies.PlainMember }
                        when to == table && DictionaryStore(written, table, key, item):
                    case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.keys" or "JSON.stringify" },
                        Parts: [{ Kind: PartKind.Item } arg], Relies: Relies.FixedGlobal } when arg.Value == table && plan.Direct(use):
                        break;
                    default: return false;
                }
            }
        }
        return true;

        static bool Table(Operand value) => ShapeArms(value.TypeOf) is [View { ClassName: null, Ordered: [],
            Tail: { Kind: TailKind.Dictionary, Value: var item, Writable: true } }] && item == Ty.Unknown;

        // The class is local to this entry point. Inspect every way to
        // obtain its instances, including 'this', and reject a replaced
        // field or a reference that an unknown operation could retain.
        bool Field(HilAlternatives method, string name)
        {
            if (method.Owner is not { Kind: FunctionKind.Method, IsStatic: false,
                    Class: { Base: null, Decorators: null, IsMadeAnew: false } type } ||
                own.Modules is not [var module] || module.File != mainFile ||
                !type.Fields.Any(f => f.Name == name && !f.IsStatic && !f.IsAccessor && f.Key == null) ||
                module.Functions.Count > remaining || module.Classes.Any(c => c.Base == new Operand.Made(type))) return false;
            var siblings = type.Fields.Where(f => !f.IsStatic && !f.IsAccessor && f.Key == null &&
                f.Name != name && f.Type.Only(Kinds.Primitive)).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
            var made = new Operand.Made(type);
            if (module.Exports.Any(x => x.Value == made) || module.Globals.Any(x => x.Value == made)) return false;
            var defined = false;
            Queue<(HilAlternatives Plan, Operand Value)> instances = [];
            HashSet<(HilAlternatives Plan, Operand Value)> seen = [];
            foreach (var code in module.Functions)
            {
                if (code.HasDirectEval || !plans.TryGetValue(code, out var plan)) return false;
                foreach (var step in Program.Walk(code.Body))
                {
                    if (--remaining < 0) return false;
                    if (step is { Kind: OpKind.New, Target: Target.OneOf target, Result: { } instance } &&
                        target.Functions.Any(f => f.Class == type))
                    {
                        if (target.Method != type.Name || step.Operands.Count > 0) return false;
                        instances.Enqueue((plan, instance));
                    }
                    foreach (var operand in step.Uses)
                    {
                        if (operand == made) return false;
                        if (operand is Operand.Named { Variable: { Kind: VariableKind.This } self } && self.Owner.Class == type)
                        {
                            if (self.Owner != code || self.IsCaptured || code.IsStatic) return false;
                            instances.Enqueue((plan, operand));
                        }
                    }
                }
            }
            while (instances.TryDequeue(out var pair))
            {
                if (!seen.Add(pair)) continue;
                var (plan, value) = pair;
                if (!plan.uses.TryGetValue(value, out var consumers)) continue;
                foreach (var use in consumers)
                {
                    if (--remaining < 0 || plan.changes.ContainsKey(use) || use.IsOpen) return false;
                    switch (use)
                    {
                        case { Kind: OpKind.Store, Variable: { } local, Relies: Relies.None } when plan.Private(local):
                            instances.Enqueue((plan, new Operand.Named(local)));
                            break;
                        case { Kind: OpKind.Write, Detail: "define", Operands: [var self, var initial] }
                            when plan.Owner.Kind == FunctionKind.Fields && self == value && use.Name == name && !defined:
                            defined = true;
                            edges.Add((use, initial));
                            pending.Enqueue((plan, initial));
                            break;
                        case { Kind: OpKind.Read, Operands: [var from], Relies: Relies.PlainMember, Result: { } field,
                            Detail: null, Class: null } when from == value && use.Name == name && Table(field):
                            tables.Add((plan, field));
                            break;
                        case { Kind: OpKind.Write, Name: { } other, Operands: [var owner, var item], Class: null,
                            Detail: "define" or null } when owner == value && siblings.Contains(other) && item.TypeOf.Only(Kinds.Primitive):
                        case { Kind: OpKind.Read, Name: { } sibling, Operands: [var obj], Relies: Relies.PlainMember,
                            Result: { } property, Class: null } when obj == value && siblings.Contains(sibling) && property.Type.Only(Kinds.Primitive):
                            break;
                        case { Kind: OpKind.Call, Target: Target.OneOf { Functions: [var callee] }, Operands: [var on],
                            Relies: Relies.DeclaredMember, Held: null, Detail: null }
                            when on == value && callee.Class == type && use.Parts.All(p => p.Value != value): break;
                        default: return false;
                    }
                }
            }
            return defined;
        }
    }
}
