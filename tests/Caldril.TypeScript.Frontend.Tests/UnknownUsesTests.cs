using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests;

// What an `any` or `unknown` answers without a type: whether it is there, and its text, which is that of
// what it holds. Where a type is needed, the refusal says how to give it one.
public sealed class UnknownUsesTests
{
    private const string Declarations = """
        class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
        class Silent { constructor(readonly n: number) {} }
        class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
        class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
        class Own extends Error { override toString(): string { return "own"; } }
        class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
        const message = (e: unknown): string => e instanceof Error ? e.message : String(e);

        """;

    private static async Task Prints(string source, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Declarations + source);
        Assert.Equal((0, string.Concat(lines.Select(static line => line + "\n"))), (run.ExitCode, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // The form every program has: `e instanceof Error ? e.message : String(e)`.
    [Theory]
    [InlineData("try { throw new Error(\"a\"); } catch (e) { console.log(e instanceof Error ? e.message : String(e)); }", "a")]
    [InlineData("try { throw new Code(3); } catch (e) { console.log(e instanceof Error ? e.message : String(e)); }", "code 3")]
    [InlineData("try { throw new Failure(\"a\"); } catch (e: any) { console.log(e instanceof Error ? e.message : String(e)); }", "a")]
    [InlineData("try { throw new Code(3); } catch (e: unknown) { console.log(`${e}`); console.log(e); }", "code 3\ncode 3")]
    [InlineData("try { throw new Failure(\"a\"); } catch (e) { console.log(`failed: ${e}`); console.log(\"failed\", e); console.log(String(e)); }", "failed: Failure: a\nfailed Failure: a\nFailure: a")]
    [InlineData("try { throw new Own(\"a\"); } catch (e) { console.log(e); }", "own")]
    [InlineData("console.log(message(\"s\"), message(1.5), message(true), message(null), message(undefined), message(2n), message(new RangeError(\"r\")));", "s 1.5 true null undefined 2 r")]
    [InlineData("try { throw new Error(\"a\"); } catch (e) { const error = e instanceof Error ? e : new Error(String(e)); console.log(error.message); }", "a")]
    [InlineData("try { throw new Code(1); } catch (e) { if (e instanceof Failure) console.log(e.name); else if (typeof e === \"string\") console.log(e); else console.log(e); }", "code 1")]
    [InlineData("let last: unknown; try { throw new Error(\"kept\"); } catch (e) { last = e; } console.log(message(last));", "kept")]
    [InlineData("try { try { throw new Code(1); } catch (e) { throw new Error(`outer: ${e}`, { cause: e }); } } catch (e) { if (e instanceof Error) console.log(e.message, e.cause); }", "outer: code 1 code 1")]
    [InlineData("function run(f: () => void): string { try { f(); return \"ok\"; } catch (e) { return e instanceof Error ? e.message : String(e); } } console.log(run(() => { throw new Error(\"w\"); }), run(() => { }));", "w ok")]
    [InlineData("async function f(): Promise<void> { try { await Promise.reject(new Error(\"q\")); } catch (e) { console.log(e instanceof Error ? e.message : String(e)); } } void f();", "q")]
    [InlineData("void Promise.reject(new Code(2)).catch(e => { console.log(e instanceof Error ? e.message : String(e)); });", "code 2")]
    [InlineData("new Promise<number>((_, reject) => { reject(new Error(\"p\")); }).then(v => { console.log(v); }, e => { console.log(e instanceof Error ? e.message : String(e)); });", "p")]
    [InlineData("async function f(): Promise<void> { for (const r of await Promise.allSettled([Promise.reject(new Error(\"z\"))])) if (r.status === \"rejected\") console.log(r.reason instanceof Error ? r.reason.message : String(r.reason), `${r.reason}`); } void f();", "z Error: z")]
    public Task ACaughtErrorIsWritten(string source, string printed) => Prints(source, printed);

    [Theory]
    [InlineData("const xs: unknown[] = [1, \"a\", null, undefined, 2n, false, new Code(1), new Box<string>(\"b\"), { toString: () => \"lit\" }, /a/g]; console.log(...xs); console.log(xs.map(String).join(\"|\")); console.log(xs.join());",
        "1 a null undefined 2n false code 1 box b lit /a/g\n1|a|null|undefined|2|false|code 1|box b|lit|/a/g\n1,a,,,2,false,code 1,box b,lit,/a/g")]
    [InlineData("const xs: any[] = [1, \"a\"]; for (const x of xs) console.log(x, `${x}`, String.raw`${x}`); const text = String; console.log(text(xs[0]));", "1 1 1\na a a\n1")]
    [InlineData("function f(x: object | string): string { return String(x); } const o: {} = 4; console.log(f(\"s\"), f(new Code(1)), o);", "s code 1 4")]
    [InlineData("function f<T>(x: T): string { const held: unknown = x; return `${held}`; } console.log(f(1), f(\"s\"), f(new Code(1)), f(null));", "1 s code 1 null")]
    [InlineData("class A { toString(): string { return \"a\"; } } class B<T> extends A { constructor(readonly v: T) { super(); } } class C extends B<number> { override toString(): string { return \"c\" + super.toString(); } } console.log(...([new B(\"x\"), new C(1), new A()] as unknown[]));", "a ca a")]
    public Task AnUnknownHasTheTextOfWhatItHolds(string source, string printed) => Prints(source, printed);

    [Theory]
    [InlineData("const u: unknown = new Silent(1); console.log(String(u));", "[object Object]")]
    [InlineData("const u: unknown = new Hidden(); console.log(String(u));", "h")]
    [InlineData("const u: unknown = [1, 2]; console.log(`${u}`);", "1,2")]
    public Task ConvertingAnUnknownUsesItsValue(string source, string expected) => Prints(source, expected);

    [Theory]
    [InlineData("const u: any = { toString: 3 }; console.log(`${u}`);", "expected a callable toString returning a string")]
    [InlineData("const u: unknown = null; const there = u!;", "expected a value of type {}")]
    [InlineData("const xs: any[] = [1, \"s\"]; const ns: number[] = xs.map(x => x as number);", "expected a value of type number")]
    public async Task WhatHasNoAnswerTraps(string source, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Declarations + source, expectedTrap: "TypeMismatch");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    // Only absence takes the default: 0, "" and false are values.
    [Theory]
    [InlineData("function f(x: unknown): string { return String(x ?? \"none\"); } console.log(f(null), f(undefined), f(0), f(\"\"), f(false));", "none none 0  false")]
    [InlineData("function f(x: any): string { return x ?? \"none\"; } console.log(f(null), f(\"a\"));", "none a")]
    [InlineData("function f(x: any): number { const n: number = x ?? 3; return n; } console.log(f(null) + f(4));", "7")]
    [InlineData("function f(x: any): void { let y = x; y ??= 5; y ??= 6; console.log(y); } f(null); f(1);", "5\n1")]
    [InlineData("const o: { v?: unknown } = {}; o.v ??= \"set\"; console.log(o.v ?? \"no\");", "set")]
    [InlineData("function once(): any { console.log(\"read\"); return null; } console.log(once() ?? \"d\");", "read\nd")]
    [InlineData("function f(x: unknown, y: unknown): unknown { return x ?? y ?? 7; } console.log(f(null, null), f(null, \"y\"));", "7 y")]
    [InlineData("const a: { a: number } | null = null; const p: { a: number } = a ?? { a: 2 }; console.log(p.a);", "2")]
    [InlineData("function f(x: unknown): string { const y = x!; return typeof y === \"string\" ? y : String(y); } console.log(f(\"a\"), f(1));", "a 1")]
    // A test for presence, once the value can be nothing falsy but absent, and JavaScript's own test, written out.
    [InlineData("function f(x: unknown): string { return typeof x === \"object\" && x ? \"y\" : \"n\"; } console.log(f(null), f([1]), f(1));", "n y n")]
    [InlineData("function f(x: any): string { return `${x != null} ${Boolean(x)}`; } console.log(f(0), f(null), f(\"a\"));", "true false false false true true")]
    public Task WhetherItIsThereIsAsked(string source, string printed) => Prints(source, printed);

    [Theory]
    [InlineData("const a: any[] = [1]; const n: number[] = a;", "a.map(x => x as number)")]
    [InlineData("const a: any[] = [1]; const n: (number | string)[] = a;", "a.map(x => x as (string | number))")]
    [InlineData("function f(n: number[]): void { } const o: { a: any[] } = { a: [1] }; f(o.a);", "o.a.map(x => x as number)")]
    [InlineData("const a: unknown[] = [1]; const n = a as number[];", "a.map(x => x as number)")]
    [InlineData("const a: any[] = [1]; const n: number[] = []; n.push(...a);", "a.map(x => x as number)")]
    [InlineData("const a: any[] = [1]; const n: number[] = a.map(v => v);", "'v as number'")]
    public async Task ARefusedArrayCanBeCopiedWithCheckedElements(string source, string copy)
    {
        var result = await Toolchain.CompileAsync(source);
        var form = source.Contains("...a", StringComparison.Ordinal) ? "Spreading unchecked elements into 'number'"
            : source.Contains("a as number[]", StringComparison.Ordinal) ? "Asserting an object type without a distinguishing tag"
            : "Accessing an object through `any` or `unknown`";
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.StartsWith($"{form} is not in Caldril at level 4.", StringComparison.Ordinal));
        var repaired = copy[0] == '\'' ? source.Replace("=> v)", $"=> {copy.Trim('\'')})", StringComparison.Ordinal)
            : Regex.Replace(source, @"(?<== )a;|a as number\[\];|(?<=f\()o\.a|(?<=\.\.\.)a(?=\))", match => copy + (match.Value.EndsWith(';') ? ";" : ""));
        Assert.NotEqual(source, repaired);
        Assert.True((await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, repaired)).Succeeded, repaired);
    }

