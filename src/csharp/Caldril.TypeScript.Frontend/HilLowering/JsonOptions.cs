using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46). Snapshot the property list once, before
        // toJSON can change it. A numeric array index is no replacer.
        private IrExpression.Sequence JsonOptions(IrExpression value, IrExpression filter, IrExpression gap)
        {
            var optional = IrType.String.OrNull();
            var by = Local("replacer", Any);
            var space = Local("space", Any);
            var result = Local("json", optional);
            var text = Get(result);
            var indent = Cond(Is(Get(space), IrTypeOfKind.String),
                Indent(Fit(text, IrType.String), Fit(Get(space), IrType.String)),
                Cond(Is(Get(space), IrTypeOfKind.Number),
                    owner.RuntimeCall("json.ts", "indentJsonBy", IrType.String,
                        [Fit(text, IrType.String), Fit(Get(space), IrType.Number)]), Fit(text, IrType.String)));
            var write = Cond(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, Get(by)),
                ReadJson(value, PropertyNames(new IrExpression.Narrow(Get(by), IrType.Object))), ReadJson(value));
            var type = filter.Type.Kind == IrTypeKind.Function ? filter.Type.NonNull() : Any;
            var visit = JsonVisitor(Fit(Get(by), type), false);
            return new IrExpression.Sequence([
                Set(by, Fit(filter, Any)), Set(space, Fit(gap, Any)),
                Set(result, Cond(Is(Get(by), IrTypeOfKind.Function), ReadJson(value, visit: visit), write)),
            ], Cond(Missing(text), text, Fit(indent, optional)));
        }

        // spec: TS-JSON-001(46). The tenth unit can end inside a pair.
        // Keep a lone surrogate out of the UTF-8 writer. A raw tab cannot
        // occur inside JSON strings, so only indentation is substituted.
        private IrExpression.Let Indent(IrExpression text, IrExpression space)
        {
            var gap = Local("gap", IrType.String);
            var tab = Text("\t");
            IrExpression Lines(IrExpression step) =>
                owner.RuntimeCall("json.ts", "indentJson", IrType.String, [text, step]);
            var pieces = owner.library.UnitSplitOptional(Lines(tab), Fit(tab, IrType.String.OrNull()), Num(uint.MaxValue));
            return new IrExpression.Let(gap, owner.library.UnitSlice(space, Num(0), Num(10)),
                Cond(Eq(Get(gap), WellFormed(Get(gap))), Lines(Get(gap)), owner.library.ArrayJoin(pieces, Get(gap))));
        }

        private IrExpression.Sequence PropertyNames(IrExpression values)
        {
            var keys = Local("names", IrType.ArrayOf(IrType.String));
            var index = Local("index", IrType.Number);
            var item = Local("key", Any);
            var name = Local("name", IrType.String);
            return new IrExpression.Sequence([
                Set(keys, ArrayOf(IrType.String)), Set(index, Num(0)),
                While(Lt(Get(index), Length(values)),
                    Set(item, new IrExpression.ArrayGetObject(values, Get(index))),
                    IrCode.If(Or(Is(Get(item), IrTypeOfKind.Number), Is(Get(item), IrTypeOfKind.String)),
                        Set(name, TextOf(Get(item))),
                        IrCode.If(Not(owner.library.ArrayIncludes(Get(keys), Get(name), Num(0))),
                            Do(new IrExpression.ArrayAppend(Get(keys), ArrayOf(IrType.String, Get(name)))))),
                    Set(index, Add(Get(index), Num(1))))], Get(keys));
        }
    }
}
