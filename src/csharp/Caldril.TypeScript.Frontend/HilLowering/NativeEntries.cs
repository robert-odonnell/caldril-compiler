using Caldril.Backend.Ir;
using Caldril.Hil;
using Ty = Caldril.Shapes.Ty;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private static HilShapes.Builtin? MappedHandle(Operand operand) =>
        operand.TypeOf.Shape?.Value.Arms.Where(t => t != Ty.Null && t != Ty.Undefined).ToArray() is
            [HilShapes.Builtin { Map: not null } map] ? map : null;

    private NativeOperation NativeMapMethod(NativeName map, string name) =>
        project!.NativeDeclaration(map)?.Members.GetValueOrDefault(name) ??
            throw new NotYetException($"a native map without '{name}'");

    private Table NativeTable(HilShapes.Builtin map)
    {
        var type = MapStorage(map.Arguments[0], map.Arguments[1], SharedEntry(map));
        return TableOf(type) ?? throw new NotYetException("a native map without a table");
    }

    private readonly Dictionary<(NativeName Id, IrType Table), int> nativeEntryCopies = [];

    private NativeOperation? EntryFactory(Op op)
    {
        if (project?.Link == null || op.Kind != OpKind.Object ||
            op.Result?.Type.Shape?.Value.Arms.ToArray() is not [HilShapes.Handle handle]) return null;
        var id = handle.Name ?? project.NativeName(handle.Owner!);
        return project.NativeDeclaration(id)?.Members.GetValueOrDefault("fromEntries") is { IsStatic: true } method ? method : null;
    }

    // Implicit calls in unselected functions are load obligations too.
    private void PrepareNativeEntries()
    {
        foreach (var (_, op) in AllOps)
        {
            if (EntryFactory(op) is { } factory) RegisterNative(factory);
            if (op is { Kind: OpKind.Read or OpKind.Write, Name: { } name, Detail: not "method", Operands: [var receiver, ..] } &&
                NativeArm(receiver) is { } arm && NativeProperty(arm, name, op.Kind == OpKind.Write) is
                    { Kind: not NativeMemberKind.Method } member)
                RegisterNative(member);
            if (op is { Kind: OpKind.Has, Operands: [Operand.Constant { Kinds: Kinds.String } key, var target] } &&
                NativeArm(target) is { } checkedArm && NativeProperty(checkedArm, key.Text, false) is
                    { Kind: NativeMemberKind.IndexRead } lookup)
                RegisterNative(lookup);

            if (op is { Target: Target.Library { Name: "Array.from" or "Map" or "Set" }, Parts: [{ Value: var input }, ..] } &&
                MappedHandle(input)?.Map is { } initial) Snapshot(initial);
            if (op.Kind == OpKind.Array)
                foreach (var item in op.Parts)
                    if (item.Kind == PartKind.Spread && MappedHandle(item.Value)?.Map is { } spread) Snapshot(spread);
            if (op.Operands is [var source] && (op.Kind == OpKind.Read && op.Name == "size" ||
                op.Kind == OpKind.Call && op.Name is "get" or "has" or "keys" or "values" or "entries" or "forEach" or "[Symbol.iterator]" ||
                op.Kind == OpKind.ForEach) && MappedHandle(source)?.Map is { } map)
            {
                if (op.Kind == OpKind.ForEach || op.Name is "entries" or "forEach" or "[Symbol.iterator]") Snapshot(map);
                else RegisterNative(NativeMapMethod(map, op.Name!));
            }
            if (op.Kind != OpKind.Call || op.Target is not Target.Package package ||
                !project!.NativeCalls.TryGetValue(package, out var call)) continue;
            foreach (var (part, parameter) in op.Parts.Zip(call.Parameters))
            {
                var expected = parameter.Value.Absent ? parameter.Value.Element : parameter.Value;
                if (expected.Kind == NativeKind.Map &&
                    part.Value.TypeOf.Shape?.Value.Arms.Any(t => t is HilShapes.Builtin { Name: "Map" }) == true)
                    RegisterNative(NativeMapMethod(expected.Id, "fromEntries"));
                if (part.Value.TypeOf.Shape?.Value.Arms.Any(t =>
                    t is Caldril.Shapes.View { Tail.Kind: Caldril.Shapes.TailKind.Dictionary }) == true &&
                    EntryConversion(expected) is { } conversion)
                    RegisterNative(conversion);
            }
        }

        void Snapshot(NativeName id)
        {
            RegisterNative(NativeMapMethod(id, "keys"));
            RegisterNative(NativeMapMethod(id, "get"));
        }
    }

    private NativeOperation? EntryConversion(NativeValue contract)
    {
        if (contract.Kind is not (NativeKind.Handle or NativeKind.Union)) return null;
        foreach (var arm in contract.Kind == NativeKind.Handle ? [contract] : contract.Parts)
            if (arm.Kind == NativeKind.Handle && project!.NativeDeclaration(arm.Id)?.Members
                .GetValueOrDefault("fromEntries") is { IsStatic: true } conversion)
                return conversion;
        return null;
    }

    private sealed partial class FunctionLowering
    {
        // A direct native argument is copied after evaluation of the other
        // arguments. Otherwise the handle is created at the literal itself.
        private IrExpression NativeLiteral(Op op, NativeOperation operation)
        {
            var table = DictionaryLiteral(op, owner.library.MapOf(IrType.String, Any));
            if (owner.StepsOf(function).Where(step => step.Uses.Contains(op.Result!)).ToArray() is
                    [{ Kind: OpKind.Call, Target: Target.Package target } call] &&
                owner.project!.NativeCalls.TryGetValue(target, out var method) &&
                call.Parts.Take(method.Rest ? method.Parameters.Length - 1 : method.Parameters.Length).Any(part => part.Value == op.Result))
                return table;
            return NativeFromEntries(operation, table);
        }

        // spec: TS-NATIVE-018(3). A ReadonlyMap can be a host handle or
        // an ordinary table. Keep the receiver itself for identity checks.
        private IrExpression MapHostRead(Op op, HilShapes.Builtin mapping)
        {
            var id = mapping.Map!.Value;
            var table = owner.NativeTable(mapping);
            var saved = Local("map", IrType.Object);
            body.Add(Set(saved, Fit(Value(op.Operands[0]), saved.Type)));
            var operation = owner.NativeMapMethod(id, op.Name!);
            var method = owner.RegisterNative(operation);
            var handle = new IrExpression.Narrow(Get(saved), method.Receiver!.Value);
            var map = new IrExpression.Narrow(Get(saved), table.Type);
            var args = op.Kind == OpKind.Read ? [] : Arguments(op);
            IrExpression local = op.Name == "size" ? RuntimeLibrary.CollectionSize(table, map) :
                TableMethod(op, map, table, args);
            var returned = op.Name is "keys" or "values" ? owner.TypeOf(owner.NativeLanguage(operation.Result)) : local.Type;
            var call = InvokeNative(operation, handle, args, returned);
            var host = op.Name is "keys" or "values" ? Cursor(op, call, "values") : Fit(call, local.Type);
            return Cond(new IrExpression.HasType(Get(saved), handle.Type), host, local);
        }

        // The static constructor receives a fresh list. Omit entries without
        // values, as the host treats a missing key and undefined identically.
        private IrExpression NativeFromEntries(NativeOperation operation, IrExpression source)
        {
            var target = owner.project!.Handle(operation.Owner);
            var key = (operation.Owner, source.Type);
            if (!owner.nativeEntryCopies.TryGetValue(key, out var index))
            {
                index = owner.nativeEntryCopies[key] = owner.Reserve();
                var code = new FunctionLowering(owner, owner.program.Modules[0].Start) { here = here };
                var table = owner.TableOf(source.Type) ?? throw new NotYetException("a native conversion without a table");
                owner.functions[index] = code.NativeEntriesBody(operation, table, target, index);
            }
            return IrCode.Call(index, target, source);
        }

        private IrFunction NativeEntriesBody(NativeOperation operation, Table table, IrType target, int index)
        {
            var conversion = owner.RegisterNative(operation);
            if (operation.Parameters is not [{ Value: { Kind: NativeKind.Array, Element: { Kind: NativeKind.Tuple, Parts: [var k, var v] } } }])
                throw new NotYetException("a native conversion without key and value pairs");
            var source = Get(Local("source", table.Type));
            var keys = Local("keys", IrType.ArrayOf(table.Key));
            var values = Local("values", IrType.ArrayOf(table.Value));
            var pairs = conversion.Parameters[0];
            var list = Local("entries", pairs);
            var turn = Local("index", IrType.Number);
            var item = At(Get(values), Get(turn));
            var present = table.Value.IsNullable ? new IrExpression.Narrow(item, table.Value.NonNull()) : (IrExpression)item;
            var path = NativePath.Start($"A value of '{operation.Owner.Name}'");
            var pair = new IrExpression.InitializeObject(pairs.ElementType().Index, [
                new(0, NativeCopy(true, At(Get(keys), Get(turn)), k, owner.NativeSlot(k), path)),
                new(1, NativeCopy(true, present, v, owner.NativeSlot(v), path)),
            ]);
            var add = Do(new IrExpression.ArrayAppend(Get(list), new IrExpression.ArrayLiteral(pairs, [pair])));
            return new IrFunction($"<>nativeEntries{index}", IrFunctionKind.Free, null, 1, [.. locals], target, [
                Set(keys, owner.library.CollectionKeys(table, source)),
                Set(values, owner.library.MapValues(table, source)),
                Set(list, new IrExpression.ArrayLiteral(pairs, [])),
                Set(turn, Num(0)),
                While(Lt(Get(turn), Length(Get(keys))),
                    table.Value.IsNullable ? IrCode.If(Not(new IrExpression.IsNull(item)), add) : add,
                    Set(turn, Add(Get(turn), Num(1)))),
                Return(Given(new IrExpression.Call(conversion.Target, [Get(list)], target), $"The native method '{operation.Symbol}' returned no value.")),
            ]) { Span = owner.project?.Span(here) };
        }
    }
}
