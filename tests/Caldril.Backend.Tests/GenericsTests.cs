using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Generics in the backend (engineering/typescript-evolution/phase-3/09-generics.html): programs
// built in IR, compiled to VM templates, stamped by the VM at load and run natively. Expected
// output follows Caldril's TypeScript profile.
public sealed class GenericsTests
{
    private static readonly IrType Number = IrType.Number;
    private static readonly IrType Text = IrType.String;
    private static readonly IrType Bool = IrType.Boolean;
    private static readonly IrType T = IrType.FunctionParameter(0);
    private static readonly IrType ClassT = IrType.ClassParameter(0);

    private static IrExpression.Number Num(double value) => new(value);

    private static IrExpression.String Str(string value) => new(value);

    private static IrExpression.Local Get(IrLocal local) => new(local);

    private static IrStatement.Assign Set(IrLocal local, IrExpression value) => new(local, value);

    private static IrStatement.Return Return(IrExpression value) => new(value);

    private static IrExpression.Intrinsic Show(IrExpression number) => new(IntrinsicId.SourceNumberToString, [number], Text);

    private static IrExpression.Intrinsic ShowBool(IrExpression boolean) => new(IntrinsicId.BoolToString, [boolean], Text);

    private static IrExpression.Intrinsic Concat(IrExpression left, IrExpression right) => new(IntrinsicId.StringConcat, [left, right], Text);

    private static IrExpression.Binary Arithmetic(IrBinaryOperator op, IrExpression left, IrExpression right) => new(op, left, right, Number);

    private static IrExpression.Binary Compare(IrBinaryOperator op, IrExpression left, IrExpression right) => new(op, left, right, Bool);

    private static IrExpression.GetField Field(IrExpression target, int field, IrType type) => new(target, field, type);

    private static IrStatement.SetField SetField(IrExpression target, int field, IrExpression value) => new(target, field, value);

    private static IrExpression.Call Call(int function, IrType result, params IrExpression[] arguments) =>
        new(new IrCallee.Function(function), [.. arguments], result);

    private static IrExpression.Call CallGeneric(int template, ImmutableArray<IrType> typeArguments, IrType result, params IrExpression[] arguments) =>
        new(new IrCallee.Generic(template, typeArguments), [.. arguments], result);

    private static IrExpression.Call CallVirtual(IrType receiver, int slot, int method, IrType result, params IrExpression[] arguments) =>
        new(new IrCallee.GenericVirtual(receiver, slot, method), [.. arguments], result);

    private static IrExpression.Call CallClosedVirtual(int @class, int slot, int method, IrType result, params IrExpression[] arguments) =>
        new(new IrCallee.Virtual(@class, slot, method), [.. arguments], result);

    private static IrStatement.Evaluate Say(LinkedModule std, IrExpression text) => new(Print(std, text));

    private static IrStatement.Evaluate Do(IrExpression expression) => new(expression);

    private static IrFunction Entry(ImmutableArray<IrLocal> locals, params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, locals, IrType.ExitCode, [.. body]);

    private static IrFunction Free(string name, ImmutableArray<IrLocal> locals, int parameters, IrType result, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, parameters, locals, result, [.. body]);

    private static IrFunction Generic(string name, int typeParameters, ImmutableArray<IrLocal> locals, int parameters, IrType result, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, parameters, locals, result, [.. body]) { TypeParameterCount = typeParameters };

    private static IrFunction Member(string name, IrFunctionKind kind, int owner, ImmutableArray<IrLocal> locals, int parameters, IrType result, params IrStatement[] body) =>
        new(name, kind, owner, parameters, locals, result, [.. body]);

