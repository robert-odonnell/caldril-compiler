using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Unions, nullability and narrowing in the backend (Ir/Unions.cs), built in
// IR as a frontend would lower the TypeScript quoted above each test.
// A failed `as` or `!` traps under the profile.
public sealed class UnionTests
{
    private static readonly IrType NullableObject = IrType.Object.OrNull();

    // class Holder { value: number | null; name: string | null; next: Holder | null; ... }
    // function same(n: number | null): number | null { return n; }        (and for string, Holder)
    // console.log(same(1.5) === null ? "absent" : String(same(1.5)!));   1.5, then absent for null
    // console.log(sameText("hi") ...);                                     hi, then absent for null
    // const outer = new Holder(null, null, new Holder(2.25, "inner", null));
    // console.log(String(sameHolder(outer)!.next!.value!));                2.25
    // console.log(outer.value === null ? "absent" : "present");  ... and outer.name, inner.next, sameHolder(null)
    [Fact]
    public async Task NullableNumbersStringsAndClassesRoundTripThroughParametersReturnsAndFields()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var holder = IrType.Of(0);
            var classes = ImmutableArray.Create(new IrClass("Holder", null,
                [new IrField("value", NullableObject), new IrField("name", IrType.String.OrNull()), new IrField("next", holder.OrNull())], []));
            var same = Identity("same", NullableObject);
            var sameText = Identity("sameText", IrType.String.OrNull());
            var sameHolder = Identity("sameHolder", holder.OrNull());

            var locals = new Locals();
            var a = locals.Add("a", NullableObject);
            var b = locals.Add("b", NullableObject);
            var s = locals.Add("s", IrType.String.OrNull());
            var t = locals.Add("t", IrType.String.OrNull());
            var inner = locals.Add("inner", holder);
            var outer = locals.Add("outer", holder);
            var number = locals.Add("<>number", NullableObject);
            var text = locals.Add("<>text", IrType.String.OrNull());
            IrExpression ShowNumber(IrExpression value) => new IrExpression.Let(number, value,
                new IrExpression.Conditional(new IrExpression.IsNull(Read(number)), Str("absent"), Text(Narrow(Read(number), IrType.Number))));
            IrExpression ShowText(IrExpression value) => new IrExpression.Let(text, value,
                new IrExpression.Conditional(new IrExpression.IsNull(Read(text)), Str("absent"), Narrow(Read(text), IrType.String)));
            IrExpression Presence(IrExpression test) => new IrExpression.Conditional(test, Str("absent"), Str("present"));
            IrExpression Field(IrExpression target, int field) =>
                new IrExpression.GetField(target, field, classes[0].Fields[field].Type);

            var main = Entry(locals,
                Assign(a, Inject(Num(1.5), NullableObject)),
                Assign(b, new IrExpression.Null(NullableObject)),
                Print(std, ShowNumber(Call(1, NullableObject, Read(a)))),
                Print(std, ShowNumber(Call(1, NullableObject, Read(b)))),
                Assign(s, Inject(Str("hi"), IrType.String.OrNull())),
                Assign(t, new IrExpression.Null(IrType.String.OrNull())),
                Print(std, ShowText(Call(2, IrType.String.OrNull(), Read(s)))),
                Print(std, ShowText(Call(2, IrType.String.OrNull(), Read(t)))),
                Assign(inner, new IrExpression.New(0, null,
                    [Inject(Num(2.25), NullableObject), Inject(Str("inner"), IrType.String.OrNull()), new IrExpression.Null(holder.OrNull())])),
                Assign(outer, new IrExpression.New(0, null,
                    [new IrExpression.Null(NullableObject), new IrExpression.Null(IrType.String.OrNull()), Inject(Read(inner), holder.OrNull())])),
                Print(std, Text(Narrow(Field(Narrow(Field(Narrow(Call(3, holder.OrNull(), Inject(Read(outer), holder.OrNull())), holder), 2), holder), 0), IrType.Number))),
                Print(std, Presence(Equal(Field(Read(outer), 0), new IrExpression.Null(NullableObject)))),
                Print(std, Presence(new IrExpression.IsNull(Field(Read(outer), 1)))),
                Print(std, Presence(new IrExpression.IsNull(Field(Read(inner), 2)))),
                Print(std, Presence(new IrExpression.IsNull(Call(3, holder.OrNull(), new IrExpression.Null(holder.OrNull()))))));
            return Program(std, classes, [main, same, sameText, sameHolder], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1.5\nabsent\nhi\nabsent\n2.25\nabsent\nabsent\nabsent\nabsent\n", run.StandardOutput);
    }

