using Caldril.Backend.Ir;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: INTRINSIC-013(5). A callback can write the next item.
        // Only the item it has already received stays fixed.
        private IrExpression FoldBytes(IrExpression view, ByteViewKind kind, string name, IrExpression[] args)
        {
            var item = ByteItem(kind);
            var index = Local("index", IrType.Number);
            var held = Local("value", item);
            var reverse = name is "reduceRight" or "findLast" or "findLastIndex";
            var size = ByteSize(view);
            var start = reverse ? Sub(size, Num(1)) : Num(0);
            var advance = Set(index, Add(Get(index), Num(reverse ? -1 : 1)));
            var more = reverse ? Ge(Get(index), Num(0)) : Lt(Get(index), size);
            var read = ByteRead(view, kind, Get(index));
            body.Add(Set(index, start));
            if (name is "reduce" or "reduceRight")
            {
                if (args.Length > 2) throw new NotYetException("extra arguments to a typed reduction");
                var type = args.Length == 2 ? args[1].Type : item;
                var result = Local("sum", type);
                var callback = ArrayCallback(args[0], [type, item, IrType.Number, view.Type], type);
                if (args.Length == 2) body.Add(Set(result, args[1]));
                else
                {
                    var message = Text("Reduce of empty array with no initial value");
                    body.Add(IrCode.If(Eq(size, Num(0)), owner.TypeError(message)));
                    body.Add(Set(result, read));
                    body.Add(advance);
                }
                var next = Apply(callback.Function, [Get(result), Get(held), Get(index), view]);
                body.Add(While(more, Set(held, read), Set(result, next), advance));
                return Get(result);
            }
            var predicate = ArrayCallback(args[0], [item, IrType.Number, view.Type], IrType.Boolean, true, args.ElementAtOrDefault(1));
            var matches = Apply(predicate.Function, [Get(held), Get(index), view]);
            var indexOf = name is "findIndex" or "findLastIndex";
            var test = name is "some" or "every";
            var found = Local("found", test ? IrType.Boolean : indexOf ? IrType.Number : Any);
            body.Add(Set(found, test ? name == "every" ? True : False : indexOf ? Num(-1) : new IrExpression.Null(Any)));
            var done = nextLabel++;
            var answer = test ? name == "every" ? False : True : indexOf ? Get(index) : Fit(Get(held), Any);
            body.Add(new IrStatement.Labelled(done, [While(more, Set(held, read),
                IrCode.If(name == "every" ? Not(matches) : matches, Set(found, answer), new IrStatement.BreakTo(done)), advance)]));
            return Get(found);
        }
    }
}
