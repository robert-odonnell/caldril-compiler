using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-005(7). At level 3 a read of a missing key traps where the dictionary's value type
// says the value is present, as an index outside an array does.
public sealed class DictionaryReadTests
{
    private const string Counts = "const d: Record<string, number> = { a: 1 }; const k = 'b' + '';\n";

    [Theory]
    [InlineData(Counts + "console.log(d[k]);")]
    [InlineData(Counts + "console.log(d.b);")]
    [InlineData(Counts + "console.log(d[k]!);")]
    [InlineData(Counts + "d[k] += 1;")]
    [InlineData(Counts + "d.b++;")]
    [InlineData(Counts + "const { b } = d; console.log(b);")]
    [InlineData(Counts + "let b = 0; ({ b } = d); console.log(b);")]
    [InlineData("const d: Record<string, number> = { a: 1 }; let size = 0; ({ size } = d); console.log(size);")]
    // A type parameter does not say that it includes undefined.
    [InlineData("function f<T>(d: Record<string, T>, k: string): T { return d[k]; } console.log(f({ a: 1 }, 'b'));")]
    public async Task AMissingKeyTrapsWhereTheTypeSaysTheValueIsPresent(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.Matches(@"^trap TypeMismatch: main\.ts:\d+:\d+: KeyPresent\r?\n", run.StandardError);
    }

