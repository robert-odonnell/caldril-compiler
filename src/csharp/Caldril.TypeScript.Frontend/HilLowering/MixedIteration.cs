using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private IrType? streamSource;

    private IrType StreamSource()
    {
        if (streamSource is { } found) return found;
        var type = IrType.Of(classes.Count);
        classes.Add(new("<>source", null, [new("iterator", Any), new("async", IrType.Boolean)], []));
        streamSource = type;
        return type;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-004(28), TS-ITERATION-006(15)
        // The source selects the protocol once. A sync item is resolved
        // before the consumer awaits the iterator result.
        private IrExpression.Sequence MixedStep(IrExpression opened, int method, IrExpression? sent)
        {
            var waits = opened.Type == owner.streamSource;
            var iterator = waits ? new IrExpression.GetField(opened, 0, Any) : opened;
            var sync = new IrExpression.HasType(iterator, owner.Iterator());
            var stream = waits ? new IrExpression.HasType(iterator, owner.AsyncIterator()) : False;
            var known = Or(sync, stream);
            var input = sent ?? new IrExpression.Null(Any);
            var name = method switch { 1 => "return", 2 => "throw", _ => "next" };
            var fn = Local(name, Any);
            var read = KeyCall(sent is null ? KeyAction.Bind : KeyAction.Send, iterator, Text(name));
            // Capture next at opening. The other methods are looked up
            // on each request, and may be absent.
            if (method == 0) body.Add(IrCode.If(Not(known), Set(fn, read)));
            var user = CallBound(fn, sent);
            var result = Local("step", Any);
            var current = Get(result);
            var done = Local("done", Any);
            var value = OpenStep(current, "value");
            var present = Local("present", IrType.Boolean);
            var output = Local("reply", owner.StepType());
            var syncStep = Resume(new IrExpression.Narrow(iterator, owner.Iterator()), method, input);
            List<IrStatement> take = [];
            if (method != 0)
            {
                take.Add(IrCode.If(Not(known), Set(fn, read)));
                take.Add(Set(present, Cond(sync, new IrExpression.HasType(iterator, owner.GeneratorMarker()),
                    Cond(stream, True, Not(new IrExpression.IsNull(Get(fn)))))));
            }

            List<IrStatement> request = [];
            var readSync = Cond(sync, Fit(syncStep, Any), user);
            IrExpression converted = value;
            IrExpression asynchronous = False;
            if (waits)
            {
                asynchronous = new IrExpression.GetField(opened, 1, IrType.Boolean);
                var promise = Request(new IrExpression.Narrow(iterator, owner.AsyncIterator()), Num(method), input);
                var readAsync = Await(Cond(stream, Fit(promise, Any), user));
                request.Add(Set(result, Cond(asynchronous, readAsync, readSync)));
                var active = method == 1 ? False : Not(Truth(Get(done)));
                var resolved = ResolveItem(value, iterator, active);
                var readValue = sent is null ? Cond(Truth(Get(done)), new IrExpression.Null(Any), value) : value;
                converted = Cond(asynchronous, readValue, resolved);
            }
            else request.Add(Set(result, readSync));
            IrExpression pair = new IrExpression.New(output.Type.Index, null, [Truth(Get(done)), converted]);
            if (!waits && sent != null) pair = KeepResult(current, Truth(Get(done)), pair);
            request.Add(Set(done, OpenStep(current, "done")));
            request.Add(Set(output, Cond(waits ? asynchronous : True, Cond(new IrExpression.HasType(current, output.Type),
                new IrExpression.Narrow(current, output.Type), pair), pair)));
            if (method == 0) take.AddRange(request);
            else
            {
                List<IrStatement> missing = [];
                if (method == 1)
                {
                    // spec: TS-ITERATION-002(16). A delegated return
                    // awaits its argument even on an async iterator.
                    if (waits && sent != null) input = Await(input);
                    else if (waits) missing.Add(IrCode.If(Not(asynchronous), Do(Await(True))));
                    missing.Add(Set(output, new IrExpression.New(output.Type.Index, null, [True, input])));
                }
                else
                {
                    missing.Add(Do(MixedStep(opened, 1, null)));
                    var message = Text("Iterator has no throw method");
                    missing.Add(owner.TypeError(message));
                }
                take.Add(IfElse(Get(present), [.. request], [.. missing]));
            }
            return new IrExpression.Sequence([.. take], Get(output));
        }
    }
}
