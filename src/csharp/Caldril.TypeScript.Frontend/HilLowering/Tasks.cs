using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private bool tasks;
    private bool? thenGetter;
    private bool ThenGetter => thenGetter ??= accessorNames.Contains("then") ||
        byName.Values.Any(c => c.Functions.Any(f => f.Member == "then" && f.Kind == FunctionKind.Getter));

    // spec: CMP-HIL-020(1)
    private IrType Promise(IrType result)
    {
        tasks = true;
        if (result.Kind == IrTypeKind.Task) throw new NotYetException("nested promises");
        return IrType.TaskOf(result);
    }

    private sealed partial class FunctionLowering
    {
        // Module bodies already run on the main fiber.
        private bool Async => function.IsAsync && function.Kind != FunctionKind.Module;

        // spec: CMP-HIL-021(1)
        private IrExpression Await(IrExpression value, bool checkedThen = false)
        {
            if (!checkedThen && MayHideThen(value)) return CheckedAwait(value);
            owner.tasks = true;
            return value.Type switch
            {
                { Kind: IrTypeKind.Task, IsNullable: false } => new IrExpression.Await(value, TakesTurn: true),
                { Kind: IrTypeKind.Object or IrTypeKind.Task } => AwaitUnknown(value),
                _ => new IrExpression.Suspend(value),
            };
        }

        // A union can contain tasks with different result types. Only test the tag here.
        private IrExpression.Let AwaitUnknown(IrExpression value)
        {
            var held = Local("awaited", Any);
            return new IrExpression.Let(held, Fit(value, Any),
                Cond(new IrExpression.HasType(Get(held), IrType.TaskOf(IrType.Void)),
                    new IrExpression.AwaitAny(new IrExpression.Narrow(Get(held), IrType.Object), TakesTurn: true),
                    new IrExpression.Suspend(Get(held))));
        }

        private IrLocal? resolution;
        private int resolveExit;
        private IrLocal? adopted;
        private int exit;

        private bool MayFallThrough()
        {
            var result = function.Result.Shape!.Value;
            if (Async && result.Arms.SingleOrDefault() is Hil.HilShapes.Builtin { Arguments: [var item] }) result = item;
            return result.Arms.Contains(Caldril.Shapes.Ty.Undefined);
        }

        // spec: TS-ASYNC-001(8). Inspect the result once. A plain
        // value returns immediately. Only a task takes the extra turns.
        private void Finish(Operand operand)
        {
            var value = Value(operand);
            // spec: TS-ASYNC-001(8,69). A getter runs after finally
            // and cannot be caught by the function returning the object.
            if (destination != null || Async && owner.ThenGetter && MayHideThen(value))
            {
                if (resolution == null)
                {
                    resolution = Local("resolution", Any);
                    resolveExit = nextLabel++;
                }
                body.Add(Set(resolution, BoxResult(value)));
                body.Add(new IrStatement.BreakTo(resolveExit));
                return;
            }
            FinishValue(value, operand.TypeOf.May(Kinds.Object));
        }

        private void FinishValue(IrExpression value, bool possibleTask)
        {
            if (Async && MayHideThen(value)) value = WithoutThen(value);
            if (Async && (value.Type is { Kind: IrTypeKind.Task, IsNullable: true } ||
                value.Type.Kind == IrTypeKind.Object && possibleTask))
            {
                var held = Local("outcome", Any);
                body.Add(Set(held, Fit(value, Any)));
                var task = owner.Promise(Any);
                body.Add(IrCode.If(Not(new IrExpression.HasType(Get(held), task)),
                    new IrStatement.Return(Returned == IrType.Void ? null : Fit(Get(held), Returned))));
                value = Fit(Get(held), task);
            }
            if (Async && value.Type.Kind == IrTypeKind.Task)
            {
                if (adopted is null)
                {
                    adopted = Local("result", value.Type);
                    exit = nextLabel++;
                }
                body.Add(Set(adopted, Fit(value, adopted.Type)));
                body.Add(new IrStatement.BreakTo(exit));
                return;
            }
            // spec: VM-LAYOUT-011(5). A function may publish a
            // wider list when its callers only read the result.
            var read = Returned.IsArray && value.Type != Returned &&
                (ReadonlyList(function.Result) && ReadsResult() ||
                    DirectArrowCall(function) is var (caller, result) && ReadsOnly(caller, result));
            body.Add(new IrStatement.Return(Returned == IrType.Void ? null : Fit(value, Returned, read)));
        }

        // Adoption takes place after the function has left its catch and finally clauses.
        // spec: CMP-HIL-021(2)
        private void Adopt()
        {
            if (resolution != null)
            {
                body = [new IrStatement.Labelled(resolveExit, [.. body])];
                if (destination != null)
                {
                    body.AddRange(Deliver(Get(resolution)));
                    return;
                }
                FinishValue(Get(resolution), true);
            }
            if (adopted is null) return;
            if (Returned == IrType.Void) body.Add(new IrStatement.Return(null));
            body = [new IrStatement.Labelled(exit, [.. body])];
            var value = Await(new IrExpression.Suspend(Get(adopted)));
            if (Returned == IrType.Void) body.Add(Do(value));
            else body.Add(Return(Fit(value, Returned)));
        }

        private IrExpression PromiseCall(Op op, string name)
        {
            var task = TypeOf(op.Result!.Type);
            if (task.Kind != IrTypeKind.Task) throw new NotYetException("a promise without its result");
            return ResolvePromise(name, task, Arguments(op), op.Parts is [var arg] && PromiseLike(arg.Value.TypeOf));
        }

        // spec: CMP-HIL-020(3)
        private IrExpression ResolvePromise(string name, IrType task, IrExpression[] args, bool like = false)
        {
            var lib = owner.library;
            if (name == "Promise.resolve")
            {
                if (args.Length == 0 && task.TaskResult() == Any)
                    return lib.PromiseResolve(task, [new IrExpression.Null(Any)]);
                if (args is [var source])
                {
                    if (source.Type is { Kind: IrTypeKind.Task, IsNullable: false }) return Fit(source, task);
                    if (source.Type.Kind is IrTypeKind.Object or IrTypeKind.Task)
                    {
                        var held = Local("source", Any);
                        var plain = like ? ResolveLike(task, Get(held)) : ResolvePlain(task, Get(held));
                        return new IrExpression.Let(held, Fit(source, Any),
                            Cond(new IrExpression.HasType(Get(held), task), Fit(Get(held), task), plain));
                    }
                }
                if (task.TaskResult() == IrType.Void) return lib.PromiseResolve(task, []);
                if (args is [var item]) return like ? ResolveLike(task, item) : ResolvePlain(task, item);
            }
            throw new NotYetException(name + " with these arguments");
        }
    }
}
