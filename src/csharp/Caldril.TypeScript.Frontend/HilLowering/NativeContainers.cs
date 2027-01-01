using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-NATIVE-003(1). A dictionary crosses as an ordered
        // sequence of pairs. Neither representation can alias the other.
        private IrStatement[] PassDictionary(IrExpression source, IrType target, NativeValue entry, NativePath path)
        {
            var map = owner.TableOf(source.Type) ?? throw new NotYetException("a native dictionary without a table");
            var keys = Local("keys", IrType.ArrayOf(map.Key));
            var values = Local("values", IrType.ArrayOf(map.Value));
            var result = Local("result", target);
            var index = Local("index", IrType.Number);
            IrExpression Entry(IrExpression position) => new IrExpression.InitializeObject(target.ElementType().Index, [
                new(0, NativeCopy(true, At(Get(keys), position), entry.Parts[0], owner.NativeSlot(entry.Parts[0]), path)),
                new(1, NativeCopy(true, At(Get(values), position), entry.Parts[1], owner.NativeSlot(entry.Parts[1]), path)),
            ]);
            return [
                Set(keys, owner.library.CollectionKeys(map, source)),
                Set(values, owner.library.MapValues(map, source)),
                IrCode.If(Eq(Length(Get(keys)), Num(0)), Return(new IrExpression.ArrayLiteral(target, []))),
                Set(result, new IrExpression.NewArray(target, Length(Get(keys)), Entry(Num(0)))),
                Set(index, Num(1)),
                While(Lt(Get(index), Length(Get(keys))),
                    Store(Get(result), Get(index), Entry(Get(index))),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(result)),
            ];
        }

        private IrStatement[] ReceiveDictionary(IrExpression source, IrType target, NativeValue pair, NativePath path)
        {
            var map = owner.TableOf(target) ?? throw new NotYetException("a native dictionary without a table");
            var result = Local("result", target);
            var index = Local("index", IrType.Number);
            var entry = Local("entry", source.Type.ElementType());
            var name = Local("key", IrType.String);
            var value = pair.Parts[1];
            return [
                Set(result, owner.library.CollectionNew(map, isDictionary: true)),
                Set(index, Num(0)),
                While(Lt(Get(index), Length(source)),
                    Set(entry, Given(At(source, Get(index)), "The host returned a string-keyed record with a missing entry.")),
                    Set(name, Given(new IrExpression.GetField(Get(entry), 0, IrType.String), "The host returned a string-keyed record with an entry without a key.")),
                    IrCode.If(owner.library.CollectionHas(map, Get(result), Get(name)),
                        new IrStatement.Trap(TrapCode.TypeMismatch, "The host returned a string-keyed record that has one key twice.")),
                    Do(owner.library.MapSet(map, Get(result), Get(name), NativeCopy(false, Given(new IrExpression.GetField(Get(entry), 1, owner.NativeSlot(value)),
                        "The host returned a string-keyed record with an entry without a value."), value, map.Value, path))),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(result)),
            ];
        }

        private IrStatement[] CopyNativeUnion(bool toHost, IrExpression source, IrType target, NativeValue union, NativePath path)
        {
            List<IrStatement> arms = [];
            var held = Fit(source, IrType.Object);
            foreach (var member in union.Parts.OrderBy(m => m.Kind == NativeKind.Record))
            {
                var slot = owner.NativeSlot(member);
                IrExpression test;
                IrExpression read;
                if (toHost && member.Kind == NativeKind.Record)
                {
                    // The HIL checker has already proved that distinct record
                    // arms have a distinguishing property or literal.
                    test = Is(held, IrTypeOfKind.Object);
                    foreach (var (name, value) in owner.nativeRecords[member.Id].Fields)
                    {
                        if (value.Absent) continue;
                        test = And(test, KeyCall(KeyAction.Has, held, Text(name)));
                        if (value.Literals.IsEmpty) continue;
                        var field = NativeField(held, name);
                        var scalar = owner.NativeSlot(value);
                        test = And(test, And(new IrExpression.HasType(field, scalar), NativeLiteral(Fit(field, scalar), value.Literals)));
                    }
                    read = held;
                }
                else if (member.Kind == NativeKind.Array)
                {
                    test = ArrayTest(held);
                    read = held;
                }
                else
                {
                    test = new IrExpression.HasType(held, slot);
                    read = new IrExpression.Narrow(held, slot);
                }
                var copied = NativeCopy(toHost, read, member, toHost ? slot : target, path);
                arms.Add(IrCode.If(test, Return(Fit(copied, target))));
            }
            arms.Add(new IrStatement.Trap(TrapCode.TypeMismatch,
                toHost ? "The value passed to the host is no member of the declared union." :
                "The host returned a value that is no member of the declared union."));
            return [.. arms];
        }
    }
}
