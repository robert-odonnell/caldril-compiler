using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<View, int> tests = [];
    private readonly Queue<(View View, int Shape)> pendingTests = [];

    // spec: VM-EXEC-015(1). Each test has one boolean slot. The receiver's
    // table selects the layout. Only the fields can say whether the current
    // values meet literal constraints, especially after an aliased write.
    private int Test(View view)
    {
        if (tests.TryGetValue(view, out var known)) return known;
        if (view.Ordered.Length == 0 || view.Tail.Kind == TailKind.Dictionary ||
            view.Ordered.Any(m => m.Key.Kind != KeyKind.Text || m.Kind is not (MemberKind.Data or MemberKind.Method)))
            throw new NotYetException("a test of a structural type");
        var id = views.Count;
        var name = "<>matches" + id;
        views.Add(new(name, [IrShapeMember.Method(name, [], IrType.Boolean)]));
        pendingTests.Enqueue((view, id));
        return tests[view] = id;
    }

    // Compiling a method can add layouts after the first round, so each
    // test asks every layout it has not seen. One left out would match nothing.
    private readonly List<(View View, int Shape)> completedTests = [];
    private readonly HashSet<(int Shape, int Class)> tested = [];
    private (int Tests, int Classes) testedCounts;
    private bool HasUntested => pendingTests.Count != 0 ||
        completedTests.Count != 0 && testedCounts != (completedTests.Count, literals.Count + indices.Count);

    private void CompleteTests()
    {
        while (HasUntested)
        {
            while (pendingTests.TryDequeue(out var test))
            {
                CompleteTableTest(test.View, test.Shape);
                completedTests.Add(test);
            }
            testedCounts = (completedTests.Count, literals.Count + indices.Count);
            var layouts = Ordered(literals.Concat(indices.Values));
            foreach (var (view, id) in completedTests)
                foreach (var index in layouts)
                {
                    if (!tested.Add((id, index))) continue;
                    var code = new FunctionLowering(this, program.Modules[0].Start);
                    if (code.TestFields(view, id, index) is not { } check) continue;
                    InstallEntry(index, id, check);
                }
        }
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression.Let MatchesView(IrExpression value, View view)
        {
            var id = owner.Test(view);
            var shape = IrType.ShapeOf(id);
            var obj = Local("tested", Any);
            var test = new IrExpression.HasType(Get(obj), shape);
            var call = new IrExpression.ShapeCall(new IrExpression.Narrow(Get(obj), shape),
                owner.views[id].DebugName, [], IrType.Boolean);
            return new IrExpression.Let(obj, Fit(value, Any), Cond(test, call, False));
        }

        // spec: CMP-HIL-011(5)
        internal IrFunction? TestFields(View view, int id, int index)
        {
            var fields = owner.classes[index].Fields;
            var instance = Get(Local("this", IrType.Of(index)));
            IrExpression valid = True;
            foreach (var member in view.Ordered)
            {
                var name = member.Key.Name;
                var slot = Array.FindIndex(fields.ToArray(), f => f.Name == name);
                if (member.Kind == MemberKind.Method)
                {
                    var wanted = owner.TypeOf(member.Type);
                    var method = owner.slots.GetValueOrDefault(index)?.Find(m =>
                        m.Kind == FunctionKind.Method && m.Member == name);
                    if (slot < 0 && method is null)
                    {
                        if (member.Optional) continue;
                        return null;
                    }
                    var held = slot >= 0 ? fields[slot].Type : owner.FunctionType(method!);
                    // spec: TS-CLASS-011(9), CMP-HIL-011(5). A void
                    // method contributes undefined to a result union.
                    // Keep the parameter and rest checks for the call.
                    if (held.Kind == IrTypeKind.Function && wanted.Kind == IrTypeKind.Function &&
                        owner.signatures[held.Index].Result == IrType.Void &&
                        member.Type.Arms.ToArray() is [Hil.HilShapes.Callable signature] &&
                        signature.Result.Arms.Contains(Ty.Undefined))
                        wanted = owner.Signature(owner.signatures[wanted.Index].Parameters, IrType.Void, signature.Rest);
                    if (!CallableAs(held, wanted)) return null;
                    continue;
                }
                if (slot < 0 && owner.openCopies.Contains(index))
                {
                    // spec: CMP-HIL-011(5). A key outside the layout
                    // participates in a structural test just like a slot.
                    var table = owner.library.MapOf(IrType.String, Any);
                    var map = new IrExpression.Narrow(RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(instance, IrType.Object)), table.Type);
                    var value = owner.library.MapGet(table, map, Text(name), Presence.OrAbsent);
                    var test = Cond(owner.library.CollectionHas(table, map, Text(name)), Holds(value, member.Type), member.Optional ? True : False);
                    valid = Cond(valid, test, False);
                    continue;
                }
                if (slot < 0)
                {
                    if (owner.slots.TryGetValue(index, out var methods) && methods.Any(m => m.Member == name))
                        throw new NotYetException("a structural check of a method or accessor");
                    if (member.Optional) continue;
                    return null;
                }
                var field = fields[slot];
                var item = Fit(new IrExpression.GetField(instance, slot, field.Type), Any);
                var present = Holds(item, member.Type);
                if (field.AssignedFlag is { } flag)
                    present = Cond(new IrExpression.GetField(instance, flag, IrType.Boolean), present, member.Optional ? True : False);
                valid = Cond(valid, present, False);
            }
            return new(owner.views[id].DebugName, IrFunctionKind.Method, index, 0, [.. locals], IrType.Boolean, [Return(valid)]);
        }
    }
}