    // class Link { value: number; next: Link | null; ... }
    // class Counter { calls: number; ... }
    // function orDefault(n: number | null): number { return n ?? -1; }
    // function nextValue(link: Link | null): number | undefined { return link?.next?.value; }
    // function counted(c: Counter): number | null { c.calls = c.calls + 1; return c.calls === 1 ? null : c.calls; }
    // const chain = new Link(1, new Link(2, null));
    // orDefault(5), orDefault(null), nextValue(chain) ?? 0, nextValue(chain.next) ?? 0, nextValue(null) ?? 0,
    // counted(c) ?? 10 twice, then c.calls: the operand of ?? is evaluated once.
    [Fact]
    public async Task NullishCoalescingAndOptionalChainingEvaluateTheirOperandOnce()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var link = IrType.Of(0);
            var counter = IrType.Of(1);
            var classes = ImmutableArray.Create(
                new IrClass("Link", null, [new IrField("value", IrType.Number), new IrField("next", link.OrNull())], []),
                new IrClass("Counter", null, [new IrField("calls", IrType.Number)], []));

            // n ?? -1, with n a parameter: no Let is needed.
            var orDefaultLocals = new Locals();
            var n = orDefaultLocals.Add("n", NullableObject);
            var orDefault = Function("orDefault", orDefaultLocals, 1, IrType.Number,
                new IrStatement.Return(new IrExpression.Conditional(new IrExpression.IsNull(Read(n)), Num(-1), Narrow(Read(n), IrType.Number))));

            // link?.next?.value: each step reads its operand once, and absence
            // short-circuits the rest of the chain.
            var nextLocals = new Locals();
            var linkParameter = nextLocals.Add("link", link.OrNull());
            var first = nextLocals.Add("<>first", link.OrNull());
            var second = nextLocals.Add("<>second", link.OrNull());
            var nextValue = Function("nextValue", nextLocals, 1, NullableObject,
                new IrStatement.Return(new IrExpression.Let(first, Read(linkParameter),
                    new IrExpression.Conditional(new IrExpression.IsNull(Read(first)), new IrExpression.Null(NullableObject),
                        new IrExpression.Let(second, new IrExpression.GetField(Narrow(Read(first), link), 1, link.OrNull()),
                            new IrExpression.Conditional(new IrExpression.IsNull(Read(second)), new IrExpression.Null(NullableObject),
                                Inject(new IrExpression.GetField(Narrow(Read(second), link), 0, IrType.Number), NullableObject)))))));

            var countedLocals = new Locals();
            var c = countedLocals.Add("c", counter);
            IrExpression Calls() => new IrExpression.GetField(Read(c), 0, IrType.Number);
            var counted = Function("counted", countedLocals, 1, NullableObject,
                new IrStatement.SetField(Read(c), 0, new IrExpression.Binary(IrBinaryOperator.Add, Calls(), Num(1), IrType.Number)),
                new IrStatement.Return(new IrExpression.Conditional(
                    new IrExpression.Binary(IrBinaryOperator.Equal, Calls(), Num(1), IrType.Boolean),
                    new IrExpression.Null(NullableObject),
                    Inject(Calls(), NullableObject))));

            var locals = new Locals();
            var chain = locals.Add("chain", link);
            var count = locals.Add("count", counter);
            var value = locals.Add("<>value", NullableObject);
            // a ?? fallback, for an operand that is a call: Let reads it once.
            IrExpression OrElse(IrExpression operand, double fallback) => new IrExpression.Let(value, operand,
                new IrExpression.Conditional(new IrExpression.IsNull(Read(value)), Num(fallback), Narrow(Read(value), IrType.Number)));
            var main = Entry(locals,
                Assign(chain, new IrExpression.New(0, null, [Num(1), Inject(new IrExpression.New(0, null, [Num(2), new IrExpression.Null(link.OrNull())]), link.OrNull())])),
                Print(std, Text(Call(1, IrType.Number, Inject(Num(5), NullableObject)))),
                Print(std, Text(Call(1, IrType.Number, new IrExpression.Null(NullableObject)))),
                Print(std, Text(OrElse(Call(2, NullableObject, Inject(Read(chain), link.OrNull())), 0))),
                Print(std, Text(OrElse(Call(2, NullableObject, new IrExpression.GetField(Read(chain), 1, link.OrNull())), 0))),
                Print(std, Text(OrElse(Call(2, NullableObject, new IrExpression.Null(link.OrNull())), 0))),
                Assign(count, new IrExpression.New(1, null, [Num(0)])),
                Print(std, Text(OrElse(Call(3, NullableObject, Read(count)), 10))),
                Print(std, Text(OrElse(Call(3, NullableObject, Read(count)), 10))),
                Print(std, Text(new IrExpression.GetField(Read(count), 0, IrType.Number))));
            return Program(std, classes, [main, orDefault, nextValue, counted], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("5\n-1\n2\n0\n0\n10\n2\n2\n", run.StandardOutput);
    }

