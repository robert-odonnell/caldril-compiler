using System.Collections.Immutable;
using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ITERATION-001(11). Each yield resumes within the same
    // handlers. A return or break runs the finalizers it actually leaves.
    private sealed class ResumeBlocks(IrType step, IrExpression frame, int position, IrLocal pc, Dictionary<IrLocal, int> saved,
        HashSet<IrLocal> transient, HashSet<IrStatement> pauses, HashSet<IrStatement> delegated, IrLocal operation, IrLocal input, IrLocal output, IrType error,
        Func<string, IrType, IrLocal> local, ImmutableArray<IrStatement> raise,
        Func<IrExpression, IrStatement> respond)
    {
        private sealed record Cleanup(int Entry, IrLocal Destination, Cleanup? Outer);
        private readonly Dictionary<int, (int Entry, Cleanup? Scope)> targets = [];
        private readonly List<ImmutableArray<IrStatement>> blocks = [];
        private IrCatch? handler;
        private Cleanup? cleanup;

        private IrStatement Jump(int to) => Set(pc, Num(to));
        private IrStatement Result(IrExpression done, IrExpression value) =>
            respond(new IrExpression.New(step.Index, null, [done, value]));

        private ImmutableArray<IrStatement>? unwind;
        private IrLocal? pending;

        private ImmutableArray<IrStatement> Protect(params IrStatement[] body)
        {
            ImmutableArray<IrStatement> guarded = handler is null ? [.. body] : [new IrStatement.Try([.. body], handler, null)];
            // spec: VM-TRAP-003(1), CMP-HIL-018(4). A private fault
            // bypasses the guest catch. Leave it pending in a real VM
            // finally. A normal jump (including a handled throw) runs
            // the existing state machine cleanup instead.
            if (unwind is not { } last || body.Length == 0 ||
                body[^1] is not (IrStatement.Assign or IrStatement.Throw)) return guarded;
            pending ??= local("unwinding", IrType.Boolean);
            return [Set(pending, True), new IrStatement.Try(guarded.Add(Set(pending, False)), null,
                [new IrStatement.If(Get(pending), last, [])]) { FinallyKind = IrFinallyKind.Handler }];
        }

        private int Block(params IrStatement[] body)
        {
            blocks.Add(Protect(body));
            return blocks.Count - 1;
        }

        private ImmutableArray<IrStatement> Keep(IrLocal value)
        {
            if (transient.Contains(value)) return [];
            if (!saved.TryGetValue(value, out var slot)) saved[value] = slot = 2 * saved.Count + position + 1;
            return [new IrStatement.SetField(frame, slot, Get(value)), new IrStatement.SetField(frame, slot + 1, True)];
        }

        private int Leave(int next, Cleanup? until, Cleanup? scope) =>
            scope == until || scope is null ? next : Block([Set(scope.Destination, Num(Leave(next, until, scope.Outer))),
                .. Keep(scope.Destination), Jump(scope.Entry)]);

        // spec: CMP-HIL-026(2). Preserve the source of a rewritten return across cleanup.
        private int ReturnValue(IrExpression value, IrSpan? span)
        {
            if (cleanup is null) return Block(Result(True, value) with { Span = span });
            var finish = Block(Result(True, Get(output)) with { Span = span });
            return Block([Set(output, value) with { Span = span }, .. Keep(output), Jump(Leave(finish, null, cleanup))]);
        }

        private IrCatch Catch(IrLocal? message, IrLocal? payload, int entry)
        {
            List<IrStatement> save = [];
            if (message is not null) save.AddRange(Keep(message));
            if (payload is not null) save.AddRange(Keep(payload));
            return new(message, payload, [.. save, Jump(entry)]);
        }

        // spec: CMP-HIL-018(4)
        private int Protected(IrStatement.Try region, int next)
        {
            var outer = handler;
            var enclosing = cleanup;
            var previous = unwind;
            IrLocal? closing = null;
            // spec: CMP-HIL-018(4), VM-TRAP-007(2). Compiler-generated
            // catches rethrow the original report. Keep them in the VM
            // catch while running a cleanup that cannot yield a value.
            var lexical = region.Catch is { } caught && caught.Body.Any(Rethrows);
            if (region.Finally is { } last)
            {
                var destination = local("destination", IrType.Number);
                var after = Block(Set(pc, Get(destination)));
                cleanup = new(Compile(last, after), destination, enclosing);
                next = Leave(next, enclosing, cleanup);
                if (lexical)
                {
                    // A guest error takes the lexical cleanup below. A
                    // foreign fault can still require every outer cleanup.
                    closing = local("closing", IrType.Boolean);
                    last = [new IrStatement.If(Not(Get(closing)), last, [])];
                }
                else
                {
                    var message = local("message", IrType.String);
                    var payload = local("exception", error);
                    var rethrow = Block(new IrStatement.Throw(Get(message), Get(payload)));
                    handler = Catch(message, payload, Leave(rethrow, enclosing, cleanup));
                }
                // A private VM fault cannot resume a generator. Keep every
                // cleanup that can finish in this invocation, innermost first.
                // Nest actual finally handlers so a failing cleanup cannot
                // strand the outer resources.
                if (!last.IsEmpty && last.All(CanUnwind))
                    unwind = previous is { } tail
                        ? [new IrStatement.Try(last, null, tail) { FinallyKind = IrFinallyKind.Handler }]
                        : last;
            }
            if (region.Catch is { } rescue)
            {
                if (!lexical) handler = Catch(rescue.Message, rescue.Payload, Compile(rescue.Body, next));
                else
                {
                    ImmutableArray<IrStatement> body = closing == null ? rescue.Body.Add(Jump(next)) :
                        [Set(closing, True), new IrStatement.Try(rescue.Body, null, region.Finally) { FinallyKind = IrFinallyKind.Handler }];
                    handler = rescue with { Body = outer == null ? body : [new IrStatement.Try(body, outer, null)] };
                }
            }
            var start = Compile(region.Body, next);
            handler = outer;
            cleanup = enclosing;
            unwind = previous;
            return closing == null ? start : Block([Set(closing, False), .. Keep(closing), Jump(start)]);
        }

        private static bool Rethrows(IrStatement statement) => statement is IrStatement.Rethrow ||
            statement is IrStatement.If branch && (branch.Then.Any(Rethrows) || branch.Else.Any(Rethrows));

        private static bool CanUnwind(IrStatement statement) => statement switch
        {
            IrStatement.If branch => branch.Then.All(CanUnwind) && branch.Else.All(CanUnwind),
            IrStatement.Try region => region.Body.All(CanUnwind) && (region.Catch == null || region.Catch.Body.All(CanUnwind)) &&
                (region.Finally == null || region.Finally.Value.All(CanUnwind)),
            IrStatement.Throw or IrStatement.Rethrow or IrStatement.Trap => true,
            _ => Straight(statement),
        };

        // spec: TS-ITERATION-001(11). A guard can throw to the
        // enclosing handler but cannot suspend. Keep it with its read.
        private static bool Straight(IrStatement statement) => statement switch
        {
            IrStatement.Assign or IrStatement.SetField or IrStatement.Evaluate or
                IrStatement.ArraySet or IrStatement.ShapeSet => true,
            IrStatement.If { Then: [IrStatement.Throw or IrStatement.Trap], Else.IsEmpty: true } => true,
            _ => false,
        };

        internal int Compile(IReadOnlyList<IrStatement> body, int next)
        {
            for (int i = body.Count - 1; i >= 0; --i)
            {
                var statement = body[i];
                switch (statement)
                {
                    case IrStatement.Labelled label:
                        targets[label.Label] = (next, cleanup);
                        next = Compile(label.Body, next);
                        break;
                    case IrStatement.BreakTo leave:
                        var target = targets[leave.Label];
                        next = Leave(target.Entry, target.Scope, cleanup);
                        break;
                    case IrStatement.Loop loop:
                        var test = Block();
                        var turn = Compile(loop.Body, Compile(loop.Step, test));
                        blocks[test] = Protect(IfElse(loop.Condition, [Jump(turn)], [Jump(next)]) with { Span = loop.Span });
                        next = test;
                        break;
                    // spec: CMP-IR-036(2)
                    // A field and its assigned flag must be written in the same block.
                    case var _ when Straight(statement):
                        var last = i;
                        while (i > 0 && Straight(body[i - 1])) --i;
                        List<IrStatement> stores = [];
                        for (int j = i; j <= last; j++)
                        {
                            stores.Add(body[j]);
                            if (body[j] is IrStatement.Assign set) stores.AddRange(Keep(set.Target));
                        }
                        next = Block([.. stores, Jump(next)]);
                        break;
                    case IrStatement.If branch:
                        next = Block(IfElse(branch.Condition, [Jump(Compile(branch.Then, next))],
                            [Jump(Compile(branch.Else, next))]) with { Span = branch.Span });
                        break;
                    case IrStatement.Return result when delegated.Contains(statement):
                        next = Block(new IrStatement.SetField(frame, position, Num(next)), respond(result.Value!) with { Span = statement.Span });
                        break;
                    case IrStatement.Return result when pauses.Contains(statement):
                        var resume = Block(IfElse(Eq(Get(operation), Num(2)), raise,
                            [IfElse(Eq(Get(operation), Num(1)), [Jump(ReturnValue(Get(input), result.Span))], [Jump(next)])]) with { Span = result.Span });
                        var yielded = local("yielded", IrType.Object.OrNull());
                        next = Block(Set(yielded, result.Value!) with { Span = statement.Span },
                            new IrStatement.SetField(frame, position, Num(resume)),
                            Result(False, Get(yielded)) with { Span = result.Span });
                        break;
                    case IrStatement.Return result:
                        next = ReturnValue(result.Value!, result.Span);
                        break;
                    case IrStatement.Try region:
                        next = Protected(region, next);
                        break;
                    case IrStatement.Throw:
                        next = Block(statement);
                        break;
                    default:
                        next = Block(statement, Jump(next));
                        break;
                }
            }
            return next;
        }

        // spec: CMP-HIL-018(3)
        internal List<IrStatement> Run(int start, bool async)
        {
            List<IrStatement> run =
            [
                Set(pc, new IrExpression.GetField(frame, position, IrType.Number)),
                new IrStatement.SetField(frame, position, Num(async ? -1 : -2)),
                If(Or(Eq(Get(pc), Num(start)), Lt(Get(pc), Num(0))),
                    IfElse(Eq(Get(operation), Num(2)), raise, [If(Eq(Get(operation), Num(1)), Result(True, Get(input)))])),
            ];
            foreach (var (value, index) in saved)
                run.Add(If(new IrExpression.GetField(frame, index + 1, IrType.Boolean),
                    Set(value, new IrExpression.GetField(frame, index, value.Type))));
            // The next block can precede this one. Return to the
            // dispatch table instead of scanning all remaining tests.
            run.Add(new IrStatement.Loop(Ge(Get(pc), Num(0)),
                [.. blocks.Select((b, i) => new IrStatement.If(Eq(Get(pc), Num(i)), b.Add(new IrStatement.Continue()), []))], []));
            run.Add(Result(True, new IrExpression.Null(IrType.Object.OrNull())));
            return run;
        }
    }
}
