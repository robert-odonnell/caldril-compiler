using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Async functions and await in the backend
// (engineering/typescript-evolution/phase-3/08-async.html), built in IR.
//
// Calling an async function runs its body at once, up to its first stop, and
// returns its task (VM-FIBER-006(6)).
public sealed class AsyncTests
{
    private static readonly IrType NumberTask = IrType.TaskOf(IrType.Number);
    private static readonly IrType StringTask = IrType.TaskOf(IrType.String);
    private static readonly IrType VoidTask = IrType.TaskOf(IrType.Void);

    // async function twice(x: number): Promise<number> { return x * 2; }
    // console.log(await twice(21));
    [Fact]
    public async Task AwaitGivesTheTaskResult()
    {
        var output = await RunAsync(std =>
        {
            var x = new IrLocal(0, "x", IrType.Number);
            var twice = Async("twice", IrType.Number, [x], 1,
                new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Multiply, Local(x), Number(2), IrType.Number)));
            var main = Entry(Println(std, Text(new IrExpression.Await(Call(1, NumberTask, Number(21))))));
            return Program(std, [], [main, twice], []);
        });
        Assert.Equal("42\n", output);
    }

    // A task's result keeps its nullability (Ir/Unions.cs), and a task of
    // `string | null` is a different task type from a task of `string`:
    //   async function maybe(present: boolean): Promise<string | null> { return present ? "here" : null; }
    //   async function sure(): Promise<string> { return "sure"; }
    //   for (const p of [true, false]) { const r = await maybe(p); console.log(r === null ? "absent" : r); }
    //   console.log(await sure());
    [Fact]
    public async Task ANullableResultStaysNullableThroughATask()
    {
        var nullableString = IrType.String.OrNull();
        Assert.Equal(nullableString, IrType.TaskOf(nullableString).TaskResult());
        Assert.NotEqual(IrType.TaskOf(IrType.String), IrType.TaskOf(nullableString));
        var output = await RunAsync(std =>
        {
            var present = new IrLocal(0, "present", IrType.Boolean);
            var maybe = Async("maybe", nullableString, [present], 1,
                new IrStatement.Return(new IrExpression.Conditional(Local(present),
                    new IrExpression.Inject(String("here"), nullableString), new IrExpression.Null(nullableString))));
            var sure = Async("sure", IrType.String, [], 0, new IrStatement.Return(String("sure")));
            IrStatement Show(bool flag)
            {
                var awaited = new IrLocal(0, "r", nullableString);
                return new IrStatement.Assign(awaited, Await(Call(1, IrType.TaskOf(nullableString), new IrExpression.Boolean(flag))));
            }
            var r = new IrLocal(0, "r", nullableString);
            IrStatement Print2() => Println(std, new IrExpression.Conditional(new IrExpression.IsNull(Local(r)),
                String("absent"), new IrExpression.Narrow(Local(r), IrType.String)));
            var main = Entry([r], Show(true), Print2(), Show(false), Print2(),
                Println(std, Await(Call(2, StringTask))));
            return Program(std, [], [main, maybe, sure], []);
        });
        Assert.Equal("here\nabsent\nsure\n", output);
    }

    // A task's result is any value: a number, a boolean, a string or an
    // object built inside the task, a function value, or nothing.
    [Fact]
    public async Task AwaitGivesTheResultOfEveryKind()
    {
        var output = await RunAsync(std =>
        {
            var box = new IrClass("Box", null, [new IrField("n", IrType.Number)], []);
            var adderEnvironment = new IrClass("<>env1", null, [new IrField("k", IrType.Number)], [], ClosureBody: 7);
            var adderType = new IrFunctionType([IrType.Number], IrType.Number);

            var s = new IrLocal(0, "s", IrType.String);
            var n = new IrLocal(0, "n", IrType.Number);
            var k = new IrLocal(0, "k", IrType.Number);
            var environment = new IrLocal(0, "<>env", IrType.Of(1));
            var x = new IrLocal(1, "x", IrType.Number);
            IrFunction[] functions =
            [
                Entry(
                    Println(std, Text(Await(Call(1, NumberTask)))),
                    Println(std, new IrExpression.Conditional(Await(Call(2, IrType.TaskOf(IrType.Boolean))), String("true"), String("false"))),
                    Println(std, Await(Call(3, StringTask, String("hi")))),
                    Println(std, Text(new IrExpression.GetField(Await(Call(4, IrType.TaskOf(IrType.Of(0)), Number(7))), 0, IrType.Number))),
                    new IrStatement.Evaluate(Await(Call(5, VoidTask))),
                    Println(std, Text(new IrExpression.CallValue(Await(Call(6, IrType.TaskOf(IrType.FunctionOf(0)), Number(10))), [Number(5)], IrType.Number)))),
                Async("number", IrType.Number, [], 0, new IrStatement.Return(Number(1.5))),
                Async("boolean", IrType.Boolean, [], 0, new IrStatement.Return(new IrExpression.Boolean(true))),
                Async("text", IrType.String, [s], 1, new IrStatement.Return(Concat(Local(s), String("!")))),
                Async("box", IrType.Of(0), [n], 1, new IrStatement.Return(new IrExpression.New(0, null, [Local(n)]))),
                Async("nothing", IrType.Void, [], 0, Println(std, String("void task ran")), new IrStatement.Return(null)),
                Async("adder", IrType.FunctionOf(0), [k], 1, new IrStatement.Return(new IrExpression.Closure(1, [Local(k)], 0))),
                new IrFunction("<>closure7", IrFunctionKind.Closure, 1, 1, [environment, x], IrType.Number,
                    [new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Add, Local(x),
                        new IrExpression.GetField(Local(environment), 0, IrType.Number), IrType.Number))]),
            ];
            return Program(std, [box, adderEnvironment], [.. functions], [adderType]);
        });
        Assert.Equal("1.5\ntrue\nhi!\n7\nvoid task ran\n15\n", output);
    }

    // async function work(name: string): Promise<number> {
    //   console.log("body of " + name); return 1;
    // }
    // console.log("before call");
    // const p = work("a");
    // console.log("after call");
    // console.log("awaited " + await p);
    //
    [Fact]
    public async Task TheBodyRunsAtTheCallUpToItsFirstAwait()
    {
        var output = await RunAsync(std =>
        {
            var name = new IrLocal(0, "name", IrType.String);
            var work = Async("work", IrType.Number, [name], 1,
                Println(std, Concat(String("body of "), Local(name))),
                new IrStatement.Return(Number(1)));
            var p = new IrLocal(0, "p", NumberTask);
            var main = Entry([p],
                Println(std, String("before call")),
                new IrStatement.Assign(p, Call(1, NumberTask, String("a"))),
                Println(std, String("after call")),
                Println(std, Concat(String("awaited "), Text(Await(Local(p))))));
            return Program(std, [], [main, work], []);
        });
        Assert.Equal("before call\nbody of a\nafter call\nawaited 1\n", output);
    }

    // async function tag(name: string): Promise<void> { console.log(name); }
    // const a = tag("a"); const b = tag("b"); tag("c");
    // console.log("main");
    // await b; console.log("b done");
    // await a; console.log("a done");
    // tag("late"); console.log("main ends");
    //
    // Each task runs at its call, awaited or not; awaiting a finished task
    // returns at once.
    [Fact]
    public async Task TasksRunInTheOrderTheyWereStartedAwaitedOrNot()
    {
        var output = await RunAsync(std =>
        {
            var name = new IrLocal(0, "name", IrType.String);
            var tag = Async("tag", IrType.Void, [name], 1, Println(std, Local(name)));
            var a = new IrLocal(0, "a", VoidTask);
            var b = new IrLocal(1, "b", VoidTask);
            var main = Entry([a, b],
                new IrStatement.Assign(a, Call(1, VoidTask, String("a"))),
                new IrStatement.Assign(b, Call(1, VoidTask, String("b"))),
                new IrStatement.Evaluate(Call(1, VoidTask, String("c"))),
                Println(std, String("main")),
                new IrStatement.Evaluate(Await(Local(b))),
                Println(std, String("b done")),
                new IrStatement.Evaluate(Await(Local(a))),
                Println(std, String("a done")),
                new IrStatement.Evaluate(Call(1, VoidTask, String("late"))),
                Println(std, String("main ends")));
            return Program(std, [], [main, tag], []);
        });
        Assert.Equal("a\nb\nc\nmain\nb done\na done\nlate\nmain ends\n", output);
    }

    // async function leaf(s: string) { return s + "1"; }
    // async function middle(s: string) { return (await leaf(s)) + "2"; }
    // async function top(s: string) { return (await middle(s)) + "3"; }
    // const t = top("0"); console.log(await t); console.log(await t);
    // async function fib(n: number): Promise<number> {
    //   return n < 2 ? n : (await fib(n - 1)) + (await fib(n - 2));
    // }
    // console.log(await fib(15));
    //
    // Each string is built on the task's own fiber.
    [Fact]
    public async Task AwaitsChainThroughTasksThatAwait()
    {
        var output = await RunAsync(std =>
        {
            var s = new IrLocal(0, "s", IrType.String);
            var n = new IrLocal(0, "n", IrType.Number);
            var t = new IrLocal(0, "t", StringTask);
            IrExpression Fib(IrExpression argument) => Await(Call(4, NumberTask, argument));
            IrFunction[] functions =
            [
                Entry([t],
                    new IrStatement.Assign(t, Call(3, StringTask, String("0"))),
                    Println(std, Await(Local(t))),
                    Println(std, Await(Local(t))),
                    Println(std, Text(Fib(Number(15))))),
                Async("leaf", IrType.String, [s], 1, new IrStatement.Return(Concat(Local(s), String("1")))),
                Async("middle", IrType.String, [s], 1, new IrStatement.Return(Concat(Await(Call(1, StringTask, Local(s))), String("2")))),
                Async("top", IrType.String, [s], 1, new IrStatement.Return(Concat(Await(Call(2, StringTask, Local(s))), String("3")))),
                Async("fib", IrType.Number, [n], 1, new IrStatement.Return(new IrExpression.Conditional(
                    new IrExpression.Binary(IrBinaryOperator.Less, Local(n), Number(2), IrType.Boolean),
                    Local(n),
                    new IrExpression.Binary(IrBinaryOperator.Add,
                        Fib(new IrExpression.Binary(IrBinaryOperator.Subtract, Local(n), Number(1), IrType.Number)),
                        Fib(new IrExpression.Binary(IrBinaryOperator.Subtract, Local(n), Number(2), IrType.Number)),
                        IrType.Number)))),
            ];
            return Program(std, [], [.. functions], []);
        });
        Assert.Equal("0123\n0123\n610\n", output);
    }

    // async function square(x: number) { return x * x; }
    // async function below(i: number, n: number) { return i < n; }
    // let total = 0;
    // for (let i = 0; i < 5; i++) total = total + await square(i);
    // console.log(total);
    // let i = 0;
    // while (await below(i, 3)) { console.log(i); i = i + 1; }
    // i = 0;
    // while (true) {
    //   i = i + 1;
    //   if (await below(i, 3)) continue;
    //   if (await below(5, i)) break;
    //   console.log(i);
    // }
    [Fact]
    public async Task AwaitRunsInLoopBodiesAndConditions()
    {
        var output = await RunAsync(std =>
        {
            var x = new IrLocal(0, "x", IrType.Number);
            var low = new IrLocal(0, "i", IrType.Number);
            var high = new IrLocal(1, "n", IrType.Number);
            var total = new IrLocal(0, "total", IrType.Number);
            var i = new IrLocal(1, "i", IrType.Number);
            IrExpression Below(IrExpression left, IrExpression right) => Await(Call(2, IrType.TaskOf(IrType.Boolean), left, right));
            IrStatement Increment() => new IrStatement.Assign(i, new IrExpression.Binary(IrBinaryOperator.Add, Local(i), Number(1), IrType.Number));
            IrFunction[] functions =
            [
                Entry([total, i],
                    new IrStatement.Assign(total, Number(0)),
                    new IrStatement.Assign(i, Number(0)),
                    new IrStatement.Loop(new IrExpression.Binary(IrBinaryOperator.Less, Local(i), Number(5), IrType.Boolean),
                        [new IrStatement.Assign(total, new IrExpression.Binary(IrBinaryOperator.Add, Local(total), Await(Call(1, NumberTask, Local(i))), IrType.Number))],
                        [Increment()]),
                    Println(std, Text(Local(total))),
                    new IrStatement.Assign(i, Number(0)),
                    new IrStatement.Loop(Below(Local(i), Number(3)), [Println(std, Text(Local(i))), Increment()], []),
                    new IrStatement.Assign(i, Number(0)),
                    new IrStatement.Loop(new IrExpression.Boolean(true),
                    [
                        Increment(),
                        new IrStatement.If(Below(Local(i), Number(3)), [new IrStatement.Continue()], []),
                        new IrStatement.If(Below(Number(5), Local(i)), [new IrStatement.Break()], []),
                        Println(std, Text(Local(i))),
                    ], [])),
                Async("square", IrType.Number, [x], 1, new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Multiply, Local(x), Local(x), IrType.Number))),
                Async("below", IrType.Boolean, [low, high], 2, new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Less, Local(low), Local(high), IrType.Boolean))),
            ];
            return Program(std, [], [.. functions], []);
        });
        Assert.Equal("30\n0\n1\n2\n3\n4\n5\n", output);
    }

    // async function accumulate(n: number): Promise<string> {
    //   let acc = n; let label = "x"; let shared = 0;
    //   const read = () => shared;
    //   acc = acc + await square(2);
    //   label = label + "y"; shared = shared + 10;
    //   acc = acc + await square(3);
    //   return label + " " + (acc + read());
    // }
    // const kept = "kept "; console.log(kept + await accumulate(1)); console.log(kept);
    //
    // The awaiting frame stays on its fiber while the fiber is parked, so its
    // locals, and the cell a closure shares with it, are simply still there.
    [Fact]
    public async Task LocalsAndCellsStayLiveAcrossAnAwait()
    {
        var output = await RunAsync(std =>
        {
            var cell = new IrClass("<>cell0", null, [new IrField("value", IrType.Number)], [], IsCell: true);
            var readEnvironment = new IrClass("<>env1", null, [new IrField("shared", IrType.Of(0))], [], ClosureBody: 3);
            var readType = new IrFunctionType([], IrType.Number);

            var x = new IrLocal(0, "x", IrType.Number);
            var n = new IrLocal(0, "n", IrType.Number);
            var acc = new IrLocal(1, "acc", IrType.Number);
            var label = new IrLocal(2, "label", IrType.String);
            var shared = new IrLocal(3, "shared", IrType.Of(0));
            var read = new IrLocal(4, "read", IrType.FunctionOf(0));
            var environment = new IrLocal(0, "<>env", IrType.Of(1));
            var kept = new IrLocal(0, "kept", IrType.String);
            IrExpression Value() => new IrExpression.GetField(Local(shared), 0, IrType.Number);
            IrExpression Plus(IrExpression left, IrExpression right) => new IrExpression.Binary(IrBinaryOperator.Add, left, right, IrType.Number);
            IrFunction[] functions =
            [
                Entry([kept],
                    new IrStatement.Assign(kept, String("kept ")),
                    Println(std, Concat(Local(kept), Await(Call(2, StringTask, Number(1))))),
                    Println(std, Local(kept))),
                Async("square", IrType.Number, [x], 1, new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Multiply, Local(x), Local(x), IrType.Number))),
                Async("accumulate", IrType.String, [n, acc, label, shared, read], 1,
                    new IrStatement.Assign(acc, Local(n)),
                    new IrStatement.Assign(label, String("x")),
                    new IrStatement.Assign(shared, new IrExpression.New(0, null, [Number(0)])),
                    new IrStatement.Assign(read, new IrExpression.Closure(1, [Local(shared)], 0)),
                    new IrStatement.Assign(acc, Plus(Local(acc), Await(Call(1, NumberTask, Number(2))))),
                    new IrStatement.Assign(label, Concat(Local(label), String("y"))),
                    new IrStatement.SetField(Local(shared), 0, Plus(Value(), Number(10))),
                    new IrStatement.Assign(acc, Plus(Local(acc), Await(Call(1, NumberTask, Number(3))))),
                    new IrStatement.Return(Concat(Local(label), Concat(String(" "),
                        Text(Plus(Local(acc), new IrExpression.CallValue(Local(read), [], IrType.Number))))))),
                new IrFunction("<>closure3", IrFunctionKind.Closure, 1, 0, [environment], IrType.Number,
                    [new IrStatement.Return(new IrExpression.GetField(
                        new IrExpression.GetField(Local(environment), 0, IrType.Of(0)), 0, IrType.Number))]),
            ];
            return Program(std, [cell, readEnvironment], [.. functions], [readType]);
        });
        Assert.Equal("kept xy 24\nkept \n", output);
    }

    // let count = 0;
    // const bump = async (by: number): Promise<number> => { count += by; return count; };
    // const p1 = bump(1); const p2 = bump(10);
    // console.log(count);
    // console.log(await p2); console.log(await p1); console.log(count);
    //
    // An async arrow is an async closure body; its cell is shared with the
    // caller. Both bodies have run when count is first read.
    [Fact]
    public async Task AnAsyncClosureSharesACellWithItsCaller()
    {
        var output = await RunAsync(std =>
        {
            var cell = new IrClass("<>cell0", null, [new IrField("value", IrType.Number)], [], IsCell: true);
            var bumpEnvironment = new IrClass("<>env1", null, [new IrField("count", IrType.Of(0))], [], ClosureBody: 1);
            var bumpType = new IrFunctionType([IrType.Number], NumberTask);

            var environment = new IrLocal(0, "<>env", IrType.Of(1));
            var by = new IrLocal(1, "by", IrType.Number);
            var count = new IrLocal(0, "count", IrType.Of(0));
            var bump = new IrLocal(1, "bump", IrType.FunctionOf(0));
            var p1 = new IrLocal(2, "p1", NumberTask);
            var p2 = new IrLocal(3, "p2", NumberTask);
            IrExpression Count() => new IrExpression.GetField(Local(count), 0, IrType.Number);
            var captured = new IrExpression.GetField(Local(environment), 0, IrType.Of(0));
            IrFunction[] functions =
            [
                Entry([count, bump, p1, p2],
                    new IrStatement.Assign(count, new IrExpression.New(0, null, [Number(0)])),
                    new IrStatement.Assign(bump, new IrExpression.Closure(1, [Local(count)], 0)),
                    new IrStatement.Assign(p1, new IrExpression.CallValue(Local(bump), [Number(1)], NumberTask)),
                    new IrStatement.Assign(p2, new IrExpression.CallValue(Local(bump), [Number(10)], NumberTask)),
                    Println(std, Text(Count())),
                    Println(std, Text(Await(Local(p2)))),
                    Println(std, Text(Await(Local(p1)))),
                    Println(std, Text(Count()))),
                new IrFunction("<>closure1", IrFunctionKind.Closure, 1, 1, [environment, by], NumberTask,
                [
                    new IrStatement.SetField(captured, 0, new IrExpression.Binary(IrBinaryOperator.Add,
                        new IrExpression.GetField(captured, 0, IrType.Number), Local(by), IrType.Number)),
                    new IrStatement.Return(new IrExpression.GetField(captured, 0, IrType.Number)),
                ]) { IsAsync = true },
            ];
            return Program(std, [cell, bumpEnvironment], [.. functions], [bumpType]);
        });
        Assert.Equal("11\n11\n1\n11\n", output);
    }

    // class Box { n: number }
    // let shared = new Box(0); let label = "none";
    // const fill = async (n: number): Promise<Box> => {
    //   const b = new Box(n); shared = b; label = "made " + n; return b;
    // };
    // const made = await fill(42);
    // console.log(shared.n); console.log(made === shared ? "same object" : "a copy");
    // console.log(label); made.n = 7; console.log(shared.n);
    //
    // The box and the string are built on the task's fiber and written into the caller's
    // cells and the task without copying, so the caller sees the very object the task built.
    [Fact]
    public async Task AValueATaskBuildsKeepsItsIdentityInASharedCell()
    {
        var output = await RunAsync(std =>
        {
            var box = new IrClass("Box", null, [new IrField("n", IrType.Number)], []);
            var boxCell = new IrClass("<>cell1", null, [new IrField("value", IrType.Of(0))], [], IsCell: true);
            var textCell = new IrClass("<>cell2", null, [new IrField("value", IrType.String)], [], IsCell: true);
            var fillEnvironment = new IrClass("<>env3", null,
                [new IrField("shared", IrType.Of(1)), new IrField("label", IrType.Of(2))], [], ClosureBody: 1);
            var boxTask = IrType.TaskOf(IrType.Of(0));
            var fillType = new IrFunctionType([IrType.Number], boxTask);

            var environment = new IrLocal(0, "<>env", IrType.Of(3));
            var n = new IrLocal(1, "n", IrType.Number);
            var b = new IrLocal(2, "b", IrType.Of(0));
            var shared = new IrLocal(0, "shared", IrType.Of(1));
            var label = new IrLocal(1, "label", IrType.Of(2));
            var fill = new IrLocal(2, "fill", IrType.FunctionOf(0));
            var made = new IrLocal(3, "made", IrType.Of(0));
            IrExpression SharedBox() => new IrExpression.GetField(Local(shared), 0, IrType.Of(0));
            IrExpression Captured(int field, int @class) => new IrExpression.GetField(Local(environment), field, IrType.Of(@class));
            IrFunction[] functions =
            [
                Entry([shared, label, fill, made],
                    new IrStatement.Assign(shared, new IrExpression.New(1, null, [new IrExpression.New(0, null, [Number(0)])])),
                    new IrStatement.Assign(label, new IrExpression.New(2, null, [String("none")])),
                    new IrStatement.Assign(fill, new IrExpression.Closure(3, [Local(shared), Local(label)], 0)),
                    new IrStatement.Assign(made, Await(new IrExpression.CallValue(Local(fill), [Number(42)], boxTask))),
                    Println(std, Text(new IrExpression.GetField(SharedBox(), 0, IrType.Number))),
                    Println(std, new IrExpression.Conditional(
                        new IrExpression.Binary(IrBinaryOperator.Equal, Local(made), SharedBox(), IrType.Boolean),
                        String("same object"), String("a copy"))),
                    Println(std, new IrExpression.GetField(Local(label), 0, IrType.String)),
                    new IrStatement.SetField(Local(made), 0, Number(7)),
                    Println(std, Text(new IrExpression.GetField(SharedBox(), 0, IrType.Number)))),
                new IrFunction("<>closure1", IrFunctionKind.Closure, 3, 1, [environment, n, b], boxTask,
                [
                    new IrStatement.Assign(b, new IrExpression.New(0, null, [Local(n)])),
                    new IrStatement.SetField(Captured(0, 1), 0, Local(b)),
                    new IrStatement.SetField(Captured(1, 2), 0, Concat(String("made "), Text(Local(n)))),
                    new IrStatement.Return(Local(b)),
                ]) { IsAsync = true },
            ];
            return Program(std, [box, boxCell, textCell, fillEnvironment], [.. functions], [fillType]);
        });
        Assert.Equal("42\nsame object\nmade 42\n7\n", output);
    }

    // class Counter { total: number; async add(by: number) { this.total += by; return this.total; } }
    // const c = new Counter(); console.log(await c.add(5)); console.log(await c.add(2)); console.log(c.total);
    [Fact]
    public async Task AnAsyncMethodRunsOnItsReceiver()
    {
        var output = await RunAsync(std =>
        {
            var counter = new IrClass("Counter", null, [new IrField("total", IrType.Number)], [1]);
            var self = new IrLocal(0, "this", IrType.Of(0));
            var by = new IrLocal(1, "by", IrType.Number);
            var c = new IrLocal(0, "c", IrType.Of(0));
            IrExpression Total() => new IrExpression.GetField(Local(self), 0, IrType.Number);
            IrExpression Add(double amount) => Await(new IrExpression.Call(new IrCallee.Virtual(0, 0, 1), [Local(c), Number(amount)], NumberTask));
            IrFunction[] functions =
            [
                Entry([c],
                    new IrStatement.Assign(c, new IrExpression.New(0, null, [Number(0)])),
                    Println(std, Text(Add(5))),
                    Println(std, Text(Add(2))),
                    Println(std, Text(new IrExpression.GetField(Local(c), 0, IrType.Number)))),
                new IrFunction("add", IrFunctionKind.Method, 0, 1, [self, by], NumberTask,
                [
                    new IrStatement.SetField(Local(self), 0, new IrExpression.Binary(IrBinaryOperator.Add, Total(), Local(by), IrType.Number)),
                    new IrStatement.Return(Total()),
                ]) { IsAsync = true },
            ];
            return Program(std, [counter], [.. functions], []);
        });
        Assert.Equal("5\n7\n7\n", output);
    }

    // const double = async (x: number) => x * 2;
    // const quad = async (x: number) => await double(await double(x));
    // console.log(await quad(3));
    //
    // An async arrow can await, here another async arrow it captured.
    [Fact]
    public async Task AnAsyncClosureCanAwait()
    {
        var output = await RunAsync(std =>
        {
            var doubleEnvironment = new IrClass("<>env0", null, [], [], ClosureBody: 1);
            var quadEnvironment = new IrClass("<>env1", null, [new IrField("double", IrType.FunctionOf(0))], [], ClosureBody: 2);
            var numberToTask = new IrFunctionType([IrType.Number], NumberTask);

            var doubleSelf = new IrLocal(0, "<>env", IrType.Of(0));
            var quadSelf = new IrLocal(0, "<>env", IrType.Of(1));
            var x = new IrLocal(1, "x", IrType.Number);
            var twice = new IrLocal(0, "double", IrType.FunctionOf(0));
            var quad = new IrLocal(1, "quad", IrType.FunctionOf(0));
            IrExpression Double(IrExpression argument) => Await(new IrExpression.CallValue(
                new IrExpression.GetField(Local(quadSelf), 0, IrType.FunctionOf(0)), [argument], NumberTask));
            IrFunction[] functions =
            [
                Entry([twice, quad],
                    new IrStatement.Assign(twice, new IrExpression.Closure(0, [], 0)),
                    new IrStatement.Assign(quad, new IrExpression.Closure(1, [Local(twice)], 0)),
                    Println(std, Text(Await(new IrExpression.CallValue(Local(quad), [Number(3)], NumberTask))))),
                new IrFunction("<>closure1", IrFunctionKind.Closure, 0, 1, [doubleSelf, x], NumberTask,
                    [new IrStatement.Return(new IrExpression.Binary(IrBinaryOperator.Multiply, Local(x), Number(2), IrType.Number))]) { IsAsync = true },
                new IrFunction("<>closure2", IrFunctionKind.Closure, 1, 1, [quadSelf, x], NumberTask,
                    [new IrStatement.Return(Double(Double(Local(x))))]) { IsAsync = true },
            ];
            return Program(std, [doubleEnvironment, quadEnvironment], [.. functions], [numberToTask]);
        });
        Assert.Equal("12\n", output);
    }

    // An unhandled AssertFail crosses the await with its own code.
    [Fact]
    public async Task AnUncaughtErrorInATaskIsThrownAgainByItsAwaiter()
    {
        var run = await Toolchain.EmitAndRunAsync(std => Program(std, [], [
            Entry(
                new IrStatement.Evaluate(Await(Call(1, NumberTask))),
                Println(std, String("after await"))),
            Failing(std)], []));
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("task body runs\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap AssertFail", run.StandardError, StringComparison.Ordinal);
    }

    // An error a task's body throws reaches the awaiter's own try, with its
    // message, and runs its finally (08-async.md section 6):
    //   async function fails(): Promise<number> { console.log("task body runs"); throw new Error("no luck"); }
    //   try { await fails(); console.log("not reached"); } catch (e) { console.log("caught " + e.message); }
    //   finally { console.log("finally"); }
    //   console.log("after");
    [Fact]
    public async Task AnErrorInATaskIsCaughtByTheAwaitersTry()
    {
        var output = await RunAsync(std =>
        {
            var fails = Async("fails", IrType.Number, [], 0,
                Println(std, String("task body runs")),
                new IrStatement.Throw(String("no luck")));
            var e = new IrLocal(0, "e", IrType.String);
            var main = Entry([e],
                new IrStatement.Try(
                    [new IrStatement.Evaluate(Await(Call(1, NumberTask))), Println(std, String("not reached"))],
                    new IrCatch(e, [Println(std, Concat(String("caught "), Local(e)))]),
                    [Println(std, String("finally"))]),
                Println(std, String("after")));
            return Program(std, [], [main, fails], []);
        });
        Assert.Equal("task body runs\ncaught no luck\nfinally\nafter\n", output);
    }

    // A trap in a task is a bug: a hard trap (@trap_raise, VM-TRAP-013), so it
    // ends the run from the task's own fiber with its code and message
    // (VM-TRAP-011(2)), and the awaiter's catch never sees it. Before
    // @trap_raise it was a THROW, which faulted the task's fiber only, and
    // the join then trapped as "fiber faulted (NullDeref)" without the message.
    [Fact]
    public async Task ATrapInATaskIsNotCaughtByTheAwaiter()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var traps = Async("traps", IrType.Number, [], 0,
                new IrStatement.Trap(TrapCode.NullDeref, "null is not assignable to 'Circle'"));
            var e = new IrLocal(0, "e", IrType.String);
            var main = Entry([e],
                new IrStatement.Try(
                    [new IrStatement.Evaluate(Await(Call(1, NumberTask)))],
                    new IrCatch(e, [Println(std, String("caught"))]),
                    null));
            return Program(std, [], [main, traps], []);
        }, expectedTrap: "NullDeref");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.StartsWith("trap NullDeref: null is not assignable to 'Circle'", run.StandardError, StringComparison.Ordinal);
    }

    // A trap in an awaited task ends the run with its own code: the awaiter's catch does not see it.
    // spec: VM-FIBER-005(4)
    [Fact]
    public async Task AnAwaitedFaultTrapsWithItsOwnCode()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var e = new IrLocal(0, "e", IrType.String);
            var main = Entry([e],
                new IrStatement.Try(
                    [new IrStatement.Evaluate(Await(Call(1, NumberTask))), Println(std, String("not reached"))],
                    new IrCatch(e, [Println(std, String("caught"))]),
                    null));
            return Program(std, [], [main, Faulting(std)], []);
        }, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("task body runs\n", run.StandardOutput.Replace("\r\n", "\n"));
        var report = run.StandardError.Replace("\r\n", "\n");
        Assert.StartsWith("trap TypeMismatch: value is not a number\nstack:\n", report, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidIntrinsic", report, StringComparison.Ordinal);
    }

    // The worker lets an escaping program error fault its fiber.
    [Fact]
    public async Task AnErrorATaskThrowsFailsTheRunWhenNobodyAwaitsIt()
    {
        var run = await Toolchain.EmitAndRunAsync(std => Program(std, [], [
            Entry(
                new IrStatement.Evaluate(Call(1, NumberTask)),
                Println(std, String("main ends"))),
            Async("fails", IrType.Number, [], 0,
                Println(std, String("task body runs")),
                new IrStatement.Throw(String("no luck")))], []));
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("task body runs\nmain ends\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains(": no luck\nstack:\n", run.StandardError.Replace("\r\n", "\n"), StringComparison.Ordinal);
        Assert.EndsWith("fiber 1 faulted and was never joined\n", run.StandardError.Replace("\r\n", "\n"), StringComparison.Ordinal);
    }

    // spec: VM-RELOC-001(2)
    [Fact]
    public async Task ATaskResultReachesItsAwaiterWithoutAHeaderFlag()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var s = new IrLocal(0, "s", IrType.String);
        var exclaim = Async("exclaim", IrType.String, [s], 1, new IrStatement.Return(Concat(Local(s), String("!"))));
        var image = ModuleEmitter.Emit(Program(std, [], [Entry(Println(std, Await(Call(1, StringTask, String("hi"))))), exclaim], []));
        var file = ModuleContentDigest.Serialize(image);
        Assert.Equal(3, file[6]);
        Assert.DoesNotContain(image.TypeLayouts.Values, static layout => layout.IsCell);

        foreach (var module in new[] { image, ModuleReader.Read(file) })
        {
            var run = await Toolchain.RunImageAsync(module);
            Assert.True(run.ExitCode == 0, run.StandardError);
            Assert.Equal("hi!\n", run.StandardOutput);
        }
    }

    // What the backend refuses, with an exception, rather than compile.
    [Fact]
    public async Task UnsupportedAsyncFormsAreRefused()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var point = new IrClass("Point", null, [], []);
        var self = new IrLocal(0, "this", IrType.Of(0));

        var constructor = new IrFunction("constructor", IrFunctionKind.Constructor, 0, 0, [self], IrType.Void, []) { IsAsync = true };
        // The IR verifier refuses both (CMP-IR-005(1)).
        Assert.Contains("A constructor cannot be async", Assert.Throws<Caldril.Core.CompilerInvariantException>(
            () => ModuleEmitter.Emit(Program(std, [point], [Entry(), constructor], []))).Message, StringComparison.Ordinal);

        var notTask = new IrFunction("f", IrFunctionKind.Free, null, 0, [], IrType.Number, [new IrStatement.Return(Number(1))]) { IsAsync = true };
        Assert.Contains("must return a task", Assert.Throws<Caldril.Core.CompilerInvariantException>(
            () => ModuleEmitter.Emit(Program(std, [], [Entry(), notTask], []))).Message, StringComparison.Ordinal);

        Assert.Throws<NotSupportedException>(() => IrType.TaskOf(NumberTask));
        Assert.Throws<NotSupportedException>(() => IrType.TaskOf(IrType.ExitCode));
        Assert.Throws<InvalidOperationException>(() => new IrExpression.Await(Number(1)));

        // Async templates are lowered since wave 7 (ModuleEmitter.Async.cs;
        // phase-3/30, section 7): GapSweepClassesTests runs them from source.

        var f = Async("f", IrType.Number, [], 0, new IrStatement.Return(Number(1)));
        foreach (var name in new[] { "<>Promise<Number>", "<>Promise", "<>Task" })
        {
            var reserved = new IrClass(name, null, [], []);
            Assert.Contains("reserved", Assert.Throws<NotSupportedException>(
                () => ModuleEmitter.Emit(Program(std, [reserved], [Entry(), f], []))).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TasksAreLocalToTheProgramThatUsesThem()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var f = Async("f", IrType.Number, [], 0, new IrStatement.Return(Number(1)));
        var consumer = Program(std, [], [Entry(), f], []);
        var linked = ModuleEmitter.Emit(consumer with { References = [] });
        Assert.Empty(linked.References);
        var task = Assert.Single(linked.Contract.Types, type => type.IntrinsicRole == ExportedIntrinsicTypeRole.Task);
        Assert.Equal(consumer.Identity, task.Type.Module);
        var run = await Toolchain.RunImageAsync(linked);
        Assert.True(run.ExitCode == 0, run.StandardError);

        var plain = ModuleEmitter.Emit(consumer with { Functions = [Entry()], References = [] });
        Assert.DoesNotContain(plain.Contract.Types, type => type.IntrinsicRole == ExportedIntrinsicTypeRole.Task);
    }

    // ---- helpers ------------------------------------------------------------

    private static ExecutableProgram Program(
        LinkedModule std, ImmutableArray<IrClass> classes, ImmutableArray<IrFunction> functions, ImmutableArray<IrFunctionType> functionTypes) =>
        BackendSmokeTests.Program(std, classes, functions, functionTypes);

    private static async Task<string> RunAsync(Func<LinkedModule, ExecutableProgram> build, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.EmitAndRunAsync(build, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // The module's entry point, function 0.
    private static IrFunction Entry(params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, [.. body]);

    private static IrFunction Entry(ImmutableArray<IrLocal> locals, params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, locals, IrType.ExitCode, [.. body]);

    // An async free function whose body returns `result`.
    private static IrFunction Async(string name, IrType result, ImmutableArray<IrLocal> locals, int parameters, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, parameters, locals, IrType.TaskOf(result), [.. body]) { IsAsync = true };

    // async function fails(): Promise<number> {
    //   console.log("task body runs"); <fail with AssertFail>; return 1;
    // }
    private static IrFunction Failing(LinkedModule std) =>
        Async("fails", IrType.Number, [], 0,
            Println(std, String("task body runs")),
            new IrStatement.Evaluate(new IrExpression.Intrinsic(IntrinsicId.Assert, [new IrExpression.Boolean(false)], IrType.Void)),
            new IrStatement.Return(Number(1)));

    // async function fails(): Promise<number> {
    //   console.log("task body runs"); (1).toFixed(200); return 1;
    // }
    // Std's toFixed throws its own TypeMismatch for the precision, which the
    // TypeScript catch lets through.
    private static IrFunction Faulting(LinkedModule std) =>
        Async("fails", IrType.Number, [], 0,
            Println(std, String("task body runs")),
            new IrStatement.Trap(TrapCode.TypeMismatch, "value is not a number"),
            new IrStatement.Return(Number(1)));

    private static IrExpression.Await Await(IrExpression task) => new(task);

    private static IrStatement.Evaluate Println(LinkedModule std, IrExpression text) => new(Print(std, text));

    private static IrExpression.Number Number(double value) => new(value);

    private static IrExpression.String String(string text) => new(text);

    private static IrExpression.Local Local(IrLocal local) => new(local);

    private static IrExpression.Call Call(int function, IrType result, params IrExpression[] arguments) =>
        new(new IrCallee.Function(function), [.. arguments], result);

    // ECMAScript number to string (intrinsic 145).
    private static IrExpression.Intrinsic Text(IrExpression number) =>
        new(IntrinsicId.SourceNumberToString, [number], IrType.String);

    private static IrExpression.Intrinsic Concat(IrExpression left, IrExpression right) =>
        new(IntrinsicId.StringConcat, [left, right], IrType.String);
}