    // A spread creates a separate array and checks each element.
    [Theory]
    [InlineData("unknown")]
    [InlineData("(number | string)")]
    public async Task ASpreadChecksItsElementsAndKeepsTheOriginalArray(string element)
    {
        var source = $"const a: {element}[] = [1]; const n = [...a].map(x => x as number);";
        await Prints(source + " n[0] = 2; console.log(a[0], n[0]);", "1 2");
        var wrong = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source.Replace("[1]", "['bad']", StringComparison.Ordinal) +
            " console.log(n.length);", expectedTrap: "TypeMismatch");
        Assert.Contains("TypeMismatch", wrong.StandardError);
    }

    // console.log writes the text of what declares one, as a template does, whatever its static type.
    [Theory]
    [InlineData("console.log(new Error(\"m\")); console.error(1); console.log(new Failure(\"f\"), 1, new Own(\"o\")); console.log(new Error(\"\"));", "Error: m\nFailure: f 1 own\nError")]
    [InlineData("try { throw new Failure(\"x\"); } catch (e) { if (e instanceof Error) console.log(\"failed:\", e); }", "failed: Failure: x")]
    [InlineData("function f(c?: Code | bigint | null): void { console.log(c); } f(); f(null); f(new Code(1)); f(2n);", "undefined\nnull\ncode 1\n2n")]
    [InlineData("const xs: (Error | string)[] = [new Error(\"a\"), \"s\"]; console.log(...xs, new Box<number>(1), { toString: () => \"lit\" }, /a/g);", "Error: a s box 1 lit /a/g")]
    [InlineData("const pair: [Error, number] = [new Error(\"a\"), 1]; console.log(...pair); function f<T extends Error>(e: T): void { console.log(e); } f(new Failure(\"g\"));", "Error: a 1\nFailure: g")]
    // A `toString` with type parameters of its own is called as one with nothing to infer them from.
    [InlineData("class G { toString<T>(x?: T): string { return \"g\"; } } const xs: (number | G)[] = [new G(), 1]; const u: unknown = xs[0]; console.log(xs.map(String).join(), [new G()].map(String).join(), u, new G());", "g,1 g g g")]
    public Task ConsoleWritesTheTextAnObjectDeclares(string source, string printed) => Prints(source, printed);

    [Theory]
    [InlineData("class M { toString(n: number): string { return \"m\" + n; } } console.log(new M());", "Caldril cannot yet compile displaying a custom conversion.")]
    [InlineData("const u: unknown = () => 1; console.log(String(u));", "Caldril cannot yet compile the text of a Function.")]
    public async Task AConversionWithoutALoweringNamesTheOperation(string source, string message)
    {
        var result = await Toolchain.CompileAsync(Declarations + source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.StartsWith(message, error.Message);
    }

    [Theory]
    [InlineData("console.log(new Hidden());", "h")]
    [InlineData("const xs = [new Hidden()]; console.log(...xs);", "h")]
    [InlineData("const e = new Error(\"m\"); console.log(e.stack?.startsWith('Error: m'));", "true")]
    [InlineData("function f(e: Failure | undefined): void { console.log(e?.stack?.startsWith('Failure: m')); } f(new Failure('m')); f(undefined);", "false\nundefined")]
    [InlineData("const o: object = new Code(1); console.log(\"toString\" in o);", "true")]
    public Task ObjectsExposeTheirTextAndInheritedMembers(string source, string expected) => Prints(source, expected);

    [Fact]
    public Task AnErrorCanBeReadThroughAReadonlyMember() =>
        Prints("const x: { readonly message?: string } = new RangeError(\"m\"); console.log(x.message);", "m");

    [Fact]
    public async Task AnErrorCanBeWrittenThroughAnOptionalMember()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const e = new Error("m");
            const x: { message?: string } = e;
            console.log(x.message);
            x.message = "k";
            console.log(e.message);
            """);
        Assert.Equal(("", "m\nk\n"), (run.StandardError, run.StandardOutput));
    }

    [Theory]
    [InlineData("try { throw new Error(\"m\"); } catch (e) { const x = e as { readonly message?: string }; console.log(x.message ?? \"none\"); }")]
    [InlineData("try { throw new Failure(\"m\"); } catch (e: any) { const x: { readonly message?: string; readonly name?: string } = e; console.log(x.message, x.name); }")]
    [InlineData("const u: unknown = { code: 1 }; console.log((u as { readonly message?: string; readonly code: number }).message ?? \"none\");")]
    [InlineData("const u: unknown = new Error(\"m\"); const x = u as { message?: string };")]
    [InlineData("const u: unknown = new Failure(\"m\"); const x = u as { message?: string };")]
    [InlineData("const u: unknown = { message: \"m\" }; const x = u as { message?: string };")]
    [InlineData("const u: unknown = new Error(\"m\"); const x = u as { readonly message?: number };")]
    public async Task UncheckedObjectsCannotSupplyMemberTypes(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, Declarations + source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.StartsWith(
            "Accessing an object through `any` or `unknown` is not in Caldril at level 2.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("const o: object = new Map<string, number>(); console.log(\"size\" in o);")]
    [InlineData("const o: object = [1]; console.log(\"length\" in o);")]
    [InlineData("const o: object = new Hidden(); const p: object = new Code(1); class Q { private n = 1; get m(): number { return this.n; } } const q: object = new Q(); console.log(\"n\" in q);")]
    public Task MembershipSeesTheRuntimeObject(string source) => Prints(source, "true");

    [Theory]
    [InlineData("try { throw new Error(\"m\"); } catch (e) { if (typeof e === \"object\" && e !== null && \"message\" in e) console.log(String(e.message)); }", "m")]
    [InlineData("function f(e: unknown): void { if (typeof e !== \"object\" || e === null || !(\"message\" in e)) { console.log(\"no\"); return; } console.log(e.message); } f({ message: 1 }); f({}); f(new Failure(\"q\")); f(new Code(1));", "1\nno\nq\nno")]
    [InlineData("class H extends Error { constructor(readonly code: string) { super(\"h\"); } } for (const e of [new H(\"E1\"), new Error(\"x\"), \"s\", null] as unknown[]) { if (typeof e === \"object\" && e !== null && \"code\" in e && \"message\" in e) console.log(e.code, e.message); else console.log(\"no\"); }", "E1 h\nno\nno\nno")]
    [InlineData("const o: object = new Error(\"e\", { cause: 1 }); if (\"cause\" in o && \"message\" in o && \"name\" in o) console.log(o.cause, o.message, o.name); const p: object = new Error(\"e\"); console.log(\"cause\" in p, \"stack\" in p);", "1 e Error\nfalse true")]
    [InlineData("const o: object = { a: undefined } as { a?: number }; const q: object = {} as { a?: number }; console.log(\"a\" in o, \"a\" in q);", "true false")]
    [InlineData("const list: object[] = []; const empty: object = {}; list.push([1], () => 1, empty, new Silent(1)); for (const o of list) console.log(\"a\" in o);", "false\nfalse\nfalse\nfalse")]
    [InlineData("class A { get g(): number { return 1; } f?: string; static s = 1; } const o: object = new A(); console.log(\"g\" in o, \"f\" in o, \"z\" in o, \"s\" in o); const b: object = new Box<number>(1); if (\"value\" in b) { const { value } = b; console.log(value, b[\"value\"]); }", "true true false false\n1 1")]
    [InlineData("function hasA(x: unknown): x is { readonly a: number } { return typeof x === \"object\" && x !== null && \"a\" in x && typeof x.a === \"number\"; } for (const v of [{ a: 1 }, { a: \"s\" }, { b: 1 }] as unknown[]) if (hasA(v)) console.log(v.a); else console.log(\"not\");", "1\nnot\nnot")]
    [InlineData("const o: object = { b: { c: 1 } }; if (\"b\" in o && typeof o.b === \"object\" && o.b !== null && \"c\" in o.b) console.log(o.b.c); const r: object = o; console.log(r === o);", "1\ntrue")]
    public Task InAsksAnObject(string source, string printed) => Prints(source, printed);

    // Membership is determined by the runtime object, including imported fields.
    [Fact]
    public async Task MembershipSeesAnImportedField()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Fail", [], ("fail.ts", """
            export class Coded extends Error { constructor(readonly code: string) { super("c"); } }
            export function coded(): unknown { return new Coded("E1"); }
            """));
        const string Declared = "import { coded } from \"Fail/fail.ts\"; const e = coded(); ";
        var known = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", Declared + "console.log(e); if (typeof e === \"object\" && e !== null && \"message\" in e) console.log(e.message);")]);
        Assert.Equal("Error: c\nc\n", known.StandardOutput.Replace("\r\n", "\n"));
        var unknown = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", Declared + "if (typeof e === \"object\" && e !== null) console.log(\"code\" in e);")]);
        Assert.Equal((0, "true\n"), (unknown.ExitCode, unknown.StandardOutput));
    }

    // An object another project made has its text here, and one of this project's has it there.
    [Fact]
    public async Task TextCrossesProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Log", [], ("log.ts", """
            export class Reason { constructor(readonly why: string) {} toString(): string { return "because " + this.why; } }
            export function line(...values: unknown[]): string { return values.map(v => `${v}`).join(" "); }
            export function held<T>(value: T): string { const u: unknown = value; return String(u); }
            export function fail(): never { throw new Reason("it did"); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { line, held, fail } from "Log/log.ts";
            class Mine { toString(): string { return "mine"; } }
            class Wrong extends Error { constructor() { super("no"); this.name = "Wrong"; } }
            console.log(line(1, new Mine(), new Wrong(), { toString: () => "lit" }), held(new Mine()), held(2));
            try { fail(); } catch (e) { console.log(e instanceof Error ? e.message : String(e)); }
            """)]);
        Assert.Equal("1 mine Wrong: no lit mine 2\nbecause it did\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
