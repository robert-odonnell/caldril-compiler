using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-024(10). Choose the storage that was
        // allocated, then check the item before changing it.
        private IrFunction PropertyWriter(IrExpression source, IrExpression key, IrExpression receiver, Place site)
        {
            var input = Get(Local("value", Any));
            var index = Local("index", IrType.Number);
            var at = Get(index);
            var numeric = Eq(NumberText(at), key);
            var outer = body;
            // spec: TS-VALUE-002(20). Writing undefined still
            // sets the presence bit on a built-in error.
            if (owner.errors.TryGetValue("Error", out var error))
            {
                var target = new IrExpression.Narrow(source, IrType.Of(error));
                for (var i = 0; i < 3; ++i)
                {
                    var field = owner.classes[error].Fields[i];
                    var match = And(new IrExpression.InstanceOf(source, error), Eq(key, Text(field.Name)));
                    outer.Add(IrCode.If(match, [.. FieldWrite(target, i, field, Fit(input, field.Type)), Return(True)]));
                }
            }
            foreach (var (kind, type) in owner.byteTypes)
            {
                if (!kind.IsTypedArray()) continue;
                var view = new IrExpression.Narrow(source, type);
                outer.Add(IrCode.If(new IrExpression.HasType(source, type),
                    Set(index, owner.library.ParseFloat(key, true)),
                    IrCode.If(And(numeric, ByteInRange(view, at)), Do(ByteWrite(view, kind, at, input))),
                    Return(numeric)));
            }
            foreach (var type in owner.storage.Values.Where(t => t.IsArray).Select(t => t.NonNull())
                .Append(IrType.ArrayOf(Any)).Distinct().ToArray())
            {
                if (owner.ContainsParameter(type)) continue;
                var array = new IrExpression.Narrow(source, type);
                // spec: TS-PATTERN-015(3). A union of arrays
                // truncates the original, whatever its element slots.
                body = [Set(index, Fit(input, IrType.Number))];
                ValidLength(at);
                body.Add(IrCode.If(Gt(at, Length(array)),
                    new IrStatement.Trap(TrapCode.InvalidArray, $"{site}: NoHoles")));
                body.Add(Do(owner.library.ArraySetLength(array, at)));
                body.Add(Return(True));
                var truncate = IrCode.If(Eq(key, Text("length")), [.. body]);
                body = [truncate, Set(index, owner.library.ParseFloat(key, true))];
                var valid = And(numeric, And(Ge(at, Num(0)), Eq(at, Trunc(at))));
                body.Add(IrCode.If(Not(And(valid, Le(at, Length(array)))),
                    new IrStatement.Trap(TrapCode.InvalidArray, $"{site}: NoHoles")));
                WriteIndex(array, at, Fit(input, type.ElementType()));
                JsonWritten(array, at);
                body.Add(Return(True));
                outer.Add(IrCode.If(new IrExpression.HasType(source, type), [.. body]));
            }
            body = outer;
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { IsMap: true, IsWeak: false } table ||
                    table.Key != IrType.String) continue;
                var map = new IrExpression.Narrow(source, type);
                body.Add(IrCode.If(And(new IrExpression.HasType(source, type), RuntimeLibrary.IsDictionary(map)),
                    Do(owner.library.MapSet(table, map, key, Fit(input, table.Value))), Return(True)));
            }
            var slot = owner.KeySlot(KeyAction.Write, site, out var writer).Slots[0];
            body.Add(Return(new IrExpression.ShapeCall(receiver, slot.Member, [Fit(key, Any), input], IrType.Boolean)));
            return new("<>propertyWrite", IrFunctionKind.Free, null, 3, [.. locals], IrType.Boolean, [.. body]);
        }
    }
}
