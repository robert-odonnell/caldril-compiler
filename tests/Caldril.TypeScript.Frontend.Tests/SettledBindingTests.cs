using Caldril.Bytecode;

namespace Caldril.TypeScript.Frontend.Tests;

// A settled module binding can be read without an initialization check.
public sealed class SettledBindingTests
{
    // spec: OPCODE-006(1)
    [Fact]
    public async Task ABindingDeclaredBeforeAnyCodeRunsIsReadWithoutACheckAndALiteralIsItsValue()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            const WIDTH = 3;
            const AREA = WIDTH * -2e3;
            const names = ["a", "b"];
            let total = 0;
            const seen = new Map<string, number>([["a", 1]]);
            class Box { static made = 0; }
            function step(): number { total += AREA; Box.made += 1; return WIDTH; }
            function look(name: string): string { return names[1] + (seen.get(name) ?? 0); }
            step();
            console.log(step(), total, Box.made, look("a"));
            """);
        Assert.NotNull(compilation.Image);
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 -12000 2 b1\n", run.StandardOutput.ReplaceLineEndings("\n"));

        Assert.DoesNotContain(compilation.Image.Functions, function => function.Identity.Name.StartsWith("<read:", StringComparison.Ordinal));
        var step = Instructions.Of(compilation.Image.Functions.Single(function => function.Identity.Name == "step").Body.Code);
        Assert.Contains(step, row => row.OpCode == OpCode.F64Const && row.Operands[1] == BitConverter.DoubleToInt64Bits(3));
        Assert.Contains(step, row => row.OpCode == OpCode.F64Const && row.Operands[1] == BitConverter.DoubleToInt64Bits(-6000));
        Assert.DoesNotContain(step, row => row.OpCode is OpCode.BranchTrue or OpCode.BranchFalse);
    }

    // Each statement runs code of the program before `late` is declared.
    [Theory]
    [InlineData("read();")]
    [InlineData("const first = read();")]
    [InlineData("const first = [1, read()];")]
    [InlineData("const first = { a: { b: read() } };")]
    [InlineData("const first = `${new Text()}`;")]
    [InlineData("const first = new Text().toString();")]
    [InlineData("const first = [...values()];")]
    [InlineData("const first = new Set<number>(values());")]
    [InlineData("const first = Math.max(read(), 1);")]
    [InlineData("const [first] = [read()];")]
    [InlineData("const first = -read();")]
    [InlineData("const first = true ? read() : 0;")]
    [InlineData("class First { static value = read(); }")]
    [InlineData("class First { static { read(); } }")]
    [InlineData("if (true) { read(); }")]
    [InlineData("const first = 1, second = read();")]
    public async Task AReadBeforeTheDeclarationStillTraps(string statement)
    {
        var run = await Toolchain.CompileAndRunAsync($$"""
            function read(): number { return late; }
            class Text { toString(): string { return "t" + read(); } }
            function* values(): Generator<number> { yield read(); }
            {{statement}}
            const late = 3;
            console.log(read());
            """, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("'late' is read before its declaration has run", run.StandardError, StringComparison.Ordinal);
    }
}
