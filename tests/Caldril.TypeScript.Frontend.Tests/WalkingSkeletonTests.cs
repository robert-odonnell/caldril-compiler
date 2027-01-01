using System.Reflection;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Compile TypeScript through the parser and run the resulting RMOD in the VM.
public sealed class WalkingSkeletonTests
{
    [Fact]
    public async Task ConsoleLogPrintsThroughStdOnTheNativeVm()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            console.log("hello");
            console.log("from the new compiler");
            """);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("hello\nfrom the new compiler\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // 03-profile.md §6, SERVICE-IO-001(1): direct calls share argument evaluation and formatting.
    [Fact]
    public async Task ConsoleErrorUsesItsOwnStreamAndEvaluatesEachArgumentOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let n = 0;
            function next(): number { n += 1; return n; }
            class Logger { error(text: string): string { return text + "!"; } }
            function local(console: Logger): string { return console.error("local"); }
            console.log("start");
            console.error("%d", next(), next(), false, undefined);
            console.log(local(new Logger()), n);
            console.error();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("start\nlocal! 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Equal("%d 1 2 false undefined\n\n", run.StandardError.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task EscapesInAStringLiteralAreResolved()
    {
        var run = await Toolchain.CompileAndRunAsync("""console.log("a\tb \"q\" \\ end");""");
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("a\tb \"q\" \\ end\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The module imports exactly what it uses: printing is the module's own code over the VM's
    // intrinsics, so it imports nothing and names no Std.
    [Fact]
    public async Task PrintingNeedsNoOtherModule()
    {
        var compilation = await Toolchain.CompileAsync("console.log(\"x\"); console.error(\"y\");");
        var image = Assert.IsType<ModuleImage>(compilation.Image);
        // The runtime library names what the console's grant is, and has no code of the program's.
        Assert.All(image.Imports, static import => Assert.IsType<ModuleImport.Type>(import));
        Assert.Equal("Caldril.TypeScript.Runtime", Assert.Single(image.References).Identity.Value);
        Assert.Equal(3, ModuleContentDigest.Serialize(image)[6]);
        ModuleContentDigest.Serialize(image);   // the assembler verifies the module as it writes it
    }

    // Anything the skeleton does not support is refused with a diagnostic at
    // its source, never guessed at.
    [Theory]
    // (An interface declaration was refused here until structural types,
    // `debugger` until the statements slice, and an enum declaration until
    // phase-3/28-enums-statics-accessors.md.)
    // (`var` is refused by the profile's own rule since the gap sweep: GapSweepExpressionsTests.)
    [InlineData("class C { private toString(): string { return \"c\"; } } console.error([new C()]);", "has no text for console.error")]
    public async Task AnUnsupportedStatementIsRefused(string source, string rule)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Message.Contains(rule, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASyntaxErrorIsReportedAndNothingIsEmitted()
    {
        var compilation = await Toolchain.CompileAsync("console.log(\"x\"");
        Assert.Null(compilation.Image);
        Assert.True(compilation.Diagnostics.HasErrors);
    }
}
