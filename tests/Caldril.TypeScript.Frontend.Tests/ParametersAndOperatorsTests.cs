using Caldril.Bytecode;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ParametersAndOperatorsTests
{
    private static async Task Output(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public Task CompoundAssignmentSnapshotsANarrowedReceiver() => Output("""
        class Entry { count = 0; }
        function run(child: Entry | undefined): void {
          if (child === undefined) child = new Entry();
          child.count++;
          const old = child;
          child.count += (child = new Entry()).count + 4;
          console.log(old.count, child.count);
        }
        run(undefined);
        """, "5 0\n");

    // spec: VM-CONF-006(4)
    [Fact]
    public async Task UnsignedShiftLowersToWrappingConversionAndLogicalShift()
    {
        var compilation = await Toolchain.CompileAsync("""
            function shift(value: number, count: number): number { return value >>> count; }
            console.log(shift(-1, 0));
            """);
        Assert.NotNull(compilation.Image);
        var function = compilation.Image.Functions.Single(f => f.Identity.Name == "shift");
        var code = Instructions.Of(function.Body.Code).Select(i => i.OpCode).ToArray();
        Assert.Equal(2, code.Count(op => op == OpCode.F64ToI32Wrap));
        Assert.Contains(OpCode.I32ShiftRightUnsigned, code);
        Assert.Contains(OpCode.U32ToF64, code);
        Assert.DoesNotContain(OpCode.CallIntrinsic, code);
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4294967295\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public Task BitwiseNumbersWrapAtThirtyTwoBits() => Output("""
        function bits(x: number, n: number): void {
          console.log(x & -1, ~x, x << n, x >> n, x >>> n);
        }
        bits(-4294967297.9, 32);
        bits(2147483648.75, -1);
        bits(-2147483648.75, 33);
        bits(9007199254740991, 4.9);
        bits(1e300, Infinity);
        bits(NaN, 0);
        bits(-Infinity, NaN);
        let x = 17;
        x |= 2; x ^= 1; x &= 30; x <<= 29; x >>= 2; x >>>= 0;
        console.log(x);
        """, "-1 0 -1 -1 4294967295\n-2147483648 2147483647 0 -1 1\n-2147483648 2147483647 0 -1073741824 1073741824\n-1 0 -16 -1 268435455\n0 -1 0 0 0\n0 -1 0 0 0\n0 -1 0 0 0\n268435456\n");

    [Fact]
    public Task LogicalAssignmentsReadOnceAndOnlyWriteOnTheTakenBranch() => Output("""
        class Switch {
          state = false;
          get on(): boolean { console.log("read"); return this.state; }
          set on(v: boolean) { console.log("write"); this.state = v; }
        }
        function run(v?: number): void {
          const s = new Switch();
          const pick = () => { console.log("pick"); return s; };
          const yes = () => { console.log("yes"); return true; };
          console.log(pick().on &&= yes());
          console.log(pick().on ||= yes());
          console.log(pick().on ||= yes());
          const xs: boolean[] = [true, false];
          let i = 0;
          xs[i++] &&= false;
          xs[i++] ||= true;
          console.log(i, xs.join(","));
          console.log(v ??= 5, v ??= 8);
        }
        run();
        """, "pick\nread\nfalse\npick\nread\nyes\nwrite\ntrue\npick\nread\ntrue\n2 false,true\n5 5\n");

    [Fact]
    public Task RestArraysAreFreshAndSpreadsEvaluateInOrder() => Output("""
        function collect(head: number, ...xs: number[]): string {
          xs.push(head);
          return xs.join(",");
        }
        class Bag {
          values: number[];
          constructor(...xs: number[]) { this.values = xs; }
          add(...xs: number[]): string { return collect(this.values.length, ...xs); }
        }
        const input = [1, 2];
        const bag = new Bag(...input);
        bag.values.push(8);
        const later = () => { input.push(9); return 3; };
        console.log(collect(0, ...input, later(), ...input, 4));
        console.log(bag.add());
        console.log(bag.add(7, ...input));
        const arrow = (...xs: number[]) => xs.join(":");
        const closure = function (...xs: number[]): string { return arrow(...xs, 5); };
        console.log(closure());
        console.log(closure(1, 2));
        function print(...xs: (number | string)[]): void { for (const x of xs) console.log(x); }
        print("before", ...input, "after");
        function fixed(a: number, b: number): number { return 10 * a + b; }
        const pair: [number, number] = [4, 2];
        console.log(fixed(...pair), fixed(...[2, 1]));
        """, "1,2,3,1,2,9,4,0\n3\n7,1,2,9,3\n5\n1:2:5\nbefore\n1\n2\n9\nafter\n42 21\n");

    [Fact]
    public Task PatternsAndClosureDefaultsBindAtEntry() => Output("""
        interface Point { x: number; y: number }
        function point({x, y: second}: Point, z = x): number { return x + second + z; }
        function pair([a, b]: [number, number]): number { return a - b; }
        const offset = 5;
        const arrow = ({x, y}: Point, more = x + offset) => x + y + more;
        const closure = function (a?: number, b = (a ?? 3) + offset): number { return b; };
        console.log(point({x: 4, y: 2}), pair([5, 2]));
        console.log(arrow({x: 1, y: 2}), closure(), closure(2), closure(2, 0));
        """, "10 3\n9 8 7 0\n");

    [Fact]
    public Task OverloadsCheckTheCallAndRunTheImplementation() => Output("""
        function twice(x: number): number;
        function twice(x: string): string;
        function twice(x: number | string): number | string {
          return typeof x === "number" ? x * 2 : x + x;
        }
        console.log(twice(6) + 1, twice("a").length);
        """, "13 2\n");

    [Theory]
    [InlineData("class A { x = 1; } class B { x = 2; } function f(...xs: A[]): void {} const b = [new B()]; f(...b);", "is not 'A' or a class derived from it")]
    [InlineData("class A { x = 1; } class B { x = 2; } function f(a: A): void {} const b: [B] = [new B()]; f(...b);", "is not 'A' or a class derived from it")]
    [InlineData("class A { x = 1; } class B { x = 2; } function f(a?: A): void { a ??= new B(); }", "Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'B' and the destination is 'A | undefined'. Construct an object with the declared fields.")]
    [InlineData("console.log(~'1');", "Caldril cannot yet compile `~` of a String.")]
    [InlineData("function f(x: number): string; function f(x: string): number { return 0; }", "compatible")]
    [InlineData("function f(a?: number): void { a ??= 'wrong'; }", "number")]
    [InlineData("function f(...xs: number[]): void {} const xs = ['x']; f(...xs);", "number")]
    [InlineData("class C { readonly n = false; } new C().n ||= true;", "read-only")]
    [InlineData("function f(n: number): number; function f(n: number | string) { return 1; } f('s');", "assignable")]
    [InlineData("function f(n: number): number; function f(n: any) { return n.x; }", "Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.")]
    [InlineData("function f(...xs: number[]): void {} f('s');", "number")]
    [InlineData("function f(a: number, b: number): void {} const xs = [1, 2]; f(...xs);", "tuple")]
    [InlineData("class A{x=1} class B{x=1} class C{constructor(a:A){}} const bs:[B]=[new B()]; new C(...bs);", "common interface")]
    public async Task InvalidProgramsAreRefused(string source, string reason)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(reason, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("let x = 1; x ||= 3; console.log(x);", "1")]
    [InlineData("let x = 1; x &&= 3; console.log(x);", "3")]
    public async Task LogicalAssignmentsTestANumber(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const two = [3, 4]; const same = two as [number, number];")]
    [InlineData("const one = [1]; const wrong = one as [number, number];")]
    public async Task AClaimCannotEstablishATupleShape(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task AFreshTupleHasItsElements()
    {
        var run = await Toolchain.RunLevel4Async("const pair = [1, 2] as [number, number], two: [number, number] = [3, 4], same = two; same[0] = 9; console.log(pair[1], two[0]);");
        Assert.Equal((0, "2 9\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public Task GenericRestArgumentsUseTheInstantiatedElementType() => Output("""
        function count<T>(...values: T[]): number { return values.length; }
        class Sized<T> {
          size: number;
          constructor(...values: T[]) { this.size = values.length; }
          count(...more: T[]): number { return this.size + more.length; }
        }
        const s = new Sized<string>("a", "b");
        console.log(count<number>(), count("a", "b"), s.count("c", "d", "e"));
        """, "0 2 5\n");

    [Fact]
    public Task ClosureRestSignaturesSurviveHigherOrderCalls() => Output("""
        function invoke(f: (...xs: number[]) => number): number { return f(1, 2, 3); }
        function count(...xs: number[]): number { return xs.length; }
        const f: (a?: number) => number = (a = 4) => a;
        console.log(invoke(count), invoke((...xs) => xs.length), f(), f(0));
        """, "3 3 4 0\n");

    [Fact]
    public Task FixedTuplesSupplyAndDestructurePositions() => Output("""
        function format(x: number, s: string): string { return s + x; }
        function read([x, s]: [number, string]): string { return format(x, s); }
        const pair: [number, string] = [3, "v"];
        console.log(format(...pair));
        console.log(read(pair));
        console.log(...pair, ...[4, "w"]);
        console.log(Math.pow(...[2, 3]));
        const m = new Map<number, string>();
        m.set(...pair);
        console.log(m.get(3));
        """, "v3\nv3\n3 v 4 w\n8\nv\n");

    [Fact]
    public Task OverloadImplementationsMayIgnoreLaterArguments() => Output("""
        function zero(): number;
        function zero(x: string, y: number): number;
        function zero(): number { return 0; }
        let hits = 0;
        console.log(zero("x", ++hits), hits);
        function outer(): string {
          function label(x: number): number;
          function label(x: string): string;
          function label(x: number | string): number | string { return x; }
          return label("x") + label(1);
        }
        console.log(outer());
        """, "0 1\nx1\n");

    [Fact]
    public Task ForwardingAnOpenRestArrayPreservesTypedElements() => Output("""
        function first<T>(...xs: T[]): T { return xs[0]; }
        function forward<T>(x: T, ...xs: T[]): T { return first(...xs, x); }
        class Box { value = 4; }
        console.log(forward(1, 2.5), forward(false, true), forward("a", "b"), forward(new Box()).value);
        """, "2.5 true b 4\n");
    [Fact]
    public Task TupleBindingsAndDefaultsUseTheActualValue() => Output("""
        const t: [number, string] = [1, "a"];
        console.log(t[0]);
        const [first, ...rest] = [1, 2];
        console.log(first, rest.length);
        const f = (x: number = 1): number => x;
        console.log(f());
        function m(n: number): number | undefined { return n > 0 ? n : undefined; }
        let y = m(1); y ??= 5; console.log(y ?? 0);
        function read([x = 7]: (number | undefined)[]): number { return x; }
        console.log(read([undefined]), read([0]), read([]));
        """, "1\n1 1\n1\n1\n7 0 7\n");

    [Fact]
    public Task ElementAndFieldWritesKeepTheirOriginalReceiver() => Output("""
        class Box { n?: number; }
        let reads = 0;
        function select(b: Box): Box { reads++; return b; }
        const b = new Box();
        console.log(select(b).n ??= 3, select(b).n ??= 4, reads);
        const x: (number | undefined)[] = [undefined, 7];
        let i = 0;
        x[i++] ??= 4;
        x[i++] ??= 9;
        console.log(x[0], x[1], i);
        let a = [1]; const old = a;
        function position(): number { a = [2]; return 0; }
        a[position()] |= 8;
        console.log(old[0], a[0]);
        """, "3 3 2\n4 7 2\n9 2\n");

    [Fact]
    public Task ShiftsAgreeForEveryLowFiveBitCount() => Output("""
        function check(x: number): number {
          let hash = 0;
          for (let i = 0; i < 32; i++) {
            hash = (hash * 31 + (x >>> i)) ^ (x << (i - 64)) ^ (x >> (i + 32));
          }
          return hash;
        }
        console.log(check(-1), check(-0), check(-3.99), check(4503599627370495.5));
        console.log(check(18446744073709548000), check(5e-324), check(1.7976931348623157e308));
        """, "2117785207 0 -581494389 2117785207\n-991465342 0 0\n");
    [Fact]
    public Task GenericOverloadsKeepTheSelectedTypeArgument() => Output("""
        function first<T>(x: T): T;
        function first<T>(x: T, y: T): T;
        function first<T>(x: T): T { return x; }
        console.log(first(3), first("a", "b"));
        """, "3 a\n");
    [Fact]
    public Task ConstructorAndMethodCallsForwardTheirRestArguments() => Output("""
        class Base {
          size: number;
          constructor(...xs: string[]) { this.size = xs.length; }
          count(...ys: string[]): number { return this.size + ys.length; }
        }
        class Inherited extends Base {}
        class Explicit extends Base {
          constructor(first: string, ...xs: string[]) { super(first, ...xs, "z"); }
        }
        const xs = ["a", "b"];
        console.log(new Inherited(...xs).size, new Explicit(...["x"], ...xs).count(...xs));
        function label(x: number, ...xs: string[]): string { return x + xs.join(""); }
        const pair: [number, string] = [3, "a"];
        console.log(label(...pair, "b"));
        """, "2 6\n3ab\n");
}
