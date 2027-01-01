using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ProfileRefusalBatchTests
{
    [Theory]
    [InlineData("Map<string, number>();", "new Map<string, number>();")]
    [InlineData("class C {} C();", "class C {} new C();")]
    public async Task ConstructionRequiresNew(string source, string rewritten)
    {
        var error = await Error(source, "TS2348");
        Assert.Contains("Did you mean to include 'new'?", error.Message);
        Assert.Equal(rewritten, source.Insert(error.Span.Start, "new "));
        Assert.True((await Toolchain.CompileAsync(rewritten)).Succeeded);
    }

    [Theory]
    [InlineData("Error(\"x\");")]
    [InlineData("Array(3);", true)]
    [InlineData("Array<number>();")]
    public async Task ErrorAndArrayMakeAnObjectWithoutNew(string source, bool lengthOnly = false)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(lengthOnly ? Toolchain.Level3.Value : Toolchain.Level4.Value, source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
    }

    [Fact]
    public async Task PrimitiveConversionsStayCalls()
    {
        var result = await Toolchain.CompileAsync("""
            const s = String(2);
            const n = Number("2");
            const b = Boolean(s);
            const big = BigInt(n);
            """);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task SubstrOffersSlice()
    {
        const string source = """const s = "hello"; const start = 1; s.substr(start, 2);""";
        static async Task<Diagnostic> Refused(string text)
        {
            var compilation = await Toolchain.CompileAsync(text);
            Assert.Null(compilation.Image);
            var error = Assert.Single(compilation.Diagnostics.Items);
            Assert.Null(error.ExternalCode);
            Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
            Assert.Equal("String.prototype.substr is not in Caldril at level 4. Use slice with an end position. For example, write s.slice(1, 3) for s.substr(1, 2).", error.Message);
            return error;
        }

        var error = await Refused(source);
        var rewritten = Apply(source, error);
        Assert.Equal("""const s = "hello"; const start = 1; s.slice(start, start + 2);""", rewritten);
        Assert.True((await Toolchain.CompileAsync(rewritten)).Succeeded);

        var effect = await Refused("""function start() { return 1; } "hello".substr(start(), 2);""");
        Assert.Empty(effect.Fixes);
    }

    [Fact]
    public async Task NumberOfUndefinedIsNotANumber()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            console.log(Number.isNaN(Number(undefined)));
            """, nameof(NumberOfUndefinedIsNotANumber));
        Assert.Equal("true", run.StandardOutput.Replace("\r\n", "\n").Trim());
    }

    [Fact]
    public async Task JsonLiteralsCanContainRowsWithDifferentMembers()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            console.log(JSON.stringify({ rows: [{ n: 1 }, { n: 2, gift: true }] }));
            """, nameof(JsonLiteralsCanContainRowsWithDifferentMembers));
        Assert.Equal("""{"rows":[{"n":1},{"n":2,"gift":true}]}""", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task FunctionNameFollowsTheFunctionAcrossAnAlias()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function declared() {}
            const inferred = () => 1;
            const other = inferred;
            console.log(declared.name);
            console.log(other.name);
            """, nameof(FunctionNameFollowsTheFunctionAcrossAnAlias));
        Assert.Equal("declared\ninferred", run.StandardOutput.Replace("\r\n", "\n").Trim());
    }

    [Theory]
    [InlineData("const value: Object = 1;")]
    [InlineData("const value: Object = 1n;")]
    [InlineData("function f(value: Object) {} f(2);")]
    [InlineData("class C { value: Object = 1; }")]
    [InlineData("const value = 1 as Object;")]
    public async Task ThePlainObjectTypeIsNotBuiltYet(string source)
    {
        var result = await CompileDiagnostics.CheckAsync(source);
        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, static d => Assert.Equal(DiagnosticRefusal.NotBuiltYet, d.Refusal));
    }

    [Fact]
    public async Task ATextHasTheMembersOfAnInterface()
    {
        var run = await Toolchain.RunLevel4Async("const value: { length: number } = \"abc\"; console.log(value.length);");
        Assert.Equal((0, "3\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("""const value: {} = "s";""")]
    [InlineData("const value: unknown = 1;")]
    [InlineData("const values: {}[] = [1];")]
    [InlineData("const values: {}[] = [...[1]];")]
    [InlineData("const value = 1 as {};")]
    public async Task PrimitiveCanBeHeldInEmptyObjectTypeOrUnknown(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items));
    }

    // spec: CMP-HIL-006(12). Reading through the dictionary is fine. Writing would change the object's own type.
    [Theory]
    [InlineData("Record<string, number>")]
    [InlineData("{ [key: string]: number }")]
    public async Task ADictionaryViewOfAnObjectIsNotWritten(string type)
    {
        var program = $"const shape = {{ x: 1 }}; const dictionary: {type} = shape;";
        Assert.True((await Toolchain.CompileAsync(program + " console.log(Object.keys(dictionary).length);")).Succeeded);
        Assert.Contains("through an incompatible type", (await Error(program + " dictionary['y'] = 2;")).Message);
        Assert.True((await Toolchain.CompileAsync($"const dictionary: {type} = {{ x: 1 }};")).Succeeded);
    }

    [Fact]
    public async Task ExtendsNullIsRefused()
    {
        var error = await Error("class C extends null {}");
        Assert.Contains("Choosing a base class at run time", error.Message);
    }

    [Theory]
    [InlineData("function f() {} f.x = 1;")]
    [InlineData("function f() {} f['x'] = 1;")]
    [InlineData("namespace NS { export function f() {} f.x = 1; }")]
    public async Task AddingAFieldToAFunctionIsNotBuiltYet(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Contains("cannot yet compile a member of a Function", error.Message);
    }

    [Theory]
    [InlineData("class A {} function base() { return A; } class C extends base() {}", "Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.")]
    [InlineData("let v: any = 1; v();", "Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.")]
    [InlineData("performance.now();", "Ambient performance access is not in Caldril at level 4. For performance.now use a granted monotonic timing service.")]
    [InlineData("const x = new TextDecoder();", "Ambient TextDecoder access is not in Caldril at level 4. Pass the value as input or use a declared, granted host service.")]
    [InlineData("declare const v: number; console.log(v);", "Using unbound 'v' is not in Caldril at level 4. Supply an implementation or import a declared binding.")]
    [InlineData("class A { static readonly n: number; } console.log(A.n);", "Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.")]
    [InlineData("console.log('a'.replace(/(a)/, (m, c) => c.toUpperCase()));", "Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.")]
    public async Task ExclusionsUseTheProfileCode(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.Message == message);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Null(error.ExternalCode);
        Assert.Equal(DiagnosticCode.TypeCheckError, error.Code);
    }

    [Theory]
    [InlineData("function f() {} interface WithField { (): void; x: number; } const g: WithField = f;", "TS2741", "g")]
    [InlineData("import f = require('pkg');", "TS1202", "import f = require('pkg');")]
    [InlineData("const f = 2; export = f;", "TS1203", "export = f;")]
    [InlineData("class C { declare constructor(); }", "TS1031", "declare")]
    [InlineData("const x = globalThis.process.argv;", "TS7017", "process")]
    [InlineData("process.stdout.write('hello');", "TS2304", "process")]
    [InlineData("console.log(process.stdout);", "TS2304", "process")]
    [InlineData("process.stderr.write('hello');", "TS2304", "process")]
    [InlineData("console.log(process.stdin);", "TS2304", "process")]
    [InlineData("const x = __filename;", "TS2304", "__filename")]
    public async Task InvalidUsesHaveTypeScriptCodesAndLocations(string source, string code, string expression)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        Assert.Equal(DiagnosticCode.TypeCheckError, error.Code);
        Assert.Equal(expression, source[error.Span.Start..error.Span.End]);
    }

    [Theory]
    [InlineData("import { readFileSync } from 'node:fs';", "'node:fs'")]
    [InlineData("import { setInterval } from 'node:timers';", "'node:timers'")]
    [InlineData("import { list as ls, readdirSync as read } from 'node:fs';", "'node:fs'")]
    public async Task AnImportOutsideTheProjectNamesTheMissingReference(string source, string specifier)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2591");
        Assert.Equal(specifier, source[error.Span.Start..error.Span.End]);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
    }

    [Theory]
    [InlineData("class A { static n = 1; } class B extends A {} B.n = 2; console.log(A.n, B.n);", "1 2")]
    [InlineData("class A { static self(): typeof A { return this; } } console.log(A.self() === A);", "true")]
    [InlineData("const value: ArrayLike<number> = [1]; console.log(value.length);", "1")]
    public async Task AcceptedUsesKeepTheirValues(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task DateNowRequiresAClockGrant()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, "Date.now();", expectedTrap: "GrantMissing");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("isolate holds no clock grant", run.StandardError);
    }

    [Fact]
    public async Task AwaitInAScriptGetsModuleGuidanceOnlyWhenCompiling()
    {
        const string source = "let await = 1;";
        var analysis = TypeScriptCompiler.Analyze([new("script.ts", source)], AnalysisFixtures.Scripts);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Contains(analysis.Symbols, symbol => symbol.Name == "await");
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS1262", error.ExternalCode);
        Assert.Equal("Identifier expected. 'await' is a reserved word at the top-level of a module.", error.Message);
        Assert.Equal("await", source[error.Span.Start..error.Span.End]);
    }

    [Theory]
    [InlineData("const s = 'text'; console.log(s.charCodeAt(0), s.codePointAt(0));", "116 116")]
    [InlineData("console.log(String.fromCharCode(97), String.fromCodePoint(97));", "a a")]
    public async Task CodeUnitAndCodePointAgreeOnAscii(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("""const all: string[] = "a".match(/a/g);""", "TS2322", "Type 'RegExpMatchArray | null' is not assignable to type 'string[]'.", "all")]
    [InlineData("""const match = "a".match(/a/); console.log(match.index);""", "TS18047", "'match' is possibly 'null'.", "match")]
    public async Task RegexResultsMayBeNull(string source, string code, string message, string at)
    {
        var error = await Error(source, code);
        Assert.StartsWith(message, error.Message);
        Assert.Equal(at, source[error.Span.Start..error.Span.End]);
    }

    // TypeScript's errors come first. What the level refuses is said once the program type checks.
    [Fact]
    public async Task ATypeErrorComesBeforeARefusal()
    {
        const string text = "class NoText {} const text = `${new NoText()}`;";
        Assert.Equal("TS2322", Assert.Single((await CompileDiagnostics.CheckAsync(text + " const other: number = 'wrong';")).Items).ExternalCode);
        Assert.Contains("Implicitly converting an object to text", (await Error(text)).Message);
    }

    [Fact]
    public async Task FromEntriesConvertsNumericKeys()
    {
        var direct = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const m = new Map<number, number>([[7, 42]]);
            console.log(Object.fromEntries(m)["7"]);
            """);
        Assert.Equal("42\n", direct.StandardOutput);
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const m = new Map<number, number>([[7, 42]]);
            console.log(Object.fromEntries([...m].map(([k, v]) => [String(k), v]))["7"]);
            """, nameof(FromEntriesConvertsNumericKeys));
        Assert.Equal("42", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task EmptyArrayConstructorStringIdentityAndEmptySpreadRun()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const rows = new Array<number[]>();
            rows.push([1, 2]);
            const s = "Ab";
            const o = { ...{}, a: 1 };
            console.log(rows.length, rows[0][1], s.toString(), o.a);
            """, nameof(EmptyArrayConstructorStringIdentityAndEmptySpreadRun));
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1 2 Ab 1", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task StringMatchWithAStringUsesAPattern()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const t = "abc"; const p = "b";
            console.log(t.match(p) !== null, t.match("^b") !== null);
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true false\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const s = new Set<number>([1]); console.log(Object.values(s).length);")]
    [InlineData("const m = new Map<string, number>(); console.log(Object.values(m).length);")]
    public async Task EnumeratingACollectionAsAnObjectIsRefused(string source) =>
        Assert.Contains("Copying properties missing from the declared type", (await Error(source)).Message);

    private static async Task<Diagnostic> Error(string source, string? code = null)
    {
        var diagnostics = code is null
            ? await CompileDiagnostics.CheckAsync(source)
            : (await Toolchain.CompileAsync(source)).Diagnostics;
        var diagnostic = Assert.Single(diagnostics.Items.Where(d => d.IsError));
        Assert.Equal(code, diagnostic.ExternalCode);
        Assert.Equal(code is null ? DiagnosticRefusal.OutOfProfile : DiagnosticRefusal.None, diagnostic.Refusal);
        if (code is null)
            Assert.Equal(DiagnosticCode.TypeCheckError, diagnostic.Code);
        return diagnostic;
    }

    private static void AssertNote(Diagnostic error, string text, StringComparison comparison = StringComparison.Ordinal) =>
        Assert.Contains(error.Notes, n => n.Message.Contains(text, comparison));

    private static string Apply(string source, Diagnostic error)
    {
        foreach (var edit in Assert.Single(error.Fixes).Edits.OrderByDescending(edit => edit.Span.Start))
            source = source[..edit.Span.Start] + edit.Replacement + source[edit.Span.End..];
        return source;
    }
}
