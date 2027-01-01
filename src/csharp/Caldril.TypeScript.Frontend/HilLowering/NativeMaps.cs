using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<IrType> widenedNativeTables = [];
    private readonly HashSet<IrType> ordinaryMaps = [];
    private readonly Dictionary<(NativeName Id, IrType Type), int> nativeSnapshots = [];
    private readonly Dictionary<NativeName, (int Index, NativeOperation Factory)> nativeMapCopies = [];

    // A readonly map can contain a host handle or an ordinary Map, even
    // when supplied by another unit. Only a Map widened into the program's
    // object storage can require an implicit fromEntries import.
    private void CompleteNativeMaps()
    {
        if (nativeMapCopies.Count == 0) return;
        var generated = 0;
        while (generated < nativeMapCopies.Count)
        {
            var (id, (index, factory)) = nativeMapCopies.ElementAt(generated++);
            var target = project!.Handle(id);
            var code = new FunctionLowering(this, program.Modules[0].Start);
            functions[index] = code.NativeMapBody(factory, index, target);
        }
    }

    private sealed partial class FunctionLowering
    {
        // The host supplies ordered snapshots. Build the ordinary table once
        // for each traversal. An ordinary Map keeps its live iterator.
        private IrExpression NativeIteration(HilShapes.Builtin mapping, IrExpression value)
        {
            var id = mapping.Map!.Value;
            var table = owner.NativeTable(mapping);
            if (value.Type == table.Type) return value;
            if (!owner.nativeSnapshots.TryGetValue((id, table.Type), out var index))
            {
                index = owner.nativeSnapshots[(id, table.Type)] = owner.Reserve();
                var code = new FunctionLowering(owner, owner.program.Modules[0].Start) { here = here };
                owner.functions[index] = code.SnapshotBody(id, table, index);
            }
            return IrCode.Call(index, table.Type, Fit(value, IrType.Object));
        }

        private IrFunction SnapshotBody(NativeName id, Table table, int index)
        {
            var source = Get(Local("source", IrType.Object));
            var type = owner.project!.Handle(id);
            body.Add(IrCode.If(Not(new IrExpression.HasType(source, type)), Return(new IrExpression.Narrow(source, table.Type))));
            var handle = new IrExpression.Narrow(source, type);
            var keys = Read("keys");
            var target = Local("snapshot", table.Type);
            var turn = Local("index", IrType.Number);
            var key = Fit(At(keys, Get(turn)), table.Key);
            var value = InvokeNative(owner.NativeMapMethod(id, "get"), handle, [key], table.Value);
            body.Add(Set(target, owner.library.CollectionNew(table)));
            body.Add(Set(turn, Num(0)));
            body.Add(While(Lt(Get(turn), Length(keys)),
                Do(owner.library.MapSet(table, Get(target), key, value)),
                Set(turn, Add(Get(turn), Num(1)))));
            body.Add(Return(Get(target)));
            return new IrFunction($"<>nativeSnapshot{index}", IrFunctionKind.Free, null, 1, [.. locals], table.Type, [.. body])
                { Span = owner.project.Span(here) };

            IrExpression Read(string member)
            {
                var method = owner.NativeMapMethod(id, member);
                var result = Local(member, owner.TypeOf(owner.NativeLanguage(method.Result)));
                body.Add(Set(result, InvokeNative(method, handle, [], result.Type)));
                return Get(result);
            }
        }

        private IrExpression PassNativeMap(IrExpression value, NativeName id)
        {
            var target = owner.project!.Handle(id);
            if (value.Type == target) return value;
            var factory = owner.NativeMapMethod(id, "fromEntries");
            if (owner.TableOf(value.Type) is { IsMap: true }) return NativeFromEntries(factory, value);
            if (!owner.nativeMapCopies.TryGetValue(id, out var known))
            {
                known = (owner.Reserve(), factory);
                owner.nativeMapCopies.Add(id, known);
            }
            return IrCode.Call(known.Index, target, Fit(value, IrType.Object));
        }

        internal IrFunction NativeMapBody(NativeOperation factory, int index, IrType target)
        {
            var input = Get(Local("source", IrType.Object));
            body.Add(IrCode.If(new IrExpression.HasType(input, target), Return(new IrExpression.Narrow(input, target))));
            var pair = factory.Parameters[0].Value.Element;
            var key = owner.TypeOf(owner.NativeLanguage(pair.Parts[0]));
            var value = owner.TypeOf(owner.NativeLanguage(pair.Parts[1]));
            foreach (var type in owner.widenedNativeTables.ToArray())
            {
                if (!owner.ordinaryMaps.Contains(type) || owner.TableOf(type) is not { IsMap: true } table ||
                    !CanStore(table.Key, key) || !CanStore(table.Value, value)) continue;
                var converted = NativeFromEntries(factory, new IrExpression.Narrow(input, type));
                body.Add(IrCode.If(new IrExpression.HasType(input, type), Return(converted)));
            }
            body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, $"Expected a handle or an ordinary map for '{factory.Owner.Name}'."));
            return new IrFunction($"<>nativeMap{index}", IrFunctionKind.Free, null, 1, [.. locals], target, [.. body]);

            static bool CanStore(IrType given, IrType declared) => given.NonNull() == declared.NonNull() ||
                given.Kind == IrTypeKind.Object || declared.Kind == IrTypeKind.Object || given.IsShape && declared.IsShape;
        }
    }
}
