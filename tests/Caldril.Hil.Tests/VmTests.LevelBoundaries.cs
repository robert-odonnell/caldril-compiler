using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private static TypeScriptCompilation AtLevel(int level, string source, bool library = false, params TypeScriptLibrary[] references) =>
        TypeScriptCompiler.CompileHil(new TypeScriptProject(library ? "Parts" : "App", [new("file.ts", source)],
            library ? null : "file.ts", [.. references]) { RuntimeLibrary = Runtime }, level, HilTests.Library.Value, TestContext.Current.CancellationToken);

    // spec: VM-ISO-009, TS-ISOLATE-004(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ChildReadsItsLibraryAndCapturesTheLocal(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            let n = 0;
            export function child() {
                const local = ++n;
                return runIsolated(() => String(n) + "," + String(local));
            }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import { child } from "Parts/file";
            console.log(child(), child());
            """, false, parts));
        await CheckLinkedOutput(app, "0,1 0,2\n", spawn: true);
        var deferred = AtLevel(level, """
            let n = 0;
            console.log(n);
            export function child() { return runIsolated(() => String(n)); }
            """, true);
        Assert.Null(deferred.Image);
        Assert.Contains(deferred.Diagnostics.Items, d => d.Message.Contains("in the child", StringComparison.Ordinal));
    }

    // spec: CMP-TOKEN-002(2), CMP-TOKEN-003(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task LocalProvisionIsOnlyAName(int level)
    {
        const string token = """
            export interface Factory { get(): number }
            export const Key: Provision<Factory> = Symbol("key");
            """;
        foreach (var use in new[] { "console.log(Key);", "const p=Key;", "console.log(Key===Key);",
            "const p=Key; providers(p);", "function f(){return {Key};}" })
        {
            var bad = AtLevel(level, token + "\n" + use);
            Assert.Null(bad.Image);
            Assert.Contains(bad.Diagnostics.Items, d => d.Rule == "provision-token-use");
        }
        ImageOf(AtLevel(level, token + "\nconst other=Symbol('o'); console.log(other,providers(Key).count());"));
        var parts = LibraryOf(AtLevel(level, token + "\nexport class Item implements Factory { get(){return 42;} } provide(Key, Item);", true));
        var app = ImageOf(AtLevel(level, "import {Key as K} from 'Parts/file'; console.log(providers(K).count());", false, parts));
        await CheckLinkedOutput(app, "1\n");
    }

    // spec: CMP-HIL-004(4), TS-ASSIGN-006(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PublishedSignatureNeedsItsOwnProof(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export function bad(x: number): number;
            export function bad(x: string): string;
            export function bad(x: string | number): string | number { return "x"; }
            export function single(x: number): number;
            export function single(x: number): string | number { return "x"; }
            export function lie(x: unknown): x is string { return true; }
            export function good(x: number): number;
            export function good(x: string): number;
            export function good(x: string | number): number { return 2; }
            export function text(x: unknown): x is string { return typeof x === "string"; }
            """, true));
        foreach (var (use, trap) in new[] { ("console.log(f(3)+1);", "TypeMismatch"),
            ("console.log(single(3)+1);", "TypeMismatch"),
            ("const x:unknown=3; if(test(x)) console.log(x.length);", "PredicateHolds") })
        {
            var app = AtLevel(level, "import {bad as f, single, lie as test} from 'Parts/file'; " + use, false, parts);
            if (level == 4)
            {
                Assert.Null(app.Image);
                Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("Relying on", StringComparison.Ordinal));
            }
            else await CheckLinkedOutput(ImageOf(app), "", expectedTrap: trap);
        }
        var valid = ImageOf(AtLevel(level, """
            import {bad, good, lie, text, single} from "Parts/file";
            bad(3);
            console.log(bad(3), typeof bad(3));
            const x: unknown = "a";
            if (text(x)) console.log(good(2) + x.length, lie(3));
            const whole: unknown = single(1);
            console.log(whole);
            """, false, parts));
        await CheckLinkedOutput(valid, "x string\n3 true\nx\n");
    }

    // spec: CMP-HIL-004(4). Type parameters are scoped to a signature.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task GenericOverloadChecksBindersAtPublication(int level)
    {
        const string functions = """
            export function pick<A>(x:A):A;
            export function pick<B>(x:B,y:B):B;
            export function pick<T>(x:T,y?:T):T { return y === undefined ? x : y; }
            """;
        const string use = "console.log(pick<number>(1), pick<string>('a','b'));";
        await CheckLinkedOutput(ImageOf(AtLevel(level, functions + "\n" + use)), "1 b\n");
        var library = LibraryOf(AtLevel(level, functions, true));
        await CheckLinkedOutput(ImageOf(AtLevel(level, "import {pick} from 'Parts/file'; " + use, false, library)), "1 b\n");
    }

    // spec: CMP-HIL-014(10)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AConstructorValueNeedsAnOverloadForEveryArgument(int level)
    {
        const string source = """
            export class D {
                readonly n: number;
                constructor();
                constructor(n: number);
                constructor(n?: number, m?: number) { this.n = (n ?? 0) + (m ?? 0); }
            }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
        {
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, source + "\n" + body) :
                AtLevel(level, "import { D } from 'Parts/file'; " + body, false, library);
            foreach (var signature in new[] { "n: number, m: number", "n: number, m: string" })
            {
                var bad = Compile($"const ctor: new ({signature}) => D = D;");
                Assert.Null(bad.Image);
                Assert.Contains(bad.Diagnostics.Items, d => d.Rule == "overloaded-constructor-value");
            }
            await CheckLinkedOutput(ImageOf(Compile("""
                const ctor: new (n: number) => {readonly n: number} = D;
                console.log(new ctor(3).n, ctor === D);
                """)), "3 true\n");
        }
    }

    // spec: CMP-HIL-014(9)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task InheritedFactorySpreadsTheActualTuple(int level)
    {
        const string source = """
            export class Base {
                constructor(readonly n: number) {}
                static make(...args: [number]): Base { return new this(...args); }
            }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
        {
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, source + "\n" + body) :
                AtLevel(level, "import { Base } from 'Parts/file'; " + body, false, library);
            var bad = Compile("""
                class Bad extends Base { constructor(text: string) { super(text.length); } }
                console.log(Bad.make(3).n);
                """);
            Assert.Null(bad.Image);
            Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("incompatible constructor", StringComparison.Ordinal));
            await CheckLinkedOutput(ImageOf(Compile("""
                class Good extends Base { constructor(n: number) { super(n + 2); } }
                const made = Good.make(3); console.log(made.n, made instanceof Good);
                """)), "5 true\n");
        }
    }

    // spec: CMP-HIL-004(4). A caller checks the instantiated type
    // whenever the implementation gives a wider answer.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AGenericOverloadChecksTheSelectedResult(int level)
    {
        const string source = """
            export function choose<A, B>(a: A, b: B): A;
            export function choose<A, B>(a: B, b: A): A { return b; }
            export function first(x: string): string;
            export function first<T>(x: T, y: T): T;
            export function first(...xs: unknown[]): unknown { return xs[0]; }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
        {
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, source + "\n" + body) :
                AtLevel(level, "import { choose, first } from 'Parts/file'; " + body, false, library);
            var bad = Compile("console.log(choose(1, 'abc') + 1);");
            var valid = Compile("console.log(first(1, 2) + 1);");
            if (level == 4)
            {
                foreach (var result in new[] { bad, valid })
                {
                    Assert.Null(result.Image);
                    Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("overload", StringComparison.Ordinal));
                }
            }
            else
            {
                await CheckLinkedOutput(ImageOf(bad), "", expectedTrap: "TypeMismatch");
                await CheckLinkedOutput(ImageOf(valid), "2\n");
            }
        }
    }

    // spec: CMP-HIL-004(4). Preserving the storage type alone does not
    // validate a narrower literal result after a function conversion.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AFunctionTypeCanHideAnOverload(int level)
    {
        const string source = """
            export function bad(n: number): "x";
            export function bad(n: string): string;
            export function bad(n: string | number): string { return "wrong"; }
            export function ask(f: (n: number) => "x"): number { return f(1).length; }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
            foreach (var body in new[]
            {
                "const f:(a:number)=>'x'=bad; console.log(f(1).length);",
                "const p:{f:(a:number)=>'x'}={f:bad}; console.log(p.f(1).length);",
                "console.log(ask(bad));",
            })
            {
                var result = local ? AtLevel(level, source + "\n" + body) :
                    AtLevel(level, "import { bad, ask } from 'Parts/file'; " + body, false, library);
                if (level == 4)
                {
                    Assert.Null(result.Image);
                    Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("overload", StringComparison.Ordinal));
                }
                else await CheckLinkedOutput(ImageOf(result), "", expectedTrap: "TypeMismatch");
            }
    }

    // spec: TS-FUNCTION-006(14). Await reads the promised type even
    // when the result is passed to a function accepting every argument.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AwaitChecksAPublishedOverload(int level)
    {
        var library = LibraryOf(AtLevel(level, """
            export async function pick(a: number): Promise<"y">;
            export async function pick(a: number): Promise<string> { return "z"; }
            """, true));
        var client = AtLevel(level, "import {pick} from 'Parts/file'; console.log(await pick(1));", false, library);
        if (level == 4)
        {
            Assert.Null(client.Image);
            Assert.Contains(client.Diagnostics.Items, d => d.Message.Contains("overload", StringComparison.Ordinal));
        }
        else await CheckLinkedOutput(ImageOf(client), "", expectedTrap: "TypeMismatch");
    }

    // spec: CMP-HIL-015(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task EnumObjectPublishesItsKeys(int level)
    {
        var parts = LibraryOf(AtLevel(level, "export enum Size { A=10, B=2, C=2, D=-3, T='s' }", true));
        var app = ImageOf(AtLevel(level, """
            import {Size as S} from "Parts/file";
            const e = S;
            console.log(e === S, Object.keys(e).join());
            """, false, parts));
        await CheckLinkedOutput(app, "true 2,10,A,B,C,D,-3,T\n");
        const string declaration = "export enum Size { Small=3, Large=4 }";
        var current = LibraryOf(TypeScriptCompiler.CompileProject(new TypeScriptProject("Parts",
            [new("file.ts", declaration)], null, []) { RuntimeLibrary = Runtime }));
        Assert.Equal("Parts", LibraryOf(AtLevel(level, declaration, true)).Name);
        const string script = "import {Size} from 'Parts/file'; console.log(Object.keys(Size).join());";
        await CheckLinkedOutput(ImageOf(AtLevel(level, script, false, current)), "3,4,Small,Large\n");

        Assert.Empty(app.Image.References);
    }

    // spec: CMP-HIL-004(5), TS-PATTERN-019(33,42)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task OnlyTheDefinitionCanProveAnArrayConstraintReadOnly(int level)
    {
        const string source = """
            export function keep<A extends unknown[]>(f: (...args: A) => number): (...args: A) => number {
                return (...args) => f(...args);
            }
            export function mutate<A extends unknown[]>(xs: A): void { xs.push("wrong"); }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        var program = AtLevel(level, """
            import { keep } from "Parts/file";
            const f = keep((x: number, y: number) => x + y);
            console.log(f(1, 2));
            """, false, library);
        await CheckLinkedOutput(ImageOf(program), "3\n");
        var unsafeCall = AtLevel(level, """
            import { mutate } from "Parts/file";
            const a: [number] = [1]; mutate(a);
            """, false, library);
        Assert.Null(unsafeCall.Image);
        Assert.Contains(unsafeCall.Diagnostics.Items, d => d.Message.Contains("writable array constraint", StringComparison.Ordinal));
        foreach (var declaration in new[]
        {
            "export function mutate<A extends unknown[]>(a:A) { a.push('bad'); }",
            "export class Store<A extends unknown[]> { mutate(a:A) { a.push('bad'); } }",
            "export const mutate = <A extends unknown[]>(a:A) => a.push('bad');",
        })
        {
            var spoof = AtLevel(level, "/** @keepsArray A */\n" + declaration, true);
            Assert.Null(spoof.Library);
            Assert.Contains(spoof.Diagnostics.Items, d => d.Rule == "compiler-written-tag");
        }
    }

    // spec: CMP-HIL-009(3), TS-LINK-007(3)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ImportedArrayWritesNeedCompatibleSlots(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export function write(a:(number|string)[]){a.push('bad');}
            export function forward(a:(number|string)[]){write(a);}
            export const put=(a:(number|string)[])=>{a.push('bad');};
            export class Writer { put(a:(number|string)[]){a.fill('bad');} }
            export function safe(a:(number|string)[]){a.push(2);}
            """, true));
        const string import = "import {write,forward,put,Writer,safe} from 'Parts/file'; ";
        foreach (var use in new[] { "write(a);", "const f=write; f(a);", "forward(a);", "put(a);", "new Writer().put(a);" })
        {
            var refused = AtLevel(level, import + "const a=[1]; " + use, false, parts);
            Assert.Null(refused.Image);
            Assert.Contains(refused.Diagnostics.Items, d => d.Span.Length > 0 && d.Message.Contains("number[]", StringComparison.Ordinal));
        }
        if (level < 4)
            await CheckLinkedOutput(ImageOf(AtLevel(level, import + "const a=[1]; safe(a); console.log(a.join());", false, parts)), "1,2\n");
        var valid = ImageOf(AtLevel(level, import + "const a:(number|string)[]=[1]; write(a); console.log(a.join());", false, parts));
        await CheckLinkedOutput(valid, "1,bad\n");
    }
}
