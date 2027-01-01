using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.Tools.Hil;

internal static partial class Visualization
{
    internal static string? RuntimePath()
    {
        var file = Caldril.TypeScript.Runtime.RuntimeModule.FileName;
        var installed = Path.Combine(AppContext.BaseDirectory, "std", file);
        if (File.Exists(installed)) return installed;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "bin", "std", file);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    // Why there is no storage to show, or null.
    private static string? Lower(Caldril.Hil.Program program, HilRecording recording, string? runtime, string entry)
    {
        runtime ??= RuntimePath();
        if (!File.Exists(runtime)) return "Supply Caldril.TypeScript.Runtime.rhil with --runtime to see storage.";
        if (!program.Modules.Any(m => m.File == entry)) return $"Unknown entry module {entry}. Select one with --entry.";
        try
        {
            var lowered = ProgramLowering.Lower(program, entry, TypeScriptLibrary.Load(runtime), recording.Lowering());
            return lowered.Program != null ? null : "Lowering declined: " + string.Join(", ", lowered.NotYet.Keys.Take(5));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or Pause)
        {
            return e.Message;
        }
    }

    private static object Analyze(List<(Function Function, Op Op)> emitted, HilRecording recording, string entry, string? status)
    {
        var storage = recording.Storage ?? new([]);
        var reader = storage.Accepted is { } accepted ? new CheckReader(accepted) : null;
        var graph = new Graph(storage.Accepted);
        var rows = emitted.Select(_ => new Row()).ToArray();
        var producer = new Dictionary<(Function, int), int>();
        var consumers = new Dictionary<Operand, List<int>>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < emitted.Count; i++)
        {
            var (function, op) = emitted[i];
            var row = rows[i];
            if (op.Result is { } result)
            {
                producer[(function, result.Id)] = i;
                Add(result.ToString(), result.Type);
            }
            if (op.Variable is { } variable) Add(variable.Name, variable.Type);
            foreach (var input in op.Uses)
            {
                if (input is Operand.Temp) continue;
                if (!consumers.TryGetValue(input, out var list)) consumers[input] = list = [];
                list.Add(i);
                if (input is Operand.Named named) Add(named.Variable.Name, named.Variable.Type);
            }
            foreach (var fact in Enum.GetValues<Relies>())
                if (fact != Relies.None && op.Relies.HasFlag(fact)) row.Relies.Add(Printer.Word(fact));
            if (reader != null) row.Runtime.AddRange(reader.Of(op));
            if (storage.Accepted?.Values.TryGetValue(op, out var slots) == true)
                foreach (var slot in slots)
                    row.Slots.Add(new(slot.Name, slot.Location, slot.Index, graph.Layout(slot.Type)));

            void Add(string name, TypeRef type)
            {
                var value = new Value(name, type.Text, graph.Shape(type));
                if (!row.Values.Contains(value)) row.Values.Add(value);
            }
        }

