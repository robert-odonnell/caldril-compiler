using System.Globalization;
using Caldril.Core;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Hil;

// Only operations owned by this compilation can be replaced. The ordinary
// verifier and refusal walk see the result, including every generated region.
internal sealed partial class HilAlternatives(Program own, Function function, HashSet<Variable> exposed, int level,
    string? mainFile, Checking.Checker checker, Dictionary<Function, HilAlternatives> plans)
{
    private static readonly TypeRef Number = new("number", Kinds.Number) { Shape = new(() => Caldril.Shapes.Ty.Number) };
    private readonly Dictionary<Operand, Op> definitions = [];
    private readonly Dictionary<Variable, Op> declarations = [];
    private readonly Dictionary<Operand, List<Op>> uses = [];
    private readonly Dictionary<Op, Op[]> changes = [];
    private int next;
    private readonly List<Function> helpers = [];

    private Function Helper(string role, Place at, TypeRef result)
    {
        int id = own.Functions.Max(f => f.Id) + 1;
        var helper = new Function(id, function.Name + "/<>" + role + id, FunctionKind.Arrow, function.File)
            { At = at, Within = function, Result = result };
        own.Modules.Single(m => m.File == function.File).Functions.Add(helper);
        helpers.Add(helper);
        return helper;
    }

    private Operand.Temp Temp(TypeRef type) => new(++next, type);

    private static bool Natural(Operand value, out int number)
    {
        number = 0;
        return value is Operand.Constant { Kinds: Kinds.Number } literal &&
            int.TryParse(literal.Text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    // spec: CMP-HIL-006(21,22)
    internal static void Rewrite(Program own, int level, string? mainFile, Checking.Checker checker, HilRecording? recording, bool debug,
        IReadOnlyList<HilShapes.ViewCheck>? viewChecks = null)
    {
        Dictionary<Op, Op[]>? replacements = recording == null ? null : [];
        HashSet<Variable> exposed = [];
        Dictionary<Function, HilAlternatives> plans = [];
        foreach (var function in own.Functions)
            plans.Add(function, new(own, function, exposed, level, mainFile, checker, plans));
        foreach (var module in own.Modules)
        {
            var start = plans[module.Start];
            foreach (var export in module.Exports) start.Expose(export.Value);
            foreach (var global in module.Globals) start.Expose(global.Value);
        }
        foreach (var plan in plans.Values) plan.Index();
        foreach (var (function, plan) in plans)
            if (!function.HasDirectEval && !function.IsGenerator) plan.Build(debug);
        foreach (var plan in plans.Values) plan.FixedArguments();
        if (viewChecks != null)
            foreach (var view in viewChecks)
                if (plans.TryGetValue(view.Owner, out var owner)) owner.SharedView(view);
        foreach (var (function, plan) in plans)
        {
            if (function.HasDirectEval || function.IsGenerator) continue;
            plan.JoinAtExit();
            Visit(function.Body);

            void Visit(List<Op> body)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                // A property map can replace many steps of one block. Copy
                // the prefix once, then append in the original evaluation order.
                List<Op>? expanded = null;
                for (var i = 0; i < body.Count; i++)
                {
                    CompilationBudget.Checkpoint();
                    var op = body[i];
                    foreach (var region in op.Regions) Visit(region.Body);
                    if (plan.changes.TryGetValue(op, out var steps))
                    {
                        expanded ??= body.GetRange(0, i);
                        expanded.AddRange(steps);
                        replacements?.Add(op, steps);
                        continue;
                    }
                    if (plan.Alternative(op) is { } alternative)
                    {
                        body[i] = alternative;
                        replacements?.Add(op, [alternative]);
                    }
                    expanded?.Add(body[i]);
                }
                if (expanded == null) return;
                body.Clear();
                body.AddRange(expanded);
            }
        }
        foreach (var module in own.Modules)
            if (module.Jsx is { Source: null } &&
                !module.Functions.Any(f => Program.Walk(f.Body).Any(op => op.Kind == OpKind.Element)))
                module.Jsx = null;
        if (replacements is { Count: > 0 }) recording!.Replace(replacements);
        if (recording != null)
            foreach (var helper in plans.Values.SelectMany(plan => plan.helpers))
                foreach (var step in Program.Walk(helper.Body))
                    recording.Emitted.Add((helper, step));
    }

    private readonly HashSet<Op> guardedReads = [];
    private bool usesArguments;

    private void Expose(Operand? value)
    {
        if (value is Operand.Named name) exposed.Add(name.Variable);
        if (value is Operand.Code code && plans.TryGetValue(code.Function, out var plan)) plan.escapes = true;
    }

    private readonly List<Operand> candidates = [];

    private void Index()
    {
        exposed.UnionWith(function.Captures);
        Op? previous = null;
        foreach (var op in Program.Walk(function.Body))
        {
            CompilationBudget.Checkpoint();
            // Object.hasOwn must test the same saved receiver and key. Even one
            // intervening operation could change what the map contains.
            if (previous is { Target: Target.Library { Name: "Object.hasOwn" }, Result: { } test,
                    Parts: [var target, var key] } &&
                op is { Kind: OpKind.If, Operands: [var flag], Regions: [{ Role: "then", Body:
                    [{ Kind: OpKind.ReadAt, Operands: [var receiver, var index] } read, ..] }, ..] } &&
                flag == test && receiver == target.Value && index == key.Value)
                guardedReads.Add(read);
            previous = op;
            if (op is { Kind: OpKind.Global, Name: "arguments" }) usesArguments = true;
            if (op.Kind == OpKind.ForEach) IndexKeyLoop(op);
            if (op is { Kind: OpKind.If, Result.Type: { } join } && join.Only(Kinds.Primitive) && join.May(Kinds.Undefined))
                foreach (var region in op.Regions)
                    if (region.Body is [.., { Kind: OpKind.Give } give]) (optionalJoins ??= [])[give] = join;
            if (op.Target is Target.One or Target.OneOf) IndexCall(op);
            if (op.Space is { } space)
                foreach (var export in space.Exports) Expose(export.Value);
            foreach (var region in op.Regions) Expose(region.Test);
            next = Math.Max(next, Math.Max(op.Item?.Id ?? 0, op.Result?.Id ?? 0));
            if (op.Result != null) definitions[op.Result] = op;
            if (op.Kind == OpKind.Declare && op.Variable != null) declarations[op.Variable] = op;
            if (op is { Kind: OpKind.Store, Variable.Kind: VariableKind.Const })
                definitions[new Operand.Named(op.Variable)] = op;
            foreach (var input in op.Uses.Concat(op.Regions.Select(r => r.Test).OfType<Operand>()))
            {
                if (input is not (Operand.Named or Operand.Temp or Operand.Code)) continue;
                if (input is Operand.Code || input is Operand.Named name && name.Variable.Owner != function) Expose(input);
                if (!uses.TryGetValue(input, out var readers)) uses.Add(input, readers = []);
                readers.Add(op);
            }
            if (DataAlias(op))
            {
                candidates.Add(op.Operands[0]);
                if (op.Operands[0].TypeOf.IsOpen || TypedAlias(op)) recordUses.Add(op);
            }
            if (op is { Kind: OpKind.Object, Relies: Relies.AllShown, Detail: null, IsOpen: false } &&
                Bans.Refusals(op, level).Any(b => b.Name == "copying what the type does not show"))
            {
                recordUses.Add(op);
                if (Copy(op)) candidates.Add(op.Parts.First(p => p.Kind == PartKind.Spread).Value);
            }
            if (op.Kind == OpKind.Rest && RestCopy(op) && Bans.Refusals(op, level).Any())
            {
                candidates.Add(op.Operands[0]);
                recordUses.Add(op);
            }
            if (op.Kind == OpKind.Call && FreshDataCopy(op))
                recordUses.Add(op);
            if (op.Kind == OpKind.Call && DataEnumeration(op) && op.Relies.HasFlag(Relies.AllShown) &&
                Bans.Refusals(op, level).Any(b => b.Name == "copying what the type does not show"))
            {
                candidates.Add(op.Parts[0].Value);
                recordUses.Add(op);
            }
            if (level < 4 && CopyView(op)) IndexCopiedUse(op);
            if (op.Kind == OpKind.Delete && Bans.Refusals(op, level).Any(b => b.Name == "`delete`"))
            {
                candidates.Add(op.Operands[0]);
                if (level < 4) IndexCopiedUse(op);
            }
            if (op.Detail == "added field" && Assign(op) && Bans.Refusals(op, level).Any(b => b.Name == "adding an undeclared field"))
                candidates.Add(op.Parts[0].Value);
        }
    }

    private void Build(bool debug)
    {
        var hasElements = false;
        if (function.Kind == FunctionKind.Module) ClassFactories();
        foreach (var op in Program.Walk(function.Body))
        {
            CompilationBudget.Checkpoint();
            // spec: CMP-HIL-006(40). Without a debugger this statement
            // has no effect. Retain the stop site on a debug build.
            if (op.Kind == OpKind.Debugger && !debug && Bans.Refusals(op, level).Any())
                changes.TryAdd(op, []);
            if (!changes.ContainsKey(op)) TryValue(op);
            if (!changes.ContainsKey(op)) TryUse(op);
            if (!changes.ContainsKey(op)) TryCheck(op);
            if (!changes.ContainsKey(op)) TryResult(op);
            if (op.Kind is OpKind.ReadAt or OpKind.Claim && !changes.ContainsKey(op))
                (observationCandidates ??= []).Add(op);
            if (op.Kind == OpKind.Element) hasElements = true;
        }
        PropertyMaps();
        RecordInputs();
        foreach (var op in looseComparisons)
            if (!changes.ContainsKey(op)) LooseComparison(op, Initial(op.Operands[0]), Initial(op.Operands[1]));
        KeyLoops();
        if (hasElements) ClassicElements();
        ObservedValues();
    }

    private Op? Alternative(Op op)
    {
        if (op.IsOpen || op.Held != null || op.Detail != null ||
            op is not ({ Kind: OpKind.WriteAt } or { Kind: OpKind.Call, Target: Target.Library }) ||
            Bans.Refusals(op, level).ToArray() is not [var refusal]) return null;
        return refusal.Name switch
        {
            "String.prototype.substr" or "the Annex B library" => StringCall(op),
            "index outside an array" when op.Kind == OpKind.WriteAt => GuardWrite(op),
            _ => null,
        };
    }

    internal static bool StrictEquality(Kinds left, Kinds right) =>
        left == right && left is Kinds.Number or Kinds.String or Kinds.Boolean or Kinds.BigInt;

    // A held method can be read before an argument runs. Changing just
    // the call would still invoke that method. Only direct built-ins qualify.
    private static Op? StringCall(Op op)
    {
        if (op is not { Kind: OpKind.Call, Target: Target.Library method, Operands: [var receiver], Relies: Relies.DeclaredMember } ||
            !receiver.TypeOf.Only(Kinds.String)) return null;
        var parts = op.Parts;
        string name;
        switch (method.Name)
        {
            case "String.trimLeft" when parts.Count == 0: name = "trimStart"; break;
            case "String.trimRight" when parts.Count == 0: name = "trimEnd"; break;
            case "String.substr" when parts is [] or [{ Kind: PartKind.Item, Value.TypeOf.Kinds: Kinds.Number }]:
                name = "slice";
                break;
            case "String.substr" when parts is [{ Kind: PartKind.Item } start, { Kind: PartKind.Item } length] &&
                Natural(start.Value, out var first) && Natural(length.Value, out var count):
                // Both positions are exact integers. Negative positions count
                // from the end and fractional arguments truncate separately.
                name = "slice";
                var end = ((long)first + count).ToString(CultureInfo.InvariantCulture);
                parts = [start, new(PartKind.Item, null, new Operand.Constant(end, Kinds.Number))];
                break;
            default: return null;
        }
        return new(OpKind.Call)
        {
            Name = name, Target = new Target.Library("String." + name), Operands = op.Operands, Parts = parts,
            Result = op.Result, Relies = op.Relies, At = op.At with { Origin = null },
        };
    }

    // spec: CMP-HIL-005(6), CMP-HIL-006(21). A typed array never grows.
    // JavaScript evaluates the right side even on a miss. Only the store
    // moves under the tests, and the intrinsic still checks the index.
    private Op? GuardWrite(Op op)
    {
        if (op.Operands is not [var view, var index, var value] || !index.TypeOf.Only(Kinds.Number) ||
            (op.Relies & ~(Relies.InRange | Relies.PlainMember)) != 0 ||
            ShapeArms(view.TypeOf) is not [HilShapes.Builtin type] ||
            !Enum.TryParse<ByteViewKind>(type.Name, out var kind) || !kind.IsTypedArray() ||
            !value.TypeOf.Only(kind.IsBigInt() ? Kinds.BigInt : Kinds.Number)) return null;

        var length = Temp(Number);
        var whole = Temp(TypeRef.Boolean);
        var lower = Temp(TypeRef.Boolean);
        var upper = Temp(TypeRef.Boolean);
        var write = new Op(OpKind.WriteAt)
        {
            Operands = op.Operands, Relies = op.Relies & ~Relies.InRange, At = op.At,
        };
        List<Op> body =
        [
            new(OpKind.Read) { Name = "length", Operands = [view], Result = length, Relies = Relies.PlainMember, At = op.At },
            new(OpKind.Call) { Name = "isInteger", Target = new Target.Library("Number.isInteger"),
                Operands = [new Operand.Outside("Number")], Parts = [new(PartKind.Item, null, index)],
                Result = whole, Relies = Relies.FixedGlobal, At = op.At },
            new(OpKind.Binary) { Name = ">=", Detail = "number", Operands = [index, new Operand.Constant("0", Kinds.Number)], Result = lower, At = op.At },
            new(OpKind.Binary) { Name = "<", Detail = "number", Operands = [index, length], Result = upper, At = op.At },
            If(whole, If(lower, If(upper, write))),
        ];
        return new(OpKind.Scope) { Regions = [new("body", body)], At = op.At };

        Op If(Operand test, Op yes) => new(OpKind.If) { Operands = [test], Regions = [new("then", [yes])], At = op.At };
    }
}
