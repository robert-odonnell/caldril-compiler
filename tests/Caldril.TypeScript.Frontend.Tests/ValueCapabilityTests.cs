using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ValueCapabilityTests
{
    [Fact]
    public async Task ProfileCollectsValueRefusalsBeforeAnyLowering()
    {
        const string source = """
            type C = { y: number, a: number };
            type D = { y: string, b: number };
            function write(w: C | D, v: number | string) { w.y = v; }
            type A = { x: number, a: number };
            type B = { x: string, b: number };
            function set(u: A | B, v: number | string) { u.x = v; }
            """;
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        At("w.y", DiagnosticRefusal.OutOfProfile, "unnarrowed union");
        At("u.x", DiagnosticRefusal.OutOfProfile, "unnarrowed union");
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));

        void At(string snippet, DiagnosticRefusal refusal, string message) =>
            Assert.Contains(result.Diagnostics.Items, d => d.Refusal == refusal &&
                source.Substring(d.Span.Start, d.Span.Length) == snippet && d.Message.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImplicitNumericConversionOfAnArrayIsRefused()
    {
        const string source = "const text = '3'; const converted = +[text];";
        var error = Assert.Single((await InspectAsync(source)).Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith("Implicitly converting an object to text or a number is not in Caldril at level 4.", error.Message);
        Assert.Equal("+[text]", source[error.Span.Start..error.Span.End]);
    }

    [Fact]
    public async Task AnUnpairedSurrogateKeepsItsCodeUnit()
    {
        var run = await Toolchain.CompileAndRunAsync("const half = '\\uD800'; console.log(half.charCodeAt(0));");
        Assert.Equal((0, "55296\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnAnnotatedUnknownReturnPreservesAGenericValue()
    {
        const string source = """
            class Box<T> { constructor(readonly value: T) {} }
            function read(x: unknown): unknown {
                return x instanceof Box ? x.value : undefined;
            }
            """;
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source + "console.log(read(new Box(42)), read(0));");
        Assert.Equal((0, "42 undefined\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("let x; class C { static { x = 1; } }")]
    public async Task ALetWithoutATypeMayBeWrittenFromAStaticBlock(string source) =>
        Assert.DoesNotContain((await InspectAsync(source)).Diagnostics.Items, d => d.Refusal is DiagnosticRefusal.NotBuiltYet or DiagnosticRefusal.OutOfProfile);

    [Fact]
    public async Task ThrowsUseTheNarrowedClassType()
    {
        const string source = "class S {} function f(s: S | null): void { throw s; }";
        var result = await InspectAsync(source);
        Assert.Empty(result.Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source + "try { f(null); } catch (e) { console.log(e === null); }");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
        var guarded = await InspectAsync("class S {} function f(s: S | null): void { if (s !== null) throw s; }");
        Assert.False(guarded.Diagnostics.HasErrors, TypeScriptProjects.Describe(guarded));
    }

    [Fact]
    public async Task AClosureWithNoAssignmentReportsTheUnassignedRead()
    {
        const string source = "let x: number; function f() { return x; }";
        var diagnostic = Assert.Single((await InspectAsync(source)).Diagnostics.Items, static d => d.ExternalCode == "TS2454");
        Assert.Equal(source.LastIndexOf('x'), diagnostic.Span.Start);
    }

    [Theory]
    [InlineData("const n = 1 + 1; switch (n) { case 1: let x = 1; break; case 2: x = 5; }", "Using 'x' from another switch clause is not in Caldril at level 4.")]
    public async Task ProfileChecksStorageAndStatements(string source, string message)
    {
        var result = await InspectAsync(source);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidArrayAnnotationFailsTypeChecking()
    {
        var result = await InspectAsync("const [n]: number[] = 'abc';");
        Assert.Equal("TS2322", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task GenericTupleRestHasArrayStorage()
    {
        const string source = "function size<T extends number[]>(t: [string, ...T]) { const [, ...rest] = t; return rest.length; }";
        Assert.Empty((await InspectAsync(source)).Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source + "console.log(size<number[]>(['a', 1, 2]));");
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-006(13)
    [Theory]
    [InlineData("function f(t: [string, ...number[]]) { t.reverse(); }", "Array.reverse on a tuple with incompatible position types")]
    [InlineData("function f(t: [string, ...number[]]) { t.push('bad'); }", "Array.push on a tuple with incompatible position types")]
    [InlineData("function f(t: [number?]) { t.push(2); }")]
    [InlineData("function f(t: [number, string]) { t.reverse(); }", "Array.reverse on a tuple with incompatible position types")]
    [InlineData("function f(t: [number, string]) { t.pop(); }")]
    [InlineData("function f(t: [number, number]) { t.push(3); }")]
    [InlineData("function f(t: [number, number]) { t.pop(); }")]
    [InlineData("function f(t: [number, number]) { t.shift(); }")]
    [InlineData("function f(t: [number, number]) { t.unshift(0); }")]
    [InlineData("function f(t: [number, number]) { t.splice(0, 1); }")]
    [InlineData("function f(t: [string,...number[]], more:string[]) { t.push(...more); }", "Array.push on a tuple with incompatible position types")]
    public async Task InspectionRejectsUnsafeTupleOperations(string source, string message = "Changing the length of a tuple")
    {
        var result = await InspectAsync(source);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith(message + " is not in Caldril at level 4.", error.Message);
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData("function isNumber(x: string | number): x is number { return true; } const xs: string[] = ['x']; xs.filter(x => isNumber(x));", "Relying on a user-defined type predicate")]
    [InlineData("const xs: unknown[] = [1, 2]; xs.filter((x): x is 1 => true);", "Narrowing filtered elements without testing them")]
    public async Task InspectionReportsImpossibleAndUnverifiableFilters(string source, string message)
    {
        var error = Assert.Single((await InspectAsync(source)).Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith(message + " is not in Caldril at level 4.", error.Message);
    }

    [Fact]
    public async Task GenericEqualityAndSafeRestTupleAppendsStillWork()
    {
        var result = await InspectAsync("""
            function same<T>(x: T, y: T) { return x === y; }
            function present<T>(x: T) { return x !== undefined; }
            function one<T extends number>(x: T) { return x === 1; }
            function append(t: [string, ...number[]]) { t.push(2); }
            """);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task InspectionChecksImplicitClosureStoresAtEachSite()
    {
        const string source = """
            type Test = (n: number) => boolean;
            const test = (v: number | string): boolean => typeof v === 'number';
            const tests: Test[] = [];
            tests.unshift(test);
            const predicates = new Map<string, Test>([['n', test]]);
            const src = { test };
            const copy: { test: Test | string } = { ...src };
            function choose(other?: Test): Test { return other ?? test; }
            """;
        var result = await InspectAsync(source);
        Assert.Empty(result.Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source + "console.log(tests.includes(test), predicates.get('n') === test, copy.test === test, choose() === test);");
        Assert.Equal((0, "true true true true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task StoringTheSameClosureIsValid()
    {
        var result = await InspectAsync("""
            type Test = (n: number) => boolean;
            const test: Test = n => n === 0;
            const tests: Test[] = [];
            tests.unshift(test);
            const predicates = new Map<string, Test>([['n', test]]);
            const src = { test };
            const copy: { test: Test | string } = { ...src };
            function choose(other?: Test): Test { return other ?? test; }
            """);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task AnIntermediateViewCannotHideAnIncompatibleOptionalField()
    {
        var result = await InspectAsync("""
            interface Wide { a: number; c: number }
            interface Mid { c: number }
            interface Narrow { c: number; readonly a?: string }
            function narrow(m: Mid): Narrow { return m; }
            const w: Wide = { a: 1, c: 2 };
            const m: Mid = w;
            narrow(m);
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("The source type is 'Mid' and the destination is 'Narrow' at 'a'.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InspectionChecksAwaitUsingInBothModules()
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new TypeScriptProject("Values", [
            new("lib.ts", "await using a = null; export const n = 1;"),
            new("input.ts", "import { n } from './lib.ts'; const copy = n; await using b = null;")
        ], "input.ts", []), metadataOnly: true);
        Assert.Null(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal(2, result.Sources.Length);
    }

    [Fact]
    public async Task CompleteSurrogatePairsAndShadowedCaseLocalsAreValid()
    {
        var result = await InspectAsync("""
            const s = "\uD83D\uDE00";
            function show(n: number): string {
                switch (n) {
                    case 0: const text = s; return text;
                    default: { const text = "other"; return text; }
                }
            }
            """);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task AModuleFieldCanBeAbsentAndAnOptionalCallCanDiscardItsResult()
    {
        var result = await InspectAsync("""
            let next: (() => void) | undefined;
            function run() { next?.(); }
            """);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    private static async Task<TypeScriptCompilation> InspectAsync(string source) => await Toolchain.CompileWithRuntimeAsync(
        new TypeScriptProject("Values", [new("input.ts", source)], "input.ts", []), metadataOnly: true);
}
