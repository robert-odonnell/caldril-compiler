using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-FUNCTION-009(26). Only rest implementations publish
    // this entry. A fixed method can also have the ordinary receiver entry.
    private int? restEntry;
    private IrType? ordinaryEntry;
    private IrType OrdinaryEntry() => ordinaryEntry ??= DispatchView("<>ordinaryParameters", 0, false);

    private IrType RestEntry(int signature)
    {
        heldRest.Add(signature);
        if (restEntry is { } known) return IrType.ShapeOf(known);
        restEntry = views.Count;
        views.Add(new("<>rest", [IrShapeMember.Method("<>rest", [Any, Any], Any)]));
        return IrType.ShapeOf(restEntry.Value);
    }

    // spec: TS-OBJECT-010(5), TS-SYNTAX-005(11). A function keeps
    // its own name and length through assignments and method reads.
    // Install only the properties asked for, after creating witnesses
    // that can introduce more detached methods.
    private void FunctionProperties()
    {
        // A fixed tuple observes the count
        // of supplied arguments even when every slot accepts absence.
        if (ordinaryEntry is { } ordinary)
        {
            foreach (var (code, env) in environments) Mark(code, env.Index);
            foreach (var (code, (slot, _)) in detached)
                if (!environments.ContainsKey(code) && initial.First(t => t.Field == slot).Value is IrExpression.Closure closure)
                    Mark(code, closure.Environment);

            void Mark(Function code, int env)
            {
                if (code.Parameters.All(p => !p.IsRest))
                    InstallEntry(env, ordinary.Index, new("<>ordinaryParameters", IrFunctionKind.Method, env, 0,
                        [new IrLocal(0, "this", IrType.Of(env))], IrType.Boolean, [Return(True)]));
            }
        }

        // spec: TS-FUNCTION-007(29). Use the same entry as methods
        // for a saved rest closure. A fixed array parameter never opts in.
        if (heldRest.Count != 0)
            foreach (var (function, env) in environments)
            {
                var signature = env.Signature.Index;
                if (!FixedEntry(function, signature) && (!rest.Contains(signature) ||
                    !heldRest.Any(id => signatures[id].Parameters.SequenceEqual(signatures[signature].Parameters)))) continue;
                var view = ReceiverCall().Index;
                if (!NeedsReceiver(function))
                {
                    var code = new FunctionLowering(this, function);
                    var entry = code.MemberEntry(env, IndexOf(function), passReceiver: false);
                    InstallEntry(env.Index, view, entry);
                }
                if (rest.Contains(signature) && restEntry is { } proof)
                {
                    var layout = classes[env.Index];
                    var invoke = layout.Conformances.Single(c => c.Shape == view);
                    classes[env.Index] = layout with
                    {
                        Conformances = layout.Conformances.Add(new(proof, invoke.Slots) { Views = [proof] }),
                    };
                }
            }

        // spec: TS-FUNCTION-009(26). The class table and detached
        // reads share the same rest declaration. Its receiver entry
        // already unpacks the supplied arguments.
        if (restEntry is { } restView && receiverCall is { } receiver)
            foreach (var (_, (slot, signature)) in detached)
            {
                if (!rest.Contains(signature.Index) ||
                    initial.First(t => t.Field == slot).Value is not IrExpression.Closure closure) continue;
                var layout = classes[closure.Environment];
                if (layout.Conformances.FirstOrDefault(c => c.Shape == receiver) is not { } entry) continue;
                classes[closure.Environment] = layout with
                {
                    Conformances = layout.Conformances.Add(new(restView, entry.Slots) { Views = [restView] }),
                };
            }

        foreach (var (request, view) in classEntries)
        {
            if (request is not { Action: ClassAction.Get, Name: "name" or "length" }) continue;
            foreach (var (code, env) in environments) Add(env.Index, code.Called, code.Length);
            var bySlot = detached.ToDictionary(pair => pair.Value.Slot, pair => pair.Key);
            var libraryNames = globalConversions.ToDictionary(pair => pair.Value, pair => pair.Key);
            foreach (var field in initial)
            {
                if (field.Value is not IrExpression.Closure closure) continue;
                if (bySlot.TryGetValue(field.Field, out var code))
                    Add(closure.Environment, code.Called, code.Length);
                else if (libraryNames.TryGetValue(field.Field, out var name))
                    Add(closure.Environment, name[(name.LastIndexOf('.') + 1)..], LibraryLength(name, closure.FunctionType));
            }

            void Add(int env, string? name, int length)
            {
                IrExpression? value = request.Name == "length" ? Num(length) : name == null ? null : Text(name);
                if (value is null) return;
                InstallEntry(env, view, new(views[view].DebugName, IrFunctionKind.Method, env, 0,
                    [new(0, "this", IrType.Of(env))], Any, [Return(new IrExpression.Inject(value, Any))]));
            }
        }
    }

    // A rest array occupies one slot. The public length of the
    // function is independent of how those arguments are packed.
    private int LibraryLength(string name, int signature) => name switch
    {
        "Math.min" or "Math.max" or "Math.hypot" or "AggregateError" => 2,
        "SuppressedError" => 3,
        _ when name.StartsWith("console.", StringComparison.Ordinal) => 0,
        _ => prototypeLengths.GetValueOrDefault(name, signatures[signature].Parameters.Length),
    };
}
