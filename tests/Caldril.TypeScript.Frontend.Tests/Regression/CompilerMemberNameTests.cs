namespace Caldril.TypeScript.Frontend.Tests.Regression;

// Names that start with `<>` are the compiler's own: a program's member `<>has` could answer
// for which optional members an object has.
public sealed class CompilerMemberNameTests
{
    // spec: CMP-OWNERSHIP-003(4)
    [Theory]
    [InlineData("""interface A { "<>has"(key: string): boolean; x?: number; } export function f(a: A): boolean { return "x" in a; }""")]
    [InlineData("""interface A { "<>x": number; } export function f(a: A): A { return a; }""")]
    [InlineData("""type A = { "<>x"?: number; y: number }; export function f(a: A): number { return a.y; }""")]
    [InlineData("""const a = { "<>x": 1, y: 2 }; console.log(a.y);""")]
    [InlineData("""const a = { "<>has"(key: string): boolean { return true; }, y: 2 }; console.log(a.y);""")]
    [InlineData("""const a = { ["<>x"]: 1, y: 2 }; console.log(a.y);""")]
    [InlineData("""type A = Record<"<>x" | "y", number>; export function f(a: A): number { return a.y; }""")]
    [InlineData("""class A { "<>x" = 1; } console.log(new A() !== undefined);""")]
    [InlineData("""class A { ["<>x"] = 1; } console.log(new A() !== undefined);""")]
    public async Task AMemberCannotTakeACompilerName(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
    }

    [Fact]
    public async Task TheRefusalNamesTheMember()
    {
        var compilation = await Toolchain.CompileAsync("""const a = { "<>x": 1, y: 2 }; console.log(a.y);""");
        Assert.Contains(compilation.Diagnostics.Items, static diagnostic => diagnostic.Message.Contains("A member cannot be named '<>x'"));
    }

    // spec: CMP-OWNERSHIP-003(4)
    [Fact]
    public async Task ADictionaryKeyIsData()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const words: Record<string, number> = { "<>x": 1, "<y>": 2 };
            words["<>z"] = 3;
            console.log(words["<>x"], words["<>z"], Object.keys(words).length);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 3 3", run.StandardOutput.Trim());
    }

    // spec: CMP-OWNERSHIP-003(4)
    [Fact]
    public async Task ComputedCompilerNameReportsTheKey()
    {
        const string source = "const k='<>reserved'; const a={ [k]: 1 };";
        var result = await Toolchain.CompileAsync(source);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("k", source[error.Span.Start..error.Span.End]);
        Assert.Contains("<>reserved", error.Message);
    }
}
