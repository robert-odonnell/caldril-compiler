using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private int? openJoin;
    // spec: TS-LINK-007(3). An open class has no type witness. Collection readers
    // test the individual constructed types with their arguments instead.
    private IEnumerable<int> DataClasses() => literals.Concat(indices.Values).Distinct().OrderDescending();

    private sealed partial class FunctionLowering
    {
        // spec: TS-ARRAY-007(1)
        // Take the length once. An earlier conversion can replace or remove a later item.
        private IrExpression JoinValues(IrExpression list, IrExpression separator)
        {
            var type = list.Type.IsArray ? list.Type.ElementType() : Any;
            if (RuntimeLibrary.HasText(type)) return owner.library.ArrayJoin(list, separator);
            var parts = Local("parts", IrType.ArrayOf(IrType.String));
            var at = Local("at", IrType.Number);
            var length = Local("length", IrType.Number);
            var item = Local("item", type);
            var value = Get(item);
            var text = Cond(new IrExpression.IsNull(value), Text(""), JoinText(Fit(value, type.NonNull())));
            IrExpression read = list.Type.IsArray ? At(list, Get(at)) : new IrExpression.ArrayGetObject(list, Get(at));
            var part = Cond(Lt(Get(at), Length(list)), new IrExpression.Let(item, read, text), Text(""));
            return new IrExpression.Sequence([
                Set(length, Length(list)), Set(parts, ArrayOf(IrType.String)), Set(at, Num(0)),
                While(Lt(Get(at), Get(length)),
                    Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, part))),
                    Set(at, Add(Get(at), Num(1))))], owner.library.ArrayJoin(Get(parts), separator));
        }

        // spec: TS-OBJECT-009(8). A substitution uses the actual
        // object's conversion even if its static type hides toString.
        private IrExpression Interpolate(IrExpression value) =>
            value.Type.IsTypeParameter || value.Type.IsShape || value.Type.Kind == IrTypeKind.Class || value.Type.IsArray && value.Type.IsNullable
                ? JoinText(Fit(value, Any)) : JoinText(value);

        private IrExpression JoinText(IrExpression value)
        {
            var type = value.Type;
            if (type.Kind == IrTypeKind.Object)
                return IrCode.Call(owner.openJoin ??= owner.Reserve(), IrType.String, Fit(value, Any));
            if (type.IsArray) return JoinValues(value, Text(","));
            if (type.IsShape) return JoinText(Fit(value, Any));
            // Dates and regular expressions are stored as classes, and
            // each has its own text instead of the default conversion.
            if (type == owner.date || owner.IsRegex(type, false)) return TextOf(value);
            if (type.Kind == IrTypeKind.Class && owner.ErrorInstance(type.Index))
                return new IrExpression.Call(new IrCallee.Virtual(type.Index, 0, owner.errorText), [value], IrType.String);
            if (type.Kind == IrTypeKind.Class)
            {
                if (owner.slots.TryGetValue(type.Index, out var members))
                {
                    var slot = members.FindIndex(m => m.Member == "toString" && m.Kind == FunctionKind.Method);
                    if (slot >= 0 && owner.Result(members[slot]) is { IsNullable: false,
                        Kind: IrTypeKind.String or IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.BigInt })
                    {
                        var converted = Invoke(members[slot], value, [], owner.virtualSlots[type.Index][slot]);
                        return converted.Type == IrType.String ? converted : TextOf(converted);
                    }
                }
                var fields = owner.classes[type.Index].Fields;
                for (int i = 0; i < fields.Length; ++i)
                {
                    var field = fields[i];
                    if (field.Name != "toString") continue;
                    // spec: TS-LIBRARY-005(8). Observe the initialization flag
                    // before using a function held in an instance field.
                    var methodValue = RawRead(value, i, field, here.ToString());
                    if (field.Type.Kind == IrTypeKind.Function && owner.signatures[field.Type.Index].Result == IrType.String)
                        return MemberCall(value, Fit(methodValue, Any), [], Apply(methodValue, []), null);
                    // A missing optional method leaves the inherited
                    // conversion in place. Test only the selected item.
                    if (field.Type == Any && field.AssignedFlag != null && owner.classes[type.Index].IsLiteral)
                    {
                        var converted = Local("converted", Any);
                        var call = OpenMethodCall(value, methodValue, []);
                        return Cond(Defined(value, field),
                            new IrExpression.Let(converted, call, TextOf(Get(converted))), Text("[object Object]"));
                    }
                }
            }
            if (type.IsShape && owner.views[type.Index].Member("toString") is { Kind: IrShapeMemberKind.Method, Parameters.Length: 0 } method &&
                method.Type == IrType.String) return Through(value, "toString", []);
            if (type.IsShape && owner.views[type.Index].Member("toString") is { Kind: IrShapeMemberKind.Property } property &&
                property.Type.Kind == IrTypeKind.Function && owner.signatures[property.Type.Index].Result == IrType.String)
                return Apply(new IrExpression.ShapeGet(value, "toString", property.Type), []);
            if (type.Kind == IrTypeKind.Class && (owner.literals.Contains(type.Index) || owner.indices.ContainsValue(type.Index)))
            {
                if (owner.classes[type.Index].Fields.Any(f => f.Name == "toString") ||
                    owner.slots.TryGetValue(type.Index, out var methods) && methods.Any(f => f.Member == "toString"))
                    // spec: TS-OBJECT-009(11). A shadowing field can
                    // prevent conversion. Only the selected item fails.
                    return new IrExpression.Trap(IrType.String, Caldril.Bytecode.TrapCode.TypeMismatch,
                        (here.File == null ? "" : $"{here}: ") + "expected a callable toString returning a string");
                // @caldril-difference TSD-025. Ordinary records inherit the default conversion.
                return Text("[object Object]");
            }
            return TextOf(value);
        }

        // Union members keep their identity. Decide which conversion to run
        // after every class layout is known, without reading another item early.
        internal IrFunction JoinReader()
        {
            var item = Get(Local("item", Any));
            // spec: TS-VALUE-005(18), TS-ARRAY-007(1). An open array
            // joins its items using the actual storage of the array.
            body.Add(IrCode.If(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, item),
                Return(JoinValues(new IrExpression.Narrow(item, IrType.Object), Text(",")))));
            if (owner.generatorClass is { } generator)
                body.Add(IrCode.If(new IrExpression.InstanceOf(item, generator.Index), Return(Text("[object Generator]"))));
            // spec: CMP-HIL-012(10). A TypeScript function has no JavaScript source text
            // in the image. Use the native function representation.
            if (owner.AllOps.Any(pair => pair.Op.Uses.Any(use => use.TypeOf.Only(Kinds.Function))))
                body.Add(IrCode.If(Is(item, IrTypeOfKind.Function), Return(Text("function () { [native code] }"))));
            if (owner.patterns.TryGetValue(false, out var regex))
                body.Add(IrCode.If(new IrExpression.HasType(item, IrType.Of(regex)),
                    Return(TextOf(new IrExpression.Narrow(item, IrType.Of(regex))))));
            if (owner.date is { } date)
                body.Add(IrCode.If(new IrExpression.HasType(item, date), Return(TextOf(new IrExpression.Narrow(item, date)))));
            if (owner.errors.TryGetValue("Error", out var error))
                body.Add(IrCode.If(new IrExpression.InstanceOf(item, error),
                    Return(JoinText(new IrExpression.Narrow(item, IrType.Of(error))))));
            foreach (var id in owner.DataClasses())
            {
                var type = IrType.Of(id);
                var text = JoinText(new IrExpression.Narrow(item, type));
                body.Add(IrCode.If(new IrExpression.HasType(item, type), Return(text)));
            }
            var message = Text("Cannot convert a Symbol to a string");
            body.Add(IrCode.If(IsSymbol(item), owner.TypeError(message)));
            body.Add(Return(TextOf(item)));
            return new IrFunction("<>joinText", IrFunctionKind.Free, null, 1, [.. locals], IrType.String, [.. body]);
        }
    }
}
