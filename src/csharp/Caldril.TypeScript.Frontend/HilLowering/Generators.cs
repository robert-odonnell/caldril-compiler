using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private IrType? stepType, iterator, asyncIterator;
    private IrType StepType() => stepType ??= IteratorClass("IteratorResultValue", new("done", IrType.Boolean), new("value", Any));
    private IrType ResumeType() => Signature([IrType.Number, Any], StepType());

    private IrType Iterator() => iterator ??= IteratorClass("GeneratorValue", new IrField("resume", ResumeType()));

    private IrType IteratorClass(string name, params IrField[] layout)
    {
        return IrType.Of(RuntimeClass("generators.ts", new(name, null, [.. layout], [])));
    }

    private IrType IteratorSubclass(string name, IrType parent)
    {
        var type = IrType.Of(classes.Count);
        classes.Add(new(name, parent.Index, classes[parent.Index].Fields, []));
        return type;
    }

    // spec: CMP-HIL-018(2). Only a loop in this module can ask its
    // own synchronous generator for an unobservable step. A delegate
    // may instead return an arbitrary object whose identity matters.
    private bool HasDelegates => delegates ??= AllOps.Any(p =>
        !p.Function.IsAsync && p.Op.Kind == OpKind.YieldAll);
    private IrType? frameGenerator;
    private IrType FrameGenerator() => !HasDelegates ? GeneratorClass() :
        frameGenerator ??= GeneratorSubclass("<>loopGenerator", GeneratorClass());

    private sealed partial class FunctionLowering
    {
        private IrExpression Resume(IrExpression it, int operation, IrExpression value)
        {
            if (it.Type == owner.asyncIterator)
                return Await(Request(it, Num(operation), value));
            if (it.Type != owner.Iterator()) throw new NotYetException("a different iterator protocol");
            return ReleaseResult(Apply(new IrExpression.GetField(it, 0, owner.ResumeType()), [Num(operation), value]));
        }

        // @caldril-difference TSD-100
        // spec: TS-ITERATION-004(14). An async-from-sync iterator first
        // resolves the value. The consumer then awaits the result object.
        private IrExpression.Suspend SyncValue(IrExpression item) => new IrExpression.Suspend(Await(item));

        // spec: TS-ITERATION-004(9), TS-ITERATION-004(10)
        // A rejected value closes a live sync iterator before the consumer
        // resumes. Do not await the close or let it replace the rejection.
        // spec: CMP-HIL-017(3)
        private IrExpression.Sequence ResolveItem(IrExpression value, IrExpression iterator, IrExpression active)
        {
            var item = Local("value", Any);
            var pending = Local("awaiting", IrType.Boolean);
            var outer = body;
            body = [];
            if (EndIteration(iterator, false) is { } close) body.Add(Do(close));
            var cleanup = new IrStatement.Try([.. body], new IrCatch(null, []), null);
            body = outer;
            var wait = Protected([Set(item, Await(Get(item))), Set(pending, False)], null,
                [IrCode.If(Get(pending), IrCode.If(active, cleanup), Do(Await(True)))]);
            return new([Set(item, Fit(value, Any)), Set(pending, True), wait],
                new IrExpression.Suspend(Get(item)));
        }

        // spec: CMP-HIL-017(2)
        private void Iterate(Op op, IrExpression source)
        {
            var waits = op.Name == "await of";
            // spec: CMP-HIL-017(1,2,4). For an erased synchronous source
            // the built-in array cursor is private to this loop. Keep its
            // position locally and skip opening an iterator for that arm.
            IrLocal? array = null, index = null, arraySource = null;
            if (!waits && source.Type.Kind == IrTypeKind.Object)
            {
                var saved = Local("source", Any);
                body.Add(Set(saved, Fit(source, Any)));
                source = Get(saved);
                array = Local("array", IrType.Boolean);
                index = Local("index", IrType.Number);
                body.Add(Set(array, Intrinsic(IntrinsicId.IsArray, IrType.Boolean, source)));
                body.Add(Set(index, Num(0)));
            }
            var opened = OpenIteration(source, waits, out var asynchronous);
            var (leave, next) = (nextLabel++, nextLabel++);
            labels[op.Detail!] = (leave, next);
            var it = Local("iterator", opened.Type);
            var setup = body;
            if (array != null) body = [];
            body.Add(Set(it, opened));
            IrLocal? inner = null;
            IrExpression advance;
            if (it.Type == owner.iterator)
            {
                inner = Local("local generator", IrType.Boolean);
                body.Add(Set(inner, new IrExpression.InstanceOf(Get(it), owner.FrameGenerator().Index)));
                var method = new IrExpression.GetField(Get(it), 0, owner.ResumeType());
                advance = Apply(method, [Cond(Get(inner), Num(-1), Num(0)), new IrExpression.Null(Any)]);
            }
            else advance = NextItem(Get(it), asynchronous);
            if (array != null)
            {
                var open = body;
                body = setup;
                // The identity of the array cannot change during iteration.
                // Narrow it once here, while keeping the length and item reads live.
                arraySource = Local("array source", IrType.Object);
                body.Add(new IrStatement.If(Get(array),
                    [Set(arraySource, new IrExpression.Narrow(source, IrType.Object))], [.. open]));
            }
            var step = Local("next", advance.Type);
            var pending = Local("closing", IrType.Boolean);
            body.Add(Set(pending, False));

            var done = Local("done", IrType.Boolean);
            var flag = StepMember(Get(step), "done");
            var tested = Local("flag", flag.Type);
            IrExpression value = StepMember(Get(step), "value");
            List<IrStatement> turn = [Set(step, advance)];
            if (inner != null && owner.HasDelegates)
            {
                // spec: TS-ITERATION-007(16). A suspended delegate
                // returns its own result. Observe done once here and
                // read value only when the consumer would do so.
                var wrapped = Local("delegated", IrType.Boolean);
                var original = new IrExpression.GetField(Get(step), 1, Any);
                turn.Add(Set(wrapped, new IrExpression.InstanceOf(Get(step), owner.DelegatedResult().Index)));
                var observed = Local("done property", Any);
                flag = Cond(Get(wrapped), new IrExpression.Let(observed, OpenStep(original, "done"), Truth(Get(observed))), flag);
                IrExpression read = waits ? Get(wrapped) : And(Get(wrapped), Not(Get(done)));
                value = Cond(read, OpenStep(original, "value"), value);
            }
            turn.Add(Set(tested, flag));
            turn.Add(Set(done, Truth(Get(tested))));
            if (inner != null)
            {
                // Copy out before any user code, including an await,
                // and do not keep the last yield alive in the frame.
                var current = Local("current", Any);
                turn.Add(Set(current, value));
                turn.Add(IrCode.If(Get(inner), new IrStatement.SetField(Get(step), 1, new IrExpression.Null(Any))));
                value = Get(current);
            }
            if (waits && !asynchronous)
            {
                var result = Local("value", Any);
                turn.Add(Set(result, ResolveItem(value, Get(it), Not(Get(done)))));
                value = Get(result);
            }
            turn.Add(IrCode.If(Get(done), new IrStatement.BreakTo(leave)));
            // spec: TS-ASSIGN-027(4). Erased generators can yield
            // lists. A read-only loop can consume their original slots.
            var item = Local("item", ReadList(op, value.Type, LoopItem(op, value.Type)));
            results[op.Item!.Id] = Get(item);
            // spec: TS-ITERATION-005(10). Reading value is still part
            // of the step. Only a departure from the body closes it.
            var readOnly = item.Type.IsArray && ReadsOnly(function, op.Item);
            turn.Add(Set(item, Fit(value, item.Type, readOnly)));
            turn.Add(Set(pending, True));
            if (array != null && index != null && arraySource != null)
            {
                // Re-read the length and slot after each visit, including
                // continue. No user return hook or step object on this arm.
                var list = Get(arraySource);
                var element = new IrExpression.ArrayGetObject(list, Get(index));
                turn = [new IrStatement.If(Get(array), [
                    IrCode.If(Not(Lt(Get(index), Length(list))), new IrStatement.BreakTo(leave)),
                    Set(item, Fit(element, item.Type, readOnly)),
                    Set(index, Add(Get(index), Num(1)))
                ], [.. turn])];
            }
            turn.Add(new IrStatement.Labelled(next, Apart(op.Regions[0].Body)));
            turn.Add(Set(pending, False));

            var loop = new IrStatement.Loop(True, [.. turn], []);
            var outer = body;
            body = [];
            var close = EndIteration(Get(it), asynchronous);
            if (waits && !asynchronous)
            {
                if (close is null) close = Await(True);
                else
                {
                    var last = Local("last", close.Type);
                    close = new IrExpression.Let(last, close, SyncValue(StepMember(Get(last), "value")));
                }
            }
            var iteration = new IrStatement.Labelled(leave, [loop]);
            var prepare = body;
            body = outer;
            if (close is null) body.Add(iteration);
            else CloseOnExit([iteration], Get(pending), [.. prepare, Do(close)]);
        }

        private IrExpression Yielded(Op op)
        {
            if (op.Operands.Count == 0) return new IrExpression.Null(Any);
            var value = function.IsAsync ? PlainAwait(op) : Value(op.Operands[0]);
            return Fit(value, Any);
        }

        private IrLocal? resumeInput;
        private readonly HashSet<IrStatement> pauses = new(ReferenceEqualityComparer.Instance);

        // spec: TS-ITERATION-001(11). Parameters run at the call.
        // The body starts on the first next with those very bindings.
        // spec: CMP-HIL-018(1)
        private bool BorrowFrame => !function.IsAsync &&
            (!owner.HasDelegates || !owner.StepsOf(function).Any(op => op.Kind == OpKind.YieldAll));

        private IrFunction Generator(int? home, bool withReceiver)
        {
            var type = function.IsAsync ? owner.AsyncIterator() : owner.Iterator();
            var result = owner.Result(function);
            if (result != type && result != IrType.Object) throw new NotYetException("a generator with an open result");
            var lower = new FunctionLowering(owner, function, through) { environment = environment };
            var request = lower.BuildResume(this);
            var instance = function.IsAsync ? type : BorrowFrame ? owner.FrameGenerator() : owner.GeneratorClass();
            body.Add(Return(Fit(new IrExpression.New(instance.Index, null, function.IsAsync ?
                [request, new IrExpression.InitializeObject(owner.queueType.Index, [])] : [request]), result)));
            var kind = environment is not null && !withReceiver ? IrFunctionKind.Closure :
                home is null ? IrFunctionKind.Free : IrFunctionKind.Method;
            // spec: TS-STATIC-015(9). Each inherited static entry
            // uses its own receiver, including the generator factory.
            var name = through == null ? function.Name : through.Name + "/" + function.Name;
            return new(name, kind, home, function.Parameters.Count + (withReceiver ? 1 : 0),
                [.. locals], result, [.. body]) { Namespace = [function.File] };
        }

        private IrExpression.Closure BuildResume(FunctionLowering factory)
        {
            var resume = owner.Reserve();
            var frame = owner.classes.Count;
            owner.classes.Add(null!);
            var env = owner.classes.Count;
            owner.classes.Add(new($"<>resume{resume}", null, [new("frame", IrType.Of(frame))], [],
                ClosureBody: resume));
            var closure = Local("this", IrType.Of(env));
            // spec: CMP-HIL-018(7). The published drain owns the fiber.
            var drains = function.IsAsync;
            var queue = drains ? Local("queue", owner.queueType) : null;
            var operation = resumeOperation = Local("operation", IrType.Number);
            var input = resumeInput = Local("input", Any);
            var state = new IrExpression.GetField(Get(closure), 0, IrType.Of(frame));
            var privateStep = BorrowFrame;
            var position = privateStep ? 2 : 0;
            var saved = new Dictionary<IrLocal, int>();
            List<IrFieldValue> values = [];
            IrLocal Save(IrLocal source)
            {
                var target = Local(source.Name, source.Type);
                var index = saved[target] = saved.Count * 2 + position + 1;
                values.Add(new(index, Get(source)));
                values.Add(new(index + 1, True));
                return target;
            }

            if (factory.self is { } context) self = Save(context);
            if (factory.receiverArgument is { } receiver) receiverArgument = Save(receiver);
            foreach (var (binding, local) in factory.variables) variables[binding] = Save(local);
            foreach (var (binding, local) in factory.shared) shared[binding] = Save(local);
            initialized.UnionWith(factory.initialized);
            StartForward();
            Steps(function.Body.Skip(function.ParameterSteps));
            var pc = Local("position", IrType.Number);
            var instructions = body;
            body = [];
            ThrowValue(Get(input));
            var reply = drains ? Local("reply", owner.StepType()) : null;
            var finish = nextLabel++;
            IrStatement Respond(IrExpression step)
            {
                if (reply != null) return IrCode.If(True, Set(reply, step), new IrStatement.BreakTo(finish));
                if (!privateStep || step is not IrExpression.New { Arguments: [var done, var value] }) return Return(step);
                // A public next always gets a fresh result. A private next
                // can return the frame itself through its two leading fields.
                return IfElse(Eq(Get(operation), Num(-1)),
                    [new IrStatement.SetField(state, 0, done), new IrStatement.SetField(state, 1, value),
                     Return(new IrExpression.Inject(state, owner.StepType()))], [Return(step)]);
            }
            var code = new ResumeBlocks(owner.StepType(), state, position, pc, saved, TurnValues(), pauses, delegated, operation, input,
                Local("completion", Any), IrType.Of(owner.ErrorClass("Error")), Local, [.. body], Respond);
            body = instructions;
            var start = code.Compile(body, -1);
            var dispatch = code.Run(start, function.IsAsync);
            if (!function.IsAsync)
            {
                // spec: TS-ITERATION-001(11)
                // A nested request fails before it can change the suspended position.
                // An escaping exception closes the generator just like a return.
                const string busy = "Generator is already running";
                var thrown = Fit(Error("TypeError", [Text(busy)]), IrType.Of(owner.ErrorClass("Error")));
                var running = Eq(new IrExpression.GetField(state, position, IrType.Number), Num(-2));
                dispatch = [
                    IrCode.If(running, new IrStatement.Throw(Text(busy), thrown)),
                    Protected([.. dispatch], null,
                        [IrCode.If(running, new IrStatement.SetField(state, position, Num(-1)))])
                ];
            }
            else if (drains) dispatch = Drain(queue!, operation, input, reply!, finish, dispatch);
            else PrepareReturn(dispatch, operation, input);
            var returned = drains ? owner.Promise(IrType.Void) : owner.StepType();
            // A method and its detached entry each have a resume body.
            var worker = NamedFunction(new($"{function.Name}/next{resume}", IrFunctionKind.Closure, env,
                drains ? 1 : 2, [.. locals], returned, [.. dispatch]) { IsAsync = drains }, saved);
            List<IrField> fields = [];
            if (privateStep)
            {
                fields.AddRange(owner.classes[owner.StepType().Index].Fields);
                values.Insert(0, new(1, new IrExpression.Null(Any)));
                values.Insert(0, new(0, False));
            }
            fields.Add(new("position", IrType.Number));
            foreach (var (local, index) in saved)
            {
                fields.Add(new("slot" + index, local.Type));
                fields.Add(new("set" + index, IrType.Boolean));
            }
            values.Insert(position, new(position, Num(start)));
            owner.functions[resume] = worker;
            owner.classes[frame] = new($"<>frame{frame}", privateStep ? owner.StepType().Index : null, [.. fields], []);
            var initial = new IrExpression.InitializeObject(frame, [.. values]);
            return new IrExpression.Closure(env, [initial], (drains ? owner.DrainType() : owner.ResumeType()).Index);
        }
    }
}
