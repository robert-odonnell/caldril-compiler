using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private IrExpression Display(IrExpression value, int depth)
        {
            if (value.Type.IsNullable && value.Type.Kind != IrTypeKind.Object)
            {
                var held = Local("member", value.Type);
                var outer = body;
                body = [];
                var present = Display(new IrExpression.Narrow(Get(held), value.Type.NonNull()), depth);
                if (body.Count != 0) present = new IrExpression.Sequence([.. body], present);
                body = outer;
                return new IrExpression.Let(held, value, Cond(new IrExpression.IsNull(Get(held)),
                    Cond(Missing(Get(held)), Text("undefined"), Text("null")), present));
            }
            if (owner.ByteKind(value.Type) is { } kind) return DisplayBytes(value, kind, depth);
            if (value.Type == owner.symbol) return SymbolText(value);
            if (value.Type == IrType.String)
                return owner.RuntimeCall("json.ts", "stringifyJson", IrType.String, [Fit(value, Any)]);
            // spec: INTRINSIC-010(2), RMOD-SECTIONS-007(7). An imported
            // base type does not identify the instance's actual public
            // fields. Use the same checked renderer as an open value.
            if (value.Type.Kind is IrTypeKind.Object or IrTypeKind.Foreign || value.Type.IsShape || value.Type.IsNullable)
                return ShowOpen(value, depth);
            if (owner.IsIndices(value.Type)) value = IndexPairs(value);
            var match = owner.IsRegex(value.Type, true);
            if (value.Type.IsArray || match)
            {
                if (depth >= 4) return Text("[...]");
                var parts = Local("parts", IrType.ArrayOf(IrType.String));
                var index = Local("index", IrType.Number);
                body.Add(Set(parts, ArrayOf(IrType.String)));
                body.Add(Set(index, Num(0)));
                var outer = body;
                body = [];
                var part = Display(match ? RegexCall("captured", IrType.String.OrNull(), value, Get(index)) : At(value, Get(index)), depth + 1);
                if (!match && owner.MayRevive) part = Cond(JsonPresent(value, Get(index)), part, Text("<hole>"));
                var size = match ? RegexCall("count", IrType.Number, value) : Length(value);
                body.Add(Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, part))));
                outer.Add(new IrStatement.Loop(Lt(Get(index), size), [.. body], [Set(index, Add(Get(index), Num(1)))]));
                body = outer;
                return Joined([Text("["), owner.library.ArrayJoin(Get(parts), Text(", ")), Text("]")]);
            }
            if (owner.TableOf(value.Type) is { IsWeak: false }) return ShowOpen(value, depth);
            if (value.Type.Kind == IrTypeKind.Task) return Text("[Promise]");
            if (owner.TableOf(value.Type) is { IsWeak: true } table) return Text("[" + table.Name + "]");
            if (value.Type == owner.weakReference) return Text("{}");
            if (value.Type == owner.date) return DateDisplay(Time(value));
            if (value.Type == owner.iterator) return Text("[Iterator]");
            if (value.Type.Kind == IrTypeKind.Function) return DisplayFunction(value);
            if (value.Type.Kind != IrTypeKind.Class) return TextOf(value, true);
            var c = owner.classes[value.Type.Index];
            // spec: TS-PATTERN-025(8). Display follows the order of the copy.
            if (!c.IsLiteral || owner.HasCopies || c.Fields.Any(f => f.AssignedFlag is not null || f.Name == "toString"))
                return ShowOpen(value, depth);
            if (depth >= 4) return Text("{...}");
            if (c.Fields.IsEmpty) return Text("{}");
            List<IrExpression> members = [Text("{ ")];
            for (int i = 0; i < c.Fields.Length; i++)
            {
                var field = c.Fields[i];
                if (field.Name.Length == 0 || char.IsAsciiDigit(field.Name[0]) || field.Name.Any(ch => !char.IsLetterOrDigit(ch) && ch is not ('_' or '$')))
                    return ShowOpen(value, depth);
                members.Add(Text((i == 0 ? "" : ", ") + field.Name + ": "));
                var member = FieldRead(value, i, field, here.ToString());
                members.Add(scalarFields.Contains((value.Type.Index, i))
                    ? Cond(Is(member, IrTypeOfKind.String), Display(new IrExpression.Narrow(member, IrType.String), depth + 1), TextOf(member, true))
                    : Display(member, depth + 1));
            }
            members.Add(Text(" }"));
            return Joined([.. members]);
        }
    }
}
