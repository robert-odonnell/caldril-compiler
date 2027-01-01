using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-004(4). Enumerating an object observes the
        // current set of enumerable own keys. Reading their values is
        // a separate step, including for an accessor.
        // spec: CMP-HIL-015(1)
        internal IrFunction KeyList(int index, IrShape view)
        {
            var target = Get(Local("this", IrType.Of(index)));
            var arity = view.Slots[0].Parameters.Length;
            if (arity != 0) Local("requested", IrType.String);
            var keys = Local("keys", IrType.ArrayOf(IrType.String));
            CopyOrder(index, target, body, (names, _) => Return(Fit(names, Any)));
            body.Add(Set(keys, ArrayOf(IrType.String)));
            foreach (var (field, slot) in owner.DataFields(index))
            {
                if (owner.autoFields.Contains((index, slot))) continue;
                // spec: TS-VALUE-002(26). A subclass keeps the non-enumerable
                // properties of the built-in error that supplied its layout.
                if (owner.errors.Values.Any(id => slot < owner.classes[id].Fields.Length &&
                    ReferenceEquals(field, owner.classes[id].Fields[slot]))) continue;
                var append = Do(new IrExpression.ArrayAppend(Get(keys), ArrayOf(IrType.String, Text(field.Name))));
                body.Add(field.AssignedFlag is not null ? IrCode.If(Defined(target, field), append) : append);
            }
            body.Add(Return(Fit(Get(keys), Any)));
            return new(view.DebugName, IrFunctionKind.Method, index, arity, [.. locals], Any, [.. body]);
        }

        private IrExpression OwnKeys(IrExpression source)
        {
            if (owner.TableOf(source.Type) is { IsMap: true, IsWeak: false } table && table.Key == IrType.String)
                return TableKeys(table, source);
            if (owner.TableOf(source.Type) != null) return ArrayOf(IrType.String);
            return OpenProperty(KeyAction.Keys, source, null);
        }

        // spec: TS-PATTERN-004(4). A dictionary and a Map share storage.
        // Only the dictionary entries are enumerable properties.
        // spec: CMP-HIL-015(3)
        private IrExpression TableKeys(RuntimeLibrary.Collection table, IrExpression map) =>
            Cond(RuntimeLibrary.IsDictionary(map), Ordered(owner.library.CollectionKeys(table, map)), ArrayOf(IrType.String));

        private IrExpression OwnValue(IrExpression source, IrExpression key)
        {
            if (owner.TableOf(source.Type) is { IsMap: true, IsWeak: false } table && table.Key == IrType.String)
                return owner.library.MapGet(table, source, key, Presence.OrAbsent);
            if (owner.ByteKind(source.Type) != null) return OpenProperty(KeyAction.Read, source, key, dataOnly: true);
            return KeyCall(KeyAction.Read, source, key, dataOnly: true);
        }

        // spec: CMP-HIL-009(3), CMP-HIL-015(3). The enumeration
        // protocol produces string slots. A fresh public key list must
        // use the slot layout selected for the caller's mutable arrays.
        private IrExpression KeyList(IrExpression keys, IrType result) =>
            keys.Type == result ? keys : Collect(keys, result);

        private IrExpression EnumerateObject(string name, IrExpression source, IrType result, IrExpression? names = null)
        {
            var obj = Local("object", source.Type);
            var keys = Local("keys", IrType.ArrayOf(IrType.String));
            body.Add(Set(obj, source));
            body.Add(Set(keys, names ?? OwnKeys(Get(obj))));
            if (name == "Object.keys") return KeyList(Get(keys), result);
            var values = Local("values", result);
            var i = Local("i", IrType.Number);
            var key = At(Get(keys), Get(i));
            var value = OwnValue(Get(obj), key);
            var item = result.ElementType();
            var entry = name == "Object.values" ? Fit(value, item) : EntryPair(item, key, value);
            body.Add(Set(values, ArrayOf(item)));
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), Length(Get(keys))),
                Do(new IrExpression.ArrayAppend(Get(values), ArrayOf(item, entry))),
                Set(i, Add(Get(i), Num(1)))));
            return Get(values);
        }
    }
}
