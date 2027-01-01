using Caldril.Bytecode;
using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: VM-VER-017(3). A changed override keeps the inherited
    // window and adds its own. Calling the derived method directly
    // must not first narrow the arguments to the base signature.
    private readonly Dictionary<int, List<(int Member, Function Contract)>> slotContracts = [];
    private readonly Dictionary<int, int[]> virtualSlots = [];

    private void BindOverrides(int id, List<Function> methods, int offset)
    {
        var type = classes[id];
        var contracts = slotContracts[id] = type.Base is { } index && slotContracts.TryGetValue(index, out var inherited)
            ? [.. inherited] : [];
        var selected = virtualSlots[id] = new int[methods.Count];
        Array.Fill(selected, -1);
        List<int> table = [.. type.VTable.Take(offset)];
        List<(int Slot, Function Method)> later = [];
        for (var slot = 0; slot < contracts.Count; slot++)
        {
            var (member, contract) = contracts[slot];
            var method = methods[member];
            // spec: TS-CLASS-010(5). An own function property shadows
            // the prototype method, including through the inherited slot.
            var field = method.Kind == FunctionKind.Method && method.Member is { } name
                ? Array.FindIndex(type.Fields.ToArray(), f => f.Name == name && f.Type.Kind == IrTypeKind.Function) : -1;
            if (method == contract || Result(contract) == Result(method) &&
                contract.Parameters.Select(Parameter).SequenceEqual(method.Parameters.Select(Parameter)) &&
                contract.Parameters.LastOrDefault()?.IsRest == method.Parameters.LastOrDefault()?.IsRest)
            {
                selected[member] = slot;
                if (field < 0) { table.Add(TableEntry(method, table.Count, later)); continue; }
            }
            var bridge = Reserve();
            functions[bridge] = new FunctionLowering(this, method).OverrideCall(id, slot, contract, field);
            table.Add(bridge);
        }
        for (var i = 0; i < methods.Count; i++)
        {
            if (selected[i] >= 0) continue;
            selected[i] = contracts.Count;
            contracts.Add((i, methods[i]));
            table.Add(TableEntry(methods[i], table.Count, later));
        }
        classes[id] = type with { VTable = [.. table] };
        foreach (var (slot, method) in later)
        {
            var key = (SlotRoot(id, slot), slot);
            if (calledSlots.Contains(key)) { FillSlot(id, slot, IndexOf(method)); continue; }
            if (!waitingSlots.TryGetValue(key, out var waiting)) waitingSlots.Add(key, waiting = []);
            waiting.Add((id, method));
        }
    }

    // With CalledOnly, a method of a linked library's class is compiled once something calls its slot, for each
    // class that has the slot. The project's own methods are all compiled, so that what cannot be built in them is reported.
    private readonly HashSet<(int Root, int Slot)> calledSlots = [];
    private readonly Dictionary<(int Root, int Slot), List<(int Class, Function Method)>> waitingSlots = [];
    private HashSet<string>? ownFiles;

    private int TableEntry(Function method, int slot, List<(int, Function)> later)
    {
        if (project is not { CalledOnly: true }) return IndexOf(method);
        ownFiles ??= [.. program.Modules.TakeLast(project.OwnFileCount).Select(module => module.File)];
        if (method.Class is not { } declaring || ownFiles.Contains(declaring.File) ||
            indexOf.ContainsKey(new(method, null, false))) return IndexOf(method);
        later.Add((slot, method));
        return IrClass.InheritedSlot;
    }

    // The class that first has the slot.
    private int SlotRoot(int id, int slot)
    {
        while (classes[id].Base is { } parent && classes[parent].VTable.Length > slot) id = parent;
        return id;
    }

    private int CalledSlot(int id, int slot)
    {
        var key = (SlotRoot(id, slot), slot);
        if (calledSlots.Add(key) && waitingSlots.Remove(key, out var waiting))
            foreach (var (type, method) in waiting) FillSlot(type, slot, IndexOf(method));
        return classes[id].VTable[slot];
    }

    private void FillSlot(int id, int slot, int function) =>
        classes[id] = classes[id] with { VTable = classes[id].VTable.SetItem(slot, function) };

    // No call names these slots. A trap keeps the table's shape, and would show a call that this missed.
    private void CloseSlots()
    {
        Dictionary<(int Root, int Slot), int> closed = [];
        foreach (var (key, waiting) in waitingSlots)
            foreach (var (type, method) in waiting)
            {
                if (indexOf.TryGetValue(new(method, null, false), out var made)) { FillSlot(type, key.Slot, made); continue; }
                if (!closed.TryGetValue(key, out var stub))
                {
                    stub = closed[key] = functions.Count;
                    functions.Add(new FunctionLowering(this, method).UncalledSlot(key.Root, key.Slot));
                }
                FillSlot(type, key.Slot, stub);
            }
        waitingSlots.Clear();
    }

    private sealed partial class FunctionLowering
    {
        internal IrFunction UncalledSlot(int id, int slot)
        {
            Local("this", IrType.Of(id));
            foreach (var parameter in function.Parameters) Local(parameter.Name, owner.Parameter(parameter));
            return new($"<>uncalled{slot}", IrFunctionKind.Method, id, function.Parameters.Count, [.. locals], owner.Result(function),
                [new IrStatement.Trap(TrapCode.InvalidFunction, $"{function.Name} was not compiled: no call to it was found")]);
        }

        // spec: VM-VER-017(3). Use the same checked conversions as a
        // direct call. The receiver and arguments are already evaluated.
        internal IrFunction OverrideCall(int id, int slot, Function contract, int field)
        {
            here = function.At;
            var receiver = Get(Local("this", IrType.Of(id)));
            IrExpression[] args = [.. contract.Parameters.Select(p => Get(Local(p.Name, owner.Parameter(p))))];
            var result = owner.Result(contract);
            // spec: TS-CLASS-012(10). Restore the argument sequence when
            // an override starts its rest parameter at another position.
            IrExpression? pack = null;
            if (contract.Parameters.LastOrDefault()?.IsRest == true)
            {
                var items = Local("arguments", IrType.ArrayOf(Any));
                body.Add(Set(items, ArrayOf(Any, [.. args.SkipLast(1).Select(v => Fit(v, Any))])));
                var tail = Collect(args[^1], items.Type);
                body.Add(Do(new IrExpression.ArrayAppend(Get(items), tail)));
                pack = Get(items);
            }
            IrExpression call = Invoke(function, receiver, args, spread: pack);
            if (field >= 0)
            {
                var storage = owner.classes[id].Fields[field];
                // During super() the derived initializer hasn't run yet.
                if (storage.AssignedFlag is { } flag)
                {
                    var fallback = result == IrType.Void
                        ? new IrStatement[] { Do(call), new IrStatement.Return(null) }
                        : [Return(Fit(call.Type == IrType.Void ? BoxResult(call) : call, result))];
                    body.Add(new IrStatement.If(Not(new IrExpression.GetField(receiver, flag, IrType.Boolean)), [.. fallback], []));
                }
                var value = FieldRead(receiver, field, storage, here.ToString());
                call = WithReceiver(receiver, Fit(value, storage.Type.NonNull()), args, pack);
            }
            body.Add(result == IrType.Void ? Do(call) : Return(Fit(call.Type == IrType.Void ? BoxResult(call) : call, result)));
            return new($"<>override{slot}", IrFunctionKind.Method, id, args.Length, [.. locals], result, [.. body]);
        }
    }
}
