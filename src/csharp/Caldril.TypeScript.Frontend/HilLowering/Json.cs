using Caldril.Backend.Ir;
using Caldril.Bytecode;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-007(20). A fresh entries array may also
        // admit non-pairs. The initial elements are still two-tuples.
        private IrExpression EntryPair(IrType slot, IrExpression key, IrExpression value)
        {
            if (!slot.IsArray && slot.Kind != IrTypeKind.Object)
                throw new NotYetException("entries without a pair type");
            var part = slot.IsArray ? slot.ElementType() : Any;
            return Fit(ArrayOf(part, Fit(key, part), Fit(value, part)), slot);
        }

        private IrExpression Json(string name, IrExpression[] args)
        {
            if (name == "JSON.stringify" && args.Length is 2 or 3)
            {
                return JsonOptions(args[0], args[1], args.Length > 2 ? args[2] : new IrExpression.Null(Any));
            }
            if (name == "JSON.parse" && args is [var input, var reviver]) return ParseAlias(input, reviver);
            if (args is not [var arg]) throw new NotYetException(name + " with options");
            if (name == "JSON.parse")
            {
                // spec: TS-JSON-001(46). The runtime builds dictionaries even
                // when the caller has no dictionary declaration of its own.
                _ = owner.library.MapOf(IrType.String, Any);
                return owner.RuntimeCall("json.ts", "parseOpen", Any, [TextOf(arg)]);
            }
            // The library declaration promises text. Leave a missing result for LibraryHolds to test.
            var optional = IrType.String.OrNull();
            if (arg is IrExpression.Null { Which: IrAbsence.Undefined } || arg.Type.Kind == IrTypeKind.Function && !arg.Type.IsNullable)
                return new IrExpression.Null(optional);
            if (arg.Type.Kind is not (IrTypeKind.String or IrTypeKind.Number or IrTypeKind.Boolean) && arg is not IrExpression.Null)
                return ReadJson(arg);
            var text = owner.RuntimeCall("json.ts", "stringifyJson", IrType.String, [Fit(arg, Any)]);
            return arg.Type.IsNullable ? Cond(Missing(arg), new IrExpression.Null(optional), Fit(text, optional)) : text;
        }

        // JavaScript gives the array indices among the keys first, by number (Library/key-order.ts).
        private IrExpression Ordered(IrExpression keys) =>
            owner.RuntimeCall("key-order.ts", "ordered", IrType.ArrayOf(IrType.String), [keys]);

        internal static uint KeyIndex(string name) =>
            uint.TryParse(name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var at) && at != uint.MaxValue &&
            at.ToString(System.Globalization.CultureInfo.InvariantCulture) == name ? at : uint.MaxValue;

        private IEnumerable<(IrField Field, int Slot)> InKeyOrder(IrType type)
        {
            var fields = owner.classes[type.Index].Fields;
            if (fields.Any(f => f.AssignedFlag is not null)) throw new NotYetException("enumerating optional members");
            var data = fields.Select(static (field, slot) => (field, slot));
            return owner.IsModule(type.Index) ? data : data.OrderBy(static f => KeyIndex(f.field.Name));
        }

        // The values or the entries of a dictionary, read by its keys in their order.
        private IrExpression ByKey(Caldril.Backend.Ir.IrExpression source, Caldril.TypeScript.Runtime.RuntimeLibrary.Collection table, IrType result, Func<IrExpression, IrExpression, IrExpression> item)
        {
            var (from, keys, found, i) = (Local("object", source.Type), Local("keys", IrType.ArrayOf(IrType.String)), Local("found", result), Local("index", IrType.Number));
            body.AddRange([Set(from, source), Set(keys, OwnKeys(Get(from))), Set(found, ArrayOf(result.ElementType())), Set(i, Num(0))]);
            var key = At(Get(keys), Get(i));
            body.Add(new IrStatement.Loop(Lt(Get(i), Length(Get(keys))),
                [Do(new IrExpression.ArrayAppend(Get(found), ArrayOf(result.ElementType(), item(key, owner.library.MapGet(table, Get(from), key, Caldril.TypeScript.Runtime.Presence.OrTrap)))))],
                [Set(i, Add(Get(i), Num(1)))]));
            return Get(found);
        }

        private IrExpression Enumerate(string name, IrExpression source, IrType result, Caldril.Hil.Operand? input = null)
        {
            if (EnumKeys(input, copying: false) is { } names) return EnumerateObject(name, source, result, names);
            if (!result.IsArray) throw new NotYetException("an enumeration without an array result");
            if (owner.TableOf(source.Type) is { IsMap: true, IsWeak: false, Key: var key } table && key == IrType.String)
            {
                var each = result.ElementType();
                return name switch
                {
                    "Object.keys" => KeyList(OwnKeys(source), result),
                    "Object.values" => ByKey(source, table, result, (_, value) => Fit(value, each)),
                    _ => ByKey(source, table, result, (key, value) => EntryPair(each, key, value)),
                };
            }
            if (owner.TableOf(source.Type) != null) return ArrayOf(result.ElementType());
            if (source.Type.IsArray) return EnumerateObject(name, Fit(source, Any), result);
            if (source.Type.Kind is IrTypeKind.Object or IrTypeKind.Shape || owner.ByteKind(source.Type) != null ||
                source.Type == owner.date || owner.IsRegex(source.Type, false) ||
                source.Type.Kind == IrTypeKind.Class && (owner.slots.ContainsKey(source.Type.Index) ||
                    owner.classes[source.Type.Index].IsLiteral && (owner.HasCopies || owner.classes[source.Type.Index].Fields.Any(f => f.AssignedFlag is not null))))
                return EnumerateObject(name, source, result);
            if (source.Type.Kind != IrTypeKind.Class || source.Type.IsNullable || !owner.classes[source.Type.Index].IsLiteral)
                throw new NotYetException("the keys of an open value");
            var item = result.ElementType();
            return ArrayOf(item, [.. InKeyOrder(source.Type).Select(at =>
            {
                var f = at.Field;
                var value = FieldRead(source, at.Slot, f, here.ToString());
                return name switch
                {
                    "Object.keys" => Fit(Text(f.Name), item),
                    "Object.values" => Fit(value, item),
                    _ => EntryPair(item, Text(f.Name), value),
                };
            })]);
        }
    }
}
