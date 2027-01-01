using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    public IrExpression PromiseResolve(IrType task, IrExpression[] arguments) =>
        Invoke(Name("Promise.resolve", task), task, arguments, f =>
            arguments.Length == 0 ? [new IrStatement.Return(null)] : [Return(Get(f.Parameter("value", task.TaskResult())))], isAsync: true);

    // Promise.all over an array of tasks that nothing else holds. Sections 5 and 6: each input has a
    // reaction, registered at the call in input order. The first input that fails, in time, rejects the
    // result; the others run on, and their reactions take whatever they throw. The last one to be
    // fulfilled collects the values in input order.
    public IrExpression PromiseAllSnapshot(IrExpression tasks)
    {
        var itemType = tasks.Type.ElementType().TaskResult();
        var values = IrType.ArrayOf(itemType == IrType.Void ? IrType.Object.OrNull() : itemType);
        return Invoke(Name("Promise.all", tasks.Type), IrType.TaskOf(values), [tasks], f =>
        {
            var inputs = f.Parameter("tasks", tasks.Type);
            var i = f.Local("index", IrType.Number);
            return JoinAll(f, values, Length(Get(inputs)), Collect(Get(inputs)), (target, settlement, remaining) =>
            [
                Set(i, Num(0)),
                While(Lt(Get(i), Length(Get(inputs))),
                    Do(AllReaction("Promise.all.input", InputTask(IrCode.At(Get(inputs), Get(i))), target, settlement, remaining, [Get(inputs)], held => Collect(held[0]))),
                    Set(i, Add(Get(i), Num(1)))),
            ]);
        });

        // Every task has been fulfilled, so no await here suspends.
        IrExpression Collect(IrExpression held) => Invoke(Name("Promise.all.values", tasks.Type), values, [held], f =>
        {
            var inputs = f.Parameter("tasks", tasks.Type);
            var result = f.Local("result", values);
            var i = f.Local("index", IrType.Number);
            return
            [
                Set(result, ArrayOf(values.ElementType())), Set(i, Num(0)),
                While(Lt(Get(i), Length(Get(inputs))),
                    AppendSettled(result, IrCode.At(Get(inputs), Get(i))),
                    Set(i, Add(Get(i), Num(1)))),
                Return(Get(result)),
            ];
        });
    }

    // An input whose type admits a plain undefined, as Promise.all<undefined> does, holds null for one.
    private IrExpression InputTask(IrExpression input)
    {
        var type = input.Type with { IsNullable = false };
        if (type == input.Type)
            return input;
        var given = new IrExpression.Narrow(input, type);
        var result = type.TaskResult();
        return result != IrType.Void && !result.IsNullable ? given :
            Cond(new IrExpression.IsNull(input), PromiseResolve(type, result == IrType.Void ? [] : [new IrExpression.Null(result)]), given);
    }

    private IrStatement AppendSettled(IrLocal result, IrExpression task)
    {
        var value = new IrExpression.Await(InputTask(task));
        var element = result.Type.ElementType();
        IrExpression item = value.Type == IrType.Void ? new IrExpression.Sequence([Do(value)], new IrExpression.Null(element)) : value;
        return Do(new IrExpression.ArrayAppend(Get(result), ArrayOf(element, item)));
    }

    private static IEnumerable<IrStatement> JoinAll(IrFunctionBuilder f, IrType values, IrExpression count, IrExpression none,
        Func<IrExpression, IrExpression, IrExpression, IEnumerable<IrStatement>> register)
    {
        var target = f.Local("result", IrType.TaskOf(values));
        var settlement = f.Local("settlement", IrType.Settlement);
        var remaining = f.Local("remaining", IrType.ArrayOf(IrType.Number));
        return
        [
            Set(target, new IrExpression.PendingTask(target.Type, settlement)),
            Set(remaining, ArrayOf(IrType.Number, count)),
            If(Eq(count, Num(0)), Settle(Get(target), Get(settlement), none)),
            .. register(Get(target), Get(settlement), Get(remaining)),
            Return(Get(target)),
        ];
    }

    private IrExpression AllReaction(string name, IrExpression input, IrExpression target, IrExpression settlement, IrExpression remaining,
        IrExpression[] tasks, Func<IrExpression[], IrExpression> collect) =>
        Invoke(Name(name, input.Type), IrType.TaskOf(IrType.Void), [input, target, settlement, remaining, .. tasks], f =>
        {
            var source = Get(f.Parameter("source", input.Type));
            var result = Get(f.Parameter("target", target.Type));
            var claim = Get(f.Parameter("settlement", settlement.Type));
            var left = Get(f.Parameter("remaining", remaining.Type));
            IrExpression[] held = [.. tasks.Select((task, i) => Get(f.Parameter($"held{i}", task.Type)))];
            var end = new IrStatement.Return(null);
            return
            [
                If(new IrExpression.ForwardFault(result, claim, Claimed: false), end),
                new IrStatement.Try([Do(new IrExpression.Await(source))], new IrCatch(null, [Settle(result, claim, null), end]), null),
                Store(left, Num(0), Sub(IrCode.At(left, Num(0)), Num(1))),
                If(Eq(IrCode.At(left, Num(0)), Num(0)), Settle(result, claim, collect(held))),
                end,
            ];
        }, isReaction: true);

    // Without a value, the task takes the error being handled.
    private static IrStatement Settle(IrExpression task, IrExpression settlement, IrExpression? value) =>
        If(new IrExpression.ClaimTask(task, settlement), Do(new IrExpression.SettleTask(task, settlement, value, value is null)));
}
