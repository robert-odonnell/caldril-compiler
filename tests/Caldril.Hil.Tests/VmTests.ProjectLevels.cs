using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-001(1,6). Compiling an object, inspecting it, and
    // compiling its source in a program must all use the same language gate.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProjectLevelChecksEverySourceBeforePublication(int level)
    {
        foreach (var library in new[] { true, false })
        foreach (var inspection in new[] { true, false })
        {
            var source = new TypeScriptProject("Checked",
                [new("main.ts", "// @ts-expect-error\nexport const x: number = 'wrong';")],
                library ? null : "main.ts", []) { RuntimeLibrary = Runtime };
            var result = Compile(source);
            Assert.Null(result.Image);
            Assert.Null(result.Library);
            Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2322" && d.Span.Source.Value == 1);

            var phased = Compile(source with
            {
                Files = [new("main.ts", "import defer * as part from './part.ts';"), new("part.ts", "export const x = 1;")],
            });
            Assert.Null(phased.Image);
            Assert.Null(phased.Library);
            Assert.Contains(phased.Diagnostics.Items, d => d.Rule == "import-phases" && d.Span.Source.Value == 1);

            TypeScriptCompilation Compile(TypeScriptProject input) =>
                TypeScriptCompiler.CompileHil(input, level, HilTests.Library.Value, TestContext.Current.CancellationToken, inspection);
        }
    }

    // spec: CMP-HIL-005(6), INTRINSIC-013(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TypedArrayWritesKeepTheLevelOfTheDefiningLibrary(int level)
    {
        const string source = """
            export function put(index: number) {
                const a = new Uint8Array(1);
                a[index] = 7;
                return a.join();
            }
            """;
        var library = LibraryOf(AtLevel(level, source, true));
        var app = ImageOf(AtLevel(4, """
            import { put } from "Parts/file";
            console.log(put(-1), put(0), put(1));
            """, false, library));
        await CheckLinkedOutput(app, "0 7 0\n");

        var strict = AtLevel(4, source, true);
        Assert.Null(strict.Library);
        Assert.Contains(strict.Diagnostics.Items, d => d.Message.Contains("typed-array write", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-001(1,6), CMP-HIL-006(1,3)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProjectAndInspectionApplyTheSelectedBans(int level)
    {
        foreach (var (text, from, reason) in new[]
        {
            ("export var value = 1;", 3, "var declaration"),
            ("class C { constructor(readonly a: number) {} } export const v: { readonly a: number; readonly b?: number } = new C(1);", 4, "undeclared optional member"),
            ("export function require(x: string | null) { return x!.length; }", 4, "non-null assertion"),
            ("export function head(xs: number[]) { return xs[0] + 1; }", 4, "indexed read"),
        })
        foreach (var library in new[] { true, false })
        foreach (var inspection in new[] { true, false })
        {
            var source = new TypeScriptProject("Test", [new("file.ts", text)],
                library ? null : "file.ts", []) { RuntimeLibrary = Runtime };
            var result = TypeScriptCompiler.CompileHil(source, level, HilTests.Library.Value, TestContext.Current.CancellationToken, inspection);
            if (level < from)
            {
                Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
                if (!inspection && library) Assert.NotNull(result.Library);
                if (!inspection && !library) Assert.NotNull(result.Image);
                continue;
            }
            Assert.Null(result.Image);
            Assert.Null(result.Library);
            Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal) &&
                d.Message.Contains($"not in Caldril at level {level}", StringComparison.Ordinal));
        }
    }

    // spec: CMP-HIL-005(2,6). Shadowing the array or the index invalidates
    // the proof. At lower levels the read still needs its range check.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AnOuterBoundsTestCannotJustifyAnInnerRead(int level)
    {
        foreach (var body in new[] { "const a = new Uint8Array(0);", "const i = 2;" })
        {
            var source = $$"""
                function look(a: Uint8Array, i: number) {
                    if (i >= 0 && i < a.length) {
                        {{body}}
                        console.log(a[i]);
                    }
                }
                look(new Uint8Array([3]), 0);
                """;
            var result = AtLevel(level, source);
            if (level == 4)
            {
                Assert.Null(result.Image);
                Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("indexed read", StringComparison.Ordinal));
            }
            else await CheckLinkedOutput(ImageOf(result), "", expectedTrap: "InvalidArray");
        }
        await CheckLinkedOutput(ImageOf(AtLevel(level, """
            function look(a: Uint8Array) {
                if (a.length > 0) { a[0] = 7; console.log(a[0]); }
            }
            look(new Uint8Array(1));
            """)), "7\n");
    }

    // spec: CMP-HIL-014(1), CMP-HIL-006(1). A class name alone cannot
    // give a project declaration the privileges of a built-in function.
    [Fact]
    public async Task DetachedMethodsUseThePublishedReceiver()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Math {
                static n = 3;
                static pure(x: number): number { return x * 2; }
                static read(): number { return this.n; }
                static defaulted(x = this.n): number { return x; }
                static nested(): () => number { return () => this.n; }
                member(): number { return this.value; }
                value = 7;
            }
            """, true));
        const string import = "import { Math as M } from 'Parts/file'; ";
        foreach (var value in new[] { "M.read", "M.nested", "M.defaulted", "new M().member" })
        {
            var result = AtLevel(4, import + $"const method = {value}; console.log(method());", false, parts);
            Assert.Null(result.Image);
            Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("off its receiver", StringComparison.Ordinal));
        }
        var app = ImageOf(AtLevel(4, import + """
            const twice = M.pure;
            console.log(twice(3), M.read(), M.nested()(), M.defaulted(), new M().member());
            """, false, parts));
        await CheckLinkedOutput(app, "6 3 3 3 7\n");
    }

    // spec: CMP-HIL-006(14), CMP-HIL-009(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AGenericBoundRetainsTheDefiningClass(int level)
    {
        const string code = """
            export class Tag { n = 4; }
            export function read<T extends Tag>(t: T): number { return t.n; }
            """;
        var library = LibraryOf(AtLevel(level, code, true));
        foreach (var imported in new[] { false, true })
        {
            TypeScriptCompilation Compile(string use) => imported
                ? AtLevel(level, "import { read, Tag } from 'Parts/file'; " + use, false, library)
                : AtLevel(level, code + "\n" + use);

            foreach (var bad in new[] { "read(new Other())", "read<Other>(new Other())", "read({ n: 2 })" })
            {
                var result = Compile("class Other { n = 1; } console.log(" + bad + ");");
                Assert.Null(result.Image);
                Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("as a class instance", StringComparison.Ordinal));
            }
            await CheckLinkedOutput(ImageOf(Compile("class Sub extends Tag {} console.log(read(new Sub()));")), "4\n");
        }
    }

    // spec: CMP-HIL-004(5), CMP-HIL-006(12,15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task StructuralLengthReadsDoNotAuthorizeStores(int level)
    {
        const string code = """
            export function clear<T extends { length: number }>(x: T) { x.length = 0; }
            export function via<T extends { length: number }>(x: T) { clear(x); }
            export function measure<T extends { length: number }>(x: T) { return x.length; }
            """;
        var library = LibraryOf(AtLevel(level, code, true));
        foreach (var imported in new[] { false, true })
        {
            TypeScriptCompilation Compile(string use) => imported
                ? AtLevel(level, "import { clear, via, measure } from 'Parts/file'; " + use, false, library)
                : AtLevel(level, code + "\n" + use);
            foreach (var use in new[] { "clear([1]);", "via([1]);", "clear('hello');" })
            {
                var result = Compile(use);
                Assert.Null(result.Image);
                if (use == "clear('hello');")
                    Assert.Contains(result.Diagnostics.Items, d => d.Rule == "readonly-to-writable");
                else
                    Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("through a structural parameter", StringComparison.Ordinal));
            }
            await CheckLinkedOutput(ImageOf(Compile("""
                const box = { length: 7 };
                via(box);
                console.log(measure([1, 2]), measure("abc"), box.length);
                """)), "2 3 0\n");
        }
    }

    // spec: CMP-HIL-006(12,15). Removing readonly in a mapped type
    // does not permit a store outside the actual member's value type.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task MappedWritesUseTheActualMemberType(int level)
    {
        const string code = """
            type W<T> = { -readonly [K in keyof T]: T[K] };
            export function set<T extends { readonly a: number | string }>(p: W<T>) { p.a = "x"; }
            export function forward<T extends { readonly a: number | string }>(q: W<T>) { set(q); }
            """;
        var library = LibraryOf(AtLevel(level, code, true));
        foreach (var imported in new[] { false, true })
        {
            TypeScriptCompilation Compile(string use) => imported
                ? AtLevel(level, "import { set, forward } from 'Parts/file'; " + use, false, library)
                : AtLevel(level, code + "\n" + use);
            foreach (var call in new[] { "set(a);", "forward(a);" })
            {
                var result = Compile("const a = { a: 1 }; " + call);
                Assert.Null(result.Image);
                Assert.Contains(result.Diagnostics.Items, d => d.Rule == "writable-field-views");
            }
            await CheckLinkedOutput(ImageOf(Compile("""
                const a = { a: "old" };
                forward(a);
                console.log(a.a);
                """)), "x\n");
        }
    }

    // spec: CMP-HIL-004(1). The fallback removes only the absent arms
    // of the selected value. A remaining text arm cannot be a number.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task NullishFallbackRetainsThePresentGenericAlternatives(int level)
    {
        const string code = """
            export function plus<T extends number | undefined | null>(x: T) { return (x ?? 0) + 1; }
            type Counts<E> = { [K in keyof E]?: number };
            export function read<E, K extends keyof E>(m: Counts<E>, k: K) { return (m[k] ?? 0) + 1; }
            """;
        const string use = """
            const counts: { a?: number; b?: number } = { a: 6 };
            console.log(plus(null), plus(undefined), plus(4), read(counts, "a"), read(counts, "b"));
            """;
        var library = LibraryOf(AtLevel(level, code, true));
        await CheckLinkedOutput(ImageOf(AtLevel(level, code + "\n" + use)), "1 1 5 7 1\n");
        await CheckLinkedOutput(ImageOf(AtLevel(level, "import { plus, read } from 'Parts/file'; " + use, false, library)), "1 1 5 7 1\n");
        var bad = AtLevel(level, """
            function less<T extends string | number | undefined>(x: T) { return (x ?? 0) < 2; }
            console.log(less("0"));
            """);
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.ExternalCode == "TS2365");
    }
}
