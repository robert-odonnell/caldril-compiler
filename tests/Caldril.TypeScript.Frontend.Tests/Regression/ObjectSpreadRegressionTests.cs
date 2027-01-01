namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ObjectSpreadRegressionTests
{
    [Fact]
    public async Task InheritedFieldsHaveDistinctSlotsAndBaseInitializersRunFirst()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function initial(label: string, value: number): number { console.log(label); return value; }
            class Base { x: number = initial("base", 7); }
            class Derived extends Base { y: number = initial("derived", 9); }
            function main(): number {
              const source = new Derived();
              return (source.x + source.y) as number;
            }
            const result = main();
            if (result !== 16) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
        Assert.Equal("base\nderived", run.StandardOutput.Replace("\r", "").Trim());
    }

    [Fact]
    public async Task SpreadCopiesFieldsOnceInSourceOrderAndLaterValuesWin()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Point { x: number; y: number; }
            function source(label: string, x: number): Point {
              console.log(label);
              return { x, y: 4 };
            }
            function tick(): number { console.log("override"); return 9; }
            function main(): number {
              const original: Point = source("original", 1);
              const copy: Point = { ...original, ...source("spread", 2), y: tick() };
              if (copy.x !== 2 || copy.y !== 9 || original.x !== 1 || original.y !== 4) return 1;
              const inferred = { ...original };
              if (inferred.x !== 1) return 2;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("original\nspread\noverride", run.StandardOutput.Replace("\r", "").Trim());
    }

    [Fact]
    public async Task ConditionalSpreadsContributeOneOptionalField()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Extra { count?: number; }
            function props(c: boolean): Extra {
              const present: Extra = { count: 2 };
              const absent: Extra = {};
              return { ...(c ? present : absent) };
            }
            console.log(props(true).count, props(false).count);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 undefined", run.StandardOutput.TrimEnd());
    }

    // A member that is present overrides, `undefined` included, and a missing
    // one does not.
    [Fact]
    public async Task APresentMemberOverridesEvenWhenItHoldsUndefined()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Options { x?: number; name?: string; at?: { n: number }; }
            const base: Options = { x: 1, name: "base", at: { n: 1 } };
            function over(o: Options | undefined): string {
              const r: Options = { ...base, ...o };
              return `${r.x} ${r.name} ${r.at === undefined ? "none" : r.at.n}`;
            }
            const explicit: Options = { x: undefined, name: undefined, at: undefined };
            console.log(over({}));
            console.log(over(undefined));
            console.log(over({ x: 2, name: "two", at: { n: 2 } }));
            console.log(over(explicit));
            console.log(over({ ...explicit }));
            console.log(over({ ...explicit, ...{} }));
            const three: Options = { ...base, ...explicit, ...{ x: 3 } };
            console.log(three.x, three.name);
            const again: Options = { ...explicit, ...base };
            console.log(again.x, again.name);
            const last: Options = { ...base, x: undefined };
            const copied: Options = { ...{ x: 5 }, ...last };
            console.log(copied.x, copied.name);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["1 base 1", "1 base 1", "2 two 2", "undefined undefined none", "undefined undefined none", "undefined undefined none",
            "3 undefined", "1 base", "undefined base"], Lines(run));
    }

    [Fact]
    public async Task EveryWayOfWritingUndefinedMakesTheMemberPresent()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Options { x?: number; y?: number; }
            const base: Options = { x: 1, y: 1 };
            function show(o: Options): void { const r: Options = { ...base, ...o }; console.log(r.x, r.y); }
            function shorthand(x?: number): Options { return { x }; }
            function maybe(give: boolean): number | undefined { return give ? 7 : undefined; }
            show(shorthand());
            show(shorthand(4));
            show({ x: maybe(false), y: maybe(true) });
            const assigned: Options = {};
            assigned.x = undefined;
            show(assigned);
            assigned.x = 8;
            show(assigned);
            const removed: Options = { x: 3, y: 3 };
            removed.y = undefined;
            show(removed);
            const keyed: Options = {};
            const key: "x" | "y" = maybe(true) === 7 ? "y" : "x";
            keyed[key] = undefined;
            show(keyed);
            const coalesced: Options = {};
            coalesced.x ??= undefined;
            show(coalesced);
            const target: Options = {};
            ({ x: target.y } = shorthand());
            show(target);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["undefined 1", "4 1", "undefined 7", "undefined 1", "8 1", "3 undefined", "1 undefined", "undefined 1", "1 undefined"], Lines(run));
    }

    // Presence is read with the value, when its operand is evaluated, and each operand once.
    [Fact]
    public async Task ALaterOperandCannotChangeWhatAnEarlierOneGave()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Options { x?: number; }
            const shared: Options = {};
            function first(): Options { console.log("first"); return shared; }
            function second(): Options { console.log("second"); shared.x = undefined; return {}; }
            const before: Options = { ...{ x: 1 }, ...first(), ...second() };
            console.log(before.x);
            const after: Options = { ...{ x: 1 }, ...first(), ...second() };
            console.log(after.x);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["first", "second", "1", "first", "second", "undefined"], Lines(run));
    }

    // The finished member would hold `undefined` where its type excludes it.
    [Theory]
    [InlineData("number", "1", "Number")]
    [InlineData("boolean", "true", "Boolean")]
    [InlineData("string", "\"a\"", "String")]
    [InlineData("Inner", "{ n: 1 }", "Object")]
    [InlineData("number[]", "[1]", "Array")]
    public async Task AnUndefinedMemberTrapsWhereItsTypeExcludesIt(string type, string value, string shown)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface Inner { n: number }
            interface Settings { depth: {{type}}; other: number }
            function merge(d: Settings, o: Partial<Settings>): Settings { return { ...d, ...o }; }
            const defaults: Settings = { depth: {{value}}, other: 1 };
            console.log(merge(defaults, { other: 2 }).other);
            console.log(merge(defaults, { depth: undefined }).other);
            """, expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith($"trap TypeMismatch: main.ts:3:70: expected {shown}\n", run.StandardError.ReplaceLineEndings("\n"));
        Assert.Equal(["2"], Lines(run));
    }

    // spec: CMP-HIL-005(3,4,9), CMP-HIL-015(4). The final value must
    // fit an explicitly required field. A presence test sees it as-is.
    [Fact]
    public async Task ARequiredNestedFieldIsCheckedAtTheTypedCopy()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Settings { depth: { n: number }; other: number }
            function check(defaults: Settings, patch: Partial<Settings>): void {
                const inferred = { ...defaults, ...patch };
                const optional: Partial<Settings> = { ...defaults, ...patch };
                const repaired: Settings = { ...defaults, ...patch, ...defaults };
                console.log(inferred.depth === undefined, "depth" in optional, optional.depth === undefined, repaired.depth.n);
                const required: Settings = { ...defaults, ...patch };
                console.log(required.other);
            }
            check({ depth: { n: 1 }, other: 2 }, { depth: undefined });
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(["true true true 1"], Lines(run));
        Assert.StartsWith("trap TypeMismatch: main.ts:7:", run.StandardError);
    }

    [Fact]
    public async Task AReplacedMemberDoesNotTrap()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Settings { depth: number; name: string }
            function repaired(d: Settings, o: Partial<Settings>): Settings { return { ...d, ...o, depth: o.depth ?? d.depth }; }
            const d: Settings = { depth: 1, name: "d" };
            console.log(repaired(d, { depth: undefined }).depth, repaired(d, { depth: 4 }).depth);
            const later: Settings = { ...d, ...{ depth: undefined } as Partial<Settings>, ...d };
            console.log(later.depth);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["1 4", "1"], Lines(run));
    }

    // A declared field exists in every instance, so spreading the instance copies it.
    [Fact]
    public async Task AnUnsetClassFieldOverrides()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Patch { x?: number; y?: number = 2; }
            interface Options { x?: number; y?: number; }
            const base: Options = { x: 1, y: 1 };
            const r: Options = { ...base, ...new Patch() };
            console.log(r.x, r.y);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["undefined 2"], Lines(run));
    }

    [Fact]
    public async Task ATaggedSpreadKeepsPresence()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Circle { kind: "circle"; r: number; label?: string }
            interface Square { kind: "square"; side: number; label?: string }
            type Shape = Circle | Square;
            function copy(s: Shape): Shape { return { ...s }; }
            function label(s: Shape): string {
              const c = copy(s);
              if (c.kind === "circle") { const named: { label?: string } = { ...{ label: "none" }, ...c }; return `${named.label}`; }
              const named: { label?: string } = { ...{ label: "none" }, ...c };
              return `${named.label}`;
            }
            console.log(label({ kind: "circle", r: 1 }), label({ kind: "circle", r: 1, label: undefined }));
            console.log(label({ kind: "square", side: 1, label: "s" }), label({ kind: "square", side: 1, label: undefined }));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["none undefined", "s undefined"], Lines(run));
    }

    // Thirty-two members to a hidden field, set by a literal, by a setter and by a spread.
    [Fact]
    public async Task PresenceHoldsMoreMembersThanOneFieldDoes()
    {
        const int count = 70;
        var names = Enumerable.Range(0, count).Select(static index => $"m{index}").ToList();
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface Wide { {{string.Join(" ", names.Select(static name => $"{name}?: number;"))}} }
            function none(): number | undefined { return undefined; }
            const base: Wide = { {{string.Join(", ", names.Select(static name => $"{name}: 1"))}} };
            const o: Wide = { m0: none(), m31: none(), m32: none(), m69: none() };
            o.m1 = undefined;
            o.m63 = undefined;
            o.m64 = undefined;
            const r: Wide = { ...base, ...{ ...o } };
            const gone: string[] = [];
            {{string.Join("\n", names.Select(static name => $"if (r.{name} === undefined) gone.push(\"{name}\");"))}}
            console.log(gone.join(" "));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["m0 m1 m31 m32 m63 m64 m69"], Lines(run));
    }

    // The view and its source both declare the optional members (CMP-HIL-006(12)).
    [Fact]
    public async Task AViewsOwnOptionalMemberHasPresence()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Small { a: number; x?: number; readonly y?: string }
            interface Large { a: number; x?: number; readonly y?: string }
            const small: Small = { a: 1 };
            const seen: Large = small;
            function show(o: Large): void { const r: Large = { ...{ a: 0, x: 9, y: "y" }, ...o }; console.log(r.a, r.x, r.y); }
            show(seen);
            seen.x = undefined;
            show(seen);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["1 9 y", "1 undefined y"], Lines(run));
    }

    // Presence passes through a chain of copies, and a written member before a spread is a default.
    [Fact]
    public Task PresencePassesThroughAChainAndAfterAWrittenMember() => Prints("""
        interface Options { x?: number; label?: string }
        const defaults: Options = { x: 1, label: "a" };
        function show(o: Options): void { console.log(o.x, o.label); }
        const none: Options = { x: undefined };
        show({ ...defaults, ...{ ...{}, ...none } });
        show({ ...defaults, ...none, ...defaults });
        show({ ...defaults, ...none, x: 5 });
        const passed: Options = { ...none, ...({} as Options) };
        show({ ...defaults, ...passed });
        show({ x: 3, label: "b", ...none });
        """, "undefined a", "1 a", "5 a", "undefined a", "undefined b");

    // A member whose type has null holds it: null is not a missing value.
    [Fact]
    public Task ANullThatTheResultCanHoldOverrides() => Prints("""
        interface Settings { name: string | null; }
        const d: Settings = { name: "a" };
        const o: Partial<Settings> = { name: null };
        const m: Settings = { ...d, ...o };
        console.log(m.name === null);
        """, "true");

    // A type parameter may stand for a type that has undefined, so the member keeps it.
    [Fact]
    public Task AGenericSpreadKeepsAnUndefinedItsTypeArgumentHas() => Prints("""
        function merge<T>(d: { v: T }, o: { v?: T }): { v: T } { return { ...d, ...o }; }
        const d: { v: string | undefined } = { v: "a" };
        const o: { v?: string | undefined } = { v: undefined };
        console.log(merge<string | undefined>(d, {}).v, merge<string | undefined>(d, o).v);
        """, "a undefined");

    [Fact]
    public async Task AnUndefinedForAPrimitiveTypeParameterTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function merge<T extends number>(d: { v: T }, o: { v?: T }): { v: T } { return { ...d, ...o }; }
            merge<number>({ v: 1 }, { v: undefined });
            """, expectedTrap: "TypeMismatch");
        Assert.StartsWith("trap TypeMismatch: main.ts:1:80: expected Number\n", run.StandardError.ReplaceLineEndings("\n"));
    }

    // A spread member's type may differ from the finished member's by `undefined` or a union.
    [Theory]
    [InlineData("interface S { x: number | undefined }", "", "{ x: 1 }", "x?: number", "1 true")]
    [InlineData("interface S { x: number | undefined }", "", "{ x: undefined }", "x?: number", "undefined true")]
    [InlineData("interface S { x: number }", "", "{ x: 1 }", "x: number | undefined", "1 true")]
    [InlineData("interface S { x: number }", "", "{ x: 1 }", "x: number | string", "1 true")]
    [InlineData("interface S { x?: string }", "x: 5,", "{}", "x: number | string", "5 true")]
    [InlineData("interface S { x?: string }", "x: 5,", "{ x: 'a' }", "x: number | string", "a true")]
    [InlineData("interface S { x?: number | string }", "", "{ x: undefined }", "x?: number | string | boolean", "undefined true")]
    [InlineData("interface S { x?: number | string }", "", "{}", "x?: number | string | boolean", "undefined false")]
    [InlineData("class S { x: number | undefined = undefined; }", "", "new S()", "x?: number | string", "undefined true")]
    public Task ASpreadConvertsAMember(string source, string before, string value, string member, string shown) => Prints($$"""
        {{source}}
        interface R { {{member}}; y: number; }
        function build(s: S): R { return { {{before}} ...s, y: 2 }; }
        const r = build({{value}});
        console.log(r.x, "x" in r);
        """, shown);

    [Fact]
    public Task ASpreadConvertsANestedObjectThatMayBeMissing() => Prints("""
        interface Wide { a: number; b: number; }
        interface Narrow { a: number; }
        interface S { p: Wide | undefined; q?: Wide; }
        interface R { p?: Narrow; q?: Narrow | undefined; }
        class Animal { name = "animal"; }
        class Dog extends Animal { bark = "woof"; }
        interface D { pet: Dog | undefined; }
        interface P { pet: Animal | number | undefined; }
        function build(s: S): R { return { ...s }; }
        function own(d: D): P { return { ...d }; }
        const one = build({ p: { a: 1, b: 2 } });
        const two = build({ p: undefined, q: { a: 3, b: 4 } });
        console.log(one.p?.a, "q" in one, two.p === undefined, "p" in two, two.q?.a);
        const pet = own({ pet: new Dog() }).pet;
        console.log(pet instanceof Animal ? pet.name : "none", own({ pet: undefined }).pet === undefined);
        """, "1 false true true 3", "animal true");

    [Fact]
    public async Task AnUndefinedTrapsAfterAConversion()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface S { x?: number }
            interface R { x: number | string }
            function build(s: S): R { return { x: "a", ...s }; }
            console.log(build({}).x, build({ x: 1 }).x);
            console.log(build({ x: undefined }).x);
            """, expectedTrap: "TypeMismatch");
        Assert.StartsWith("trap TypeMismatch: main.ts:3:34: expected Object\n", run.StandardError.ReplaceLineEndings("\n"));
        Assert.Equal(["a 1"], Lines(run));
    }

    // What a later operand always replaces needs no conversion.
    [Fact]
    public Task AReplacedMemberIsNotConverted() => Prints("""
        interface Opts { x: number; }
        interface Text { x: string; z: number; }
        interface Some { x?: number; }
        const text: Text = { x: "a", z: 1 };
        const opts: Opts = { x: 4 };
        const some: Some = { x: 6 };
        const none: Some = {};
        const c = { ...text, ...opts };
        const d = { ...text, x: 7 };
        const e = { x: undefined, ...some };
        const f = { x: undefined, ...none };
        console.log(c.x + c.z, d.x + d.z, e.x, f.x, "x" in f);
        """, "5 8 6 undefined true");

    // The compiler knows what a literal in the operand's place holds.
    [Fact]
    public Task ALiteralOperandHasWhatItWrites() => Prints("""
        interface O { x?: number; y?: number; s?: string; }
        const o: O = { x: 1, y: 2 };
        function maybe(b: boolean): number | undefined { return b ? 5 : undefined; }
        function show(r: O): void { console.log("x" in r, r.x, "y" in r, r.y, "s" in r, r.s); }
        function pick(c: boolean, b: boolean): void {
          show({ ...o, ...(c ? { x: 3 } : {}) });
          show({ ...o, ...(c ? { x: maybe(b) } : {}) });
          show({ ...{}, ...(c ? { x: maybe(b) } : { x: 9 }) });
        }
        show({ ...o, ...{ x: undefined } });
        show({ ...o, ...{ x: maybe(true), s: "b" } });
        show({ ...{ x: 7 }, ...o });
        pick(true, false);
        pick(false, false);
        """,
        "true undefined true 2 false undefined", "true 5 true 2 true b", "true 1 true 2 false undefined",
        "true 3 true 2 false undefined", "true undefined true 2 false undefined", "true undefined false undefined false undefined",
        "true 1 true 2 false undefined", "true 1 true 2 false undefined", "true 9 false undefined false undefined");

    // Each project makes objects that the other one asks.
    [Fact]
    public async Task PresenceCrossesProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("options.ts", """
            export interface Options { x?: number; label?: string }
            export function none(): Options { return { x: undefined }; }
            export function empty(): Options { return {}; }
            export function clear(o: Options): void { o.label = undefined; }
            export function over(o: Options): string {
              const r: Options = { ...{ x: 1, label: "a" }, ...o };
              return `${r.x} ${r.label}`;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { type Options, none, empty, clear, over } from "Lib/options.ts";
            function here(o: Options): string {
              const r: Options = { ...{ x: 2, label: "b" }, ...o };
              return `${r.x} ${r.label}`;
            }
            console.log(here(none()), here(empty()));
            console.log(over({ x: undefined }), over({}));
            const mine: Options = {};
            clear(mine);
            const theirs = empty();
            theirs.x = undefined;
            console.log(here(mine), over(mine), here(theirs), over(theirs));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["undefined b 2 b", "undefined a 1 a", "2 undefined 1 undefined undefined b undefined a"], Lines(run));
    }

    [Theory]
    [InlineData("x: number", "x: 0", "true 0")]
    [InlineData("x: number | undefined", "x: undefined", "true undefined")]
    [InlineData("x?: number", "x: undefined", "true undefined")]
    [InlineData("x?: number", "", "false undefined")]
    public async Task ASpreadPreservesThePresenceOfAProperty(string member, string initializer, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface P { {{member}}; y: string; }
            function copy(a: P): P { return { ...a, y: "b" }; }
            const a: P = { x: 1, y: "a" };
            console.log("x" in copy(a), copy(a).x);
            const b = copy({ y: "a", {{initializer}} });
            console.log("x" in b, b.x);
            """);
        Assert.Equal((0, $"true 1\n{expected}\n"), (run.ExitCode, run.StandardOutput));
    }

    private static async Task Prints(string program, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(lines, Lines(run));
    }

    private static string[] Lines(ToolRun run) => run.StandardOutput.Replace("\r", "").TrimEnd().Split('\n');
}