    private static async Task<string> RunAsync(Func<LinkedModule, ExecutableProgram> build, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.EmitAndRunAsync(build, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // function identity<T>(value: T): T { return value; }
    // class Point { x: number; constructor(x: number) { this.x = x; } }
    // console.log(identity(1.5));
    // console.log(identity("text"));
    // const p = new Point(3);
    // console.log(identity(p).x);
    // console.log(identity(p) === p);
    // console.log(identity(0.1 + 0.2));
    // const inc = (x: number): number => x + 1;
    // console.log(identity<(x: number) => number>(inc)(41));
    // console.log(identity<boolean>(true));
    [Fact]
    public async Task IdentityKeepsNumbersStringsInstancesAndFunctionValues()
    {
        var output = await RunAsync(std =>
        {
            var point = IrType.Of(0);
            var increment = IrType.FunctionOf(0);
            var p = new IrLocal(0, "p", point);
            var value = new IrLocal(0, "value", T);
            var x = new IrLocal(1, "x", Number);
            var identity = Generic("identity", 1, [value], 1, T, Return(Get(value)));
            var main = Entry([p],
                Say(std, Show(CallGeneric(0, [Number], Number, Num(1.5)))),
                Say(std, CallGeneric(0, [Text], Text, Str("text"))),
                Set(p, new IrExpression.New(0, null, [Num(3)])),
                Say(std, Show(Field(CallGeneric(0, [point], point, Get(p)), 0, Number))),
                Say(std, ShowBool(Compare(IrBinaryOperator.Equal, CallGeneric(0, [point], point, Get(p)), Get(p)))),
                Say(std, Show(CallGeneric(0, [Number], Number, Arithmetic(IrBinaryOperator.Add, Num(0.1), Num(0.2))))),
                Say(std, Show(new IrExpression.CallValue(
                    CallGeneric(0, [increment], increment, new IrExpression.Closure(1, [], 0)), [Num(41)], Number))),
                Say(std, ShowBool(CallGeneric(0, [Bool], Bool, new IrExpression.Boolean(true)))));
            var inc = Member("<>inc", IrFunctionKind.Closure, 1, [new IrLocal(0, "env", IrType.Of(1)), x], 1, Number,
                Return(Arithmetic(IrBinaryOperator.Add, Get(x), Num(1))));
            return Program(std,
                [new IrClass("Point", null, [new IrField("x", Number)], []), new IrClass("<>env", null, [], [], ClosureBody: 1)],
                [main, inc], [new IrFunctionType([Number], Number)]) with { Templates = [identity] };
        });

        Assert.Equal("1.5\ntext\n3\ntrue\n0.30000000000000004\n42\ntrue\n", output);
    }

    // class Box<T> {
    //   value: T;
    //   count: number;
    //   constructor(value: T) { this.value = value; this.count = 0; }
    //   get(): T { this.count = this.count + 1; return this.value; }
    //   set(value: T): void { this.value = value; }
    // }
    // const n = new Box<number>(2.5);
    // console.log(n.get());
    // n.set(n.get() * 4);
    // console.log(n.get());
    // console.log(n.count);
    // const s = new Box<string>("a");
    // for (let i = 0; i < 3000; i++) { new Box<string>("garbage"); }
    // s.set(s.get() + "b");
    // console.log(s.get());
    // const b = new Box<Box<number>>(n);
    // console.log(b.get().get());
    // console.log(b.value.count);
    // n.value = 1e21;
    // console.log(b.get().value);
    [Fact]
    public async Task ABoxHoldsANumberInAWideFieldAndAReferenceBesideIt()
    {
        var output = await RunAsync(BoxProgram);

        Assert.Equal("2.5\n10\n3\nab\n10\n4\n1e+21\n", output);
    }

    // The Box program compiles to one closed function (main), three
    // callable templates and one class template, and the VM stamps the rest:
    // nothing is specialised in the module.
    [Fact]
    public async Task TheBackendEmitsTemplatesNotSpecialisedCopies()
    {
        var image = ModuleEmitter.Emit(BoxProgram(await Toolchain.StandardLibraryAsync()));

        Assert.Equal(["main"], image.Functions.Select(static function => function.Identity.Name));
        Assert.Equal(["constructor", "get", "set"], image.Templates.Select(static template => template.Identity.Name));
        Assert.Equal(["Box"], image.TypeTemplates.Select(static template => template.Identity.Name));
        var roots = image.InstantiationRoots.Select(root => image.Instantiations[root]).ToArray();
        Assert.Equal(3, roots.Count(static root => root.Template is Caldril.Modules.TemplateTargetIdentity.Type));
        Assert.All(roots, static root => Assert.All(root.TypeArguments, static argument => Assert.IsType<Caldril.Modules.ModuleTypeReference.Closed>(argument)));
    }

    private static ExecutableProgram BoxProgram(LinkedModule std)
    {
        var self = IrType.ConstructedOf(0);
        var numbers = IrType.ConstructedOf(1);
        var strings = IrType.ConstructedOf(2);
        var boxes = IrType.ConstructedOf(3);
        var @this = new IrLocal(0, "this", self);
        var value = new IrLocal(1, "value", ClassT);
        var box = new IrClass("Box", null, [new IrField("value", ClassT), new IrField("count", Number)], [1, 2]) { TypeParameterCount = 1 };
        var constructor = Member("constructor", IrFunctionKind.Constructor, 0, [@this, value], 1, IrType.Void,
            SetField(Get(@this), 0, Get(value)),
            SetField(Get(@this), 1, Num(0)));
        var get = Member("get", IrFunctionKind.Method, 0, [@this], 0, ClassT,
            SetField(Get(@this), 1, Arithmetic(IrBinaryOperator.Add, Field(Get(@this), 1, Number), Num(1))),
            Return(Field(Get(@this), 0, ClassT)));
        var set = Member("set", IrFunctionKind.Method, 0, [@this, value], 1, IrType.Void,
            SetField(Get(@this), 0, Get(value)));

        var n = new IrLocal(0, "n", numbers);
        var s = new IrLocal(1, "s", strings);
        var b = new IrLocal(2, "b", boxes);
        var i = new IrLocal(3, "i", Number);
        IrExpression GetN() => CallVirtual(numbers, 0, 1, Number, Get(n));
        var main = Entry([n, s, b, i],
            Set(n, new IrExpression.NewGeneric(numbers, 0, [Num(2.5)])),
            Say(std, Show(GetN())),
            Do(CallGeneric(2, [Number], IrType.Void, Get(n), Arithmetic(IrBinaryOperator.Multiply, GetN(), Num(4)))),
            Say(std, Show(GetN())),
            Say(std, Show(Field(Get(n), 1, Number))),
            Set(s, new IrExpression.NewGeneric(strings, 0, [Str("a")])),
            Set(i, Num(0)),
            new IrStatement.Loop(Compare(IrBinaryOperator.Less, Get(i), Num(3000)),
                [Do(new IrExpression.NewGeneric(strings, 0, [Str("garbage")]))],
                [Set(i, Arithmetic(IrBinaryOperator.Add, Get(i), Num(1)))]),
            Do(CallVirtual(strings, 1, 2, IrType.Void, Get(s), Concat(CallVirtual(strings, 0, 1, Text, Get(s)), Str("b")))),
            Say(std, CallVirtual(strings, 0, 1, Text, Get(s))),
            Set(b, new IrExpression.NewGeneric(boxes, 0, [Get(n)])),
            Say(std, Show(CallVirtual(numbers, 0, 1, Number, CallVirtual(boxes, 0, 1, numbers, Get(b))))),
            Say(std, Show(Field(Field(Get(b), 0, numbers), 1, Number))),
            SetField(Get(n), 0, Num(1e21)),
            Say(std, Show(Field(CallVirtual(boxes, 0, 1, numbers, Get(b)), 0, Number))));
        return Program(std, [box], [main], []) with
        {
            Templates = [constructor, get, set],
            ConstructedTypes =
            [
                new IrConstructedType(0, [ClassT]),
                new IrConstructedType(0, [Number]),
                new IrConstructedType(0, [Text]),
                new IrConstructedType(0, [numbers]),
            ],
        };
    }

    // function same<T>(a: T, b: T): boolean { return a === b; }
    // class Point { x: number; constructor(x: number) { this.x = x; } }
    // class Box<T> {
    //   value: T;
    //   constructor(value: T) { this.value = value; }
    //   holds(other: T): boolean { return same<T>(this.value, other); }
    // }
    // class Picker {
    //   first: boolean;
    //   constructor(first: boolean) { this.first = first; }
    //   pick<T>(a: T, b: T): T { return choose<T>(a, b, this.first); }
    // }
    // function choose<T>(a: T, b: T, takeFirst: boolean): T { return takeFirst ? a : b; }
    // console.log(new Box<number>(0.3).holds(0.1 + 0.2));
    // console.log(new Box<number>(NaN).holds(NaN));
    // console.log(new Box<number>(-0).holds(0));
    // console.log(new Box<string>("ab").holds("a" + "b"));
    // const pt = new Point(1);
    // console.log(new Box<Point>(pt).holds(pt));
    // console.log(new Box<Point>(pt).holds(new Point(1)));
    // const picker = new Picker(true);
    // console.log(picker.pick<number>(1, 2));
    // console.log(picker.pick<string>("x", "y"));
    // console.log(new Picker(false).pick<Point>(pt, new Point(7)).x);
    // function countdown<T>(n: number, value: T): T { return n === 0 ? value : countdown<T>(n - 1, value); }
    // function ping<T>(n: number, value: T): T { return n === 0 ? value : pong<T>(n - 1, value); }
    // function pong<T>(n: number, value: T): T { return ping<T>(n, value); }
    // console.log(countdown<string>(100, "done"));
    // console.log(ping<number>(7, 6.5));
    [Fact]
    public async Task GenericMethodsCallGenericFunctionsAndCompareByTheArgumentsEquality()
    {
        var output = await RunAsync(std =>
        {
            var point = IrType.Of(0);
            var self = IrType.ConstructedOf(0);
            var numbers = IrType.ConstructedOf(1);
            var strings = IrType.ConstructedOf(2);
            var points = IrType.ConstructedOf(3);
            var picker = IrType.Of(2);
            var a = new IrLocal(0, "a", T);
            var b = new IrLocal(1, "b", T);
            var same = Generic("same", 1, [a, b], 2, Bool, Return(Compare(IrBinaryOperator.Equal, Get(a), Get(b))));
            var @this = new IrLocal(0, "this", self);
            var value = new IrLocal(1, "value", ClassT);
            var constructor = Member("constructor", IrFunctionKind.Constructor, 1, [@this, value], 1, IrType.Void,
                SetField(Get(@this), 0, Get(value)));
            var holds = Member("holds", IrFunctionKind.Method, 1, [@this, value], 1, Bool,
                Return(CallGeneric(0, [ClassT], Bool, Field(Get(@this), 0, ClassT), Get(value))));
            var takeFirst = new IrLocal(2, "takeFirst", Bool);
            var choose = Generic("choose", 1, [a, b, takeFirst], 3, T,
                Return(new IrExpression.Conditional(Get(takeFirst), Get(a), Get(b))));
            var me = new IrLocal(0, "this", picker);
            var first = new IrLocal(1, "a", T);
            var second = new IrLocal(2, "b", T);
            var pick = Member("pick", IrFunctionKind.Method, 2, [me, first, second], 2, T,
                Return(CallGeneric(3, [T], T, Get(first), Get(second), Field(Get(me), 0, Bool)))) with { TypeParameterCount = 1 };
            var n = new IrLocal(0, "n", Number);
            var countdown = Generic("countdown", 1, [n, new IrLocal(1, "value", T)], 2, T,
                Return(new IrExpression.Conditional(Compare(IrBinaryOperator.Equal, Get(n), Num(0)), Get(new IrLocal(1, "value", T)),
                    CallGeneric(5, [T], T, Arithmetic(IrBinaryOperator.Subtract, Get(n), Num(1)), Get(new IrLocal(1, "value", T))))));
            var ping = Generic("ping", 1, [n, new IrLocal(1, "value", T)], 2, T,
                Return(new IrExpression.Conditional(Compare(IrBinaryOperator.Equal, Get(n), Num(0)), Get(new IrLocal(1, "value", T)),
                    CallGeneric(7, [T], T, Arithmetic(IrBinaryOperator.Subtract, Get(n), Num(1)), Get(new IrLocal(1, "value", T))))));
            var pong = Generic("pong", 1, [n, new IrLocal(1, "value", T)], 2, T,
                Return(CallGeneric(6, [T], T, Get(n), Get(new IrLocal(1, "value", T)))));

            var pt = new IrLocal(0, "pt", point);
            var chooser = new IrLocal(1, "picker", picker);
            IrExpression Holds(IrType box, IrExpression content, IrExpression other) =>
                CallVirtual(box, 0, 2, Bool, new IrExpression.NewGeneric(box, 1, [content]), other);
            var main = Entry([pt, chooser],
                Say(std, ShowBool(Holds(numbers, Num(0.3), Arithmetic(IrBinaryOperator.Add, Num(0.1), Num(0.2))))),
                Say(std, ShowBool(Holds(numbers, Num(double.NaN), Num(double.NaN)))),
                Say(std, ShowBool(Holds(numbers, Num(-0.0), Num(0)))),
                Say(std, ShowBool(Holds(strings, Str("ab"), Concat(Str("a"), Str("b"))))),
                Set(pt, new IrExpression.New(0, null, [Num(1)])),
                Say(std, ShowBool(Holds(points, Get(pt), Get(pt)))),
                Say(std, ShowBool(Holds(points, Get(pt), new IrExpression.New(0, null, [Num(1)])))),
                Set(chooser, new IrExpression.New(2, null, [new IrExpression.Boolean(true)])),
                Say(std, Show(CallGeneric(4, [Number], Number, Get(chooser), Num(1), Num(2)))),
                Say(std, CallGeneric(4, [Text], Text, Get(chooser), Str("x"), Str("y"))),
                Say(std, Show(Field(CallGeneric(4, [point], point,
                    new IrExpression.New(2, null, [new IrExpression.Boolean(false)]), Get(pt), new IrExpression.New(0, null, [Num(7)])), 0, Number))),
                Say(std, CallGeneric(5, [Text], Text, Num(100), Str("done"))),
                Say(std, Show(CallGeneric(6, [Number], Number, Num(7), Num(6.5)))));
            return Program(std,
                [
                    new IrClass("Point", null, [new IrField("x", Number)], []),
                    new IrClass("Box", null, [new IrField("value", ClassT)], [2]) { TypeParameterCount = 1 },
                    new IrClass("Picker", null, [new IrField("first", Bool)], []),
                ],
                [main], []) with
            {
                Templates = [same, constructor, holds, choose, pick, countdown, ping, pong],
                ConstructedTypes =
                [
                    new IrConstructedType(1, [ClassT]),
                    new IrConstructedType(1, [Number]),
                    new IrConstructedType(1, [Text]),
                    new IrConstructedType(1, [point]),
                ],
            };
        });

        Assert.Equal("false\nfalse\ntrue\ntrue\ntrue\nfalse\n1\nx\n7\ndone\n6.5\n", output);
    }

    // class Shape {
    //   kind: string;
    //   constructor(kind: string) { this.kind = kind; }
    //   area(): number { return 0; }
    //   name(): string { return "shape " + this.kind; }
    // }
    // class Tagged<T> extends Shape {
    //   tag: T;
    //   size: number;
    //   constructor(tag: T, size: number) { super("tagged"); this.tag = tag; this.size = size; }
    //   override area(): number { return this.size * this.size; }
    //   label(): T { return this.tag; }
    // }
    // class Plain extends Shape {
    //   constructor() { super("plain"); }
    //   override area(): number { return 1; }
    // }
    // function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
    // const t = new Tagged<string>("red", 3);
    // console.log(total(t, new Plain()));
    // console.log(t.name());
    // console.log(t.label());
    // const u: Shape = new Tagged<number>(7, 2);
    // console.log(u.area());
    // console.log(u.name());
    // console.log(u instanceof Tagged);
    // console.log(u instanceof Shape);
    // console.log(new Plain() instanceof Tagged);
    // function areaOf<T extends Shape>(shape: T): number { return shape.area(); }
    // function plusOne<T extends number>(x: T): number { return x + 1; }
    // console.log(areaOf<Tagged<string>>(t));
    // console.log(plusOne<number>(41));
    // function isShape<T>(x: T): boolean { return x instanceof Shape; }
    // console.log(isShape<number>(1.5));
    // console.log(isShape<number>(NaN));
    // console.log(isShape<Shape>(u));
    // console.log(isShape<string>("s"));
    // console.log(isShape<Tagged<string>>(t));
    //
    // The IR tests one instantiation, as the frontend names it from the
    // operand's static type: u is also not a Tagged<string>, which TypeScript
    // cannot ask. isTagged<T>(shape: Shape) tests Tagged<T> inside a template,
    // at T = number (true) and T = string (false), printed after plusOne.
    // isShape tests a type parameter's value, a number at T = number, which
    // the backend boxes before the type test.
    [Fact]
    public async Task AGenericClassDerivesFromAClosedBaseAndDispatchesThroughIt()
    {
        var output = await RunAsync(std =>
        {
            var shape = IrType.Of(0);
            var plain = IrType.Of(2);
            var self = IrType.ConstructedOf(0);
            var strings = IrType.ConstructedOf(1);
            var numbers = IrType.ConstructedOf(2);
            var classes = ImmutableArray.Create(
                new IrClass("Shape", null, [new IrField("kind", Text)], [1, 2]),
                new IrClass("Tagged", 0, [new IrField("kind", Text), new IrField("tag", ClassT), new IrField("size", Number)],
                    [1, IrClass.InheritedSlot, 2]) { TypeParameterCount = 1 },
                new IrClass("Plain", 0, [new IrField("kind", Text)], [4, 2]));

            var shapeThis = new IrLocal(0, "this", shape);
            var kind = new IrLocal(1, "kind", Text);
            var plainThis = new IrLocal(0, "this", plain);
            var left = new IrLocal(0, "a", shape);
            var right = new IrLocal(1, "b", shape);
            var t = new IrLocal(0, "t", strings);
            var u = new IrLocal(1, "u", shape);
            var main = Entry([t, u],
                Set(t, new IrExpression.NewGeneric(strings, 0, [Str("red"), Num(3)])),
                Say(std, Show(Call(6, Number, Get(t), new IrExpression.New(2, 5, [])))),
                Say(std, CallClosedVirtual(0, 1, 2, Text, Get(t))),
                Say(std, CallVirtual(strings, 2, 2, Text, Get(t))),
                Set(u, new IrExpression.NewGeneric(numbers, 0, [Num(7), Num(2)])),
                Say(std, Show(CallClosedVirtual(0, 0, 1, Number, Get(u)))),
                Say(std, CallClosedVirtual(0, 1, 2, Text, Get(u))),
                Say(std, ShowBool(new IrExpression.InstanceOfGeneric(Get(u), numbers))),
                Say(std, ShowBool(new IrExpression.InstanceOf(Get(u), 0))),
                Say(std, ShowBool(new IrExpression.InstanceOfGeneric(new IrExpression.New(2, 5, []), numbers))),
                Say(std, Show(CallGeneric(3, [strings], Number, Get(t)))),
                Say(std, Show(CallGeneric(4, [Number], Number, Num(41)))),
                Say(std, ShowBool(new IrExpression.InstanceOfGeneric(Get(u), strings))),
                Say(std, ShowBool(CallGeneric(5, [Number], Bool, Get(u)))),
                Say(std, ShowBool(CallGeneric(5, [Text], Bool, Get(u)))),
                Say(std, ShowBool(CallGeneric(6, [Number], Bool, Num(1.5)))),
                Say(std, ShowBool(CallGeneric(6, [Number], Bool, Num(double.NaN)))),
                Say(std, ShowBool(CallGeneric(6, [shape], Bool, Get(u)))),
                Say(std, ShowBool(CallGeneric(6, [Text], Bool, Str("s")))),
                Say(std, ShowBool(CallGeneric(6, [strings], Bool, Get(t)))));
            var functions = ImmutableArray.Create(
                main,
                Member("area", IrFunctionKind.Method, 0, [shapeThis], 0, Number, Return(Num(0))),
                Member("name", IrFunctionKind.Method, 0, [shapeThis], 0, Text, Return(Concat(Str("shape "), Field(Get(shapeThis), 0, Text)))),
                Member("constructor", IrFunctionKind.Constructor, 0, [shapeThis, kind], 1, IrType.Void, SetField(Get(shapeThis), 0, Get(kind))),
                Member("area", IrFunctionKind.Method, 2, [plainThis], 0, Number, Return(Num(1))),
                Member("constructor", IrFunctionKind.Constructor, 2, [plainThis], 0, IrType.Void, Do(Call(3, IrType.Void, Get(plainThis), Str("plain")))),
                Free("total", [left, right], 2, Number, Return(Arithmetic(IrBinaryOperator.Add,
                    CallClosedVirtual(0, 0, 1, Number, Get(left)), CallClosedVirtual(0, 0, 1, Number, Get(right))))));

            var @this = new IrLocal(0, "this", self);
            var tag = new IrLocal(1, "tag", ClassT);
            var size = new IrLocal(2, "size", Number);
            var shapeOf = new IrLocal(0, "shape", T);
            var x = new IrLocal(0, "x", T);
            var templates = ImmutableArray.Create(
                Member("constructor", IrFunctionKind.Constructor, 1, [@this, tag, size], 2, IrType.Void,
                    Do(Call(3, IrType.Void, Get(@this), Str("tagged"))),
                    SetField(Get(@this), 1, Get(tag)),
                    SetField(Get(@this), 2, Get(size))),
                Member("area", IrFunctionKind.Method, 1, [@this], 0, Number,
                    Return(Arithmetic(IrBinaryOperator.Multiply, Field(Get(@this), 2, Number), Field(Get(@this), 2, Number)))),
                Member("label", IrFunctionKind.Method, 1, [@this], 0, ClassT, Return(Field(Get(@this), 1, ClassT))),
                Generic("areaOf", 1, [shapeOf], 1, Number,
                    Return(CallClosedVirtual(0, 0, 1, Number, new IrExpression.Reinterpret(Get(shapeOf), shape)))),
                Generic("plusOne", 1, [x], 1, Number,
                    Return(Arithmetic(IrBinaryOperator.Add, new IrExpression.Reinterpret(Get(x), Number), Num(1)))),
                Generic("isTagged", 1, [new IrLocal(0, "shape", shape)], 1, Bool,
                    Return(new IrExpression.InstanceOfGeneric(Get(new IrLocal(0, "shape", shape)), IrType.ConstructedOf(3)))),
                Generic("isShape", 1, [new IrLocal(0, "x", T)], 1, Bool,
                    Return(new IrExpression.InstanceOf(Get(new IrLocal(0, "x", T)), 0))));
            return Program(std, classes, functions, []) with
            {
                Templates = templates,
                ConstructedTypes =
                [
                    new IrConstructedType(1, [ClassT]),
                    new IrConstructedType(1, [Text]),
                    new IrConstructedType(1, [Number]),
                    new IrConstructedType(1, [T]),
                ],
            };
        });

        Assert.Equal("10\nshape tagged\nred\n4\nshape tagged\ntrue\ntrue\nfalse\n9\n42\nfalse\ntrue\nfalse\nfalse\nfalse\ntrue\nfalse\ntrue\n", output);
    }

    // function constant<T>(value: T): () => T { return () => value; }
    // function twice<T>(f: (x: T) => T): (x: T) => T { return (x: T) => f(f(x)); }
    // function alternate<T>(first: T, second: T): () => T {
    //   let current = first;
    //   return () => { const old = current; current = second; second = old; return old; };
    // }
    // const c = constant<number>(2.5);
    // console.log(c());
    // const s = constant<string>("s");
    // console.log(s());
    // const add = twice<number>((x: number) => x + 3);
    // console.log(add(1));
    // const shout = twice<string>((x: string) => x + "!");
    // console.log(shout("hi"));
    // const flip = alternate<string>("a", "b");
    // console.log(flip());
    // console.log(flip());
    // console.log(flip());
    // const nums = alternate<number>(0.5, -1);
    // console.log(nums());
    // console.log(nums());
    //
    // alternate's bindings are shared with its closure, so each lives in a
    // generic capture cell (template kind 2).
    [Fact]
    public async Task ClosuresInsideGenericFunctionsCaptureValuesAndCells()
    {
        var output = await RunAsync(std =>
        {
            // Function types: 0 () => T, 1 (T) => T, 2 () => number,
            // 3 () => string, 4 (number) => number, 5 (string) => string,
            // 6 (T) => T over the class's parameter.
            var producer = IrType.FunctionOf(0);
            var mapper = IrType.FunctionOf(1);
            var classMapper = IrType.FunctionOf(6);
            var constantEnvironment = IrType.ConstructedOf(0);
            var twiceEnvironment = IrType.ConstructedOf(1);
            var cell = IrType.ConstructedOf(2);
            var classCell = IrType.ConstructedOf(3);
            var alternateEnvironment = IrType.ConstructedOf(4);
            var classes = ImmutableArray.Create(
                new IrClass("<>constant", null, [new IrField("value", ClassT)], [], ClosureBody: 1) { TypeParameterCount = 1 },
                new IrClass("<>twice", null, [new IrField("f", classMapper)], [], ClosureBody: 3) { TypeParameterCount = 1 },
                new IrClass("<>cell", null, [new IrField("value", ClassT)], [], IsCell: true) { TypeParameterCount = 1 },
                new IrClass("<>alternate", null, [new IrField("current", classCell), new IrField("second", classCell)], [], ClosureBody: 5)
                    { TypeParameterCount = 1 },
                new IrClass("<>add", null, [], [], ClosureBody: 1),
                new IrClass("<>shout", null, [], [], ClosureBody: 2));

            var value = new IrLocal(0, "value", T);
            var f = new IrLocal(0, "f", mapper);
            var x = new IrLocal(1, "x", T);
            var firstValue = new IrLocal(0, "first", T);
            var secondValue = new IrLocal(1, "second", T);
            var currentCell = new IrLocal(2, "current", cell);
            var secondCell = new IrLocal(3, "secondCell", cell);
            var alternateThis = new IrLocal(0, "env", alternateEnvironment);
            var old = new IrLocal(1, "old", T);
            IrExpression Cell(int field) => Field(Get(alternateThis), field, cell);
            var templates = ImmutableArray.Create(
                Generic("constant", 1, [value], 1, producer, Return(new IrExpression.GenericClosure(constantEnvironment, [Get(value)], 0))),
                Member("<>constantBody", IrFunctionKind.Closure, 0, [new IrLocal(0, "env", constantEnvironment)], 0, T,
                    Return(Field(Get(new IrLocal(0, "env", constantEnvironment)), 0, T))) with { TypeParameterCount = 1 },
                Generic("twice", 1, [f], 1, mapper, Return(new IrExpression.GenericClosure(twiceEnvironment, [Get(f)], 1))),
                Member("<>twiceBody", IrFunctionKind.Closure, 1, [new IrLocal(0, "env", twiceEnvironment), x], 1, T,
                    Return(new IrExpression.CallValue(Field(Get(new IrLocal(0, "env", twiceEnvironment)), 0, mapper),
                        [new IrExpression.CallValue(Field(Get(new IrLocal(0, "env", twiceEnvironment)), 0, mapper), [Get(x)], T)], T)))
                    with { TypeParameterCount = 1 },
                Generic("alternate", 1, [firstValue, secondValue, currentCell, secondCell], 2, producer,
                    Set(currentCell, new IrExpression.NewGeneric(cell, null, [Get(firstValue)])),
                    Set(secondCell, new IrExpression.NewGeneric(cell, null, [Get(secondValue)])),
                    Return(new IrExpression.GenericClosure(alternateEnvironment, [Get(currentCell), Get(secondCell)], 0))),
                Member("<>alternateBody", IrFunctionKind.Closure, 3, [alternateThis, old], 0, T,
                    Set(old, Field(Cell(0), 0, T)),
                    SetField(Cell(0), 0, Field(Cell(1), 0, T)),
                    SetField(Cell(1), 0, Get(old)),
                    Return(Get(old))) with { TypeParameterCount = 1 });

            var n = new IrLocal(1, "x", Number);
            var word = new IrLocal(1, "x", Text);
            var c = new IrLocal(0, "c", IrType.FunctionOf(2));
            var s = new IrLocal(1, "s", IrType.FunctionOf(3));
            var add = new IrLocal(2, "add", IrType.FunctionOf(4));
            var shout = new IrLocal(3, "shout", IrType.FunctionOf(5));
            var flip = new IrLocal(4, "flip", IrType.FunctionOf(3));
            var nums = new IrLocal(5, "nums", IrType.FunctionOf(2));
            var main = Entry([c, s, add, shout, flip, nums],
                Set(c, CallGeneric(0, [Number], IrType.FunctionOf(2), Num(2.5))),
                Say(std, Show(new IrExpression.CallValue(Get(c), [], Number))),
                Set(s, CallGeneric(0, [Text], IrType.FunctionOf(3), Str("s"))),
                Say(std, new IrExpression.CallValue(Get(s), [], Text)),
                Set(add, CallGeneric(2, [Number], IrType.FunctionOf(4), new IrExpression.Closure(4, [], 4))),
                Say(std, Show(new IrExpression.CallValue(Get(add), [Num(1)], Number))),
                Set(shout, CallGeneric(2, [Text], IrType.FunctionOf(5), new IrExpression.Closure(5, [], 5))),
                Say(std, new IrExpression.CallValue(Get(shout), [Str("hi")], Text)),
                Set(flip, CallGeneric(4, [Text], IrType.FunctionOf(3), Str("a"), Str("b"))),
                Say(std, new IrExpression.CallValue(Get(flip), [], Text)),
                Say(std, new IrExpression.CallValue(Get(flip), [], Text)),
                Say(std, new IrExpression.CallValue(Get(flip), [], Text)),
                Set(nums, CallGeneric(4, [Number], IrType.FunctionOf(2), Num(0.5), Num(-1))),
                Say(std, Show(new IrExpression.CallValue(Get(nums), [], Number))),
                Say(std, Show(new IrExpression.CallValue(Get(nums), [], Number))));
            var functions = ImmutableArray.Create(
                main,
                Member("<>addBody", IrFunctionKind.Closure, 4, [new IrLocal(0, "env", IrType.Of(4)), n], 1, Number,
                    Return(Arithmetic(IrBinaryOperator.Add, Get(n), Num(3)))),
                Member("<>shoutBody", IrFunctionKind.Closure, 5, [new IrLocal(0, "env", IrType.Of(5)), word], 1, Text,
                    Return(Concat(Get(word), Str("!")))));
            return Program(std, classes, functions,
                [
                    new IrFunctionType([], T),
                    new IrFunctionType([T], T),
                    new IrFunctionType([], Number),
                    new IrFunctionType([], Text),
                    new IrFunctionType([Number], Number),
                    new IrFunctionType([Text], Text),
                    new IrFunctionType([ClassT], ClassT),
                ]) with
            {
                Templates = templates,
                ConstructedTypes =
                [
                    new IrConstructedType(0, [T]),
                    new IrConstructedType(1, [T]),
                    new IrConstructedType(2, [T]),
                    new IrConstructedType(2, [ClassT]),
                    new IrConstructedType(3, [T]),
                ],
            };
        });

        Assert.Equal("2.5\ns\n7\nhi!!\na\nb\na\n0.5\n-1\n", output);
    }

    // class Box<T> {
    //   value: T;
    //   constructor(value: T) { this.value = value; }
    //   get(): T { return this.value; }
    //   map<U>(f: (x: T) => U): Box<U> { return new Box<U>(f(this.value)); }
    //   later<U>(f: (x: T) => U): () => U { return () => f(this.get()); }
    // }
    // function unwrap<T>(box: Box<T>): T { return box.get(); }
    // const b = new Box<number>(4);
    // const s = b.map<string>((x: number) => "n=" + x);
    // console.log(unwrap<string>(s));
    // console.log(unwrap<number>(b.map<number>((x: number) => x / 2)));
    // const l = s.later<string>((x: string) => x + "!");
    // b.value = 5;
    // console.log(l());
    // console.log(b.later<boolean>((x: number) => x > 4)());
    // const nested = b.map<Box<number>>((x: number) => new Box<number>(x * 10));
    // console.log(unwrap<number>(unwrap<Box<number>>(nested)));
    //
    // map and later take the class's argument and their own (the template's
    // vector is [T, U]); later's closure environment is generic over both,
    // and its body calls get virtually on an open receiver.
    [Fact]
    public async Task MethodsWithTypeParametersOfTheirOwnRunOnAGenericClass()
    {
        var output = await RunAsync(std =>
        {
            var self = IrType.ConstructedOf(0);
            var boxOfT = IrType.ConstructedOf(1);
            var laterEnvironment = IrType.ConstructedOf(2);
            var laterBodyEnvironment = IrType.ConstructedOf(3);
            var numbers = IrType.ConstructedOf(4);
            var strings = IrType.ConstructedOf(5);
            var boxes = IrType.ConstructedOf(6);
            var U = IrType.FunctionParameter(0);
            var classes = ImmutableArray.Create(
                new IrClass("Box", null, [new IrField("value", ClassT)], [1]) { TypeParameterCount = 1 },
                new IrClass("<>later", null, [new IrField("self", self), new IrField("f", IrType.FunctionOf(1))], [], ClosureBody: 4)
                    { TypeParameterCount = 2 },
                new IrClass("<>describe", null, [], [], ClosureBody: 1),
                new IrClass("<>half", null, [], [], ClosureBody: 2),
                new IrClass("<>bang", null, [], [], ClosureBody: 3),
                new IrClass("<>above", null, [], [], ClosureBody: 4),
                new IrClass("<>tenfold", null, [], [], ClosureBody: 5));

            var @this = new IrLocal(0, "this", self);
            var f = new IrLocal(1, "f", IrType.FunctionOf(0));
            var environment = new IrLocal(0, "env", laterBodyEnvironment);
            var box = new IrLocal(0, "box", boxOfT);
            var templates = ImmutableArray.Create(
                Member("constructor", IrFunctionKind.Constructor, 0, [@this, new IrLocal(1, "value", ClassT)], 1, IrType.Void,
                    SetField(Get(@this), 0, Get(new IrLocal(1, "value", ClassT)))),
                Member("get", IrFunctionKind.Method, 0, [@this], 0, ClassT, Return(Field(Get(@this), 0, ClassT))),
                Member("map", IrFunctionKind.Method, 0, [@this, f], 1, boxOfT,
                    Return(new IrExpression.NewGeneric(boxOfT, 0, [new IrExpression.CallValue(Get(f), [Field(Get(@this), 0, ClassT)], U)])))
                    with { TypeParameterCount = 1 },
                Member("later", IrFunctionKind.Method, 0, [@this, f], 1, IrType.FunctionOf(3),
                    Return(new IrExpression.GenericClosure(laterEnvironment, [Get(@this), Get(f)], 3))) with { TypeParameterCount = 1 },
                Member("<>laterBody", IrFunctionKind.Closure, 1, [environment], 0, IrType.FunctionParameter(1),
                    Return(new IrExpression.CallValue(Field(Get(environment), 1, IrType.FunctionOf(2)),
                        [CallVirtual(boxOfT, 0, 1, T, Field(Get(environment), 0, boxOfT))], IrType.FunctionParameter(1))))
                    with { TypeParameterCount = 2 },
                Generic("unwrap", 1, [box], 1, T, Return(CallVirtual(boxOfT, 0, 1, T, Get(box)))));

            IrExpression X(IrType type) => Get(new IrLocal(1, "x", type));
            IrFunction Lambda(string name, int environmentClass, IrType parameter, IrType result, IrExpression body) =>
                Member(name, IrFunctionKind.Closure, environmentClass,
                    [new IrLocal(0, "env", IrType.Of(environmentClass)), new IrLocal(1, "x", parameter)], 1, result, Return(body));
            var b = new IrLocal(0, "b", numbers);
            var s = new IrLocal(1, "s", strings);
            var l = new IrLocal(2, "l", IrType.FunctionOf(7));
            var nested = new IrLocal(3, "nested", boxes);
            var main = Entry([b, s, l, nested],
                Set(b, new IrExpression.NewGeneric(numbers, 0, [Num(4)])),
                Set(s, CallGeneric(2, [Number, Text], strings, Get(b), new IrExpression.Closure(2, [], 4))),
                Say(std, CallGeneric(5, [Text], Text, Get(s))),
                Say(std, Show(CallGeneric(5, [Number], Number,
                    CallGeneric(2, [Number, Number], numbers, Get(b), new IrExpression.Closure(3, [], 5))))),
                Set(l, CallGeneric(3, [Text, Text], IrType.FunctionOf(7), Get(s), new IrExpression.Closure(4, [], 6))),
                SetField(Get(b), 0, Num(5)),
                Say(std, new IrExpression.CallValue(Get(l), [], Text)),
                Say(std, ShowBool(new IrExpression.CallValue(
                    CallGeneric(3, [Number, Bool], IrType.FunctionOf(9), Get(b), new IrExpression.Closure(5, [], 8)), [], Bool))),
                Set(nested, CallGeneric(2, [Number, numbers], boxes, Get(b), new IrExpression.Closure(6, [], 10))),
                Say(std, Show(CallGeneric(5, [Number], Number, CallGeneric(5, [numbers], numbers, Get(nested))))));
            var functions = ImmutableArray.Create(
                main,
                Lambda("<>describeBody", 2, Number, Text, Concat(Str("n="), Show(X(Number)))),
                Lambda("<>halfBody", 3, Number, Number, Arithmetic(IrBinaryOperator.Divide, X(Number), Num(2))),
                Lambda("<>bangBody", 4, Text, Text, Concat(X(Text), Str("!"))),
                Lambda("<>aboveBody", 5, Number, Bool, Compare(IrBinaryOperator.Greater, X(Number), Num(4))),
                Lambda("<>tenfoldBody", 6, Number, numbers,
                    new IrExpression.NewGeneric(numbers, 0, [Arithmetic(IrBinaryOperator.Multiply, X(Number), Num(10))])));
            return Program(std, classes, functions,
                [
                    new IrFunctionType([ClassT], U),
                    new IrFunctionType([ClassT], IrType.ClassParameter(1)),
                    new IrFunctionType([T], IrType.FunctionParameter(1)),
                    new IrFunctionType([], U),
                    new IrFunctionType([Number], Text),
                    new IrFunctionType([Number], Number),
                    new IrFunctionType([Text], Text),
                    new IrFunctionType([], Text),
                    new IrFunctionType([Number], Bool),
                    new IrFunctionType([], Bool),
                    new IrFunctionType([Number], numbers),
                ]) with
            {
                Templates = templates,
                ConstructedTypes =
                [
                    new IrConstructedType(0, [ClassT]),
                    new IrConstructedType(0, [T]),
                    new IrConstructedType(1, [ClassT, T]),
                    new IrConstructedType(1, [T, IrType.FunctionParameter(1)]),
                    new IrConstructedType(0, [Number]),
                    new IrConstructedType(0, [Text]),
                    new IrConstructedType(0, [numbers]),
                ],
            };
        });

        Assert.Equal("n=4\n2\nn=4!\ntrue\n50\n", output);
    }

    // Std's equalsOf<T> is a template compiled into
    // Std.rmod by the Caldril compiler; this module imports it as a generic
    // callable and instantiates it at its own types, from closed code and
    // from inside its own template (VM-GEN-005).
    // function sameViaStd<T>(a: T, b: T): boolean { return equalsOf<T>(a, b); }
    // With equalsOf<T>(a, b) as a === b for these types:
    // console.log(equalsOf<number>(0.3, 0.1 + 0.2));
    // console.log(equalsOf<string>("ab", "a" + "b"));
    // console.log(sameViaStd<number>(NaN, NaN));
    // const pt = new Point(1);
    // console.log(sameViaStd<Point>(pt, pt));
    // console.log(sameViaStd<Point>(pt, new Point(1)));
    [Fact]
    public async Task ALinkedModulesTemplateIsInstantiatedAtThisModulesTypes()
    {
        var output = await RunAsync(std =>
        {
            var exported = std.Image.Contract.Callables.Single(static callable => callable.Identity.Name == "equalsOf");
            IrExpression.Call EqualsOf(IrType type, IrExpression a, IrExpression b) =>
                new(new IrCallee.ImportedGeneric(exported.Identity, exported.Parameters, exported.Signature, [type]), [a, b], Bool);
            var point = IrType.Of(0);
            var a = new IrLocal(0, "a", T);
            var b = new IrLocal(1, "b", T);
            var pt = new IrLocal(0, "pt", point);
            var main = Entry([pt],
                Say(std, ShowBool(EqualsOf(Number, Num(0.3), Arithmetic(IrBinaryOperator.Add, Num(0.1), Num(0.2))))),
                Say(std, ShowBool(EqualsOf(Text, Str("ab"), Concat(Str("a"), Str("b"))))),
                Say(std, ShowBool(CallGeneric(0, [Number], Bool, Num(double.NaN), Num(double.NaN)))),
                Set(pt, new IrExpression.New(0, null, [Num(1)])),
                Say(std, ShowBool(CallGeneric(0, [point], Bool, Get(pt), Get(pt)))),
                Say(std, ShowBool(CallGeneric(0, [point], Bool, Get(pt), new IrExpression.New(0, null, [Num(1)])))));
            return Program(std, [new IrClass("Point", null, [new IrField("x", Number)], [])], [main], []) with
            {
                Templates = [Generic("sameViaStd", 1, [a, b], 2, Bool, Return(EqualsOf(T, Get(a), Get(b))))],
            };
        });

        Assert.Equal("false\ntrue\nfalse\ntrue\nfalse\n", output);
    }

    // ---- what the backend refuses -------------------------------------------

    private static async Task RefusesAsync(Func<LinkedModule, ExecutableProgram> build, string reason)
    {
        var std = await Toolchain.StandardLibraryAsync();
        var error = Assert.Throws<NotSupportedException>(() => ModuleEmitter.Emit(build(std)));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    private static readonly IrFunction Nothing = new("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, []);

    private static IrClass Holder(string name = "Box") =>
        new(name, null, [new IrField("value", ClassT)], []) { TypeParameterCount = 1 };

    // function nest<T>(n: number, value: T): void {
    //   if (n > 0) nest<Box<T>>(n - 1, new Box<T>(value));
    // }
    // Each instantiation asks for a larger one: the instantiations never close.
    [Fact]
    public Task PolymorphicRecursionIsRefused() => RefusesAsync(std =>
    {
        var nested = IrType.ConstructedOf(0);
        var n = new IrLocal(0, "n", Number);
        var value = new IrLocal(1, "value", T);
        var nest = Generic("nest", 1, [n, value], 2, IrType.Void,
            new IrStatement.If(Compare(IrBinaryOperator.Greater, Get(n), Num(0)),
                [Do(CallGeneric(0, [nested], IrType.Void, Arithmetic(IrBinaryOperator.Subtract, Get(n), Num(1)),
                    new IrExpression.NewGeneric(nested, null, [Get(value)])))],
                []));
        var main = Entry([], Do(CallGeneric(0, [Number], IrType.Void, Num(3), Num(1))));
        return Program(std, [Holder()], [main], []) with
        {
            Templates = [nest],
            ConstructedTypes = [new IrConstructedType(0, [T])],
        };
    }, "polymorphic recursion");

    // class Chain<T> { next: Chain<Chain<T>>; }: every instantiation's field
    // type is a larger instantiation.
    [Fact]
    public Task AnExpandingFieldTypeIsRefused() => RefusesAsync(std =>
        Program(std, [new IrClass("Chain", null, [new IrField("next", IrType.ConstructedOf(1))], []) { TypeParameterCount = 1 }], [Nothing], []) with
        {
            ConstructedTypes = [new IrConstructedType(0, [ClassT]), new IrConstructedType(0, [IrType.ConstructedOf(0)])],
        }, "polymorphic recursion");

    // class Box<T> { wrap<S>(): Box<T[]> } with wrap listed in Box's template
    // (not IsCallOnly): the loader resolves the part of a listed generic method's
    // signature that names only class parameters when it stamps the class, so
    // Box<T> stamps Box<T[]>, which stamps Box<T[][]>, without end.
    [Fact]
    public Task AListedGenericMethodNamingItsClassAtALargerArgumentIsRefused() => RefusesAsync(std =>
    {
        var items = new IrLocal(1, "items", IrType.ArrayOf(ClassT));
        var wrap = Member("wrap", IrFunctionKind.Method, 0, [new IrLocal(0, "this", IrType.ConstructedOf(0)), items], 1, IrType.ConstructedOf(1),
            Return(new IrExpression.NewGeneric(IrType.ConstructedOf(1), null, [Get(items)])))
            with { TypeParameterCount = 1 };
        return Program(std, [Holder()], [Nothing], []) with
        {
            Templates = [wrap],
            ConstructedTypes = [new IrConstructedType(0, [ClassT]), new IrConstructedType(0, [IrType.ArrayOf(ClassT)])],
        };
    }, "polymorphic recursion");

    // class Derived<T> extends Base<...>: a generic base names its type
    // arguments (IrClass.BaseArguments; GenericBasesTests runs one that does).
    [Fact]
    public Task AGenericBaseWithoutItsTypeArgumentsIsRefused() => RefusesAsync(std =>
        Program(std, [Holder("Base"), new IrClass("Derived", 0, [new IrField("value", ClassT)], []) { TypeParameterCount = 1 }], [Nothing], []),
        "type arguments to its base");

    // class Numbers extends Box<number>: a closed class over an instantiation
    // names its base's type arguments too (GenericsCompletenessTests
    // runs one that does).
    [Fact]
    public Task AClosedClassOverAGenericClassNamesItsBaseArguments() => RefusesAsync(std =>
        Program(std, [Holder(), new IrClass("Numbers", 0, [new IrField("value", Number)], [])], [Nothing], []),
        "type arguments to its base");

    // class Box<T> { map<U>(): U } with map virtual: a dispatch slot binds
    // one instantiation, so a generic method is called directly.
    [Fact]
    public Task AVirtualGenericMethodIsRefused() => RefusesAsync(std =>
    {
        var box = Holder() with { VTable = [0] };
        var map = Member("map", IrFunctionKind.Method, 0, [new IrLocal(0, "this", IrType.ConstructedOf(0))], 0, IrType.Void)
            with { TypeParameterCount = 1 };
        return Program(std, [box], [Nothing], []) with
        {
            Templates = [map],
            ConstructedTypes = [new IrConstructedType(0, [ClassT])],
        };
    }, "cannot be virtual");

    private static ExecutableProgram IdentityProgram(LinkedModule std, params IrStatement[] main) =>
        Program(std, [Holder()], [Entry([], main)], []) with
        {
            Templates = [Generic("identity", 1, [new IrLocal(0, "value", T)], 1, T, Return(Get(new IrLocal(0, "value", T))))],
        };

    // spec: CMP-EMIT-006(2)
    [Fact]
    public Task EveryTypeArgumentIsNamed() => RefusesAsync(std =>
        IdentityProgram(std, Do(CallGeneric(0, [], Number, Num(1)))), "takes 1 type arguments");

    [Fact]
    public Task VoidIsNotATypeArgument() => RefusesAsync(std =>
        IdentityProgram(std, Do(CallGeneric(0, [IrType.Void], Number, Num(1)))), "is not a type argument");

    [Fact]
    public Task AGenericClassIsUsedThroughAConstructedType() => RefusesAsync(std =>
        IdentityProgram(std, Do(CallGeneric(0, [IrType.Of(0)], IrType.Of(0), Num(1)))), "without type arguments");

    // function same<T, U>(a: T, b: U): boolean { return a === b; } compares
    // values whose representations can differ.
    [Fact]
    public Task ComparingValuesOfTwoTypeParametersIsRefused() => RefusesAsync(std =>
    {
        var a = new IrLocal(0, "a", T);
        var b = new IrLocal(1, "b", IrType.FunctionParameter(1));
        return Program(std, [], [Nothing], []) with
        {
            Templates = [Generic("same", 2, [a, b], 2, Bool, Return(Compare(IrBinaryOperator.Equal, Get(a), Get(b))))],
        };
    }, "same type parameter");
}