    [Fact]
    public async Task AMissingArrayIsCheckedBeforeReadingItsLength()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value,
            "const d: { [key: string]: number[] } = {}; console.log(d.rows.length);", expectedTrap: "TypeMismatch");
        Assert.StartsWith("trap TypeMismatch: main.ts:1:56: expected Array", run.StandardError);
        Assert.Empty(run.StandardOutput);
    }

    [Fact]
    public async Task DeleteIsRefusedBeforeTheRead()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "const d: Record<string, string> = { a: 'x' }; delete d.a; console.log(d.a);");
        Assert.Null(compilation.Image);
        Assert.StartsWith("Deleting a property with `delete` is not in Caldril at level 2.", Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData(Counts + "const o: Record<string, number> | undefined = d as Record<string, number> | undefined; console.log(o?.[k], o?.b);", "undefined undefined")]
    [InlineData("const d: Record<string, JsonValue> = { a: null }; console.log(d.b === null);", "false")]
    [InlineData("function f<T>(d: Record<string, T>, k: string): T { return d[k]; } console.log(f<string | undefined>({ a: 'x' }, 'b'));", "undefined")]
    public async Task AnAbsenceAwareReadSeesTheMissingKey(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AMissingKeyIsUndefinedWhereTheValueTypeIncludesIt()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const counts: Record<string, number | undefined> = {};
            for (const word of ["a", "b", "a"]) counts[word] = (counts[word] ?? 0) + 1;
            console.log(counts.a, counts.b, counts.c, counts["d"] === undefined);
            const groups: { [key: string]: string[] | undefined } = {};
            for (const name of ["ann", "bob", "al"]) (groups[name.slice(0, 1)] ??= []).push(name);
            console.log(groups.a?.join(), groups.b?.join(), groups.c?.join());
            const both: Record<string, string | null | undefined> = { n: null };
            console.log(both.missing == null);
            const open: Record<string, unknown> = { a: 1 };
            console.log(open.missing == null, open.a == null);
            function find<T>(d: Record<string, T | undefined>, key: string): T | undefined { return d[key]; }
            console.log(find(counts, "a"), find(counts, "z"));
            const { a, z } = counts;
            console.log(a, z);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 1 undefined true\nann,al bob undefined\ntrue\ntrue false\n2 undefined\n2 undefined\n", run.StandardOutput);
    }

    [Fact]
    public async Task APresentKeyReadsAsItsValueType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const d: Record<string, number> = { zero: 0, one: 1 };
            const n: number = d["zero"] + d.one;
            d.one += 4;
            d["one"]++;
            console.log(n, d.one, Object.hasOwn(d, "two") ? d.two : -1);
            const { one, three = 3 } = d;
            console.log(one, three);
            const nullable: Record<string, string | null> = { a: null, b: "x" };
            console.log(nullable.a === null, nullable.b ?? "null");
            const json: JsonValue = { a: null, b: [1] };
            if (json !== null && typeof json === "object" && !Array.isArray(json)) console.log(json.a == null, JSON.stringify(json.b ?? null));
            function get<T>(from: Record<string, T>, key: string): T { return from[key]; }
            console.log(get(d, "one"), get({ s: "text" }, "s"));
            const maybe = [d, undefined];
            for (const each of maybe) console.log(each?.zero, each?.["one"].toFixed(1));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 6 -1\n6 3\ntrue x\ntrue [1]\n6 text\n0 6.0\nundefined undefined\n", run.StandardOutput);
    }

    // Narrow the untrusted parse result before reading the member.
    [Fact]
    public async Task AJsonObjectsMissingMemberIsUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function count(text: string): number {
                const parsed: unknown = JSON.parse(text);
                if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) return -1;
                const value = "n" in parsed ? parsed : { n: undefined };
                const { n } = value;
                console.log(typeof value["n"] === "number", typeof n === "number", value.n == null);
                return typeof value["n"] === "number" ? value["n"] : 0;
            }
            console.log(count("{\"n\":3}"), count("{}"), count("[]"));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true false\nfalse false true\n3 0 -1\n", run.StandardOutput);
    }

    // Explicit undefined remains an own property.
    [Fact]
    public async Task PresenceSurvivesCopyingIntoAJsonObject()
    {
        var run = await Toolchain.RunLevel4Async("""
            interface Options { x?: number; y?: string }
            const given = { x: undefined, y: "b" };
            const all: Options = { ...{ x: 1, y: "a" }, ...given };
            console.log("x" in given, "x" in all, all.x, all.y);
            const o: JsonObject = { x: all.x, y: all.y };
            console.log("x" in given, Object.hasOwn(o, "x"), Object.hasOwn(o, "y"), JSON.stringify(o));
            const back: Options = { x: typeof o["x"] === "number" ? o["x"] : undefined };
            console.log("x" in back, "y" in back);
            function put(s: TemplateStringsArray, v: number | undefined): void { if (s.length === 0) throw new Error("missing key"); o[s[0]] = v; }
            put`x${3}`;
            put`y${undefined}`;
            console.log(JSON.stringify(o));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true undefined b\ntrue true true {\"y\":\"b\"}\ntrue false\n{\"x\":3}\n", run.StandardOutput);
    }

    [Fact]
    public async Task OnlySerializationOmitsUndefinedMembers()
    {
        var run = await Toolchain.RunLevel4Async("""
            function text(s: string): string | undefined { return s === "" ? undefined : s; }
            const some = text("x"), none = text("");
            const o: JsonObject = { a: 1, some, none, nil: null, gone: undefined, inner: { none, list: [null] } };
            console.log(JSON.stringify(o), Object.keys(o).length, Object.hasOwn(o, "none"));
            o.a = undefined;
            o["b"] = none;
            o.c = some;
            o.some = null;
            console.log(JSON.stringify(o));
            o.c = none;
            o.d ??= none;
            [o.nil, o["e"]] = [none, some];
            ({ x: o.f, y: o.some } = { x: some, y: none });
            console.log(JSON.stringify(o));
            const v: JsonValue = { none, some };
            console.log(JSON.stringify(v));
            const copy: JsonObject = {};
            for (const key of Object.keys(o)) copy[key] = o[key] ?? null;
            console.log(JSON.stringify(copy));
            const key = "a" + "";
            const twice: JsonObject = { a: 1, [key]: none };
            console.log(JSON.stringify(twice));
            const members: Record<string, JsonValue | undefined> = { none, some };
            console.log(JSON.stringify(members), members.other == null);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            {"a":1,"some":"x","nil":null,"inner":{"list":[null]}} 6 true
            {"some":null,"nil":null,"inner":{"list":[null]},"c":"x"}
            {"inner":{"list":[null]},"e":"x","f":"x"}
            {"some":"x"}
            {"a":null,"some":null,"none":null,"nil":null,"gone":null,"inner":{"list":[null]},"b":null,"c":null,"d":null,"e":"x","f":"x"}
            {}
            {"some":"x"} true

            """.ReplaceLineEndings("\n"), run.StandardOutput);
    }

    // Both values are present. Only null appears in JSON.
    [Fact]
    public async Task AJsonMemberTellsNullFromUndefined()
    {
        var run = await Toolchain.RunLevel4Async("""
            function set(v: JsonValue | undefined): string {
                const o: JsonObject = { a: 1, b: 2, c: v };
                o.a = v; [o.b] = [v]; ({ x: o.e } = { x: v }); o["f"] ??= v;
                return JSON.stringify(o);
            }
            console.log(set(null), set(undefined), set([null]));
            function copy(p: JsonObject): JsonObject { const o: JsonObject = {}; o.a = p.a; o.b = p.b; return o; }
            console.log(JSON.stringify(copy({ a: null })), Object.hasOwn(copy({ a: null }), "b"));
            function made(v: string | null | undefined): JsonObject { return { v }; }
            console.log(JSON.stringify(made(null)), JSON.stringify(made(undefined)), JSON.stringify(made("s")));
            function from(p: [string, JsonValue | undefined][]): JsonObject { return Object.fromEntries(p); }
            console.log(JSON.stringify(from([["a", null], ["b", undefined], ["c", 1], ["c", undefined], ["d", 2]])));
            const u: number | null | undefined = [1, null, undefined][made(null).v === null ? 1 : 0];
            const direct: JsonObject = Object.fromEntries([["n", u], ["m", made(undefined).v], ["k", 3]]);
            console.log(JSON.stringify(direct), Object.keys(direct).length);
            const plain: Record<string, number | null | undefined> = Object.fromEntries<number | null | undefined>([["a", null], ["b", undefined]]);
            console.log(Object.keys(plain).length, plain.a, plain.b);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            {"a":null,"b":null,"c":null,"e":null,"f":null} {} {"a":[null],"b":[null],"c":[null],"e":[null],"f":[null]}
            {"a":null} true
            {"v":null} {} {"v":"s"}
            {"a":null,"d":2}
            {"n":null,"k":3} 3
            2 null undefined

            """.ReplaceLineEndings("\n"), run.StandardOutput);
    }

    // Undefined is not a JsonValue, nor an array's element.
    [Theory]
    [InlineData("function f(o: JsonObject): JsonValue { return o.a; }", "undefined")]
    [InlineData("const v: JsonValue = undefined;", "undefined")]
    [InlineData("const v: JsonValue[] = [undefined];", "undefined")]
    [InlineData("function f(o: JsonObject): Record<string, JsonValue> { return o; }", "Type 'JsonObject' is not assignable")]
    public async Task UndefinedStaysOutOfJsonValues(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
    }

    // Both aliases can be serialized. Writing undefined through JsonValue needs an
    // index signature that permits it. The parse result still needs a check.
    [Theory]
    [InlineData("J")]
    [InlineData("J | undefined")]
    public async Task AProgramsJsonAliasIsJson(string member)
    {
        var alias = $"type J = null | boolean | number | string | J[] | {{ [key: string]: {member} }};\n";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, alias + "const j: J = { a: [1, { b: null }] }; console.log(JSON.stringify(j));");
        Assert.Equal("", run.StandardError);
        Assert.Equal("""{"a":[1,{"b":null}]}""" + "\n", run.StandardOutput);
        var source = alias + """
            const j: J = [1, { a: null, c: 1 }];
            const v: JsonValue = j;
            const text = (value: JsonValue): string => JSON.stringify(value);
            const js: J[] = [2];
            if (Array.isArray(v)) {
                v.push({ x: 1 });
                const o = v[1];
                if (o !== null && typeof o === "object" && !Array.isArray(o)) { o.b = 2; o.a = undefined; }
            }
            console.log(JSON.stringify(j), text(js), text({ a: js }));
            """;
        if (member == "J")
        {
            var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
            Assert.Null(result.Image);
            Assert.Contains(result.Diagnostics.Items, d => d.Message.StartsWith("Writing or deleting a field through an incompatible type is not in Caldril at level 2.", StringComparison.Ordinal));
        }
        else
        {
            var shared = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
            Assert.Equal("", shared.StandardError);
            Assert.Equal("""[1,{"c":1,"b":2},{"x":1}] [2] {"a":[2]}""" + "\n", shared.StandardOutput);
        }
        foreach (var use in new[] { "const j: J = JSON.parse('{}');", "let j: J = 1; j = JSON.parse('{}');", "function f(j: J) { } f(JSON.parse('{}'));" })
        {
            var parsed = await Toolchain.CompileAsync(alias + use);
            Assert.Null(parsed.Image);
            Assert.Equal("Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.",
                Assert.Single(parsed.Diagnostics.Items).Message);
        }
    }

    // INTRINSIC-010. JSON leaves out an entry that is undefined, at any depth. The entry stays.
    [Fact]
    public async Task StringifyLeavesOutAnUndefinedEntry()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const counts: Record<string, number | undefined> = { a: 1 };
            counts.b = undefined;
            counts.c = 2;
            console.log(JSON.stringify(counts), Object.keys(counts).length);
            const lists: Record<string, string[] | number | undefined> = { a: ["p"], b: 3, z: undefined };
            const nested: Record<string, Record<string, string | undefined> | undefined> = { q: { a: "1", b: undefined }, r: undefined };
            console.log(JSON.stringify(lists), JSON.stringify(nested), JSON.stringify({ lists, n: 1 }), JSON.stringify([counts]));
            const holes: Record<string, (number | null)[] | undefined> = { a: [1, null], b: undefined };
            console.log(JSON.stringify(holes));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            {"a":1,"c":2} 3
            {"a":["p"],"b":3} {"q":{"a":"1"}} {"lists":{"a":["p"],"b":3},"n":1} [{"a":1,"c":2}]
            {"a":[1,null]}

            """, run.StandardOutput, ignoreLineEndingDifferences: true);
    }

    [Fact]
    public async Task StringifyTellsNullFromUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function f(x: number | null | undefined, y: number[] | null | undefined, z?: string): string {
                const o = { x, y, z, n: 1 };
                return JSON.stringify({ x, y, z, in: { x } }) + " " + JSON.stringify(o) + " " + JSON.stringify([x, y, z]);
            }
            console.log(f(null, null));
            console.log(f(undefined, undefined, "s"));
            console.log(f(1, [2]));
            const d: Record<string, number | null | undefined> = { a: null, b: undefined, c: 1 };
            const l: Record<string, number[] | null | undefined> = { a: null, b: undefined, c: [1] };
            console.log(JSON.stringify(d), JSON.stringify(l), JSON.stringify([d, l]));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            {"x":null,"y":null,"in":{"x":null}} {"x":null,"y":null,"n":1} [null,null,null]
            {"z":"s","in":{}} {"z":"s","n":1} [null,null,"s"]
            {"x":1,"y":[2],"in":{"x":1}} {"x":1,"y":[2],"n":1} [1,[2],null]
            {"a":null,"c":1} {"a":null,"c":[1]} [{"a":null,"c":1},{"a":null,"c":[1]}]

            """.ReplaceLineEndings("\n"), run.StandardOutput);
    }

    // An assignment pattern reads the entries a binding pattern reads.
    [Fact]
    public async Task AnAssignmentPatternReadsEntriesByKey()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const d: Record<string, number> = { a: 1, size: 70, length: 80 };
            const o = { n: 0 };
            let a = 0, size = 0, length = 0, b = 0, c = 0;
            ({ a, size, length, b = 5, c: c = 6, "a": o.n } = d);
            console.log(a, size, length, b, c, o.n);
            const { size: bound } = d;
            console.log(bound);
            const nested: Record<string, Record<string, number>> = { row: { size: 9 } };
            ({ row: { size, b = 8 } } = nested);
            console.log(size, b);
            const open: Record<string, number | undefined> = { a: 2 };
            let x: number | undefined = 0, y: number | undefined = 0;
            ({ a: x, size: y } = open);
            console.log(x, y);
            for ({ a } of [d, { a: 3 }] as Record<string, number>[]) console.log(a);
            const m = new Map([["a", 1], ["b", 2]]);
            ({ size } = m);
            console.log(size);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 70 80 5 6 1\n70\n9 8\n2 undefined\n1\n3\n2\n", run.StandardOutput);
    }

    // An entry named like an array method takes its storage from the dictionary, through the
    // operators that pass a context on and at any depth.
    [Fact]
    public async Task ALiteralsEntriesTakeTheirStorageFromTheDictionaryArm()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const some = (): boolean => true;
            const v: JsonValue = {
                keys: some() ? ["a"] : [],
                values: (["b"]),
                map: { entries: ["c"], name: [1], filter: { keys: [] } },
                at: ["d"].map(x => x + "!"),
                "0": [2],
            };
            console.log(JSON.stringify(v));
            const wide: Record<string, JsonValue> | string[] = { keys: some() ? ["a"] : [], values: [1] };
            if (!Array.isArray(wide)) console.log(JSON.stringify(wide));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""{"0":[2],"keys":["a"],"values":["b"],"map":{"entries":["c"],"name":[1],"filter":{"keys":[]}},"at":["d!"]}""" +
            "\n" + """{"keys":["a"],"values":[1]}""" + "\n", run.StandardOutput);
    }

    // A read that tests for absence finds a missing key (TestedReadTests), so nothing is reported.
    [Theory]
    [InlineData("function f(d: Record<string, number>, k: string) { return d[k] ?? 0; }")]
    [InlineData("function f(d: Record<string, number>) { return (d.a) ?? 0; }")]
    [InlineData("function f(d: Record<string, number>, k: string) { d[k] ??= 0; }")]
    [InlineData("function f(d: Record<string, number | null>, k: string) { return d[k] ?? 0; }")]
    [InlineData("function f<T>(d: Record<string, T>, k: string) { return d[k] === undefined; }")]
    [InlineData("function f<T>(d: Record<string, T>) { return undefined !== (d.a); }")]
    [InlineData("function f(d: Record<string, number>, k: string) { return d[k] == null; }")]
    [InlineData("function f(d: Record<string, number>, k: string) { return null != d[k]; }")]
    [InlineData("function f(d: Record<string, () => number>) { return d.a?.(); }")]
    [InlineData("function f(d: Record<string, { n: number[] }>, k: string) { return d[k]?.n.length; }")]
    [InlineData("function f(d: Record<string, number[]>, k: string) { return (d[k])?.[0]; }")]
    [InlineData("function f(d: Record<string, number | undefined>, k: string) { return d[k] ?? 0; }")]
    [InlineData("function f(d: Map<string, number>, k: string) { return d.get(k) ?? 0; }")]
    [InlineData("function f(d: Record<string, number | undefined>, k: string) { return d[k] === undefined; }")]
    [InlineData("function f(d: Record<string, number[] | undefined>, k: string) { return d[k]?.length; }")]
    [InlineData("function f(d: Record<string, number | null>, k: string) { return d[k] === null; }")]
    [InlineData("function f(d: Record<string, number> | undefined, k: string) { return d?.[k] === undefined; }")]
    [InlineData("function f(d: { a: number | undefined }) { return d.a === undefined; }")]
    public async Task ACheckThatFindsAMissingKeyIsNot(string source) =>
        Assert.Empty((await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source)).Diagnostics.Items);

    // A literal is built as the dictionary it enters.
    [Fact]
    public async Task ALiteralEntersACollectionOfDictionaries()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const h: Record<string, number | null>[] = [{ a: 1 }];
            h.push({ b: 2 });
            h.push({ c: null }, { d: 4 });
            h.unshift({ z: 0 });
            const byName = new Map<string, Record<string, number | null>>();
            byName.set("x", { e: 5 });
            const all = new Set<Record<string, number | null>>();
            all.add({ f: 6 });
            console.log(h.length, h[0]["z"], h[2]["b"], h[3]["c"], h[4]["d"], byName.get("x")?.["e"], [...all][0]["f"]);
            """, nameof(ALiteralEntersACollectionOfDictionaries));
        Assert.Equal("", run.StandardError);
        Assert.Equal("5 0 2 null 4 5 6", run.StandardOutput.Trim());
    }
}
