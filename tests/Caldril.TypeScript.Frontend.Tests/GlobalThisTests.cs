using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Qualified reads use the same declared library binding,
// representation and capability as the unqualified operation.
public sealed class GlobalThisTests
{
    [Fact]
    public async Task ReadsUseTheOriginalBindingAndPreserveFunctionIdentity()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function read(Math: number, parseInt: number): number {
                return (globalThis).Math.max(Math, globalThis["parseInt"]("20", 16)) + parseInt;
            }
            globalThis.console.log(read(7, 10), globalThis.Math.PI === Math.PI);
            const abs: typeof globalThis.Math.abs = globalThis[`M\u0061th`][`a\u0062s`];
            const finite: typeof globalThis.Number.isFinite = n => typeof n === "number" && globalThis.isFinite(n);
            type N = typeof globalThis.NaN;
            const eps: N = (globalThis.Number).EPSILON;
            const num = globalThis[("Number")];
            (globalThis["console"]["log"])(abs === Math.abs, num === Number, num("17"), eps === Number.EPSILON, finite(1));
            console.log(globalThis.isNaN(globalThis.NaN), globalThis.Infinity === Infinity,
                globalThis.undefined === undefined);
            const parts = new globalThis.Array<number>(2).fill(0);
            parts[0] = await globalThis.Promise.resolve(9);
            const dictionary: Record<string, number> = { first: 1 };
            console.log(parts.join(","), globalThis.Object.keys(dictionary).join(","));
            const set = new globalThis.Set<number>([2, 2]);
            console.log(set.size, globalThis.Array.of(1, 2).length);
            const e = new globalThis.TypeError("bad");
            console.log(e instanceof globalThis.Error, e.message);
            """, nameof(ReadsUseTheOriginalBindingAndPreserveFunctionIdentity));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("42 true\ntrue true 17 true true\ntrue true true\n9,0 first\n1 2\ntrue bad\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ALocalGlobalThisIsAnOrdinaryValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function bump(globalThis: { Math: number }): number {
                globalThis.Math++;
                return globalThis.Math;
            }
            console.log(bump({ Math: 4 }));
            """, nameof(ALocalGlobalThisIsAnOrdinaryValue));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("5\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task QualifiedConsoleErrorWritesFormattedArgumentsToStandardError()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let n = 0;
            globalThis.console.error(++n, ++n, true);
            globalThis["console"]["error"]();
            """, nameof(QualifiedConsoleErrorWritesFormattedArgumentsToStandardError));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardOutput);
        Assert.Equal("1 2 true\n\n", run.StandardError.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task QualifiedConsoleErrorPrintsAFunctionOnTheErrorStream()
    {
        var run = await Toolchain.RunLevel4Async("function print(x: Function) { globalThis.console.error(x); } print(() => 1);");
        Assert.Equal((0, "", "[Function]\n"), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    [Theory]
    [InlineData("log")]
    [InlineData("error")]
    public async Task QualifiedConsoleRequiresTheHostsWriteGrant(string method)
    {
        var compilation = await Toolchain.CompileAsync($"globalThis.console.{method}('private');");
        Assert.True(compilation.Succeeded);
        using var dir = TestDirectories.Create("globalThis-console");
        var path = Path.Combine(dir.FullName, "program.rmod");
        await File.WriteAllBytesAsync(path, ModuleContentDigest.Serialize(compilation.Image!));
        var run = await Toolchain.RunVmAsync(path,
            ["--module-path", Path.GetDirectoryName((await Toolchain.RuntimeLibraryBuild.Value).Path)!],
            ProgramCorpusTests.InstructionBudget, expectedTrap: "GrantMissing");
        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.Contains("GrantMissing", run.StandardError);
        Assert.DoesNotContain("private", run.StandardError);
    }

    private const string GlobalWrite =
        "Assigning to a global or one of its properties is not in Caldril at level 4. Keep the value in a local binding.";
    private const string MethodWrite =
        "Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.";

    [Theory]
    [InlineData("globalThis.Math = Math;", GlobalWrite)]
    [InlineData("globalThis['Infinity']++;", GlobalWrite)]
    [InlineData("globalThis.Math.abs = x => x;", MethodWrite)]
    [InlineData("(globalThis.Math as Math).abs = x => x;", MethodWrite)]
    [InlineData("for (globalThis.Infinity of [1]) {}", GlobalWrite)]
    [InlineData("await globalThis.fetch('x');", "Ambient fetch access is not in Caldril at level 4. Supply the response as input or use a declared, granted network service.")]
    public async Task UnsupportedAccessNamesTheProfileRule(string source, string reason)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile && d.Message == reason);
    }

    [Theory]
    [InlineData("const alias = globalThis; console.log(alias.Math.PI);")]
    [InlineData("const object = { globalThis }; console.log(object.globalThis.Math.PI);")]
    public async Task AStoredGlobalStillHasItsMembers(string source)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, "3.141592653589793\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task TheSymbolRegistryIsNotBuiltYet()
    {
        var result = await Toolchain.CompileAsync("globalThis.Symbol.for('x');");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Contains("cannot yet compile `Symbol`", error.Message);
    }

    // TypeScript lets a program assign a library's `declare var`.
    [Theory]
    [InlineData("NaN = 1;")]
    [InlineData("Infinity++;")]
    [InlineData("[NaN] = [1];")]
    [InlineData("({ a: NaN } = { a: 1 });")]
    [InlineData("for (Infinity of [1]) {}")]
    [InlineData("Number = Number;")]
    [InlineData("globalThis.NaN = 1;")]
    [InlineData("[globalThis.Number] = [Number];")]
    public async Task TheLibrarysBindingsAreReadOnly(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Equal(GlobalWrite, diagnostic.Message);
    }

    // The language checker alone gives a member the type TypeScript's own library gives it.
    [Theory]
    [InlineData("globalThis.console.log", "(...data: unknown[]) => void")]
    [InlineData("globalThis.NaN", "number")]
    [InlineData("globalThis.Infinity", "number")]
    [InlineData("new globalThis.TypeError('x')", "TypeError")]
    public void MembersNeedNoProfileRule(string expression, string type)
    {
        // Analysis has no profile view: the error states the language checker's type.
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", $"const x: {{ missing: 1 }} = {expression};")]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.IsError);
        Assert.Contains($"type '{type}'", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AGlobalNotBuiltThroughGlobalThisIsNamed()
    {
        var result = await Toolchain.CompileAsync("const c = globalThis.create;");
        var diagnostic = Assert.Single(result.Diagnostics.Items, static item => item.Refusal == DiagnosticRefusal.NotBuiltYet);
        Assert.Contains("cannot yet compile `create`", diagnostic.Message);
    }

    [Theory]
    [InlineData("type Missing = typeof globalThis.misspelled;", "TS7017")]
    [InlineData("function mine() {} globalThis.mine();", "TS7017")]
    [InlineData("delete globalThis.console;", "TS2790")]
    [InlineData("globalThis.Math.misspelled();", "TS2339")]
    [InlineData("let key = 'Math'; globalThis[key];", "TS7053")]
    public async Task CheckerErrorsOwnTheInvalidExpression(string source, string? code)
    {
        var result = await Toolchain.CompileAsync(source);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal((code, code is null ? DiagnosticRefusal.OutOfProfile : DiagnosticRefusal.None), (diagnostic.ExternalCode, diagnostic.Refusal));
    }

    [Theory]
    [InlineData("console")]
    [InlineData("Math")]
    [InlineData("Object")]
    public async Task LibraryObjectsRetainIdentity(string name)
    {
        foreach (var spelling in new[] { name, $"globalThis.{name}" })
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
                $"const alias = [{spelling}]; console.log(alias[0] === {name});");
            Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
        }
    }

    [Theory]
    [InlineData("Array")]
    [InlineData("Map")]
    [InlineData("Set")]
    [InlineData("Promise")]
    public async Task AConstructorValueIsNotBuiltYet(string name)
    {
        foreach (var spelling in new[] { name, $"globalThis.{name}" })
        {
            var result = await Toolchain.CompileAsync($"const alias = [{spelling}];");
            Assert.Null(result.Image);
            var diagnostic = Assert.Single(result.Diagnostics.Items);
            Assert.Equal(DiagnosticRefusal.NotBuiltYet, diagnostic.Refusal);
            Assert.Contains($"cannot yet compile `{name}`", diagnostic.Message);
        }
    }

    [Fact]
    public async Task LibraryObjectCanBeStoredInAShorthandProperty()
    {
        var run = await Toolchain.RunLevel4Async("const saved = { console }; saved.console.log(saved.console === console);");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("await Promise?.all([Promise.resolve(1)]);")]
    [InlineData("await globalThis['Promise']?.all([Promise.resolve(1)]);")]
    public async Task AnOptionalPromiseConstructorIsNotBuiltYet(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Contains("cannot yet compile `Promise`", error.Message);
    }

    [Theory]
    [InlineData("console.log(Math?.PI);", "3.141592653589793")]
    [InlineData("const d: Record<string, number> = { x: 1 }; console.log(Object.keys?.(d).join());", "x")]
    [InlineData("const d: Record<string, number> = { x: 1 }; console.log(Object['keys']?.(d).join());", "x")]
    [InlineData("console.log((Math.abs)?.(-1));", "1")]
    [InlineData("globalThis.console.log?.('x');", "x")]
    [InlineData("globalThis?.console.log(42);", "42")]
    public async Task LibraryNamesCanBeChainedOptionally(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }
}
