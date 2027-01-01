namespace Caldril.TypeScript.Frontend.Tests;

// Whether an object has an optional member, whatever it holds:
// `in` and object rest over literals. Spread's own tests are ObjectSpreadRegressionTests.
public sealed class OptionalPresenceTests
{
    // spec: CMP-OWNERSHIP-003(1)
    [Fact]
    public Task InIsTrueForAMemberThatHoldsNoValue() => Prints("""
        interface Options { x?: number; y?: number; z?: string | null }
        function show(o: Options): void { console.log("x" in o, "y" in o, "z" in o); }
        function maybe(give: boolean): number | undefined { return give ? 7 : undefined; }
        function shorthand(x?: number): Options { return { x }; }
        show({});
        show({ x: undefined });
        show({ x: 1, z: null });
        show(shorthand());
        show({ y: maybe(false) });
        const o: Options = {};
        o.x = undefined;
        show(o);
        const key: "x" | "y" = maybe(true) === 7 ? "y" : "x";
        o[key] = undefined;
        show(o);
        o.z ??= undefined;
        show(o);
        show({ ...{ x: 1 }, ...o });
        const { x, ...rest } = o;
        console.log("x" in rest, "y" in rest, "z" in rest);
        const { y, ...none }: Options = {};
        console.log("x" in none, "y" in none, "z" in none);
        """,
        "false false false", "true false false", "true false true", "true false false", "false true false",
        "true false false", "true true false", "true true true", "true true true", "false true true", "false false false");

    // The object is evaluated once, and a key that is chosen at run time asks the same question.
    [Fact]
    public Task InEvaluatesItsObjectOnce() => Prints("""
        interface Options { x?: number; y?: number }
        function make(): Options { console.log("made"); return { x: undefined }; }
        console.log("x" in make());
        function has(o: Options, key: "x" | "y"): boolean { return key in o; }
        console.log(has({ x: undefined }, "x"), has({ x: undefined }, "y"));
        """, "made", "true", "true false");

    [Fact]
    public Task InNarrowsAUnionByPresence() => Prints("""
        interface A { a: number; note?: string }
        interface B { b: number; mark?: string }
        function which(s: A | B): string { return "note" in s ? "note" : "mark" in s ? "mark" : "none"; }
        console.log(which({ a: 1 }), which({ a: 1, note: undefined }), which({ b: 1, mark: undefined }), which({ b: 1 }));
        """, "none note mark none");

    [Fact]
    public Task AGenericParameterAsksItsConstraint() => Prints("""
        function has<T extends { x?: number }>(v: T): boolean { return "x" in v; }
        const present: { x?: number } = { x: undefined };
        const missing: { x?: number } = {};
        console.log(has(present), has(missing));
        """, "true false");

    [Fact]
    public Task RestKeepsPresence() => Prints("""
        interface Options { a: number; x?: number; y?: string; at?: { n: number } }
        const defaults: { x?: number; y?: string; at?: { n: number } } = { x: 9, y: "y", at: { n: 9 } };
        function rest(o: Options): void {
          const { a, ...others } = o;
          const r: { x?: number; y?: string; at?: { n: number } } = { ...defaults, ...others };
          console.log(a, "x" in others, "y" in others, "at" in others, r.x, r.y, r.at?.n);
        }
        rest({ a: 1 });
        rest({ a: 2, x: undefined, at: undefined });
        rest({ a: 3, x: 3, y: "z", at: { n: 3 } });
        let assigned: { x?: number; y?: string; at?: { n: number } } = {};
        let first = 0;
        ({ a: first, ...assigned } = { a: 4, y: undefined } as Options);
        console.log(first, "x" in assigned, "y" in assigned);
        """, "1 false false false 9 y 9", "2 true false true undefined y undefined", "3 true true true 3 z 3", "4 false true");

    [Fact]
    public Task ATaggedRestKeepsPresence() => Prints("""
        interface A { kind: "a"; n: number; x?: number }
        interface B { kind: "b"; n: number; y?: string }
        function strip(s: A | B): void {
          const { n, ...rest } = s;
          console.log(n, rest.kind === "a" ? "x" in rest : "y" in rest);
        }
        strip({ kind: "a", n: 1 });
        strip({ kind: "a", n: 2, x: undefined });
        strip({ kind: "b", n: 3, y: undefined });
        strip({ kind: "b", n: 4 });
        """, "1 false", "2 true", "3 true", "4 false");

    // Null is a value: a member that holds it is there, and a spread copies it. An undefined
    // member is there too, and only a missing one leaves the earlier value.
    [Fact]
    public Task AMemberHoldsNullOrUndefinedOrIsMissing() => Prints("""
        interface Options { x?: number | null; y?: string | null }
        function set(o: Options, x: number | null | undefined): Options { o.x = x; return o; }
        function show(o: Options): void {
          const r: Options = { ...{ x: 9, y: "d" }, ...o };
          const { y, ...rest } = o;
          console.log("x" in o, o.x, r.x, r.y, "x" in rest, rest.x);
        }
        show({}); show({ x: null }); show({ x: undefined }); show(set({}, null)); show(set({}, undefined)); show(set({ x: 1 }, null));
        show({ ...{ x: null }, ...{} as Options }); show({ ...null as Options | null }); show({ ...undefined as Options | undefined, x: null });
        class Held { x?: number | null = null; y?: string | null; }
        show(new Held());
        class Failure extends Error {}
        function caused(c: { cause?: unknown }): boolean { return "cause" in c; }
        console.log(caused(new Failure("e", { cause: null })), caused(new Failure("e")));
        """,
        "false undefined 9 d false undefined", "true null null d true null", "true undefined undefined d true undefined",
        "true null null d true null", "true undefined undefined d true undefined", "true null null d true null",
        "true null null d true null", "false undefined 9 d false undefined", "true null null d true null",
        "true null null undefined true null", "true false");

    // A spread's undefined does not enter a member whose type has null alone.
    [Fact]
    public async Task ReadingAnUndefinedMemberAsAStringTraps()
    {
        const string source = """
            interface Options { x?: string | null }
            function over(o: Options): { x: string | null } { return { ...{ x: "d" as string | null }, ...o }; }
            console.log(over({}).x, over({ x: null }).x, over({ x: "s" }).x);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source +
            "\nconst v = over({ x: undefined }).x; if (v !== null) console.log(v.length);", expectedTrap: "TypeMismatch");
        Assert.Equal("d null s", run.StandardOutput.Trim());
        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("trap TypeMismatch: main.ts:4:65: expected String\n", run.StandardError.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    // An object answers at once when it records nothing, so a bit in any of its hidden fields
    // must still count.
    [Fact]
    public async Task OneRecordedMemberAmongManyIsFound()
    {
        var names = string.Join(" ", Enumerable.Range(0, 70).Select(static index => $"m{index}?: number;"));
        var run = await Toolchain.CompileAndRunAsync($$"""
            interface Wide { {{names}} }
            const late: Wide = { m40: undefined };
            const last: Wide = {};
            last.m69 = undefined;
            console.log("m40" in late, "m8" in late, "m69" in late, "m69" in last, "m5" in last);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true false false true false", run.StandardOutput.Replace("\r", "").Trim());
    }

    private static async Task Prints(string program, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(lines, run.StandardOutput.Replace("\r", "").TrimEnd().Split('\n'));
    }
}