        foreach (var site in recording.Sites)
        {
            int index = site.Value is Operand.Temp temp ? producer.GetValueOrDefault((site.Function, temp.Id), -1)
                : consumers.TryGetValue(site.Value, out var uses)
                    ? uses.FirstOrDefault(i => i >= site.Next && emitted[i].Function == site.Function, -1) : -1;
            if (index < 0) continue;
            foreach (var check in site.Checks)
            {
                var answer = check.Answer;
                rows[index].Checks.Add(new(site.At, graph.Type(check.Source), graph.Type(check.Target),
                    check.Ownership.ToString(), answer.Status.ToString(), answer.Rule,
                    answer.Test?.Kind.ToString(), answer.Error?.Path, answer.Error?.Message));
            }
        }
        // Reuse the selected rows. A declined attempt can still explain a
        // retry, but its partial values never appear in the Storage view.
        var history = storage.Passes.Count < 2 ? [] : storage.Passes.Select(pass =>
        {
            var other = new Graph(pass, graph.Nodes);
            var prior = pass == storage.Accepted ? null : emitted.Select(pair =>
                pass.Values.TryGetValue(pair.Op, out var slots)
                    ? slots.Select(s => new Slot(s.Name, s.Location, s.Index, other.Layout(s.Type))).ToArray()
                    : Array.Empty<Slot>()).ToArray();
            return new
            {
                pass.Complete, pass.Changes, prior,
                conflicts = emitted.Select((pair, i) => pass.Conflicts.Contains(pair.Op) ? i : -1)
                    .Where(i => i >= 0).ToArray(),
            };
        }).ToArray();
        return new { rows, graph.Nodes, entry, status, history, passes = storage.Passes.Count,
            selected = storage.Accepted == null ? 0 : storage.Passes.IndexOf(storage.Accepted) + 1 };
    }

    private sealed record Value(string Name, string Text, int? Node);
    private sealed record Slot(string Name, string Location, int? Index, int Node);
    private sealed record Check(Place At, int Source, int Target, string Ownership, string Status,
        string Rule, string? Test, string? Path, string? Message);
    private sealed class Row
    {
        public List<Value> Values { get; } = [];
        public List<Slot> Slots { get; } = [];
        public List<Check> Checks { get; } = [];
        public List<RuntimeCheck> Runtime { get; } = [];
        public List<string> Relies { get; } = [];
    }

    private sealed record Edge(string Label, int To);
    private sealed record Node(string Label, string Kind, List<Edge> Edges);
    private sealed class Graph(StorageRecording.Pass? pass, List<Node>? shared = null)
    {
        public List<Node> Nodes { get; } = shared ?? [new("Expansion limit", "", [])];
        private readonly Dictionary<Ty, int> types = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<IrType, int> layouts = [];

        // Opening an otherwise unused type can reach a shape budget even
        // after lowering succeeded. Keep the rest of the trace accessible.
        public int? Shape(TypeRef type)
        {
            try { return type.Shape?.Value is { } shape ? Type(shape) : null; }
            catch (Pause) { return 0; }
        }

        public int Type(Ty type, int depth = 0)
        {
            try { return Describe(type, depth); }
            catch (Pause) { return 0; }
            catch (Exception e) when (type is Reference && e is InvalidOperationException or ArgumentException)
            {
                int index = types[type] = Nodes.Count;
                Nodes.Add(new(((Reference)type).Target.Name, "Unresolved", []));
                return index;
            }
        }

        private int Describe(Ty type, int depth)
        {
            if (types.TryGetValue(type, out var known)) return known;
            if (depth >= 16 || Nodes.Count >= 50000) return 0;
            // HIL wraps even simple records and lists in references. Open one
            // layer at a time, with the same depth bound for growing generics.
            if (type is Reference { Arguments.IsEmpty: true } named)
                return types[type] = Type(named.Unfold(), depth + 1);
            var index = types[type] = Nodes.Count;
            List<Edge> edges = [];
            Nodes.Add(new(type switch
            {
                Atom a => a.ToString(),
                View v => v.ClassName ?? "Record",
                Sequence s => s.Frozen ? "Frozen list" : s.Readonly ? "Readonly list" : "List",
                Reference r => r.Target.Name,
                Caldril.Shapes.Variable t => t.Name,
                HilShapes.Builtin b => b.Name,
                _ => type.GetType().Name,
            }, type is View view ? view.Tail.Kind.ToString() : type.GetType().Name, edges));
            void Add(string label, Ty child) => edges.Add(new(label, Type(child, depth + 1)));
            void Many(string label, IEnumerable<Ty> items)
            {
                int i = 0;
                foreach (var item in items) Add($"{label} {++i}", item);
            }

            switch (type)
            {
                case Union u: Many("Arm", u.Options); break;
                case Sequence s: Add("Item", s.Item); break;
                case View v:
                    foreach (var m in v.Ordered)
                        Add((m.Readonly ? "readonly " : "") + m.Key + (m.Optional ? "?" : ""), m.Type);
                    if (v.Tail.Value is { } tail) Add(v.Tail.Kind.ToString(), tail);
                    break;
                case Reference r:
                    Many("Argument", r.Arguments);
                    Add("Definition", r.Unfold());
                    break;
                case HilShapes.Builtin b: Many("Argument", b.Arguments); break;
                case HilShapes.Callable f:
                    Many("Parameter", f.Parameters);
                    Add("Returns", f.Result);
                    break;
                case HilShapes.Predicate p: Add("Target", p.Target); break;
            }
            return index;
        }

        public int Layout(IrType type, int depth = 0)
        {
            if (layouts.TryGetValue(type, out var known)) return known;
            if (depth >= 16 || Nodes.Count >= 100000) return 0;
            var index = layouts[type] = Nodes.Count;
            List<Edge> edges = [];
            var program = pass!;
            // A failed attempt can leave a reserved descriptor unfilled.
            if (type.Kind switch
                {
                    IrTypeKind.Class => program.Classes.ElementAtOrDefault(type.Index) == null,
                    IrTypeKind.Shape => program.Shapes.ElementAtOrDefault(type.Index) == null,
                    IrTypeKind.Constructed => program.ConstructedTypes.ElementAtOrDefault(type.Index) is not { } app ||
                        program.Classes.ElementAtOrDefault(app.Class) == null,
                    IrTypeKind.Function => program.FunctionTypes.ElementAtOrDefault(type.Index) == null,
                    _ => false,
                })
            {
                Nodes.Add(new("Incomplete layout", type.Kind.ToString(), []));
                return index;
            }
            string label = type.Kind switch
            {
                IrTypeKind.Class => program.Classes[type.Index].Name,
                IrTypeKind.Constructed => program.Classes[program.ConstructedTypes[type.Index].Class].Name,
                IrTypeKind.Shape => program.Shapes[type.Index].DebugName,
                IrTypeKind.Object => "Union carrier",
                IrTypeKind.Array when type.IsByteArray => "Packed bytes",
                IrTypeKind.Array when type.IsContractArray => "Contract array",
                IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter => $"Parameter {type.Index + 1}",
                _ => type.Kind.ToString(),
            };
            Nodes.Add(new(label + (type.IsNullable ? "?" : ""), type.Kind.ToString(), edges));
            void Add(string name, IrType child) => edges.Add(new(name, Layout(child, depth + 1)));
            switch (type.Kind)
            {
                case IrTypeKind.Class:
                    int i = 0;
                    foreach (var field in program.Classes[type.Index].Fields)
                        Add($"#{i++} {field.Name}" + (field.AssignedFlag is int flag ? $" · flag #{flag}" : ""), field.Type);
                    break;
                case IrTypeKind.Constructed:
                    var constructed = program.ConstructedTypes[type.Index];
                    int j = 0;
                    foreach (var argument in constructed.Arguments) Add($"Argument {++j}", argument);
                    Add("Definition", IrType.Of(constructed.Class));
                    break;
                case IrTypeKind.Array: Add("Element", type.ElementType()); break;
                case IrTypeKind.Task: Add("Result", type.TaskResult()); break;
                case IrTypeKind.Function:
                    var function = program.FunctionTypes[type.Index];
                    int k = 0;
                    foreach (var parameter in function.Parameters) Add($"Parameter {++k}", parameter);
                    Add("Returns", function.Result);
                    break;
                case IrTypeKind.Shape:
                    foreach (var slot in program.Shapes[type.Index].Slots)
                    {
                        var name = $"#{slot.Index} {slot.Kind} {slot.Member}";
                        int n = 0;
                        foreach (var parameter in slot.Parameters) Add($"{name} · input {++n}", parameter);
                        if (slot.Result.Kind != IrTypeKind.Void) Add(name, slot.Result);
                    }
                    break;
            }
            return index;
        }
    }
}
