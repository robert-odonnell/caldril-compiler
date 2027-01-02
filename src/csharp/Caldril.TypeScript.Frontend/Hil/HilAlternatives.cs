using System.Globalization;
using Caldril.Core;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-006(21). Pick the binding before any load, store, closure
    // or debug scope takes its identity. Reuse the source repair's scope and
    // initialization proof. A captured loop binding would be fresh each turn.
    private bool CanDeclareLet(Symbol symbol, Node declaration, TypeRef storage, int level)
    {
        if (declaration is not { Kind: Kind.VariableDeclaration, NameSlot.Kind: Kind.Identifier,
                Parent: { Kind: Kind.VariableDeclarationList, DeclarationsList: [_] } list } ||
            Declarations(symbol).Count != 1 || captured.Contains(symbol) || outer.ContainsKey(symbol) ||
            usedBindings.Contains(symbol) || // A separate export can expose the binding during an import cycle.
            declaration.InitializerSlot == null && list.Parent?.Kind != Kind.ForOfStatement ||
            list.Parent?.Parent?.Kind == Kind.ModuleBlock) return false;
        var candidate = new Op(OpKind.Declare)
        {
            Variable = new(symbol.Name, VariableKind.Var, storage, FunctionAround(declaration)), At = At(declaration),
        };
        return Bans.Refusals(candidate, level).Any(ban => ban.Name == "`var`, labels and `debugger`") &&
            Project!.VariableFixes(list, checker) is [{ PreservesMeaning: true }];
    }
}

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
    internal static void Rewrite(Program own, int level, string? mainFile, Checking.Checker checker, HilRecording? recording, bool debug)
    {
        Dictionary<Op, Op[]>? replacements = recording == null ? null : [];
        var exposed = Exposed(own);
        Dictionary<Function, HilAlternatives> plans = [];
        foreach (var function in own.Functions)
        {
            var plan = new HilAlternatives(own, function, exposed, level, mainFile, checker, plans);
            plans.Add(function, plan);
            plan.Index();
        }
        foreach (var (function, plan) in plans)
            if (!function.HasDirectEval && !function.IsGenerator) plan.Build(debug);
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
        if (replacements is { Count: > 0 }) recording!.Replace(replacements);
        if (recording != null)
            foreach (var helper in plans.Values.SelectMany(plan => plan.helpers))
                foreach (var step in Program.Walk(helper.Body))
                    recording.Emitted.Add((helper, step));
    }

    private readonly HashSet<Op> guardedReads = [];

    private static HashSet<Variable> Exposed(Program own)
    {
        HashSet<Variable> result = [];
        foreach (var module in own.Modules)
        {
            foreach (var export in module.Exports) Keep(export.Value);
            foreach (var global in module.Globals) Keep(global.Value);
            foreach (var f in module.Functions)
            {
                result.UnionWith(f.Captures);
                foreach (var op in Program.Walk(f.Body))
                {
                    CompilationBudget.Checkpoint();
                    if (op.Space is { } space)
                        foreach (var export in space.Exports) Keep(export.Value);
                    foreach (var region in op.Regions) Keep(region.Test);
                    foreach (var name in op.Uses.OfType<Operand.Named>())
                        if (name.Variable.Owner != f) Keep(name);
                }
            }
        }
        return result;

        void Keep(Operand? value)
        {
            if (value is Operand.Named name) result.Add(name.Variable);
        }
    }

    private readonly List<Operand> candidates = [];

    private void Index()
    {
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
            next = Math.Max(next, Math.Max(op.Item?.Id ?? 0, op.Result?.Id ?? 0));
            if (op.Result != null) definitions[op.Result] = op;
            if (op.Kind == OpKind.Declare && op.Variable != null) declarations[op.Variable] = op;
            if (op is { Kind: OpKind.Store, Variable.Kind: VariableKind.Const })
                definitions[new Operand.Named(op.Variable)] = op;
            foreach (var input in op.Uses.Concat(op.Regions.Select(r => r.Test).OfType<Operand>()))
            {
                if (input is not (Operand.Named or Operand.Temp or Operand.Code)) continue;
                if (!uses.TryGetValue(input, out var readers)) uses.Add(input, readers = []);
                readers.Add(op);
            }
            if (DataAlias(op)) candidates.Add(op.Operands[0]);
            if (Copy(op)) candidates.Add(op.Parts[0].Value);
            if (op.Kind == OpKind.Delete && Bans.Refusals(op, level).Any(b => b.Name == "`delete`"))
                candidates.Add(op.Operands[0]);
            if (op.Detail == "added field" && Assign(op) && Bans.Refusals(op, level).Any(b => b.Name == "adding an undeclared field"))
                candidates.Add(op.Parts[0].Value);
        }
    }

    private void Build(bool debug)
    {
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
        }
        PropertyMaps();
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
            view.TypeOf.Shape?.Value.Arms.ToArray() is not [HilShapes.Builtin type] ||
            !Enum.TryParse<ByteViewKind>(type.Name, out var kind) || !kind.IsTypedArray() ||
            !value.TypeOf.Only(kind.IsBigInt() ? Kinds.BigInt : Kinds.Number) ||
            (op.Relies & ~(Relies.InRange | Relies.PlainMember)) != 0) return null;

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
