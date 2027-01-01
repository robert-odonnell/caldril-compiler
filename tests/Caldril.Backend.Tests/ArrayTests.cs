using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Backend.Verification;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Raw arrays (Ir/Arrays.cs), built in IR and run on the native VM. Expected output follows Caldril's
// TypeScript profile.
public sealed class ArrayTests
{
    private static readonly IrType Numbers = IrType.ArrayOf(IrType.Number);

    // spec: VM-VER-014(8)
    [Fact]
    public void ArrayOperandsEncodeTheirIndexTypeAndValidateTheirElement()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var array = main.Local("array", Numbers);
        var index = main.Local("index", IrType.Number);
        var function = main.Build(
            Set(array, ArrayOf(IrType.Number, Num(7))),
            Set(index, Num(0)),
            Store(Get(array), Get(index), At(Get(array), Num(0))),
            Set(index, At(Get(array), Get(index))),
            Set(index, Length(Get(array))));
        var program = new ExecutableProgram(new ModuleIdentity("ArrayOps"), [], [], [function], []);
        var image = ModuleEmitter.Emit(program);
        var body = image.Functions[0].Body;
        var instructions = Instructions.Of(body.Code);
        foreach (var opcode in new[] { OpCode.ArrSetI32, OpCode.ArrSetF64, OpCode.ArrGetI32, OpCode.ArrGetF64, OpCode.ArrLenF64 })
            Assert.Contains(instructions, instruction => instruction.OpCode == opcode);

