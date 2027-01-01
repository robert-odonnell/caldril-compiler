using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The grammar gaps of 14 item 34 as the owner narrowed it (engineering/typescript-evolution/
// phase-3/25-grammar-gaps.html): arrow functions as a conditional's branches, identifiers beyond
// the Basic Multilingual Plane, whitespace and reserved bindings.
public sealed class GrammarGapsTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    private static async Task<IReadOnlyList<Diagnostic>> ErrorsAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded, "the program compiled");
        return [.. compilation.Diagnostics.Items.Where(static d => d.Severity == DiagnosticSeverity.Error)];
    }

    // ---- comparisons that look like type arguments ---------------------------------------------

    // The `>` that ends type arguments ends a token: TypeScript reads `a < b, c >= d` as two comparisons.
    [Fact]
    public async Task ALessThanBeforeAGreaterOrEqualIsNoTypeArgument()
    {
        var output = await RunAsync("""
            const a = 1n, b = 2n, c = 3n, d = 3n;
            console.log(a < b, c >= d);
            console.log([1 < 2, 2 >= 2].length);
            const same = <T>(value: T): T => value;
            console.log(same<number>(1) >= 1, same<string>("s"));
            """);
        Assert.Equal(Lines("true true", "2", "true s"), output);
    }

    // ---- arrow functions as a conditional's branches -------------------------------------------

    // `x ? y => ({ y: y }) : z => ...`: the true branch's body is `({ y: y })`, which a `:`
    // ends, not an arrow function `({ y: y }): z => ...` with a return type.
    [Fact]
    public async Task AnArrowFunctionIsATrueBranchWhoseBodyAColonEnds()
    {
        var output = await RunAsync("""
            type Boxed = { v: number };
            function choose(flag: boolean): (v: number) => Boxed {
              return flag ? v => ({ v: v }) : w => ({ v: w * 2 });
            }
            console.log(choose(true)(3).v);
            console.log(choose(false)(3).v);
            """);
        Assert.Equal(Lines("3", "6"), output);
    }

    // `b ? (c) : d => e`: `(c)` is the true branch, and the arrow function the false one.
    // `a ? (b) => (c) : d => e`: the true branch is an arrow function whose body is `(c)`.
    [Fact]
    public async Task AParenthesisedTrueBranchIsNotAnArrowFunctionsParameters()
    {
        var output = await RunAsync("""
            const twice = (n: number) => n * 2;
            function pick(flag: boolean, f: (n: number) => number): (n: number) => number {
              return flag ? (f) : n => n * 10;
            }
            function wrap(flag: boolean, k: number): (n: number) => number {
              return flag ? (n) => (n + k) : n => n - k;
            }
            console.log(pick(true, twice)(4));
            console.log(pick(false, twice)(4));
            console.log(wrap(true, 1)(4));
            console.log(wrap(false, 1)(4));
            """);
        Assert.Equal(Lines("8", "40", "5", "3"), output);
    }

    // `a ? b ? c : (d) : e => f`: the inner conditional's false branch is `(d)`; the arrow
    // function is the outer false branch.
    [Fact]
    public async Task ANestedConditionalsBranchEndsAtTheOuterColon()
    {
        var output = await RunAsync("""
            function pick(a: boolean, b: boolean, one: (n: number) => number, two: (n: number) => number): (n: number) => number {
              return a ? b ? one : (two) : n => n * 3;
            }
            const one = (n: number) => 1;
            const two = (n: number) => 2;
            console.log(pick(true, true, one, two)(5));
            console.log(pick(true, false, one, two)(5));
            console.log(pick(false, true, one, two)(5));
            """);
        Assert.Equal(Lines("1", "2", "15"), output);
    }

    // A conditional that parsed before parses as it did: an unambiguous typed arrow function
    // in the true branch keeps its return type, and so does one a `:` follows.
    [Fact]
    public async Task ATypedArrowFunctionInATrueBranchKeepsItsReturnType()
    {
        var output = await RunAsync("""
            function pick(flag: boolean): (n: number) => string {
              const fallback = (n: number) => "none";
              return flag ? (n: number): string => "n=" + n : fallback;
            }
            console.log(pick(true)(2));
            console.log(pick(false)(2));
            """);
        Assert.Equal(Lines("n=2", "none"), output);
    }

    // ---- identifiers beyond the Basic Multilingual Plane ---------------------------------------

    // Identifiers follow Unicode's ID_Start and ID_Continue in every plane: mathematical
    // letters, a second-plane ideograph and a hieroglyph name variables, a field and a method.
    [Fact]
    public async Task IdentifiersMayUseCharactersBeyondTheBasicMultilingualPlane()
    {
        var output = await RunAsync("""
            const 𝑚 = 4;
            const 𝑀 = 5;
            const 𡚭𓀺ⱱ𝓮 = "ok";
            class K {
              𝓋: number = 4;
              𝓥(): number { return this.𝓋 * 2; }
            }
            console.log(𝑀 + 𝑚);
            console.log(𡚭𓀺ⱱ𝓮);
            console.log(new K().𝓥());
            """);
        Assert.Equal(Lines("9", "ok", "8"), output);
    }

    // A code point outside ID_Start and ID_Continue is no identifier character in any plane.
    [Theory]
    [InlineData("const a\U0001F600 = 1;")]
    [InlineData("const a\u2E2F = 1;")]
    public async Task ACodePointThatIsNoIdentifierCharacterIsRefused(string source)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, static d => d.Matches("TS1127: Invalid character."));
    }

    // TypeScript skips NEXT LINE as whitespace. It cannot end a line comment.
    [Fact]
    public async Task NextLineIsWhiteSpaceOutsideCommentsAndStrings()
    {
        var output = await RunAsync("const a = 1;\u0085const b = 2; // note\u0085console.log(0);\nconsole.log(a + b, \"a\u0085b\");");
        Assert.Equal(Lines("3 a\u0085b"), output);
    }

    // spec: CMP-HIL-001(1). TypeScript inserts a semicolon at a line
    // terminator after return. The following statement is unreachable.
    [Theory]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public async Task LineAndParagraphSeparatorsTerminateStatements(string separator)
    {
        var text = "function f() { return" + separator + "1; }";
        var errors = (await CompileDiagnostics.CheckAsync(text)).Items;
        Assert.Equal("TS7027", Assert.Single(errors).ExternalCode);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public async Task LineTerminatorsAdvanceTheReportedSourceLineOnce(string separator)
    {
        var source = "// note" + separator + "let x: number; function f(): number { return x; } console.log(f()); x = 1;";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "NullDeref");
        Assert.StartsWith("trap NullDeref: main.ts:2:46: 'x' is read before it is assigned (FirstValue)",
            run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LineAndParagraphSeparatorsInTextAreCharacters()
    {
        var output = await RunAsync("console.log(\"a\u2028b\".length);\nconsole.log(`c\u2029d`.length);\n");
        Assert.Equal(Lines("3", "3"), output);
    }

    // Modules reserve await at top level, and async functions reserve
    // it in their parameter lists. Strict mode also reserves yield.
    [Theory]
    [InlineData("const await = 1;")]
    [InlineData("function f(): void { let yield = 1; }")]
    [InlineData("function await(): void {}")]
    [InlineData("class yield {}")]
    [InlineData("async function f(await: number): Promise<void> {}")]
    [InlineData("const { a: yield } = { a: 1 };")]
    public async Task ReservedBindingsAreRejected(string source)
    {
        var errors = (await CompileDiagnostics.CheckAsync(source)).Items;
        Assert.Contains(errors, static d => d.Message.Contains("is a reserved word", StringComparison.Ordinal));
    }

    // As property names they are names like any other.
    [Fact]
    public async Task AwaitAndYieldAreStillPropertyNames()
    {
        var output = await RunAsync("""
            const o = { await: 1, yield: 2 };
            class C { await(): number { return 3; } }
            console.log(o.await + o.yield + new C().await());
            """);
        Assert.Equal(Lines("6"), output);
    }

    // ---- invalid syntax the grammar reads and the compiler refuses ------------------------------

    // The scanner and grammar checker report each in TypeScript's words.
    [Theory]
    [InlineData("const s = \"\\u{110000}\";", "TS1198")]
    [InlineData("const s = \"\\u{67\";", "TS1199")]
    [InlineData("const s = \"\\u{}\";", "TS1125")]
    [InlineData("const s = \"\\uff_ff\";", "TS1125")]
    [InlineData("const s = \"\\xf_f\";", "TS1125")]
    [InlineData("const s = \"\\01\";", "TS1487: Octal escape sequences are not allowed. Use the syntax '\\x01'.")]
    [InlineData("const s = \"\\8\";", "TS1488")]
    [InlineData("const s = `\\u{zz}`;", "TS1125")]
    [InlineData("let t: \"\\u{110000}\" | number = 1;", "TS1198")]
    [InlineData("const n = 012;", "TS1121: Octal literals are not allowed. Use the syntax '0o12'.")]
    [InlineData("const n = 09;", "TS1489")]
    [InlineData("const \\u0031a = 1;", "TS1127")]
    [InlineData("const \\uD800\\uDEA7 = 1;", "TS1127")]
    [InlineData("class C { constructor: number = 1; }", "TS1005: '(' expected.")]
    [InlineData("class C { 'constructor': number = 1; }", "TS18006")]
    [InlineData("class A { b(): number { return 1; } }\nconst x = new A?.b();", "TS1209")]
    [InlineData("interface I { a: string b: string }", "TS1005: ';' expected.")]
    [InlineData("class C { public public p: number = 1; }", "TS1028: Accessibility modifier already seen.")]
    [InlineData("class C { readonly readonly p: number = 1; }", "TS1030: 'readonly' modifier already seen.")]
    [InlineData("class C { static static m(): void {} }", "TS1030: 'static' modifier already seen.")]
    [InlineData("function ([a, b]: number[]): void {}", "TS1003: Identifier expected.")]
    [InlineData("class C { #b = 1; m(c: C | undefined): void { c?.#b; } }", "TS18030")]
    public async Task InvalidSyntaxIsRefusedInTypeScriptsWords(string source, string expected)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, d => d.Matches(expected));
    }

    // Escapes TypeScript accepts are still read: a `\0`, an escaped name, a template's
    // `\u{...}` and `\x..`.
    [Fact]
    public async Task WellFormedEscapesAreRead()
    {
        var output = await RunAsync("""
            const \u0061b = "x\0y".length;
            console.log(ab);
            console.log(`\u{43}\x44\u0045`);
            """);
        Assert.Equal(Lines("3", "CDE"), output);
    }

    // A triple-slash reference directive names a source this compiler never reads.
    [Fact]
    public async Task AReferenceDirectiveIsRefused()
    {
        var errors = await ErrorsAsync("/// <reference path=\"other.ts\" />\nconsole.log(1);\n");
        var error = Assert.Single(errors);
        Assert.Equal("TS6053", error.ExternalCode);
        Assert.Equal("File 'other.ts' not found.", error.Message);
    }

    // The grammar's own refusals: `super` not called or read from, an object pattern's rest
    // that is a pattern, a shorthand property that names no binding, `yield*` without an
    // operand, a generator mark on a property, an import named by a string with no binding.
    [Theory]
    [InlineData("class B {}\nclass D extends B { m(): void { const s = super; } }")]
    [InlineData("class B { m(): void {} }\nclass D extends B { m(): void { super<number>.m(); } }")]
    [InlineData("const o = { a: { b: 1 } };\nconst { ...{ a } } = o;")]
    [InlineData("const v = { \"\" };")]
    [InlineData("const v = { class };")]
    [InlineData("const { while } = { while: 1 };")]
    [InlineData("function* g() { yield *; }")]
    [InlineData("class C { *foo: number = 1; }")]
    [InlineData("import { \"a b\" } from \"./m\";")]
    public async Task TheGrammarRejectsWhatTypeScriptsParserRejects(string source)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, static d => d.Code == DiagnosticCode.ExpectedToken);
    }
}
