using Caldril.Backend.Links;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: INTRINSIC-010
public sealed class JsonTests
{
    [Theory]
    [InlineData("type J = null | boolean | number | string | J[] | { [key: string]: J };")]
    [InlineData("type J = { [key: string]: J } | Array<J> | string | number | boolean | null;")]
    [InlineData("type J = null | boolean | number | string | J[] | D; interface D extends Record<string, J> {}")]
    [InlineData("type J = D | boolean | null | Array<J> | string | number; interface D { [k: string]: J }")]
    [InlineData("type J = null | boolean | number | string | J[] | D; type D = { [k: string]: J };")]
    [InlineData("type J = null | boolean | number | string | Items | D; type Items = J[]; type D = { [k: string]: J };")]
    public async Task RecursiveJsonAliasesUseJsonStorage(string declaration)
    {
        Assert.Equal("{\"keys\":[\"a\"]}\n", await Run($$"""
            {{declaration}}
            const j: J = { keys: ["a"] };
            console.log(JSON.stringify(j));
            """));
    }

    // TypeScript resolves an alias argument at once, so an alias cannot contain itself through
    // Record. TypeScript reports TS2456 on each circular alias.
    [Theory]
    [InlineData("type J = null | boolean | number | string | J[] | Record<string, J>;")]
    [InlineData("type J = null | boolean | number | string | J[] | D; type D = Record<string, J>;")]
    [InlineData("type J = string | Record<string, J>;")]
    [InlineData("type J = null | boolean | number | string | undefined | J[] | Record<string, J>;")]
    public async Task AliasThroughRecordIsCircular(string declaration)
    {
        var result = await Toolchain.CompileAsync(declaration + " const value: J = null;");
        Assert.False(result.Succeeded);
        string[] aliases = declaration.Contains("type D =", StringComparison.Ordinal) ? ["J", "D"] : ["J"];
        Assert.Equal(aliases, result.Diagnostics.Items.Select(d => declaration[d.Span.Start..d.Span.End]));
        Assert.All(result.Diagnostics.Items, static d => Assert.Equal("TS2456", d.ExternalCode));
    }

    [Fact]
    public async Task JsonAliasAndProfileValuesShareContainers()
    {
        Assert.Equal("1 [{\"n\":2}]\n", await Run("""
            type J = null | boolean | number | string | J[] | D;
            interface D { [k: string]: J | undefined }
            function fromProfile(x: JsonValue): J { return x; }
            function toProfile(x: J): JsonValue { return x; }
            class Box { value: J = [{ n: 1 }]; }
            const j: J = new Box().value;
            const items = fromProfile(toProfile(j));
            if (Array.isArray(items) && Array.isArray(j)) {
                const obj = items[0];
                if (!obj || typeof obj !== "object" || Array.isArray(obj)) throw new Error();
                const n = obj["n"];
                if (typeof n === "number") obj["n"] = n + 1;
                console.log(j.length, JSON.stringify(j));
            }
            """));
    }

    [Fact]
    public async Task ARecursiveNumericIndexSignatureIsAnOrdinaryType()
    {
        Assert.Equal("null\n", await Run("type J = null | boolean | number | string | J[] | { [k: number]: J }; const value: J = null; console.log(value);"));
    }

