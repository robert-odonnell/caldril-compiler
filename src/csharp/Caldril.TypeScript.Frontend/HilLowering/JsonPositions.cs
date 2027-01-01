using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46). Moving a subrange moves its holes.
        private IrExpression SlicePresent(IrExpression array, IrExpression start, IrExpression end)
        {
            var copy = Local("slice", array.Type);
            var from = Position(array, start, false);
            var index = Local("index", IrType.Number);
            body.Add(Set(copy, owner.library.ArraySlice(array, Get(from), end, array.Type, static item => item)));
            body.Add(Set(index, Num(0)));
            body.Add(While(Lt(Get(index), Length(Get(copy))),
                IrCode.If(Not(JsonPresent(array, Add(Get(from), Get(index)))), MarkHole(Get(copy), Get(index))),
                Set(index, Add(Get(index), Num(1)))));
            return Get(copy);
        }

        // Unlike includes, indexOf and lastIndexOf skip absent entries.
        private IrExpression SearchPresent(IrExpression array, IrExpression value, IrExpression start, bool backwards)
        {
            var at = Position(array, start, backwards);
            var found = Local("found", IrType.Number);
            body.Add(Set(found, Num(-1)));
            var valid = backwards ? Ge(Get(at), Num(0)) : Lt(Get(at), Length(array));
            body.Add(While(And(valid, Lt(Get(found), Num(0))),
                IrCode.If(And(JsonPresent(array, Get(at)), SameIdentity(At(array, Get(at)), value)), Set(found, Get(at))),
                Set(at, Add(Get(at), Num(backwards ? -1 : 1)))));
            return Get(found);
        }

        private IrLocal Position(IrExpression array, IrExpression start, bool backwards)
        {
            var at = Local("position", IrType.Number);
            var key = Get(at);
            body.Add(Set(at, start));
            body.Add(Set(at, Cond(Ne(key, key), Num(0), Trunc(key))));
            body.Add(IrCode.If(Lt(key, Num(0)), Set(at, Add(key, Length(array)))));
            body.Add(backwards ? IrCode.If(Ge(key, Length(array)), Set(at, Sub(Length(array), Num(1)))) :
                IrCode.If(Lt(key, Num(0)), Set(at, Num(0))));
            return at;
        }
    }
}