        var get = Assert.Single(instructions, instruction => instruction.OpCode == OpCode.ArrGetI32);
        // Reading the f64 element into the i32 index slot must fail before execution.
        var offset = checked((int)get.Offset);
        var invalidCode = body.Code.SetItem(offset + 1, body.Code[offset + 5]).SetItem(offset + 2, body.Code[offset + 6]);
        var invalid = image with { Functions = [image.Functions[0] with { Body = body with { Code = invalidCode } }] };
        Assert.False(ModuleVerifier.Verify(invalid).IsValid);
    }

    // const a = [1.5, 2, 3]; a[1] = 20;
    // console.log(a.length); console.log(a[0]); console.log(a[1]); console.log(a[2]);
    // spec: VM-LAYOUT-003(6)
    [Fact]
    public async Task ANumberArrayIsBuiltReadWrittenAndMeasured()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1.5), Num(2), Num(3))),
                Store(Get(a), Num(1), Num(20)),
                PrintNumber(std, Length(Get(a))),
                PrintNumber(std, At(Get(a), Neg(Num(0)))),
                PrintNumber(std, At(Get(a), Num(1))),
                PrintNumber(std, At(Get(a), Num(2))),
            ];
        });

        AssertOutput(run, "3\n1.5\n20\n3\n");
    }

    // An array held as an Object: its length and a boxed element are read from the array itself, so
    // a later write is seen. An index that is no integer has no element.
    // spec: VM-LAYOUT-011(2), VM-LAYOUT-011(3)
    [Fact]
    public async Task AnArrayHeldAsAnObjectGivesItsLengthAndBoxedElements()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            var o = main.Local("o", IrType.Object);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1.5), Num(2))),
                Set(o, new IrExpression.Inject(Get(a), IrType.Object)),
                Store(Get(a), Num(1), Num(20)),
                PrintNumber(std, Length(Get(o))),
                PrintNumber(std, new IrExpression.Narrow(new IrExpression.ArrayGetObject(Get(o), Num(1)), IrType.Number)),
            ];
        });

        AssertOutput(run, "2\n20\n");
    }

    // spec: VM-VER-014(8)
    [Fact]
    public void ABoxedElementReadTakesAnObjectAndANumber()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var array = main.Local("array", Numbers);
        var item = main.Local("item", IrType.Object.OrNull());
        var program = new ExecutableProgram(new ModuleIdentity("BoxedRead"), [], [], [main.Build(
            Set(array, ArrayOf(IrType.Number, Num(7))),
            Set(item, new IrExpression.ArrayGetObject(Get(array), Num(0))),
            Set(item, new IrExpression.ArrayGetObject(new IrExpression.Inject(Get(array), IrType.Object), True)))], []);
        var errors = IrVerifier.Verify(program).Errors;
        Assert.Equal(2, errors.Length);
        Assert.All(errors, static error => Assert.Equal(IrRules.Clause(IrRules.NodeTyping, 1), error.Rule));
    }

    // console.log([1, 2, 3][3]) is undefined in JavaScript; the profile traps (Q2).
    [Fact]
    public async Task AnOutOfBoundsReadTraps()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1), Num(2), Num(3))),
                Do(Print(std, Text("before"))),
                PrintNumber(std, At(Get(a), Add(Num(1), Num(2)))),
                Do(Print(std, Text("after"))),
            ];
        });

        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.Contains("array index must be an integer from zero to length minus one", run.StandardError);
    }

    // const flags = [true, false]; flags[1] = true; console.log(String(flags[0] && flags[1]));
    // const words = ["é", "😀"]; console.log(words[0] + words[1]);
    // const points = [new Point(1), new Point(2)]; points[0] = new Point(5); console.log(points[0].x + points[1].x);
    // const fns = [x => x + 1, x => x * 2]; console.log(fns[1](fns[0](3)));
    // const grid = [["a", "b"], ["c"]]; console.log(grid[0][1] + grid[1][0] + grid.length + grid[0].length);
    [Fact]
    public async Task ArraysHoldEveryValueType()
    {
        // Classes: 0 Point { x }, 1 and 2 the closure environments of the two
        // function values; functions: 0 main, 1 x => x + 1, 2 x => x * 2.
        var point = IrType.Of(0);
        var unary = IrType.FunctionOf(0);
        var strings = IrType.ArrayOf(IrType.String);
        var run = await RunMainAsync((std, main) =>
        {
            var flags = main.Local("flags", IrType.ArrayOf(IrType.Boolean));
            var words = main.Local("words", strings);
            var points = main.Local("points", IrType.ArrayOf(point));
            var functions = main.Local("fns", IrType.ArrayOf(unary));
            var grid = main.Local("grid", IrType.ArrayOf(strings));
            return
            [
                Set(flags, ArrayOf(IrType.Boolean, True, False)),
                Store(Get(flags), Num(1), True),
                PrintBoolean(std, And(At(Get(flags), Num(0)), At(Get(flags), Num(1)))),
                Set(words, ArrayOf(IrType.String, Text("é"), Text("😀"))),
                Do(Print(std, Concat(At(Get(words), Num(0)), At(Get(words), Num(1))))),
                Set(points, ArrayOf(point, NewPoint(1), NewPoint(2))),
                Store(Get(points), Num(0), NewPoint(5)),
                PrintNumber(std, Add(X(At(Get(points), Num(0))), X(At(Get(points), Num(1))))),
                Set(functions, ArrayOf(unary, new IrExpression.Closure(1, [], 0), new IrExpression.Closure(2, [], 0))),
                PrintNumber(std, new IrExpression.CallValue(At(Get(functions), Num(1)),
                    [new IrExpression.CallValue(At(Get(functions), Num(0)), [Num(3)], IrType.Number)], IrType.Number)),
                Set(grid, ArrayOf(strings, ArrayOf(IrType.String, Text("a"), Text("b")), ArrayOf(IrType.String, Text("c")))),
                Do(Print(std, Concat(Concat(At(At(Get(grid), Num(0)), Num(1)), At(At(Get(grid), Num(1)), Num(0))),
                    Concat(NumberText(Length(Get(grid))), NumberText(Length(At(Get(grid), Num(0)))))))),
            ];
        },
        classes:
        [
            new IrClass("Point", null, [new IrField("x", IrType.Number)], []),
            new IrClass("increment", null, [], [], ClosureBody: 1),
            new IrClass("double", null, [], [], ClosureBody: 2),
        ],
        functionTypes: [new IrFunctionType([IrType.Number], IrType.Number)],
        more: () => [ClosureBody("increment", 1, x => Add(x, Num(1))), ClosureBody("double", 2, x => Mul(x, Num(2)))]);

        AssertOutput(run, "true\né😀\n7\n8\nbc22\n");
    }

    // new Array(n).fill(value) for each element type, and for n of 0.
    [Fact]
    public async Task ANewArrayIsFilledWithItsValue()
    {
        var point = IrType.Of(0);
        var run = await RunMainAsync((std, main) =>
        {
            var zeros = main.Local("zeros", Numbers);
            var p = main.Local("p", point);
            var ps = main.Local("ps", IrType.ArrayOf(point));
            var ss = main.Local("ss", IrType.ArrayOf(IrType.String));
            return
            [
                Set(zeros, NewArray(IrType.Number, Num(3), Num(0))),
                PrintNumber(std, Length(Get(zeros))),
                PrintNumber(std, At(Get(zeros), Num(2))),
                PrintNumber(std, At(NewArray(IrType.Number, Add(Num(1), Num(1)), Num(7)), Num(1))),
                PrintBoolean(std, At(NewArray(IrType.Boolean, Num(2), False), Num(1))),
                PrintBoolean(std, At(NewArray(IrType.Boolean, Num(2), True), Num(0))),
                Set(ss, NewArray(IrType.String, Num(3), Text("ab"))),
                Do(Print(std, Concat(At(Get(ss), Num(0)), At(Get(ss), Num(2))))),
                Set(p, NewPoint(4)),
                Set(ps, NewArray(point, Num(2), Get(p))),
                PrintBoolean(std, Eq(At(Get(ps), Num(0)), At(Get(ps), Num(1)))),
                PrintNumber(std, Length(NewArray(IrType.Number, Num(0), Num(1)))),
            ];
        },
        classes: [new IrClass("Point", null, [new IrField("x", IrType.Number)], [])]);

        AssertOutput(run, "3\n0\n7\nfalse\ntrue\nabab\ntrue\n0\n");
    }

    // const a = [1, 2]; const b = a;
    // console.log(a.push(3, 4)); console.log(b.length); console.log(b[3]);
    // console.log(a.push(...a)); console.log(b.length); console.log(b[7]);
    [Fact]
    public async Task AppendGrowsTheArrayInPlaceForEveryAlias()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            var b = main.Local("b", Numbers);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1), Num(2))),
                Set(b, Get(a)),
                PrintNumber(std, new IrExpression.ArrayAppend(Get(a), ArrayOf(IrType.Number, Num(3), Num(4)))),
                PrintNumber(std, Length(Get(b))),
                PrintNumber(std, At(Get(b), Num(3))),
                PrintNumber(std, new IrExpression.ArrayAppend(Get(a), Get(a))),
                PrintNumber(std, Length(Get(b))),
                PrintNumber(std, At(Get(b), Num(7))),
            ];
        });

        AssertOutput(run, "4\n4\n4\n8\n8\n4\n");
    }

    // const a = [1, 2, 3]; const b = a; a.length = 1;
    // console.log(b.length); console.log(b[0]); a.length = 0; console.log(b.length);
    [Fact]
    public async Task TruncateShortensTheArrayInPlace()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            var b = main.Local("b", Numbers);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1), Num(2), Num(3))),
                Set(b, Get(a)),
                Do(new IrExpression.ArrayTruncate(Get(a), Num(1))),
                PrintNumber(std, Length(Get(b))),
                PrintNumber(std, At(Get(b), Num(0))),
                Do(new IrExpression.ArrayTruncate(Get(a), Num(0))),
                PrintNumber(std, Length(Get(b))),
            ];
        });

        AssertOutput(run, "1\n1\n0\n");
    }

    // const a = [1, 2, 3, 4]; const s = a.slice(1, 3); s[0] = 99;
    // console.log(s.length); console.log(s[0]); console.log(s[1]); console.log(a[1]);
    // const b = a; const c = a.slice(0, 1);
    // console.log(String(a === b)); console.log(String(a === c)); console.log(String(a !== c));
    // console.log([10, 20][-0]);
    [Fact]
    public async Task SliceCopiesAndArraysCompareByIdentity()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            var s = main.Local("s", Numbers);
            var b = main.Local("b", Numbers);
            var c = main.Local("c", Numbers);
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1), Num(2), Num(3), Num(4))),
                Set(s, new IrExpression.ArraySlice(Get(a), Num(1), Num(2))),
                Store(Get(s), Num(0), Num(99)),
                PrintNumber(std, Length(Get(s))),
                PrintNumber(std, At(Get(s), Num(0))),
                PrintNumber(std, At(Get(s), Num(1))),
                PrintNumber(std, At(Get(a), Num(1))),
                Set(b, Get(a)),
                Set(c, new IrExpression.ArraySlice(Get(a), Num(0), Num(1))),
                PrintBoolean(std, Eq(Get(a), Get(b))),
                PrintBoolean(std, Eq(Get(a), Get(c))),
                PrintBoolean(std, Ne(Get(a), Get(c))),
                PrintNumber(std, At(ArrayOf(IrType.Number, Num(10), Num(20)), Neg(Num(0)))),
            ];
        });

        AssertOutput(run, "2\n99\n3\n2\ntrue\nfalse\ntrue\n10\n");
    }

    // A byte array is the VM's array<u8>, what strings convert to and from:
    // new TextEncoder().encode("é😀") has 6 bytes, 195 first and 128 last;
    // new TextDecoder().decode(Uint8Array.of(104, 105)) is "hi"; a stored
    // number keeps its low byte, as a Uint8Array's does (300 -> 44, -1 -> 255,
    // 1.7 -> 1). Appending to the encoded bytes shows both have one element type.
    [Fact]
    public async Task ByteArraysConvertToAndFromStrings()
    {
        var run = await RunMainAsync((std, main) =>
        {
            var bytes = main.Local("bytes", IrType.Bytes);
            var u = main.Local("u", IrType.Bytes);
            return
            [
                Set(bytes, new IrExpression.StringToBytes(Text("é😀"))),
                PrintNumber(std, Length(Get(bytes))),
                PrintNumber(std, At(Get(bytes), Num(0))),
                PrintNumber(std, At(Get(bytes), Num(5))),
                Do(Print(std, new IrExpression.StringFromBytes(new IrExpression.ArrayLiteral(IrType.Bytes, [Num(104), Num(105)])))),
                Set(u, new IrExpression.NewArray(IrType.Bytes, Num(3), Num(0))),
                Store(Get(u), Num(0), Num(300)),
                Store(Get(u), Num(1), Num(-1)),
                Store(Get(u), Num(2), Num(1.7)),
                PrintNumber(std, At(Get(u), Num(0))),
                PrintNumber(std, At(Get(u), Num(1))),
                PrintNumber(std, At(Get(u), Num(2))),
                Do(new IrExpression.ArrayAppend(Get(bytes), new IrExpression.ArrayLiteral(IrType.Bytes, [Num(33)]))),
                Do(Print(std, new IrExpression.StringFromBytes(Get(bytes)))),
            ];
        });

        AssertOutput(run, "6\n195\n128\nhi\n44\n255\n1\né😀!\n");
    }

    // Arrays hold their elements across collections: the reference flag
    // makes the collector trace a string array's elements and a class
    // field's array. 20,000 iterations allocate far more than the heap's
    // collection threshold.
    // const holder = { items: ["first", "second"] }; let keep = [];
    // for (let i = 0; i < 20000; i++) { const s = "item" + i; keep.push(s); const junk = s + s + s; }
    // console.log(keep.length); console.log(keep[0] + keep[19999]); console.log(holder.items[1]);
    [Fact]
    public async Task ArrayElementsSurviveCollection()
    {
        var strings = IrType.ArrayOf(IrType.String);
        var run = await RunMainAsync((std, main) =>
        {
            var holder = main.Local("holder", IrType.Of(0));
            var keep = main.Local("keep", strings);
            var i = main.Local("i", IrType.Number);
            var s = main.Local("s", IrType.String);
            var junk = main.Local("junk", IrType.String);
            return
            [
                Set(holder, new IrExpression.New(0, null, [ArrayOf(IrType.String, Text("first"), Text("second"))])),
                Set(keep, ArrayOf(IrType.String)),
                Set(i, Num(0)),
                While(Lt(Get(i), Num(20000)),
                    Set(s, Concat(Text("item"), NumberText(Get(i)))),
                    Do(new IrExpression.ArrayAppend(Get(keep), ArrayOf(IrType.String, Get(s)))),
                    Set(junk, Concat(Concat(Get(s), Get(s)), Get(s))),
                    Set(i, Add(Get(i), Num(1)))),
                PrintNumber(std, Length(Get(keep))),
                Do(Print(std, Concat(At(Get(keep), Num(0)), At(Get(keep), Num(19999))))),
                Do(Print(std, At(new IrExpression.GetField(Get(holder), 0, strings), Num(1)))),
            ];
        },
        classes: [new IrClass("Holder", null, [new IrField("items", strings)], [])]);

        AssertOutput(run, "20000\nitem0item19999\nsecond\n");
    }

    // Every malformed index, length or range traps InvalidArray after the
    // output before it, as an out-of-bounds read does (profile Q2): a
    // fractional or NaN index is never truncated to a valid one, and an
    // assignment past the end does not grow the array.
    // spec: VM-LAYOUT-003(6)
    [Theory]
    [InlineData("read at the length")]
    [InlineData("read at -1")]
    [InlineData("read at 1.5")]
    [InlineData("read at NaN")]
    [InlineData("write at infinity")]
    [InlineData("read at 2^32")]
    [InlineData("write at the length")]
    [InlineData("new with a negative length")]
    [InlineData("new with a fractional length")]
    [InlineData("truncate beyond the length")]
    [InlineData("slice beyond the end")]
    public async Task AMalformedIndexOrLengthTraps(string error)
    {
        var run = await RunMainAsync((std, main) =>
        {
            var a = main.Local("a", Numbers);
            var nan = Div(Num(0), Num(0));
            IrStatement failing = error switch
            {
                "read at the length" => PrintNumber(std, At(Get(a), Length(Get(a)))),
                "read at -1" => PrintNumber(std, At(Get(a), Num(-1))),
                "read at 1.5" => PrintNumber(std, At(Get(a), Add(Num(1), Num(0.5)))),
                "read at NaN" => PrintNumber(std, At(Get(a), nan)),
                "write at infinity" => Store(Get(a), Div(Num(1), Num(0)), Num(4)),
                "read at 2^32" => PrintNumber(std, At(Get(a), Mul(Num(65536), Num(65536)))),
                "write at the length" => Store(Get(a), Num(3), Num(4)),
                "new with a negative length" => PrintNumber(std, Length(NewArray(IrType.Number, Sub(Num(0), Num(1)), Num(0)))),
                "new with a fractional length" => PrintNumber(std, Length(NewArray(IrType.Number, Div(Num(3), Num(2)), Num(0)))),
                "truncate beyond the length" => Do(new IrExpression.ArrayTruncate(Get(a), Num(4))),
                _ => Do(new IrExpression.ArraySlice(Get(a), Num(2), Num(2))),
            };
            return
            [
                Set(a, ArrayOf(IrType.Number, Num(1), Num(2), Num(3))),
                Do(Print(std, Text("before"))),
                failing,
                Do(Print(std, Text("after"))),
            ];
        });

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith("trap InvalidArray:", run.StandardError);
    }

    // spec: CMP-IR-005(2)
    [Fact]
    public void TheVerifierRefusesAnElementOfTheWrongType()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var a = main.Local("a", Numbers);
        var program = new ExecutableProgram(new Caldril.Modules.ModuleIdentity("program"), [], [],
            [main.Build(Set(a, ArrayOf(IrType.Number, Text("one"))))], []);

        var error = Assert.Throws<Caldril.Core.CompilerInvariantException>(() => Caldril.Backend.Emission.ModuleEmitter.Emit(program));
        Assert.Contains("An array literal's element is String, where Number is expected.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ArrayTypesAreStructural()
    {
        var grid = IrType.ArrayOf(IrType.ArrayOf(IrType.Of(3)));
        Assert.Equal(grid, IrType.ArrayOf(IrType.ArrayOf(IrType.Of(3))));
        Assert.NotEqual(grid, IrType.ArrayOf(IrType.ArrayOf(IrType.Of(4))));
        Assert.Equal(IrType.ArrayOf(IrType.Of(3)), grid.ElementType());
        Assert.Equal(IrType.Of(3), grid.ElementType().ElementType());
        Assert.Equal(IrType.Number, IrType.ArrayOf(IrType.Number).ElementType());
        Assert.Equal(IrType.Number, IrType.Bytes.ElementType());
        Assert.True(IrType.Bytes.IsByteArray);
        Assert.False(IrType.ArrayOf(IrType.Number).IsByteArray);
        Assert.Equal(IrType.Bytes, IrType.ArrayOf(IrType.Bytes).ElementType());
        Assert.NotEqual(IrType.Bytes, IrType.ArrayOf(IrType.Number));
        Assert.Equal(grid.GetHashCode(), IrType.ArrayOf(IrType.ArrayOf(IrType.Of(3))).GetHashCode());
        Assert.True(grid.IsReference);
        var deep = Enumerable.Range(0, 20).Aggregate(IrType.String, static (element, _) => IrType.ArrayOf(element));
        Assert.Equal(IrType.String, Enumerable.Range(0, 20).Aggregate(deep, static (array, _) => array.ElementType()));
        Assert.Throws<ArgumentException>(() => IrType.ArrayOf(IrType.Void));
        Assert.Throws<InvalidOperationException>(() => IrType.Number.ElementType());
    }

    // ---- helpers ------------------------------------------------------------

    private static IrExpression.NewArray NewArray(IrType element, IrExpression length, IrExpression fill) =>
        new IrExpression.NewArray(IrType.ArrayOf(element), length, fill);

    private static IrExpression.New NewPoint(double x) => new IrExpression.New(0, null, [Num(x)]);

    private static IrExpression.GetField X(IrExpression point) => new IrExpression.GetField(point, 0, IrType.Number);

    // A closure body over an empty environment of class `environment`.
    private static IrFunction ClosureBody(string name, int environment, Func<IrExpression, IrExpression> body)
    {
        var self = new IrLocal(0, "env", IrType.Of(environment));
        var x = new IrLocal(1, "x", IrType.Number);
        return new IrFunction(name, IrFunctionKind.Closure, environment, 1, [self, x], IrType.Number,
            [Return(body(Get(x)))]);
    }

    // A free function of a Std namespace, as Std.<space>.<name>(arguments).
    internal static IrExpression CallStd(LinkedModule std, string space, string name, IrType result, params IrExpression[] arguments)
    {
        var callable = std.Image.Contract.Callables.Single(callable =>
            callable.Identity.Name == name &&
            callable.Identity.Owner is Caldril.Modules.SymbolOwnerIdentity.Namespace { Path: var owner } &&
            owner.Segments.Length > 0 && owner.Segments[^1] == space);
        return new IrExpression.Call(new IrCallee.Imported(callable.Identity, callable.Signature), [.. arguments], result);
    }


    internal delegate IEnumerable<IrStatement> MainBody(LinkedModule std, IrFunctionBuilder main);

    // Runs `main` (function 0) with the given body, after which it returns 0.
    internal static Task<ToolRun> RunMainAsync(MainBody body, ImmutableArray<IrClass> classes = default,
        ImmutableArray<IrFunctionType> functionTypes = default, Func<ImmutableArray<IrFunction>>? more = null,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "") =>
        Toolchain.EmitAndRunAsync(std =>
        {
            var main = new IrFunctionBuilder("main", IrType.ExitCode);
            var statements = body(std, main).ToArray();
            return Program(std, classes.IsDefault ? [] : classes,
                [main.Build(statements), .. more?.Invoke() ?? []],
                functionTypes.IsDefault ? [] : functionTypes);
        }, test);

    internal static IrStatement PrintNumber(LinkedModule std, IrExpression value) => Do(Print(std, NumberText(value)));

    internal static IrStatement PrintBoolean(LinkedModule std, IrExpression value) =>
        Do(Print(std, Intrinsic(IntrinsicId.BoolToString, IrType.String, value)));

    internal static void AssertOutput(ToolRun run, string expected)
    {
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(expected, run.StandardOutput);
    }
}
