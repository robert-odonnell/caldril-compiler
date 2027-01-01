using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(15), CMP-HIL-014(9,10)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ConstructorAliasesKeepTheirReceiverAndParameterTypes(int level)
    {
        const string source = """
            export class Base {
                constructor(readonly n: number) {}
                static #id = 3;
                static id(): number { const read = () => this.#id; return read(); }
                static make(n: number): Base { const make = () => new this(n); return make(); }
            }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
        {
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, source + "\n" + body) :
                AtLevel(level, "import { Base } from 'Parts/file'; " + body, false, library);
            var narrow = Compile("""
                class One extends Base { constructor(n: 1) { super(n); } }
                function build(C: typeof Base) { return C.make(4); }
                console.log(build(One).n);
                """);
            Assert.Null(narrow.Image);
            Assert.Contains(narrow.Diagnostics.Items, d => d.Rule == "overloaded-constructor-value");
            var inherited = Compile("""
                class One extends Base { constructor(n: 1) { super(n); } }
                console.log(One.make(4).n);
                """);
            Assert.Null(inherited.Image);
            Assert.Contains(inherited.Diagnostics.Items, d => d.Rule == "inherited-static-constructor");
            var privateRead = Compile("""
                class Child extends Base {}
                const C: typeof Base = Child;
                console.log(C.id());
                """);
            Assert.Null(privateRead.Image);
            Assert.Contains(privateRead.Diagnostics.Items, d => d.Rule == "static-receiver-rebinding");
            var throughSuper = Compile("""
                class One extends Base {
                    constructor(n: 1) { super(n); }
                    static read(): number { return super.id() + super.make(4).n; }
                }
                console.log(One.read());
                """);
            Assert.Null(throughSuper.Image);
            Assert.Contains(throughSuper.Diagnostics.Items, d => d.Rule == "inherited-static-constructor");
            Assert.Contains(throughSuper.Diagnostics.Items, d => d.Rule == "static-receiver-rebinding");
            await CheckLinkedOutput(ImageOf(Compile("""
                class Child extends Base { constructor(n: number) { super(n + 1); } }
                const C: typeof Base = Child;
                const B: typeof Base = Base;
                console.log(C.make(4).n, B.id());
                """)), "5 3\n");
        }
    }

    // spec: CMP-HIL-006(12,13), TS-PATTERN-019(26)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ACallbackMayReceiveItsOwnBorrowedTuple(int level)
    {
        const string fold = """
            export function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A {
                let value = initial;
                for (const item of items) value = step(value, item);
                return value;
            }
            """;
        var library = LibraryOf(AtLevel(level, fold, true));
        foreach (var local in new[] { true, false })
        {
            const string pairs = "const xs: [number, number][] = [[1, 2], [3, 4]];";
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, fold + "\n" + pairs + body) :
                AtLevel(level, "import { fold } from 'Parts/file'; " + pairs + body, false, library);
            var bad = Compile("""
                const result = fold(xs, [0], (a, x) => { a.push(5); return x; });
                console.log(result.length, xs.at(0)?.length);
                """);
            Assert.Null(bad.Image);
            Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("original type", StringComparison.Ordinal));
            await CheckLinkedOutput(ImageOf(Compile("""
                const result = fold(xs, [0], (a, x) => { a.push(5); return [...x]; });
                console.log(result.length, xs.at(0)?.length);
                """)), "2 2\n");
        }
    }

    // spec: CMP-HIL-006(9), CMP-HIL-014(10)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void OverloadsMustAcceptEveryDeclaredArgument(int level)
    {
        const string bad = """
            export class C {
                constructor(a: number | string);
                constructor(a: string, b: string);
                constructor(a: string, b?: string) {}
                m(a: string): string;
                m(a: "x"): string { return a; }
            }
            """;
        foreach (var publish in new[] { true, false })
        {
            var result = AtLevel(level, bad, publish);
            Assert.False(result.Succeeded);
            Assert.Equal(2, result.Diagnostics.Items.Count(d => d.Rule == "overload-implementation"));
        }
    }

    // spec: CMP-HIL-012(6), CMP-HIL-014(10)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ACallbackCannotHideAnArgumentItsBodyReads(int level)
    {
        const string source = """
            export function show(x: number): string;
            export function show(x: number, sep: string): string;
            export function show(x: number, sep?: string): string { return x + (sep ?? "!"); }
            export class C {
                static show(x: number): string;
                static show(x: number, sep: string): string;
                static show(x: number, sep?: string): string { return x + (sep ?? "!"); }
            }
            export function offset(x: number): number;
            export function offset(x: number, i: number): number;
            export function offset(x: number, i?: number): number { return x + (i ?? 0); }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        foreach (var local in new[] { true, false })
        {
            TypeScriptCompilation Compile(string body) => local ? AtLevel(level, source + "\n" + body) :
                AtLevel(level, "import { show, C, offset } from 'Parts/file'; " + body, false, library);
            foreach (var callback in new[] { "show", "held", "C.show" })
            {
                var bad = Compile($"const held = show; console.log([2, 4].map({callback}).join());");
                Assert.Null(bad.Image);
                Assert.Contains(bad.Diagnostics.Items, d => d.Rule == "overload-implementation");
            }
            var erased = Compile("const held: (n: number) => string = show; console.log([2, 4].map(held).join());");
            Assert.Null(erased.Image);
            Assert.Contains(erased.Diagnostics.Items, d => d.Rule == "erased-callback");
            await CheckLinkedOutput(ImageOf(Compile("""
                console.log([2, 4].map(x => show(x)).join(), [2, 4].map(offset).join());
                """)), "2!,4! 2,5\n");
        }
    }

    // spec: TS-RECORD-001
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task OpenDictionaryKeysMustFitTheirPossibleDestinations(int level)
    {
        const string source = """
            interface Sized { readonly [key: string]: number | string; size: number }
            const d: Record<string, string> = { a: "x" };
            """;
        foreach (var body in new[]
        {
            "const r: Record<string, number> = { ...d, b: 1 };",
            "const make = (key: string): Sized => ({ size: 1, [key]: 'x' });",
            "const make = (values: Record<string, string>): Sized => ({ size: 1, ...values });",
        })
        {
            var bad = AtLevel(level, source + "\n" + body);
            Assert.Null(bad.Image);
            Assert.Contains(bad.Diagnostics.Items, d => d.Rule == "dictionary-literal");
        }
        await CheckLinkedOutput(ImageOf(AtLevel(level, source + """

            const make = (key: string): Sized => ({ [key]: "x", size: 1 });
            const r: Record<string, string> = { ...d, b: "y" };
            console.log(make("size").size, r.a ?? "-", r.b ?? "-");
            """)), "1 x y\n");
    }
}
