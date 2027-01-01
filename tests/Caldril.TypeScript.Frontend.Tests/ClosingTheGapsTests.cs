namespace Caldril.TypeScript.Frontend.Tests;

// The gaps the wave-3 merges left (engineering/typescript-evolution/phase-3/
// 22-closing-the-wave-3-gaps.html): a conditional expression or `??` whose operands have different
// representations; printing a nullable or union value with console.log; optional chaining on
// arrays, strings and element access; and the small refusals lifted with them. Expected output
// follows Caldril's TypeScript profile.
public sealed class ClosingTheGapsTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // ---- joins ------------------------------------------------------------------------------

    // A conditional and `??` whose operands are a number and an array: `number | number[]` is
    // carried as Object, and narrowing to the array member is the VM's checked cast.
    [Fact]
    public async Task AConditionalJoinsANumberAndAnArray()
    {
        var output = await RunAsync("""
            function pick(c: boolean, n: number): number | number[] { return c ? n : [n, n * 2]; }
            const a = pick(true, 3);
            const b = pick(false, 4);
            console.log(typeof a);
            console.log(typeof b);
            if (typeof a === "number") console.log(a + 1);
            if (typeof b !== "number") console.log(b.length + b[1]);
            const words: string | string[] = a === 3 ? ["x", "y"] : "z";
            console.log(typeof words === "string" ? words : words.join("+"));
            function orEmpty(xs: number[] | undefined): number[] { return xs ?? []; }
            console.log(orEmpty(undefined).length);
            console.log(orEmpty([7, 8]).length);
            function either(n: number | undefined): number | number[] { return n ?? [0, 0, 0]; }
            const e1 = either(5);
            const e2 = either(undefined);
            console.log(typeof e1 === "number" ? e1 : -1);
            console.log(typeof e2 === "number" ? -1 : e2.length);
            """, TestLevel.Level3);
        Assert.Equal(Lines("number", "object", "4", "10", "x+y", "0", "2", "5", "3"), output);
    }

    // A conditional and `??` joining a class instance, another class and an object literal
    // where a structural type is expected: each operand is converted to the interface (the
    // literal built as it), and identity holds through the view (P-1).
    [Fact]
    public async Task OperandsJoinAtTheStructuralTypeTheContextExpects()
    {
        var output = await RunAsync("""
            interface Named { name: string }
            class Dog { name: string; constructor(name: string) { this.name = name; } bark(): string { return "woof"; } }
            class Cat { name: string; lives: number = 9; constructor(name: string) { this.name = name; } }
            function choose(c: boolean): Named { return c ? new Dog("rex") : { name: "literal" }; }
            console.log(choose(true).name);
            console.log(choose(false).name);
            function pet(c: boolean): Named { return c ? new Dog("fido") : new Cat("tom"); }
            console.log(pet(true).name + " " + pet(false).name);
            const rex = new Dog("rex");
            const viewed: Named = rex.name === "rex" ? rex : { name: "other" };
            console.log(viewed === rex);
            function orDefault(d: Dog | undefined): Named { return d ?? { name: "nobody" }; }
            console.log(orDefault(undefined).name);
            console.log(orDefault(rex) === rex);
            function describe(n: Named): string { return "<" + n.name + ">"; }
            console.log(describe(rex.name.length > 1 ? new Cat("arg") : rex));
            const all: Named[] = [rex, rex.name === "x" ? rex : { name: "elem" }];
            console.log(all[1].name);
            """);
        Assert.Equal(Lines("rex", "literal", "fido tom", "true", "nobody", "true", "<arg>", "elem"), output);
    }

    // ---- printing -----------------------------------------------------------------------------

    // A nullable or union value prints as its member does, evaluated once. Undefined
    // prints as `undefined` (14, item 14).
    [Fact]
    public async Task NullableAndUnionValuesPrintAsTheirMembers()
    {
        var output = await RunAsync("""
            function m(n: number): number | undefined { return n > 0 ? n * 1.5 : undefined; }
            console.log(m(1));
            console.log(m(-1));
            function s(n: number): string | undefined { return n > 0 ? "yes" : undefined; }
            console.log(s(1));
            console.log(s(0));
            function u(n: number): number | string | boolean { return n === 0 ? 0.5 : n === 1 ? "one" : true; }
            console.log(u(0));
            console.log(u(1));
            console.log(u(2));
            function flag(n: number): boolean | undefined { return n > 0 ? n > 1 : undefined; }
            console.log(flag(2));
            console.log(flag(1));
            console.log(flag(0));
            console.log(undefined);
            const big: number | string = 1e21;
            console.log(big);
            class Counter { count = 0; next(): number | undefined { this.count++; return this.count > 1 ? undefined : this.count; } }
            const k = new Counter();
            console.log(k.next());
            console.log(k.next());
            console.log(k.count);
            """);
        Assert.Equal(Lines("1.5", "undefined", "yes", "undefined", "0.5", "one", "true", "true", "false", "undefined", "undefined",
            "1e+21", "1", "undefined", "2"), output);
    }

    // Several arguments print on one line, joined by a space, and none prints an empty line.
    [Fact]
    public async Task SeveralArgumentsPrintOnOneLine()
    {
        var output = await RunAsync("""
            console.log(1, "a", true);
            console.log("a", 1, "b");
            console.log();
            console.log("x", undefined, undefined);
            function maybe(n: number): number | string | undefined { return n === 0 ? undefined : n === 1 ? "one" : n; }
            console.log(0, maybe(0), maybe(1), maybe(2));
            console.log(`no directives`, 0.1 + 0.2);
            """);
        Assert.Equal(Lines("1 a true", "a 1 b", "", "x undefined undefined", "0 undefined one 2", "no directives 0.30000000000000004"), output);
    }

    // The absent value's text in a template or `+` is "undefined", as console.log prints it
    // (phase-3/14, items 14 and 37); a union of primitives joins by its member.
    [Fact]
    public async Task AnAbsentValueJoinsAsUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function s(n: number): string | undefined { return n > 0 ? "x" : undefined; }
            function m(n: number): number | string | undefined { return n > 1 ? n : n > 0 ? "one" : undefined; }
            console.log(`[${s(0)}] [${s(1)}]`);
            console.log("v=" + m(0) + " " + m(1) + " " + m(2));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("[undefined] [x]\nv=undefined one 2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Every argument prints as text, including a dynamic
    // first argument with percent signs.
    [Fact]
    public async Task ConsolePrintsPercentSignsLiterally()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function label(): string { return "%d items"; }
            console.log(label(), 3);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("%d items 3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("console.log([1, new C()]);", "[1, c]")]
    [InlineData("const xs = [[new C()]]; console.log(...xs);", "[c]")]
    public async Task ConsoleUsesTheClassTextInsideAnArray(string statement, string expected)
    {
        var run = await Toolchain.RunLevel4Async("class C { private toString(): string { return \"c\"; } } " + statement);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // ---- optional chains ----------------------------------------------------------------------

    // `?.` through arrays and strings: `?.length`, `?.[i]`, and the runtime library's methods,
    // as values and as statements, on locals, results, fields and nested chains; and `if (xs)`
    // on a nullable array, which is never falsy.
    [Fact]
    public async Task OptionalChainsReachArraysStringsAndElements()
    {
        var output = await RunAsync("""
            function lengthOf(xs: number[] | undefined): number { return xs?.length ?? -1; }
            console.log(lengthOf([1, 2, 3]));
            console.log(lengthOf(undefined));
            function first(xs: string[] | null): string | undefined { return xs?.[0]; }
            console.log(first(["a", "b"]) ?? "none");
            console.log(first(null) ?? "none");
            const grid: number[][] = [[1, 2], [3, 4]];
            console.log(grid[1]?.[0]);
            function at(xs: number[] | undefined, i: number): number | undefined { return xs?.[i + 1]; }
            console.log(at([5, 6, 7], 1));
            console.log(at(undefined, 1));
            function doubled(xs: number[] | undefined): number[] | undefined { return xs?.map(x => x * 2); }
            console.log(doubled([1, 2])?.join(","));
            console.log(doubled(undefined)?.join(",") ?? "none");
            function fresh(n: number): number[] | undefined { return n > 0 ? [n] : undefined; }
            let log = fresh(1);
            log?.push(2);
            log?.push(3, 4);
            console.log(log?.length);
            const none = fresh(0);
            none?.push(5);
            console.log(none?.length);
            function shout(s: string | undefined): string | undefined { return s?.toUpperCase(); }
            console.log(shout("hey"));
            console.log(shout(undefined));
            const word: string | undefined = "héllo";
            console.log(word?.length);
            console.log(word?.[1]);
            class Bag { items?: number[]; label: string | null = null; }
            const bag = new Bag();
            console.log(bag.items?.length ?? 0);
            bag.items = [9, 8];
            console.log(bag.items?.[1]);
            console.log(bag.items?.includes(8));
            console.log(bag.label?.length ?? -1);
            function maybeBag(b: boolean, it: Bag): Bag | undefined { return b ? it : undefined; }
            console.log(maybeBag(true, bag)?.items?.[0]);
            console.log(maybeBag(false, bag)?.items?.[0]);
            console.log(maybeBag(true, bag)?.items?.slice(1).length);
            function check(xs: number[] | undefined): string { if (xs) return "present " + xs.length; return "absent"; }
            console.log(check([]));
            console.log(check(undefined));
            function negate(xs: number[] | undefined): boolean { return !xs; }
            console.log(negate(undefined));
            """, TestLevel.Level3);
        Assert.Equal(Lines("3", "-1", "a", "none", "3", "7", "undefined", "2,4", "none", "4", "undefined", "HEY", "undefined", "5", "é", "0", "8",
            "true", "-1", "9", "undefined", "1", "present 0", "absent", "true"), output);
    }

    // Arrays as union members through parameters, returns, fields, `===`, `!`, `for…of` and
    // narrowing; an array literal whose context is `number | Animal[]` is built as `Animal[]`,
    // so that its elements are Animals and the narrowed read's checked cast holds.
    [Fact]
    public async Task ArraysAreUnionMembersEverywhereAValueGoes()
    {
        var output = await RunAsync("""
            class Animal { speak(): string { return "..."; } }
            class Dog extends Animal { override speak(): string { return "woof"; } }
            class Cat extends Animal { override speak(): string { return "meow"; } }
            function herd(c: boolean): number | Animal[] { return c ? 0 : [new Dog(), new Cat()]; }
            const h = herd(false);
            if (typeof h !== "number") console.log(h.map(a => a.speak()).join(" "));
            console.log(typeof herd(true));
            function total(xs: number[] | undefined): number {
              if (xs === undefined) return -1;
              let sum = 0;
              for (const x of xs) sum += x;
              return sum + xs.length;
            }
            console.log(total([1, 2, 3]));
            console.log(total(undefined));
            function firstOr(xs: number[] | null, fallback: number): number { return xs !== null ? xs[0] : fallback; }
            console.log(firstOr([4], 0));
            console.log(firstOr(null, 9));
            function sure(xs: string[] | undefined): number { return xs!.length; }
            console.log(sure(["a", "b"]));
            class Store { rows: string[] | undefined; constructor(rows?: string[]) { this.rows = rows; } }
            console.log(new Store(["r"]).rows?.length);
            console.log(new Store().rows === undefined);
            """, TestLevel.Level3);
        Assert.Equal(Lines("woof meow", "number", "9", "-1", "4", "9", "2", "1", "true"), output);
    }

    // A narrowing to an array member is the VM's checked cast: a wrong `as` traps TypeMismatch.
    [Fact]
    public async Task AWrongCastToAnArrayMemberTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function pick(n: number): number | number[] | string { return n === 0 ? 1 : n === 1 ? [1] : "s"; }
            const v = pick(2);
            console.log("before");
            console.log((v as number[]).length);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("TypeMismatch", run.StandardError, StringComparison.Ordinal);
    }

    // A chain through an element of an array of a structural type, of nullable numbers, an
    // `instanceof` narrowing to an array member, and an optional array parameter.
    [Fact]
    public async Task ChainsReachElementsOfEveryKind()
    {
        var output = await RunAsync("""
            interface Named { name: string }
            class Dog { name: string; constructor(n: string) { this.name = n; } }
            const rex = new Dog("rex");
            const xs: Named[] | undefined = [rex, { name: "lit" }];
            console.log(xs?.[1].name);
            const grid: (number | null)[] | undefined = [1, null];
            console.log(grid?.[1] ?? -1);
            function f(u: Dog | number[]): number { return u instanceof Dog ? 1 : u.length; }
            console.log(f(rex) + f([1, 2, 3]));
            function g(ys?: number[]): number { return ys?.length ?? 0; }
            console.log(g());
            console.log(g([1]));
            """);
        Assert.Equal(Lines("lit", "-1", "4", "0", "1"), output);
    }

    // ---- small refusals lifted ----------------------------------------------------------------

    // A class field with an initializer and no annotation has the type the checker infers; a
    // conditional whose value is unused is an `if`, so its branches may be of type void, or
    // assignments and increments, in a statement, a comma and a `for` loop's step.
    [Fact]
    public async Task UnannotatedFieldsAndConditionalsUsedAsStatements()
    {
        var output = await RunAsync("""
            class Counter { count = 0; label = "c"; ready = false; step = 2.5; }
            const k = new Counter();
            k.count += 3;
            console.log(k.count + " " + k.label + " " + k.ready + " " + k.step);
            function note(n: number): void { console.log("note " + n); }
            let hits = 0;
            for (let i = 0; i < 4; i++) {
              i % 2 === 0 ? note(i) : hits++;
            }
            console.log(hits);
            const flag = hits > 1;
            flag ? note(100) : note(200);
            (flag ? note(1) : flag) ;
            let a = 0;
            let b = 0;
            flag ? a = 5 : b = 6;
            console.log(a + " " + b);
            !flag ? (a += 1, b += 1) : (a -= 1, b -= 1);
            console.log(a + " " + b);
            for (let j = 0; j < 3; j % 2 === 0 ? j += 1 : j += 2) console.log("j " + j);
            """);
        Assert.Equal(Lines("3 c false 2.5", "note 0", "note 2", "2", "note 100", "note 1", "5 0", "4 -1", "j 0", "j 1"), output);
    }

    // `+` with a string, and a template literal, join a union of numbers, booleans and strings
    // by its member's ToString, the value evaluated once.
    [Fact]
    public async Task StringsJoinUnionsOfPrimitivesByTheirMember()
    {
        var output = await RunAsync("""
            function id(n: number): number | string { return n > 0 ? n * 0.5 : "none"; }
            console.log("#" + id(3));
            console.log(id(0) + "!");
            console.log(`[${id(1)}|${id(-1)}]`);
            function flag(n: number): boolean | string { return n > 0 ? n > 1 : "?"; }
            console.log(`${flag(2)} ${flag(1)} ${flag(0)}`);
            class Source { n = 0; next(): number | string { this.n++; return this.n % 2 === 0 ? "even" : this.n; } }
            const src = new Source();
            console.log(`${src.next()} ${src.next()} ${src.next()} ${src.n}`);
            """);
        Assert.Equal(Lines("#1.5", "none!", "[0.5|none]", "true false ?", "1 even 3 3"), output);
    }

    [Fact]
    public async Task AnArrayOfAnEmptySubclassCanEnterAUnionThroughItsBase()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Animal { } class Dog extends Animal { }
            const dogs: Dog[] = [new Dog()];
            const u: number | Animal[] = dogs;
            console.log(typeof u, u === dogs);
            """);
        Assert.Equal((0, "object true\n"), (run.ExitCode, run.StandardOutput));
    }

    // A spread prints each of its values as an argument of its
    // own, read when its turn comes; an empty one adds neither text nor a space.
    [Fact]
    public async Task ConsolePrintsEachValueOfASpread()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const xs: string[] = ["x", "y"];
            const none: string[] = [];
            const mixed: (number | string | undefined)[] = [1, "b", undefined];
            const pair: [string, number] = ["t", 2];
            const big: bigint[] = [3n];
            const live: number[] = [1];
            function add(): string { live.push(2); return "add"; }
            function* two(): Generator<number> { yield 1; yield 2; }
            function show<T extends string | number>(ts: readonly T[]): void { console.log(...ts, "end"); }
            console.log(...xs);
            console.log(...none, "z", ...none);
            console.log("a", ...mixed, ...pair, ...big);
            console.log(...none);
            console.log(...live, add(), ...live);
            console.log(...new Set([true, false]), ...two(), ..."hi");
            show([1.5]); show(["s"]);
            function both<T extends string | number>(ts: [T, T]): void { console.log(...ts); }
            both([7, 8]);
            """);
        Assert.Equal("x y\nz\na 1 b undefined t 2 3n\n\n1 add 1 2\ntrue false 1 2 h i\n1.5 end\ns end\n7 8\n", run.StandardOutput);
    }
}