    [Theory]
    [InlineData("type J = null | boolean | number | J[] | { [k: string]: J };")]
    [InlineData("type J = null | boolean | number | string | undefined | J[] | { [k: string]: J };")]
    [InlineData("type J = null | boolean | number | string | readonly J[] | { [k: string]: J };")]
    [InlineData("type Generic<T> = null | boolean | number | string | Generic<T>[] | { [k: string]: Generic<T> }; type J = Generic<number>;")]
    [InlineData("type J = null | boolean | number | string | J[] | { [k: string]: J; id: J };")]
    public async Task RecursiveNearMissIsATypeOfItsOwn(string declaration)
    {
        var result = await Toolchain.CompileAsync(declaration + " const value: J = { id: 1, a: [1, null] }; console.log(value);");
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task ARecursiveAliasCannotExposeAWiderWritableArray()
    {
        var result = await Toolchain.CompileAsync("""
            type J = boolean | number | string | J[] | { [key: string]: J };
            function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
            const j: J = { keys: ["a"] };
            emit(j);
            """);
        Assert.False(result.Succeeded);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'J[]' and the destination is 'JsonValue[]'. Expose a readonly view or copy the fields.", error.Message);
    }

    [Fact]
    public async Task JsonAliasAndFunctionCrossProjectBoundary()
    {
        const string library = """
            export type J = null | boolean | number | string | J[] | { [key: string]: J | undefined };
            export function echo(value: J): J { return value; }
            """;
        const string body = """
            const j: J = { n: [1] };
            console.log(JSON.stringify(echo(j)));
            """;
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", library));
        await AssertProjectOutput(lib, "import { type J, echo } from \"Lib/lib.ts\";\n" + body,
            library + "\n" + body, "{\"n\":[1]}\n");
    }

    [Fact]
    public async Task DictionaryKeysDoNotUseArrayMethodsAsContext()
    {
        var output = await Run("""
            const keys: JsonValue = { keys: ["a"] };
            const values: JsonValue = { values: ["b"] };
            const entries: JsonValue = { entries: ["c"] };
            const nested: JsonValue = { inner: [{ keys: ["d"] }] };
            const quoted: JsonValue = { "keys": ["e"] };
            const empty: JsonValue = { keys: [], other: [] };
            function print(value: JsonValue): void { console.log(JSON.stringify(value)); }
            print(keys);
            print(values);
            print(entries);
            print(nested);
            print(quoted);
            print({ values: ["f"] });
            print(empty);
            """);
        Assert.Equal("""
            {"keys":["a"]}
            {"values":["b"]}
            {"entries":["c"]}
            {"inner":[{"keys":["d"]}]}
            {"keys":["e"]}
            {"values":["f"]}
            {"keys":[],"other":[]}
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // spec: INTRINSIC-010(3)
    [Theory]
    [InlineData("Record<string, JsonValue>")]
    [InlineData("{ [key: string]: JsonValue }")]
    [InlineData("Record<string, JsonValue> | string[]")]
    [InlineData("{ [key: string]: JsonValue } | string[]")]
    public async Task DictionaryContextsUseTheIndexSignature(string type)
    {
        var output = await Run($$"""
            const row: {{type}} = { keys: ["a"], values: [], entries: [1] };
            console.log(JSON.stringify(row));
            """);
        Assert.Equal("{\"keys\":[\"a\"],\"values\":[],\"entries\":[1]}\n", output);
    }

    [Fact]
    public async Task ParseReturnsANarrowableJsonValue()
    {
        var output = await Run("""
            function show(value: unknown): string {
                if (value === null) return "null";
                if (typeof value === "boolean") return value ? "true" : "false";
                if (typeof value === "string") return value;
                if (typeof value === "number") return 1 / value === -Infinity ? "negative zero" : String(value);
                if (Array.isArray(value)) return "array " + value.length;
                if (typeof value === "object" && "a" in value && "b" in value)
                    return show(value.a) + " " + show(value.b);
                throw new Error();
            }
            for (const text of ["null", "false", "-0", '"text"', "[]", '{"a":[true],"b":1,"b":2}'])
                console.log(show(JSON.parse(text)));
            """);
        Assert.Equal("null\nfalse\nnegative zero\ntext\narray 0\narray 1 2\n", output);
    }

    [Fact]
    public async Task ParsedPrototypeNameIsAnOwnDataProperty()
    {
        var output = await Run("""
            const parsed: unknown = JSON.parse('{"__proto__":[true],"b":1,"b":2}');
            console.log(JSON.stringify(parsed));
            """);
        Assert.Equal("{\"__proto__\":[true],\"b\":2}\n", output);
    }

    [Fact]
    public async Task ParsedMatrixAssertionIsRefusedAtTheAssertion()
    {
        const string assertion = "JSON.parse(JSON.stringify(m)) as number[][]";
        await AssertImpossibleAssertion($$"""
            const m: number[][] = [[1, 0], [0, 1]];
            const c = {{assertion}};
            console.log(c.length);
            """, assertion, "number[][]");
    }

    [Theory]
    [InlineData("JSON.parse('[1]') as [number]", "[number]")]
    [InlineData("JSON.parse('{\"n\":1}') as { n: number }", "{ n: number }")]
    [InlineData("JSON.parse('{\"n\":1}') as Record<string, number>", "Record<string, number>")]
    [InlineData("JSON.parse('[1]') as unknown[]", "unknown[]")]
    [InlineData("<number[]>JSON.parse('[1]')", "number[]")]
    [InlineData("JSON.parse('[1]') as number[] | bigint", "number[] | bigint")]
    public Task RefusesAssertionsToIncompatibleJsonRepresentations(string assertion, string target) =>
        AssertImpossibleAssertion($"const result = {assertion};", assertion, target);

    [Theory]
    [InlineData("JsonValue | bigint", "value as number[]", "number[]")]
    [InlineData("JsonValue[]", "value as readonly number[]", "readonly number[]")]
    [InlineData("JsonValue[][]", "value as readonly (readonly number[])[]", "readonly (readonly number[])[]")]
    [InlineData("JsonObject", "value as Record<string, number>", "Record<string, number>")]
    public Task RefusesAssertionsFromTypesContainingJsonValue(string type, string assertion, string target) =>
        AssertImpossibleAssertion($"function check(value: {type}): void {{ const result = {assertion}; }}",
            assertion, target);

    [Theory]
    [InlineData("JsonValue[]", "[1]")]
    [InlineData("JsonObject", "{\"n\":1}")]
    [InlineData("Record<string, JsonValue>", "{\"n\":1}")]
    public Task ParsedObjectsRequireACheck(string type, string json)
    {
        var assertion = $"JSON.parse('{json}') as {type}";
        return AssertImpossibleAssertion($"const value = {assertion};", assertion, type);
    }

    [Theory]
    [InlineData("number", "1", "value + 1", "2")]
    [InlineData("string", "\"one\"", "value + '!'", "one!")]
    [InlineData("boolean", "true", "!value", "false")]
    [InlineData("null", "null", "value === null", "true")]
    public async Task PrimitiveJsonAssertionsRun(string type, string json, string use, string expected)
    {
        var output = await Run($$"""
            const value = JSON.parse('{{json}}') as {{type}};
            console.log({{use}});
            """);
        Assert.Equal(expected + "\n", output);
    }

    [Fact]
    public async Task NarrowingTheParsedMatrixChecksEachLevel()
    {
        var output = await Run("""
            const m: number[][] = [[1, 0], [0, 1]];
            const value = JSON.parse(JSON.stringify(m));
            if (Array.isArray(value)) {
                const row = value[0];
                if (Array.isArray(row)) {
                    const cell = row[0];
                    if (typeof cell === "number") console.log(cell);
                }
            }
            """);
        Assert.Equal("1\n", output);
    }

    [Fact]
    public Task AUnionWithJsonArraysNeedsADistinguishingTag() =>
        AssertImpossibleAssertion("function first(value: JsonValue | number[]): number { return (value as number[])[0]; }",
            "value as number[]", "number[]");

    private static async Task AssertImpossibleAssertion(string source, string assertion, string target)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.False(compilation.Succeeded);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Contains(target, assertion);
        Assert.Equal(assertion.Contains("JSON.parse", StringComparison.Ordinal)
            ? "Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object."
            : "Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.",
            diagnostic.Message);
        Assert.Empty(diagnostic.Fixes);
        Assert.Equal(assertion, source[diagnostic.Span.Start..diagnostic.Span.End]);
    }

    // spec: INTRINSIC-010(4)
    [Fact]
    public async Task ParseDistinguishesSyntaxAndRepresentationFailures()
    {
        var output = await Run("""
            for (const text of ["01", "1.", "[]a", "[1,]", '"\\ud800"']) {
                try { JSON.parse(text); }
                catch (error) {
                    console.log(error instanceof SyntaxError, error instanceof TypeError);
                }
            }
            console.log(JSON.stringify(JSON.parse('"\\ud83d\\ude00"')));
            """);
        Assert.Equal("true false\ntrue false\ntrue false\ntrue false\nfalse true\n\"😀\"\n", output);
    }

    // spec: INTRINSIC-010(3), INTRINSIC-010(4)
    [Fact]
    public async Task StringifyPreservesValuesAndPropertyOrder()
    {
        var run = await Toolchain.RunLevel4Async("""
            const row: Record<string, number> = { "2": 2, "4294967295": 9, "01": 1, "1": 3, z: 4 };
            row["0"] = 0;
            row["2"] = 5;
            console.log(JSON.stringify(row));
            const fixed = { b: 1, a: 2 };
            fixed.b = 3;
            console.log(JSON.stringify(fixed));
            console.log(JSON.stringify({ z: "é\n", "2": -0, "1": NaN, y: Infinity, missing: undefined }));
            const child: JsonValue[] = [true, null];
            const parent: JsonValue[] = [child, child];
            console.log(JSON.stringify(parent));
            child.push(parent);
            try { JSON.stringify(parent); } catch (error) { console.log(error instanceof TypeError); }
            """);
        Assert.Equal("""
            {"0":0,"1":3,"2":5,"4294967295":9,"01":1,"z":4}
            {"b":3,"a":2}
            {"1":null,"2":0,"z":"é\n","y":null}
            [[true,null],[true,null]]
            true
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task DeletingADictionaryKeyIsRefusedFromLevelTwo()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, "const d: Record<string, number> = { b: 1 }; delete d['b'];");
        Assert.Null(result.Image);
        Assert.Equal("Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    // @caldril-difference TSD-051: array indices precede other string keys. Map keeps insertion order.
    [Theory]
    [InlineData("const d: Record<string, number> = { b: 1, \"10\": 2, \"2\": 3 }; d[\"b\"] = 4; d[\"1\"] = 5; d[\"10\"] = 6; console.log(Object.keys(d).join(), Object.values(d).join(), Object.entries(d).map(([k, v]) => k + v).join(), JSON.stringify(d));",
        "1,2,10,b 5,3,6,4 15,23,106,b4 {\"1\":5,\"2\":3,\"10\":6,\"b\":4}\n")]
    [InlineData("const t = '{\"b\":{\"z\":1,\"7\":2},\"10\":[{\"y\":0,\"0\":1}],\"2\":3}'; const value: unknown = JSON.parse(t); if (typeof value === \"function\" || typeof value === \"symbol\" || value === undefined) throw new Error(\"not JSON\"); console.log(JSON.stringify(value));",
        "{\"2\":3,\"10\":[{\"0\":1,\"y\":0}],\"b\":{\"7\":2,\"z\":1}}\n")]
    [InlineData("console.log(JSON.stringify({ b: 1, 10: 2, 2: { a: 1, 0: 2 } }), JSON.stringify({ z: 1, \"5\": 2, inner: { c: 0, \"3\": 1, \"1\": 2 } }));",
        "{\"2\":{\"0\":2,\"a\":1},\"10\":2,\"b\":1} {\"5\":2,\"z\":1,\"inner\":{\"1\":2,\"3\":1,\"c\":0}}\n")]
    [InlineData("const m = new Map<string, number>([[\"b\", 1], [\"10\", 2], [\"2\", 3]]); const o = Object.fromEntries(m); console.log([...m.keys()].join(), Object.keys(o).join(), JSON.stringify(o));",
        "b,10,2 2,10,b {\"2\":3,\"10\":2,\"b\":1}\n")]
    public async Task KeysFollowJavaScriptOrder(string source, string expected) =>
        Assert.Equal(expected, (await Toolchain.RunLevel4Async(source)).StandardOutput);

    // Of a value whose type is unknown or any, what it holds decides: primitives, what JSON.parse gives, arrays,
    // dictionaries and objects with toJSON are written.
    [Theory]
    [InlineData("for (const v of [1, \"s\\\"\", true, null, NaN, -0] as unknown[]) console.log(JSON.stringify(v));", "1\n\"s\\\"\"\ntrue\nnull\nnull\n0\n")]
    [InlineData("const u: unknown = JSON.parse('{\"a\":[1,{\"b\":null}],\"2\":1}'); console.log(JSON.stringify(u));", "{\"2\":1,\"a\":[1,{\"b\":null}]}\n")]
    [InlineData("const a: number[] = [1, 2]; const u: unknown = a; const v: any = [a, [\"s\"], [], undefined]; console.log(JSON.stringify(u), JSON.stringify(v));", "[1,2] [[1,2],[\"s\"],[],null]\n")]
    [InlineData("const r: Record<string, unknown> = { a: 1, b: undefined, c: [undefined, 'x'], d: null }; const u: unknown = r; console.log(JSON.stringify(r), JSON.stringify(u));", "{\"a\":1,\"c\":[null,\"x\"],\"d\":null} {\"a\":1,\"c\":[null,\"x\"],\"d\":null}\n")]
    [InlineData("const u: unknown = undefined; console.log(JSON.stringify({ a: u, b: JSON.stringify([u]) }), JSON.stringify(u ?? null));", "{\"b\":\"[null]\"} null\n")]
    [InlineData("const r: Record<string, unknown[] | number> = { a: [1], b: 2 }; const t: [number, unknown] = [1, 'a']; const o: object = [1]; console.log(JSON.stringify(r), JSON.stringify(t), JSON.stringify(o));", "{\"a\":[1],\"b\":2} [1,\"a\"] [1]\n")]
    [InlineData("const a: unknown[] = []; a.push(a); try { JSON.stringify(a); } catch (e) { console.log(e); } let d: unknown = 0; for (let i = 0; i < 129; ++i) d = [d]; try { JSON.stringify(d); } catch (e) { console.log(e); }",
        "TypeError: JSON.stringify cannot serialize a cycle\nRangeError: JSON.stringify limit exceeded\n")]
    [InlineData("type R<T> = { [k: string]: T }; const a: R<number> = { b: 1, \"2\": 2, c: NaN }; const b: R<boolean | undefined> = { c: true, d: undefined }; const c: R<R<number>> = { d: { e: 1 } }; const d: R<string | null> = { n: null }; const e: R<[number, string]> = { t: [1, \"a\"] }; for (const u of [a, b, c, d, e, [a]] as unknown[]) console.log(JSON.stringify(u));",
        "{\"2\":2,\"b\":1,\"c\":null}\n{\"c\":true}\n{\"d\":{\"e\":1}}\n{\"n\":null}\n{\"t\":[1,\"a\"]}\n[{\"2\":2,\"b\":1,\"c\":null}]\n")]
    [InlineData("function one<T>(v: T): Record<string, T> { return { v }; } console.log(JSON.stringify(one(1) as unknown), JSON.stringify(one(\"s\") as object));",
        "{\"v\":1} {\"v\":\"s\"}\n")]
    [InlineData("class M { constructor(private c: number) {} toJSON(): string { return `${this.c}`; } } class N extends M {} class P { toJSON(key: string): unknown { return [key, new M(1)]; } } class Q { a = 1; toJSON(): number | undefined { return undefined; } } const u: unknown = [new M(1), new N(2), new P(), new Q()]; const r: Record<string, unknown> = { a: new M(1), p: new P(), q: new Q(), z: 1 }; const w: unknown = new P(); console.log(JSON.stringify(u), JSON.stringify(r), JSON.stringify(w));",
        "[\"1\",\"2\",[\"2\",\"1\"],null] {\"a\":\"1\",\"p\":[\"p\",\"1\"],\"z\":1} [\"\",\"1\"]\n")]
    [InlineData("class A { toJSON(): boolean { return false; } } class B { toJSON(k?: string): number { return k === undefined ? 0 : 1; } } class C<T> { constructor(public v: T) {} toJSON(): unknown { return this.v; } } const o = { toJSON() { return { k: 1 } as Record<string, number>; } }; const u: unknown = [new A(), new B(), new C(1), new C(\"s\"), o]; console.log(JSON.stringify(u));",
        "[false,1,1,\"s\",{\"k\":1}]\n")]
    [InlineData("class T { constructor(public n: string) {} toJSON(k: string): unknown { console.log(this.n, k); return { [this.n]: this.n === \"a\" ? new T(\"in\") : 1 } as Record<string, unknown>; } } const u: unknown = [new T(\"a\"), new T(\"b\")]; console.log(JSON.stringify(u));",
        "a 0\nin a\nb 1\n[{\"a\":{\"in\":1}},{\"b\":1}]\n")]
    [InlineData("class Q { toJSON(): number { throw new Error(\"no\"); } } const u: unknown = [new Q()]; try { JSON.stringify(u); } catch (e) { console.log(e); } const r: Record<string, unknown> = {}; r[\"a\"] = [r]; const v: unknown = r; try { JSON.stringify(v); } catch (e) { console.log(e); }",
        "Error: no\nTypeError: JSON.stringify cannot serialize a cycle\n")]
    public async Task StringifyWritesTheJsonDataAnUnknownHolds(string source, string expected) => Assert.Equal(expected, await Run(source));

    [Theory]
    [InlineData("class C { a = () => 1; } const u: unknown = new C();", "{}")]
    [InlineData("const u: unknown = [1, { a: () => 1 }];", "[1,{}]")]
    [InlineData("const u: unknown = new Error('m');", "{}")]
    [InlineData("const u: unknown = new Map<string, number>();", "{}")]
    [InlineData("const u: unknown = [new Set<number>([1])];", "[{}]")]
    [InlineData("const u: unknown = new Date(0);", "\"1970-01-01T00:00:00.000Z\"")]
    [InlineData("const u: unknown = new Uint8Array(2);", "{\"0\":0,\"1\":0}")]
    [InlineData("class Q { private toJSON(): number { return 1; } a() { return this.toJSON(); } } const u: unknown = new Q();", "1")]
    [InlineData("const r: Record<string, string> = {}; const m = new Map<string, number>([[\"a\", r[\"x\"] === undefined ? 1 : 2]]); const u: unknown = [m];", "[{}]")]
    public async Task StringifyUsesEnumerablePropertiesAndConversionHooks(string source, string expected) =>
        Assert.Equal(expected + "\n", await Run(source + " console.log(JSON.stringify(u));"));

    [Theory]
    [InlineData("const u: any = [1n];")]
    [InlineData("const u: unknown = { a: 1n };")]
    public async Task StringifyingBigIntThrowsACatchableTypeError(string source) =>
        Assert.Equal("true\n", await Run(source + " try { JSON.stringify(u); } catch (e) { console.log(e instanceof TypeError); }"));

    [Theory]
    [InlineData("const u: unknown = () => 1;")]
    [InlineData("const u: unknown = undefined;")]
    [InlineData("class Q { toJSON(): number | undefined { return undefined; } } const u: unknown = new Q();")]
    public async Task AMissingStringifyResultFailsTheStringCheck(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source + " console.log(JSON.stringify(u));", expectedTrap: "TypeMismatch");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.Matches(@"^trap TypeMismatch: main\.ts:1:\d+: LibraryHolds for string\r?\n", run.StandardError);
    }

    [Fact]
    public async Task LinkedConversionsOnUnknown()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("lib.ts", """
            export function from(): unknown { return { toJSON() { return 17; } }; }
            export function json(x: unknown) { return JSON.stringify(x) ?? ""; }
            export function text(x: unknown) { return String(x); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { from, json, text } from "Parts/lib.ts";
            class X { toJSON() { return true; } toString() { return "here"; } }
            console.log(JSON.stringify(from()), json(new X()), text(new X()));
            """)]);
        Assert.Equal("17 true here", run.StandardOutput.Trim());
    }

    // Each project writes the other's objects by their toJSON.
    [Fact]
    public async Task ToJsonOfAnotherProjectsObjectIsCalled()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("parts.ts", """
            export class Part { toJSON(): number { return 3; } }
            export function hidden(): unknown { return { toJSON() { return "four"; } }; }
            export function text(value: unknown): string { return JSON.stringify(value); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Part, hidden, text } from "Parts/parts.ts";
            class Own { toJSON(): boolean { return true; } }
            const all: unknown = [new Part(), hidden(), new Own()];
            console.log(JSON.stringify(all), text(all));
            """)]);
        Assert.Equal("[3,\"four\",true] [3,\"four\",true]\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // TypeScript gives the array the Record's type, so each literal in it is one.
    [Theory]
    [InlineData("const r: Record<string, number> = { a: 1 }; const u: unknown = [r, r, {}]; const v: any = [{}, r]; const w: object = [r, { z: 2 }]; console.log(JSON.stringify(u), JSON.stringify(v), JSON.stringify(w));",
        "[{\"a\":1},{\"a\":1},{}] [{},{\"a\":1}] [{\"a\":1},{\"z\":2}]\n")]
    [InlineData("const r: Record<string, number> = { a: 1 }; const xs = [r, {}]; xs[1][\"b\"] = 2; const q = r[\"a\"] === 2 ? r : { m: 4 }; const o = { p: [[r], [{ x: 1 }], []] }; console.log(JSON.stringify(xs), JSON.stringify(q), JSON.stringify(o.p));",
        "[{\"a\":1},{\"b\":2}] {\"m\":4} [[{\"a\":1}],[{\"x\":1}],[]]\n")]
    [InlineData("const r: Record<string, Record<string, number>> = { a: {} }; const o = [r, { y: { q: 2 } }]; const l: Record<string, number[]> = { a: [1] }; const m = [l, { b: [] }, { c: [3] }]; console.log(JSON.stringify(o), JSON.stringify(m));",
        "[{\"a\":{}},{\"y\":{\"q\":2}}] [{\"a\":[1]},{\"b\":[]},{\"c\":[3]}]\n")]
    public async Task ALiteralBesideADictionaryIsOne(string source, string expected) => Assert.Equal(expected, await Run(source));

    // spec: INTRINSIC-010(3), INTRINSIC-010(4)
    [Fact]
    public async Task LimitsAreRangeErrors()
    {
        var output = await Run("""
            let text = "0";
            let data: JsonValue = 0;
            for (let i = 0; i < 129; ++i) {
                text = "[" + text + "]";
                const row: JsonValue[] = [data];
                data = row;
            }
            try { JSON.parse(text); } catch (error) { console.log(error instanceof RangeError); }
            try { JSON.stringify(data); } catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal("true\ntrue\n", output);
    }

    [Fact]
    public async Task ReplacedMembersLeaveNoTrace()
    {
        var output = await Run("""
            const text = '{"b":{"x":[1,2],"9":0,"x":{"k":1,"k":2},"1":3},"a":"\\ud800","a":[{}],"b2":[],"a":"end"}';
            console.log(JSON.stringify(JSON.parse(text)));
            """);
        Assert.Equal("{\"b\":{\"1\":3,\"9\":0,\"x\":{\"k\":2}},\"a\":\"end\",\"b2\":[]}\n", output);
    }

    [Fact]
    public async Task TheLimitAppliesToEachOpenJsonToken()
    {
        // INTRINSIC-010(3). Open JSON limits a single token or key to 16 MiB.
        var output = await Run("""
            const token = '"' + "x".repeat(16 * 1024 * 1024 + 1) + '"';
            try { JSON.parse(token); } catch (error) { console.log(error instanceof RangeError); }
            console.log(JSON.stringify(JSON.parse('{"a":' + "[" + "0,".repeat(1000) + "0]" + ',"a":1}')));
            """);
        Assert.Equal("true\n{\"a\":1}\n", output);
    }

    [Theory]
    [InlineData("console.log(JSON.parse('0', () => 1));", "1")]
    [InlineData("function f(x: { a: () => void }) { return JSON.stringify(x); } console.log(f({ a: () => {} }));", "{}")]
    [InlineData("console.log(JSON.stringify({ toJSON: () => 1 }));", "1")]
    public async Task JsonCallsSupportReviversAndConversionHooks(string source, string expected) =>
        Assert.Equal(expected + "\n", await Run(source));

    [Fact]
    public async Task StringifyAcceptsAtMostThreeArguments()
    {
        var compilation = await Toolchain.CompileAsync("JSON.stringify(1, null, 2, 3);");
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(("TS2554", 27, 1), (error.ExternalCode, error.Span.Start, error.Span.Length));
        Assert.Null(compilation.Image);
    }

    [Fact]
    public async Task StringifyOfUndefinedCannotSupplyAStringAtLevelFour()
    {
        var compilation = await Toolchain.CompileAsync("JSON.stringify(undefined);");
        Assert.Null(compilation.Image);
        Assert.Equal("Relying on a library result that can be absent or differ from its declaration is not in Caldril at level 4. Handle the missing result before using it.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // TypeScript's type for the result is string, and JavaScript gives undefined for undefined.
    [Fact]
    public async Task TheTextOfAValueThatIsUndefinedTraps()
    {
        const string program = """
            function f(x: number | null | undefined): string { return JSON.stringify(x); }
            function g(x?: { [k: string]: number[] | undefined }): string { return JSON.stringify(x); }
            console.log(f(1), f(null), g({ a: [1], b: undefined }));
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 null {\"a\":[1]}\n", run.StandardOutput);
        foreach (var call in new[] { "f(undefined)", "g()" })
        {
            run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program + $"\ntry {{ {call}; }} catch {{ console.log('caught'); }}", expectedTrap: "TypeMismatch");
            Assert.Matches(@"^trap TypeMismatch: main\.ts:\d+:\d+: LibraryHolds for string\r?\n", run.StandardError);
            Assert.DoesNotContain("caught", run.StandardOutput, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ALocalJsonNameResolvesNormally()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function f(): number {
                const JSON = { parse(text: string) { return text.length + 1; } };
                return JSON.parse("abc");
            }
            console.log(f());
            """);
        Assert.Equal("4\n", run.StandardOutput);
    }

    // spec: INTRINSIC-010(1)
    [Fact]
    public async Task RootNeedsNoGrants()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            const text = '{"answer":42}';
            if (JSON.stringify(JSON.parse(text)) !== text) throw new Error("JSON round trip");
            """);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(RootNeedsNoGrants), [], grantConsole: false);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
    }

    // spec: INTRINSIC-010(1)
    [Fact]
    public async Task SpawnedIsolateNeedsNoGrants()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            const text = '{"b":2,"a":1}';
            if (runIsolated(() => JSON.stringify(JSON.parse(text))) !== text) throw new Error("JSON round trip");
            """);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(SpawnedIsolateNeedsNoGrants), [], grantSpawn: true, grantConsole: false);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: CMP-OWNERSHIP-002(3)
    [Theory]
    [InlineData("echo", "export function echo(value: JsonValue) { return value; }",
        """console.log(JSON.stringify(echo({ n: [1, null] })));""", "{\"n\":[1,null]}\n")]
    [InlineData("echo", "export function echo(value: JsonValue[]): JsonValue[] { return value; }",
        """console.log(JSON.stringify(echo([1, { a: true }])));""", "[1,{\"a\":true}]\n")]
    [InlineData("echo", "export function echo(value: Record<string, JsonValue>): Record<string, JsonValue> { return value; }",
        """console.log(JSON.stringify(echo({ b: 2, a: [true] })));""", "{\"b\":2,\"a\":[true]}\n")]
    [InlineData("echo", "export function echo(value: JsonObject): JsonObject { return value; }",
        """console.log(JSON.stringify(echo({ b: 2, a: [true] })));""", "{\"b\":2,\"a\":[true]}\n")]
    [InlineData("echo", "export function echo(value?: JsonValue): JsonValue { return value == null ? null : value; }",
        """console.log(JSON.stringify(echo()), JSON.stringify(echo(false)));""", "null false\n")]
    [InlineData("echo", "export function echo(value: JsonValue | undefined): JsonValue { return value == null ? null : value; }",
        """console.log(JSON.stringify(echo(undefined)), JSON.stringify(echo(false)));""", "null false\n")]
    [InlineData("value", """export const value: JsonValue = { n: [1, null] };""",
        """console.log(JSON.stringify(value));""", "{\"n\":[1,null]}\n")]
    [InlineData("Result", "export class Result { emit(value: JsonValue): void { console.log(JSON.stringify(value)); } }",
        """new Result().emit({ n: 1 });""", "{\"n\":1}\n")]
    public async Task JsonValuesCrossSeparatelyCompiledDeclarations(string name, string library, string body, string expected)
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", library));
        var declarations = lib.Module.Declarations.Single(file => file.Path == "lib.ts");
        Assert.Contains(library.Contains("JsonObject", StringComparison.Ordinal) ? "JsonObject" : "JsonValue", declarations.Text);
        await AssertProjectOutput(lib, $"import {{ {name} }} from \"Lib/lib.ts\";\n{body}", library + "\n" + body, expected);
    }

    // spec: CMP-OWNERSHIP-002(3)
    [Fact]
    public async Task Case3JsonValueExportRuns()
    {
        const string Library = """
            // Module Lib, compiled on its own: an exported function whose parameter is JsonValue.
            export function emit(value: JsonValue): string { return JSON.stringify(value); }
            """;
        const string Program = """
            import { emit } from "Lib/lib.ts";
            console.log(emit({ n: 1 }));
            """;
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", Library));
        await AssertProjectOutput(lib, Program, Library + "\nconsole.log(emit({ n: 1 }));", "{\"n\":1}\n");
    }

    // TypeScript has said what is wrong with a part of the value; that its keys are unknown says nothing more.
    [Theory]
    [InlineData("const x: { n: number } | undefined = undefined; console.log(JSON.stringify(x?.n ?? -1));")]
    [InlineData("const x: { n: number } | undefined = undefined; console.log(JSON.stringify({ a: x?.n || \"s\" }));")]
    [InlineData("console.log(JSON.stringify([missing ?? 1]));")]
    public async Task AValueWithATypeErrorInItIsNotRefusedAgain(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.DoesNotContain("JSON.stringify", Assert.Single(compilation.Diagnostics.Items, static d => d.IsError).Message, StringComparison.Ordinal);
    }

    private static async Task AssertProjectOutput(TypeScriptLibrary library, string program, string combined, string expected,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var local = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", combined)], test);
        var imported = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", program)], test);
        Assert.Equal(0, local.ExitCode);
        Assert.Equal(0, imported.ExitCode);
        Assert.Equal("", local.StandardError);
        Assert.Equal("", imported.StandardError);
        Assert.Equal(expected, local.StandardOutput);
        Assert.Equal(local.StandardOutput, imported.StandardOutput);
    }

    // CMP-HIL-005(3). Level 3 checks the possibly absent JSON result when it is used.
    private static async Task<string> Run(string source, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, name, []);
        Assert.True(run.ExitCode == 0, run.StandardError);
        return run.StandardOutput.Replace("\r\n", "\n");
    }
}