    // class Point { x: number; ... }
    // function describe(x: number | string): string {
    //   if (typeof x === "number") return "number " + String(x * 2);
    //   return "string " + x;
    // }
    // function kind(x: number | string | boolean | Point): string { return typeof x; }
    // function call(f: (() => number) | number): number { return typeof f === "function" ? f() : f; }
    // function stringOrAbsent(x: number | string | null): boolean { return x === null || typeof x === "string"; }
    [Fact]
    public async Task NumberOrStringIsBoxedAndTestedByTypeof()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var point = IrType.Of(0);
            var thunk = IrType.FunctionOf(0);
            var classes = ImmutableArray.Create(
                new IrClass("Point", null, [new IrField("x", IrType.Number)], []),
                new IrClass("<>env1", null, [], [], ClosureBody: 4));

            var describeLocals = new Locals();
            var x = describeLocals.Add("x", IrType.Object);
            var describe = Function("describe", describeLocals, 1, IrType.String,
                new IrStatement.If(new IrExpression.HasType(Read(x), IrType.Number),
                    [new IrStatement.Return(Concat(Str("number "), Text(new IrExpression.Binary(IrBinaryOperator.Multiply,
                        Narrow(Read(x), IrType.Number), Num(2), IrType.Number))))],
                    []),
                new IrStatement.Return(Concat(Str("string "), Narrow(Read(x), IrType.String))));

            // typeof x as a value: one read, then a test per member.
            var kindLocals = new Locals();
            var kindParameter = kindLocals.Add("x", IrType.Object);
            var operand = kindLocals.Add("<>operand", IrType.Object);
            IrExpression Is(IrType member) => new IrExpression.HasType(Read(operand), member);
            var kind = Function("kind", kindLocals, 1, IrType.String,
                new IrStatement.Return(new IrExpression.Let(operand, Read(kindParameter),
                    new IrExpression.Conditional(Is(IrType.Number), Str("number"),
                        new IrExpression.Conditional(Is(IrType.String), Str("string"),
                            new IrExpression.Conditional(Is(IrType.Boolean), Str("boolean"), Str("object")))))));

            var callLocals = new Locals();
            var f = callLocals.Add("f", IrType.Object);
            var call = Function("call", callLocals, 1, IrType.Number,
                new IrStatement.Return(new IrExpression.Conditional(new IrExpression.HasType(Read(f), thunk),
                    new IrExpression.CallValue(Narrow(Read(f), thunk), [], IrType.Number),
                    Narrow(Read(f), IrType.Number))));

            var sevenLocals = new Locals();
            sevenLocals.Add("<>environment", IrType.Of(1));
            var seven = new IrFunction("<>closure1", IrFunctionKind.Closure, 1, 0, sevenLocals.ToArray(), IrType.Number,
                [new IrStatement.Return(Num(7))]);

            var absentLocals = new Locals();
            var maybe = absentLocals.Add("x", NullableObject);
            var stringOrAbsent = Function("stringOrAbsent", absentLocals, 1, IrType.Boolean,
                new IrStatement.Return(new IrExpression.HasType(Read(maybe), IrType.String.OrNull())));

