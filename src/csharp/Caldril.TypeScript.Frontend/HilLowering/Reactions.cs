using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-FUNCTION-006(14). Even when both tasks store strings,
        // the overload may have promised a literal. Test the fulfilled
        // value before fitting it to the promised slot. Rejections bypass it.
        private IrExpression CheckedPromise(IrExpression source, TypeRef promised, Caldril.Shapes.Ty eventual)
        {
            if (source.Type.Kind != IrTypeKind.Task) source = Fit(source, owner.Promise(Any));
            var task = TypeOf(promised);
            // The reaction has no source statement of its own.
            var worker = new FunctionLowering(owner, function);
            var input = worker.Local("source", source.Type);
            var value = worker.Local("value", Any);
            worker.body.Add(Set(value, worker.BoxResult(new IrExpression.Await(Get(input)))));
            var text = promised.Text;
            if (text.StartsWith("Promise<", StringComparison.Ordinal) && text.EndsWith('>')) text = text[8..^1];
            worker.body.Add(IrCode.If(Not(worker.Holds(Get(value), eventual)),
                new IrStatement.Trap(TrapCode.TypeMismatch, $"This value is not of type '{text}', which is what it is read as here.")));
            worker.body.Add(new IrStatement.Return(task.TaskResult() == IrType.Void ? null : worker.Fit(Get(value), task.TaskResult())));
            return worker.Helper("promised", task, [source], true);
        }

        // spec: VM-FIBER-006(3)
        // A reaction is queued on its first argument. Its join therefore takes no extra turn.
        // spec: CMP-HIL-021(4)
        private IrExpression Reaction(Op op, string name)
        {
            var task = TypeOf(op.Result!.Type);
            if (task.Kind != IrTypeKind.Task) throw new NotYetException("a reaction without a promise result");
            var args = Arguments(op);
            if (name == "Promise.reject") return Reject(task, args.FirstOrDefault() ?? new IrExpression.Null(Any));
            var worker = new FunctionLowering(owner, function) { here = here };
            var source = Receiver(op.Operands[0]);
            if (source.Type.Kind != IrTypeKind.Task) throw new NotYetException("a reaction on a possible promise");
            var input = worker.Local("source", source.Type);
            var handlers = args.Select(a => a is IrExpression.Null ? null : worker.Local("handler", a.Type)).ToArray();
            var first = handlers.FirstOrDefault();
            var failed = name == "Promise.catch" ? first : name == "Promise.then" ? handlers.ElementAtOrDefault(1) : null;
            if (name != "Promise.finally" && op.Parts.Any(p => ReturnsLike(p.Value)))
            {
                worker.Destination(task);
                worker.React(name, task.TaskResult(), input, first, failed);
                return StartResult(worker, name, [source, .. args.Where(a => a is not IrExpression.Null)], true);
            }
            worker.React(name, task.TaskResult(), input, first, failed);
            return worker.Helper(name, task, [source, .. args.Where(a => a is not IrExpression.Null)], true);
        }

        // spec: CMP-HIL-026(2). A reaction belongs to one call, even after it resumes.
        private IrExpression Helper(string name, IrType task, IrExpression[] args, bool reaction)
        {
            int id = owner.Reserve();
            owner.functions[id] = new IrFunction("<>" + name + id, IrFunctionKind.Free, null, args.Length, [.. locals], task, [.. body])
                { IsAsync = true, IsReaction = reaction, Span = owner.project?.Span(here) };
            return IrCode.Call(id, task, args);
        }

        // spec: TS-VALUE-011(21), TS-ASYNC-005(24). A void
        // signature lets the caller ignore a result. A reaction must
        // observe it, including a returned promise. Check the closure
        // for a value entry before calling through the void signature.
        // spec: CMP-HIL-021(5)
        private IrExpression RunHandler(IrLocal handler, IrExpression[] args)
        {
            var call = Apply(Fit(Get(handler), handler.Type.NonNull()), args);
            return call is IrExpression.CallValue original && call.Type == IrType.Void ? ObservedVoid(original) : call;
        }

        // spec: TS-VALUE-011(21). A void view lets the caller ignore
        // the result. It cannot make a hidden value disappear.
        private IrExpression.Let ObservedVoid(IrExpression.CallValue original)
        {
            var signature = original.Callee.Type.Index;
            var type = owner.Signature(owner.signatures[signature].Parameters, Any, owner.rest.Contains(signature));
            var held = Local("observed", original.Callee.Type);
            var closure = Fit(Get(held), Any);
            return new IrExpression.Let(held, original.Callee, Cond(new IrExpression.HasType(closure, type),
                new IrExpression.CallValue(new IrExpression.Narrow(closure, type), original.Arguments, Any),
                BoxResult(original with { Callee = Get(held) })));
        }

        // spec: CMP-HIL-021(6)
        private void React(string name, IrType result, IrLocal input, IrLocal? first, IrLocal? failed)
        {
            var joined = new IrExpression.Await(Get(input));
            var success = joined.Type == IrType.Void ? null : Local("value", joined.Type);
            IrStatement join = success == null ? Do(joined) : Set(success, joined);
            if (name == "Promise.finally" && first != null)
            {
                owner.ErrorClass("Error");
                IrExpression effect = RunHandler(first, []);
                if (MayHideThen(effect))
                    effect = WithoutThen(effect);
                IrStatement turn = Do(new IrExpression.Suspend(Num(0)));
                ImmutableArray<IrStatement> cleanup;
                if (effect.Type.Kind == IrTypeKind.Object || effect.Type.Kind == IrTypeKind.Task && effect.Type.IsNullable)
                {
                    // A synchronous throw bypasses the turns. A rejected cleanup still
                    // takes the forwarding turn before replacing the original failure.
                    var held = Local("cleanup", Any);
                    var wait = new IrExpression.AwaitAny(new IrExpression.Narrow(Get(held), IrType.Object), TakesTurn: true);
                    cleanup = [Set(held, Fit(effect, Any)), IfElse(new IrExpression.HasType(Get(held), owner.Promise(Any)),
                        [new IrStatement.Try([Do(wait)], null, [turn]) { FinallyKind = IrFinallyKind.Handler }], [turn, turn])];
                }
                else if (effect.Type.Kind == IrTypeKind.Task)
                {
                    var task = Local("cleanup", effect.Type);
                    cleanup = [Set(task, effect), new IrStatement.Try([Do(Await(Get(task)))], null, [turn]) { FinallyKind = IrFinallyKind.Handler }];
                }
                else cleanup = [Do(effect), turn, turn];
                if (first.Type.IsNullable)
                    cleanup = [new IrStatement.If(Not(new IrExpression.IsNull(Get(first))), cleanup, [])];
                body.Add(new IrStatement.Try([join], null, cleanup) { FinallyKind = IrFinallyKind.Handler });
            }
            else if (failed != null)
            {
                // Only the join is protected. An exception from the success handler rejects the next promise.
                caught = Local("failure", IrType.Of(owner.ErrorClass("Error")));
                var recovery = Complete(RunHandler(failed, [Caught()]), result);
                if (failed.Type.IsNullable)
                    recovery = [IrCode.If(new IrExpression.IsNull(Get(failed)), Again(caught)), .. recovery];
                body.Add(new IrStatement.Try([join], new IrCatch(null, caught, recovery), null));
            }
            else body.Add(join);
            var value = success == null ? new IrExpression.Null(Any) : Get(success);
            // spec: CMP-HIL-021(4). A missing handler forwards the
            // original outcome on this turn, without calling a function.
            if (name == "Promise.then" && first is { Type.IsNullable: true })
                body.Add(new IrStatement.If(new IrExpression.IsNull(Get(first)), Complete(value, result), []));
            body.AddRange(Complete(name == "Promise.then" && first != null ? RunHandler(first, [value]) : value, result));
        }

        private ImmutableArray<IrStatement> Complete(IrExpression value, IrType result, bool adopt = true)
        {
            if (destination != null) return Deliver(value);
            if (adopt && MayHideThen(value))
                value = WithoutThen(value);
            if (adopt && (value.Type.Kind == IrTypeKind.Object || value.Type.Kind == IrTypeKind.Task && value.Type.IsNullable))
            {
                // A handler returning T | Promise<T> takes the extra turns only for a promise.
                var saved = Local("outcome", Any);
                var task = owner.Promise(Any);
                return [Set(saved, Fit(value, Any)),
                    IfElse(new IrExpression.HasType(Get(saved), task),
                        Complete(Fit(Get(saved), task), result), Complete(Get(saved), result, false))];
            }
            if (value.Type.Kind == IrTypeKind.Task)
            {
                var adopted = Local("adopted", value.Type);
                var self = new IrExpression.ScalarBinary(IrScalarOperator.Equal, new IrExpression.TaskFiber(Get(adopted)),
                    Intrinsic(IntrinsicId.FiberCurrentId, IrType.I32), IrType.Boolean);
                var message = Text("Promise cycle");
                var error = Error("TypeError", [message]);
                return [Set(adopted, value), IrCode.If(self, new IrStatement.Throw(message, error)),
                    .. Complete(Await(new IrExpression.Suspend(Get(adopted))), result, false)];
            }
            if (result == IrType.Void) return [Do(value), new IrStatement.Return(null)];
            if (value.Type == IrType.Void) return [Do(value), Return(Fit(new IrExpression.Null(Any), result))];
            return [Return(Fit(value, result))];
        }
    }
}
