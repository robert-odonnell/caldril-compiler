using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-017(4,9,10). Each read advances one step.
        // A default can run before the next step, including a nested pattern.
        private sealed record IteratorBinding(IrLocal Done, IrLocal Result, IrExpression Advance);
        private readonly Dictionary<int, IteratorBinding> patterns = [];

        private void BindIterator(Op op, IrExpression source)
        {
            if (source.Type == IrType.String) source = Collect(source, IrType.ArrayOf(IrType.String));
            if (source.Type.IsArray) source = Cursor(source, "values", source.Type.ElementType());
            if (owner.TableOf(source.Type) is { } table)
                source = Cursor(source, table.IsMap ? "entries" : "values", table.IsMap ? IrType.ArrayOf(Any) : table.Key);
            var opened = OpenIteration(source, false, out var async);
            if (async) throw new NotYetException("synchronous use of an async generator");
            var iterator = Local("iterator", opened.Type);
            body.Add(Set(iterator, opened));
            var advance = NextItem(Get(iterator), false);
            var done = Local("done", IrType.Boolean);
            body.Add(Set(done, False));
            patterns[op.Item!.Id] = new(done, Local("result", advance.Type), advance);
            var bind = Apart(op.Regions[0].Body);
            var outer = body;
            body = [];
            var close = EndIteration(Get(iterator), false);
            var prepare = body;
            body = outer;
            if (close == null) body.AddRange(bind);
            else CloseOnExit(bind, Not(Get(done)), [.. prepare, Do(close)]);
        }

        private void PatternItem(Op op, IteratorBinding pattern)
        {
            var (done, result, advance) = pattern;
            var step = Get(result);
            var flag = StepMember(step, "done");
            var held = Local("flag", flag.Type);
            var rest = op.Operands[1] is Operand.Constant c && c.Text.EndsWith("...", StringComparison.Ordinal);
            var used = owner.StepsOf(function).Any(s => s.Uses.Contains(op.Result!));
            var value = rest || used ? StepMember(step, "value") : new IrExpression.Null(Any);
            var item = Local("element", Any);
            IrStatement[] take = [Set(done, True), Set(result, advance), Set(held, flag),
                IrCode.If(Not(Truth(Get(held))), Set(item, Fit(value, Any)), Set(done, False))];
            if (rest)
            {
                var type = StorageOf(op);
                if (!type.IsArray) throw new NotYetException("a rest binding without an array");
                var tail = Local("rest", type);
                body.Add(Set(tail, ArrayOf(type.ElementType())));
                body.Add(While(Not(Get(done)), [.. take, IrCode.If(Not(Get(done)),
                    Do(new IrExpression.ArrayAppend(Get(tail), ArrayOf(type.ElementType(), Fit(Get(item), type.ElementType())))))]));
                Gives(op, Get(tail));
                return;
            }
            body.Add(Set(item, new IrExpression.Null(Any)));
            body.Add(IrCode.If(Not(Get(done)), take));
            if (!used) return;
            if (RequiresItem(op))
                body.Add(IrCode.If(Get(done), new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: InRange")));
            Gives(op, Get(item));
        }

        private static IrStatement.Rethrow Again(IrLocal e) => new(e);

        // A return failure cannot replace the exception that caused the close.
        private void CloseOnExit(ImmutableArray<IrStatement> work, IrExpression active, ImmutableArray<IrStatement> close)
        {
            var fault = Local("fault", IrType.Of(owner.ErrorClass("Error")));
            var failed = Local("failed", IrType.Boolean);
            body.Add(Set(failed, False));
            var trap = new IrCatch(null, fault, [Set(failed, True), Again(fault)]);
            var closing = Local("closing", fault.Type);
            var ignore = new IrCatch(null, closing, [IrCode.If(Not(Get(failed)), Again(closing))]);
            body.Add(Protected(work, trap, [IrCode.If(active, new IrStatement.Try(close, ignore, null))]));
        }
    }
}