            var main = Entry(new Locals(),
                Print(std, Call(1, IrType.String, Inject(Num(21), IrType.Object))),
                Print(std, Call(1, IrType.String, Inject(Str("hi"), IrType.Object))),
                Print(std, Call(2, IrType.String, Inject(Num(3), IrType.Object))),
                Print(std, Call(2, IrType.String, Inject(Str("three"), IrType.Object))),
                Print(std, Call(2, IrType.String, Inject(new IrExpression.Boolean(true), IrType.Object))),
                Print(std, Call(2, IrType.String, Inject(new IrExpression.New(0, null, [Num(1)]), IrType.Object))),
                Print(std, Text(Call(3, IrType.Number, Inject(new IrExpression.Closure(1, [], 0), IrType.Object)))),
                Print(std, Text(Call(3, IrType.Number, Inject(Num(8), IrType.Object)))),
                Print(std, Words(
                    BoolText(Call(5, IrType.Boolean, new IrExpression.Null(NullableObject))),
                    BoolText(Call(5, IrType.Boolean, Inject(Str("s"), NullableObject))),
                    BoolText(Call(5, IrType.Boolean, Inject(Num(1), NullableObject))))));
            return Program(std, classes, [main, describe, kind, call, seven, stringOrAbsent], [new IrFunctionType([], IrType.Number)]);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("number 42\nstring hi\nnumber\nstring\nboolean\nobject\n7\n8\ntrue true false\n", run.StandardOutput);
    }

    // class Point { x: number; ... }
    // function kindOf(x: unknown): string {
    //   if (x === null || x === undefined) return "absent";
    //   if (typeof x === "number") return "number";  ... "string", "boolean", "function", "object"
    //   return "other";
    // }
    // function callOr(f: (() => number) | null): number { return f?.() ?? -1; }
    // typeof p === "object", typeof s === "string", typeof p === "function" for p: Point, s: string | null
    [Fact]
    public async Task TypeofClassifiesAnUnknownValueAndAnOptionalCallReadsItsCalleeOnce()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var point = IrType.Of(0);
            var thunk = IrType.FunctionOf(0);
            var classes = ImmutableArray.Create(
                new IrClass("Point", null, [new IrField("x", IrType.Number)], []),
                new IrClass("<>env1", null, [], [], ClosureBody: 3));

            var kindLocals = new Locals();
            var x = kindLocals.Add("x", NullableObject);
            IrStatement When(IrExpression test, string kind) =>
                new IrStatement.If(test, [new IrStatement.Return(Str(kind))], []);
            IrExpression Is(IrTypeOfKind kind) => new IrExpression.TypeOf(Read(x), kind);
            var kindOf = Function("kindOf", kindLocals, 1, IrType.String,
                When(new IrExpression.IsNull(Read(x)), "absent"),
                When(Is(IrTypeOfKind.Number), "number"),
                When(Is(IrTypeOfKind.String), "string"),
                When(Is(IrTypeOfKind.Boolean), "boolean"),
                When(Is(IrTypeOfKind.Function), "function"),
                When(Is(IrTypeOfKind.Object), "object"),
                new IrStatement.Return(Str("other")));

            // f?.() ?? -1: the callee is read once, and called only when present.
            var callLocals = new Locals();
            var f = callLocals.Add("f", thunk.OrNull());
            var callee = callLocals.Add("<>callee", thunk.OrNull());
            var callOr = Function("callOr", callLocals, 1, IrType.Number,
                new IrStatement.Return(new IrExpression.Let(callee, Read(f),
                    new IrExpression.Conditional(new IrExpression.IsNull(Read(callee)), Num(-1),
                        new IrExpression.CallValue(Narrow(Read(callee), thunk), [], IrType.Number)))));

            var sevenLocals = new Locals();
            sevenLocals.Add("<>environment", IrType.Of(1));
            var seven = new IrFunction("<>closure1", IrFunctionKind.Closure, 1, 0, sevenLocals.ToArray(), IrType.Number,
                [new IrStatement.Return(Num(7))]);

            IrExpression Kind(IrExpression value) => Call(1, IrType.String, Inject(value, NullableObject));
            var locals = new Locals();
            var p = locals.Add("p", point);
            var s = locals.Add("s", IrType.String.OrNull());
            var main = Entry(locals,
                Print(std, Words(Kind(Num(1)), Kind(Str("s")), Kind(new IrExpression.Boolean(false)),
                    Kind(new IrExpression.Closure(1, [], 0)), Kind(new IrExpression.New(0, null, [Num(1)])),
                    Call(1, IrType.String, new IrExpression.Null(NullableObject)))),
                Assign(p, new IrExpression.New(0, null, [Num(2)])),
                Assign(s, Inject(Str("t"), IrType.String.OrNull())),
                Print(std, Words(
                    BoolText(new IrExpression.TypeOf(Read(p), IrTypeOfKind.Object)),
                    BoolText(new IrExpression.TypeOf(Read(s), IrTypeOfKind.String)),
                    BoolText(new IrExpression.TypeOf(Read(p), IrTypeOfKind.Function)))),
                Print(std, Words(
                    Text(Call(2, IrType.Number, Inject(new IrExpression.Closure(1, [], 0), thunk.OrNull()))),
                    Text(Call(2, IrType.Number, new IrExpression.Null(thunk.OrNull()))))));
            return Program(std, classes, [main, kindOf, callOr, seven], [new IrFunctionType([], IrType.Number)]);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("number string boolean function object absent\ntrue true false\n7 -1\n", run.StandardOutput);
    }

    // class Circle { r: number; ... }  class Square { side: number; ... }
    // class Unit extends Square { constructor() { super(1); } }
    // function area(s: Circle | Square): number {
    //   if (s instanceof Circle) return 3 * s.r * s.r;
    //   return s.side * s.side;
    // }
    // function isSquare(s: Circle | Square): boolean { return s instanceof Square; }
    // area(new Circle(2)), area(new Square(3)), area(new Unit()); isSquare(new Unit()), isSquare(new Circle(1));
    // const sq: Square = new Unit(); (sq as Unit).side
    [Fact]
    public async Task AUnionOfClassesNarrowsByInstanceof()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var (circle, square, unit) = (IrType.Of(0), IrType.Of(1), IrType.Of(2));
            var classes = Shapes();

            var areaLocals = new Locals();
            var s = areaLocals.Add("s", IrType.Object);
            IrExpression Times(IrExpression left, IrExpression right) =>
                new IrExpression.Binary(IrBinaryOperator.Multiply, left, right, IrType.Number);
            IrExpression Radius() => new IrExpression.GetField(Narrow(Read(s), circle), 0, IrType.Number);
            IrExpression Side() => new IrExpression.GetField(Narrow(Read(s), square), 0, IrType.Number);
            var area = Function("area", areaLocals, 1, IrType.Number,
                new IrStatement.If(new IrExpression.InstanceOf(Read(s), 0),
                    [new IrStatement.Return(Times(Times(Num(3), Radius()), Radius()))], []),
                new IrStatement.Return(Times(Side(), Side())));

            var isSquareLocals = new Locals();
            var shape = isSquareLocals.Add("s", IrType.Object);
            var isSquare = Function("isSquare", isSquareLocals, 1, IrType.Boolean,
                new IrStatement.Return(new IrExpression.HasType(Read(shape), square)));

            var locals = new Locals();
            var sq = locals.Add("sq", square);
            var main = Entry(locals,
                Print(std, Text(Call(1, IrType.Number, Inject(new IrExpression.New(0, null, [Num(2)]), IrType.Object)))),
                Print(std, Text(Call(1, IrType.Number, Inject(new IrExpression.New(1, null, [Num(3)]), IrType.Object)))),
                Print(std, Text(Call(1, IrType.Number, Inject(new IrExpression.New(2, null, [Num(1)]), IrType.Object)))),
                Print(std, Words(
                    BoolText(Call(2, IrType.Boolean, Inject(new IrExpression.New(2, null, [Num(1)]), IrType.Object))),
                    BoolText(Call(2, IrType.Boolean, Inject(new IrExpression.New(0, null, [Num(1)]), IrType.Object))))),
                Assign(sq, Inject(new IrExpression.New(2, null, [Num(1)]), square)),
                Print(std, Text(new IrExpression.GetField(Narrow(Read(sq), unit), 0, IrType.Number))));
            return Program(std, classes, [main, area, isSquare], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("12\n9\n1\ntrue false\n1\n", run.StandardOutput);
    }

    // The profile checks what TypeScript trusts (03-profile.md section 3, Q6):
    // `x as Circle` on a Square, `x!` on null, `x as number` on a string and
    // `n!` on an absent number each trap, and the program stops there.
    [Theory]
    [InlineData("cast", "TypeMismatch", "object is not assignable to 'program.Circle'")]
    [InlineData("assertion", "NullDeref", "null is not assignable to 'Circle'")]
    [InlineData("scalar cast", "TypeMismatch", "object is not assignable to 'f64'")]
    [InlineData("scalar assertion", "NullDeref", "null is not assignable to 'number'")]
    public async Task AFailedCheckedNarrowingTraps(string failure, string trap, string message)
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var circle = IrType.Of(0);
            IrExpression radius = failure switch
            {
                "cast" => new IrExpression.GetField(Narrow(Inject(new IrExpression.New(1, null, [Num(3)]), IrType.Object), circle), 0, IrType.Number),
                "assertion" => new IrExpression.GetField(Narrow(new IrExpression.Null(circle.OrNull()), circle), 0, IrType.Number),
                "scalar cast" => Narrow(Inject(Str("s"), IrType.Object), IrType.Number),
                _ => Narrow(new IrExpression.Null(NullableObject), IrType.Number),
            };
            var main = Entry(new Locals(),
                Print(std, Str("before")),
                Print(std, Text(radius)),
                Print(std, Str("after")));
            return Program(std, Shapes(), [main], []);
        }, $"{nameof(AFailedCheckedNarrowingTraps)}-{failure.Replace(' ', '-')}", expectedTrap: trap);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith($"trap {trap}: {message}\n", run.StandardError);
    }

    // A nullable array (Ir/Arrays.cs with Ir/Unions.cs):
    //   function same(a: number[] | null): number[] | null { return a; }
    //   console.log(same(null) === null ? "absent" : "present");          absent
    //   console.log(String(same([1, 2, 3])!.length));                       3
    [Fact]
    public async Task ANullableArrayRoundTripsAndNarrows()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var numbers = IrType.ArrayOf(IrType.Number);
            var same = Identity("same", numbers.OrNull());
            var main = Entry(new Locals(),
                Print(std, new IrExpression.Conditional(
                    new IrExpression.IsNull(Call(1, numbers.OrNull(), new IrExpression.Null(numbers.OrNull()))), Str("absent"), Str("present"))),
                Print(std, Text(new IrExpression.ArrayLength(Narrow(
                    Call(1, numbers.OrNull(), Inject(new IrExpression.ArrayLiteral(numbers, [Num(1), Num(2), Num(3)]), numbers.OrNull())),
                    numbers)))));
            return Program(std, [], [main, same], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("absent\n3\n", run.StandardOutput);
    }

    // A failed narrowing is a bug, so it traps through an enclosing try:
    //   try { print("before"); print(radius); } catch (e) { print("caught"); } finally { print("finally"); }
    // Neither the catch nor the finally runs (07-exceptions.md: handlers
    // catch only the error code; 03-profile.md Q6: bugs trap).
    [Theory]
    [InlineData("cast", "TypeMismatch")]
    [InlineData("assertion", "NullDeref")]
    public async Task AFailedNarrowingInsideATryIsNotCaughtAndRunsNoFinally(string failure, string trap)
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var circle = IrType.Of(0);
            IrExpression radius = failure == "cast"
                ? new IrExpression.GetField(Narrow(Inject(new IrExpression.New(1, null, [Num(3)]), IrType.Object), circle), 0, IrType.Number)
                : new IrExpression.GetField(Narrow(new IrExpression.Null(circle.OrNull()), circle), 0, IrType.Number);
            var locals = new Locals();
            var e = locals.Add("e", IrType.String);
            var main = Entry(locals,
                new IrStatement.Try(
                    [Print(std, Str("before")), Print(std, Text(radius))],
                    new IrCatch(e, [Print(std, Str("caught"))]),
                    [Print(std, Str("finally"))]));
            return Program(std, Shapes(), [main], []);
        }, $"{nameof(AFailedNarrowingInsideATryIsNotCaughtAndRunsNoFinally)}-{failure}", expectedTrap: trap);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith($"trap {trap}: ", run.StandardError);
    }

    // class P {}
    // function eq(a: number | string | null, b: number | string | null) { return a === b; }   and ne with !==
    // function eqb(a: boolean | number, b: boolean | number) { return a === b; }
    // function isFive(x: number | string) { return 5 === x; }  function isAb(x: number | string) { return x === "ab"; }
    // function same(u: P | null, p: P) { return u === p; }
    // function text(s: string | null, t: string) { return s === t; }  function absent(s: string | null) { return s === null; }
    // const v: number | string = NaN; v === v
    // 1 === null; and a boolean is never absent
    [Fact]
    public async Task StrictEqualityComparesAcrossRepresentations()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var p = IrType.Of(0);
            var classes = ImmutableArray.Create(new IrClass("P", null, [], []));
            var eq = Comparison("eq", IrBinaryOperator.Equal, NullableObject, NullableObject);
            var ne = Comparison("ne", IrBinaryOperator.NotEqual, NullableObject, NullableObject);
            var eqb = Comparison("eqb", IrBinaryOperator.Equal, IrType.Object, IrType.Object);

            var isFiveLocals = new Locals();
            var five = isFiveLocals.Add("x", IrType.Object);
            var isFive = Function("isFive", isFiveLocals, 1, IrType.Boolean, new IrStatement.Return(Equal(Num(5), Read(five))));
            var isAbLocals = new Locals();
            var ab = isAbLocals.Add("x", IrType.Object);
            var isAb = Function("isAb", isAbLocals, 1, IrType.Boolean, new IrStatement.Return(Equal(Read(ab), Str("ab"))));
            var same = Comparison("same", IrBinaryOperator.Equal, p.OrNull(), p);
            var text = Comparison("text", IrBinaryOperator.Equal, IrType.String.OrNull(), IrType.String);
            var absentLocals = new Locals();
            var maybe = absentLocals.Add("s", IrType.String.OrNull());
            var absent = Function("absent", absentLocals, 1, IrType.Boolean,
                new IrStatement.Return(Equal(Read(maybe), new IrExpression.Null(IrType.String.OrNull()))));

            IrExpression N(double value) => Inject(Num(value), NullableObject);
            IrExpression S(string value) => Inject(Str(value), NullableObject);
            IrExpression B(bool value) => Inject(new IrExpression.Boolean(value), IrType.Object);
            IrExpression O(double value) => Inject(Num(value), IrType.Object);
            IrExpression Absent() => new IrExpression.Null(NullableObject);
            IrExpression Test(int function, params IrExpression[] arguments) => BoolText(Call(function, IrType.Boolean, arguments));

            var locals = new Locals();
            var first = locals.Add("p", p);
            var second = locals.Add("q", p);
            var v = locals.Add("v", IrType.Object);
            var main = Entry(locals,
                Print(std, Words(Test(1, N(1), N(1)), Test(1, N(1), S("1")), Test(1, S("a"), S("a")), Test(1, Absent(), Absent()),
                    Test(1, Absent(), N(0)), Test(1, N(double.NaN), N(double.NaN)), Test(1, N(0), N(-0.0)))),
                Print(std, Words(Test(2, N(1), N(1)), Test(2, N(1), S("1")), Test(2, Absent(), Absent()))),
                Print(std, Words(Test(3, B(true), B(true)), Test(3, B(true), O(1)), Test(3, B(false), B(false)), Test(3, O(2), O(2)))),
                Print(std, Words(Test(4, O(5)), Test(4, O(6)), Test(4, Inject(Str("5"), IrType.Object)),
                    Test(5, Inject(Str("ab"), IrType.Object)), Test(5, O(5)))),
                Assign(first, new IrExpression.New(0, null, [])),
                Assign(second, new IrExpression.New(0, null, [])),
                Print(std, Words(Test(6, Inject(Read(first), p.OrNull()), Read(first)), Test(6, Inject(Read(second), p.OrNull()), Read(first)),
                    Test(6, new IrExpression.Null(p.OrNull()), Read(first)))),
                Print(std, Words(Test(7, Inject(Str("ab"), IrType.String.OrNull()), Str("ab")), Test(7, Inject(Str("ab"), IrType.String.OrNull()), Str("cd")),
                    Test(7, new IrExpression.Null(IrType.String.OrNull()), Str("ab")), Test(8, new IrExpression.Null(IrType.String.OrNull())),
                    Test(8, Inject(Str("x"), IrType.String.OrNull())))),
                Assign(v, O(double.NaN)),
                Print(std, BoolText(Equal(Read(v), Read(v)))),
                Print(std, Words(BoolText(Equal(Num(1), Absent())), BoolText(new IrExpression.IsNull(new IrExpression.Boolean(true))))));
            return Program(std, classes, [main, eq, ne, eqb, isFive, isAb, same, text, absent], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(
            "true false true true false false true\n" +
            "false true false\n" +
            "true false true true\n" +
            "true false false true false\n" +
            "true false false\n" +
            "true false false true false\n" +
            "false\n" +
            "false false\n",
            run.StandardOutput);
    }

    // Safe by default: what the carriers cannot represent is refused by the
    // emitter, not compiled.
    [Fact]
    public async Task UnrepresentableUnionOperationsAreRefused()
    {
        var std = await Toolchain.StandardLibraryAsync();
        void Refused(string expected, IrType type, Func<IrExpression, IrExpression>? use = null)
        {
            var locals = new Locals();
            var x = locals.Add("x", type);
            ImmutableArray<IrStatement> body = use is null ? [] : [new IrStatement.Evaluate(use(Read(x)))];
            // x is never assigned: these programs are refused for what they do with it.
            var program = Program(std, Shapes(), [Entry(locals, [.. body])], []) with { DefinitelyAssignsLocals = false };
            // The IR verifier refuses a type no slot represents and an ordering of non-numbers
            // (CMP-IR-004, CMP-IR-005); the emitter, the rest.
            var error = Record.Exception(() => ModuleEmitter.Emit(program));
            Assert.True(error is NotSupportedException or Caldril.Core.CompilerInvariantException, error?.ToString());
            Assert.Contains(expected, error!.Message, StringComparison.Ordinal);
        }

        // A nullable number has no slot of its own: it is a nullable Object.
        Refused("cannot be nullable", IrType.Number.OrNull());
        // Narrow narrows; widening is Inject's.
        Refused("not a narrowing", IrType.Of(0), x => Narrow(x, IrType.Object));
        // A number enters only the Object carrier.
        Refused("enters a union as IrType.Object", IrType.Object, _ => Inject(Num(1), IrType.String.OrNull()));
        // A nullable value cannot enter a non-null carrier.
        Refused("not a widening", IrType.String.OrNull(), x => Inject(x, IrType.Object));
        // Ordering takes numbers, not a union value.
        Refused("narrow the operands first", IrType.Object, x => new IrExpression.Binary(IrBinaryOperator.Less, x, Num(1), IrType.Boolean));
        // No runtime test names the carrier itself.
        Refused("No runtime test names Object", IrType.Object, x => new IrExpression.HasType(x, IrType.Object));
    }

    // ---- building IR --------------------------------------------------------

    private static ImmutableArray<IrClass> Shapes() =>
    [
        new IrClass("Circle", null, [new IrField("r", IrType.Number)], []),
        new IrClass("Square", null, [new IrField("side", IrType.Number)], []),
        new IrClass("Unit", 1, [new IrField("side", IrType.Number)], []),
    ];

    private sealed class Locals
    {
        private readonly List<IrLocal> all = [];

        public IrLocal Add(string name, IrType type)
        {
            var local = new IrLocal(all.Count, name, type);
            all.Add(local);
            return local;
        }

        public ImmutableArray<IrLocal> ToArray() => [.. all];
    }

    private static IrFunction Entry(Locals locals, params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, locals.ToArray(), IrType.ExitCode, [.. body]);

    private static IrFunction Function(string name, Locals locals, int parameters, IrType result, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, parameters, locals.ToArray(), result, [.. body]);

    // function name(x: T): T { return x; }
    private static IrFunction Identity(string name, IrType type)
    {
        var locals = new Locals();
        var x = locals.Add("x", type);
        return Function(name, locals, 1, type, new IrStatement.Return(Read(x)));
    }

    // function name(a: L, b: R): boolean { return a op b; }
    private static IrFunction Comparison(string name, IrBinaryOperator @operator, IrType left, IrType right)
    {
        var locals = new Locals();
        var a = locals.Add("a", left);
        var b = locals.Add("b", right);
        return Function(name, locals, 2, IrType.Boolean,
            new IrStatement.Return(new IrExpression.Binary(@operator, Read(a), Read(b), IrType.Boolean)));
    }

    private static IrStatement.Assign Assign(IrLocal target, IrExpression value) => new IrStatement.Assign(target, value);

    private static IrStatement.Evaluate Print(Caldril.Backend.Links.LinkedModule std, IrExpression text) =>
        new IrStatement.Evaluate(BackendSmokeTests.Print(std, text));

    private static IrExpression.Local Read(IrLocal local) => new IrExpression.Local(local);

    private static IrExpression.Call Call(int function, IrType result, params IrExpression[] arguments) =>
        new IrExpression.Call(new IrCallee.Function(function), [.. arguments], result);

    private static IrExpression.Number Num(double value) => new IrExpression.Number(value);

    private static IrExpression.String Str(string value) => new IrExpression.String(value);

    private static IrExpression.Inject Inject(IrExpression value, IrType carrier) => new IrExpression.Inject(value, carrier);

    private static IrExpression.Narrow Narrow(IrExpression value, IrType target) => new IrExpression.Narrow(value, target);

    private static IrExpression.Binary Equal(IrExpression left, IrExpression right) =>
        new IrExpression.Binary(IrBinaryOperator.Equal, left, right, IrType.Boolean);

    // String(n): ECMAScript number to string (intrinsic 145).
    private static IrExpression.Intrinsic Text(IrExpression number) =>
        new IrExpression.Intrinsic(IntrinsicId.SourceNumberToString, [number], IrType.String);

    private static IrExpression.Intrinsic BoolText(IrExpression value) =>
        new IrExpression.Intrinsic(IntrinsicId.BoolToString, [value], IrType.String);

    private static IrExpression.Intrinsic Concat(IrExpression left, IrExpression right) =>
        new IrExpression.Intrinsic(IntrinsicId.StringConcat, [left, right], IrType.String);

    // console.log(a, b, ...): the texts joined by spaces.
    private static IrExpression Words(params IrExpression[] parts) =>
        parts.Aggregate((left, right) => Concat(Concat(left, Str(" ")), right));
}
