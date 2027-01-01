using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Variable, string> libraryAliases = [];
    private readonly Dictionary<(Function, Operand.Temp), string> libraryReads = [];

    // spec: TS-CLASSVALUE-005(3), CMP-HIL-022(1). Follow immutable
    // names to their definitions, including reads during destructuring.
    private void FindLibraryAliases()
    {
        Dictionary<Variable, (Function, Operand)> stores = [];
        Dictionary<Variable, List<(Function, Operand)>> writes = [];
        foreach (var (f, op) in AllOps)
        {
            if (op is { Kind: OpKind.Global, Name: { } property })
            {
                var name = GlobalName(property);
                if (IsError(name) || name is "JSON" or "JSON.stringify" or "JSON.parse" or "Date" or "Date.UTC" or "Number" or "String" or "Boolean" or
                    "console" or "console.log" or "console.warn" or "console.info" or "console.error" or "console.debug")
                    libraryReads[(f, op.Result!)] = name;
            }
            if (op is { Kind: OpKind.Read, Name: "stringify" or "parse", Operands: [var receiver] } &&
                LibraryAlias(f, receiver) == "JSON") libraryReads[(f, op.Result!)] = "JSON." + op.Name;
            if (op is { Kind: OpKind.Read, Name: "log" or "info" or "warn" or "error" or "debug", Operands: [var obj] } &&
                LibraryAlias(f, obj) == "console") libraryReads[(f, op.Result!)] = "console." + op.Name;
            if (op is not { Kind: OpKind.Store, Variable: { } binding }) continue;
            if (binding.Kind == VariableKind.Const) stores[binding] = (f, op.Operands[0]);
            if (binding.Kind == VariableKind.Let)
            {
                if (!writes.TryGetValue(binding, out var values)) writes[binding] = values = [];
                values.Add((f, op.Operands[0]));
            }
        }
        foreach (var (binding, (f, value)) in stores)
        {
            var (within, source) = (f, value);
            HashSet<Variable> seen = [];
            while (source is Operand.Named alias && seen.Add(alias.Variable) && stores.TryGetValue(alias.Variable, out var next))
                (within, source) = next;
            if (source is Operand.Temp temp && libraryReads.TryGetValue((within, temp), out var name))
                libraryAliases[binding] = name;
        }
        // Different error constructors share a call convention. Dispatch
        // on the held value, even if an argument changes the binding.
        HashSet<Variable> constructors = [];
        foreach (var (binding, values) in writes)
            if (values.All(v => IsError(LibraryAlias(v.Item1, v.Item2)))) constructors.Add(binding);
        foreach (var (f, op) in AllOps)
        {
            if (op is { Kind: OpKind.Load, Variable: { } loaded } && constructors.Contains(loaded))
                errorReads.Add((f, op.Result!));
            if (op is { Kind: OpKind.Load, Variable: { } binding } && libraryAliases.TryGetValue(binding, out var held))
                libraryReads[(f, op.Result!)] = held;
            if (op is { Kind: OpKind.Class, Class.Base: { } source } && LibraryAlias(f, source) is { } name && IsError(name))
                errorBases[op.Class] = name;
        }
    }

    private readonly HashSet<(Function, Operand.Temp)> errorReads = [];

    private string? LibraryAlias(Function f, Operand source) => source switch
    {
        Operand.Named binding => libraryAliases.GetValueOrDefault(binding.Variable),
        Operand.Temp temp => libraryReads.GetValueOrDefault((f, temp)),
        _ => null,
    };

    // spec: CMP-HIL-010(4). Keep the implementation signature of an
    // overloaded function. Its declaration describes several calls.
    private IrType? AliasStorage(Variable binding) => libraryAliases.GetValueOrDefault(binding) switch
    {
        "JSON.stringify" => Signature([Any, Any, Any], IrType.String.OrNull()),
        "JSON.parse" => Signature([Any, Any], Any),
        "Date" => Signature([], IrType.String),
        "Date.UTC" => Signature([IrType.ArrayOf(Any)], IrType.Number, true),
        _ => null,
    };

    private sealed partial class FunctionLowering
    {
        // spec: TS-VALUE-014(1), TS-JSON-001(46). Read the binding
        // before using the call site and the original argument list.
        private bool CallLibraryAlias(Op op)
        {
            if (op.Target is not Target.Value { Held: var held }) return false;
            var name = owner.LibraryAlias(function, held);
            if (IsError(name) || held is Operand.Temp temp && owner.errorReads.Contains((function, temp)))
            {
                Gives(op, ConstructFrom(op, held));
                return true;
            }
            if (name is not ("JSON.stringify" or "JSON.parse") || op.Parts.Any(p => p.Kind == PartKind.Spread)) return false;
            body.Add(Do(Value(held)));
            var result = Json(name, Arguments(op));
            Gives(op, result, keepStorage: name == "JSON.stringify" && Observed(op));
            return true;
        }
    }
}
