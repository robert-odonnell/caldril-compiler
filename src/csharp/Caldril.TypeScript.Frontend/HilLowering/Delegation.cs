using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private IrLocal? resumeOperation;
        private readonly HashSet<IrStatement> delegated = new(ReferenceEqualityComparer.Instance);

        // spec: TS-ITERATION-001(11). Yield* owns the next request,
        // including return and throw, until its delegate finishes.
        // spec: CMP-HIL-018(5)
        private void Delegate(Op op)
        {
            var source = Value(op.Operands[0]);
            var waits = function.IsAsync;
            var cursor = source.Type == IrType.String || source.Type.IsArray || owner.TableOf(source.Type) != null ||
                owner.ByteKind(source.Type) is { } kind && kind.IsTypedArray();
            if (source.Type == IrType.String) source = Cursor(source, "values", IrType.String);
            else if (source.Type.IsArray) source = Cursor(source, "values", source.Type.ElementType());
            else if (owner.TableOf(source.Type) is { } table)
                source = Cursor(source, table.IsMap ? "entries" : "values", table.IsMap ? IrType.ArrayOf(Any) : table.Key);
            var opened = OpenIteration(source, waits, out var asynchronous);
            var iterator = Local("delegate", opened.Type);
            var action = Local("method", IrType.Number);
            var input = Local("argument", Any);
            var item = Local("step", owner.StepType());
            var leave = nextLabel++;
            body.Add(Set(iterator, opened));
            body.Add(Set(action, Num(0)));
            body.Add(Set(input, new IrExpression.Null(Any)));

            var mixed = opened.Type == owner.streamSource || opened.Type.Kind == IrTypeKind.Object;
            var advance = mixed ? MixedStep(Get(iterator), 0, Get(input)) : null;
            var around = body;
            body = [];
            var callee = Get(iterator);
            var value = new IrExpression.GetField(Get(item), 1, Any);
            var done = new IrExpression.GetField(Get(item), 0, IrType.Boolean);
            var next = Forward(0, "next") ?? throw new NotYetException("a delegate without next");
            var end = Forward(1, "return");
            var fail = Forward(2, "throw");
            var message = Text("Iterator has no throw method");
            var error = owner.TypeError(message);
            List<IrStatement> missing = [];
            if (fail is null && !cursor && EndIteration(callee, asynchronous) is { } close) missing.Add(Do(close));
            missing.Add(error);
            // spec: TS-ITERATION-002(16). With no return method an
            // async yield* awaits the received value before unwinding.
            IrExpression returned = waits ? Await(Get(input)) : Get(input);
            body.Add(IfElse(Eq(Get(action), Num(0)), [Set(item, next)],
                [IfElse(Eq(Get(action), Num(1)), Send(end, [Return(returned)]), Send(fail, [.. missing]))]));

            // spec: TS-ITERATION-002(16). Both cursors and generators
            // implement next. Only a generator accepts return and throw.
            ImmutableArray<IrStatement> Send(IrExpression? method, ImmutableArray<IrStatement> absent)
            {
                if (method == null) return absent;
                if (callee.Type != owner.iterator) return [Set(item, method)];
                var generator = new IrExpression.HasType(callee, owner.GeneratorMarker());
                return [IfElse(generator, [Set(item, method)], absent)];
            }
            if (waits && !asynchronous)
            {
                var active = And(Not(done), Ne(Get(action), Num(1)));
                body.Add(Set(item, new IrExpression.New(item.Type.Index, null, [done, ResolveItem(value, callee, active)])));
            }
            body.Add(IrCode.If(done, IrCode.If(Eq(Get(action), Num(1)), Return(value)), new IrStatement.BreakTo(leave)));
            var pause = new IrStatement.Return(Get(item));
            delegated.Add(pause);
            body.Add(pause);
            body.Add(Set(action, Get(resumeOperation!)));
            body.Add(Set(input, Get(resumeInput!)));
            around.Add(new IrStatement.Labelled(leave, [new IrStatement.Loop(True, [.. body], [])]));
            body = around;
            if (op.Result is { } result && owner.StepsOf(function).Any(s => s.Uses.Contains(result)))
                Gives(op, value);

            IrExpression? Forward(int method, string name)
            {
                if (mixed) return method == 0 ? advance : MixedStep(callee, method, Get(input));
                if (cursor && method != 0) return null;
                var saved = body;
                body = [];
                var builtin = callee.Type == owner.iterator || callee.Type == owner.asyncIterator;
                var request = builtin ? Resume(callee, method, Get(input)) : ProtocolCall(callee, name, [Get(input)]);
                var before = body;
                body = saved;
                if (request is null) return null;
                if (asynchronous && !builtin) request = Await(request);
                if (request.Type != owner.stepType)
                {
                    var pair = Local("result", request.Type);
                    var flag = StepMember(Get(pair), "done");
                    var test = Local("done", flag.Type);
                    var finished = Truth(Get(test));
                    var reply = new IrExpression.New(item.Type.Index, null,
                        [finished, Fit(StepMember(Get(pair), "value"), Any)]);
                    request = new IrExpression.Let(pair, request, new IrExpression.Let(test, flag,
                        // spec: CMP-HIL-017(4). Preserve a shared runtime
                        // step as-is. Only arbitrary protocol results need the
                        // private wrapper that keeps their getters and identity.
                        waits ? reply : Cond(new IrExpression.HasType(Get(pair), item.Type),
                            new IrExpression.Narrow(Get(pair), item.Type), KeepResult(Get(pair), finished, reply))));
                }
                return before.Count == 0 ? request : new IrExpression.Sequence([.. before], request);
            }
        }
    }
}
