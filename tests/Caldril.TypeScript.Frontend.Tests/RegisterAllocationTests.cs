using Caldril.Bytecode;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class RegisterAllocationTests
{
    // spec: OPCODE-006(1), VM-DIAG-014(3)
    [Fact]
    public async Task AnUntakenArmDoesNotSpendBudgetLoadingItsParameter()
    {
        var compilation = await Toolchain.CompileAsync("""
            function pick(take: boolean, payload: number): number {
              if (take) return payload;
              return 0;
            }
            pick(false, 12);
            """);
        Assert.NotNull(compilation.Image);

        var body = Assert.Single(compilation.Image.Functions, function => function.Identity.Name == "pick").Body;
        var code = Instructions.Of(body.Code);
        var branch = Assert.Single(code, instruction => instruction.OpCode == OpCode.BranchFalse);
        var payload = Assert.Single(code, instruction => instruction.OpCode == OpCode.LoadLocal && instruction.Operands[1] == 1);
        Assert.True(branch.Offset < payload.Offset);

        // OPCODE-006(1,2). Twelve dispatches (main 3, start 5, pick 4) plus six
        // units of frame and transfer work. Hoisting the load costs another dispatch.
        const int budget = 12 + 6;
        var run = await Toolchain.RunImageAsync(compilation.Image,
            nameof(AnUntakenArmDoesNotSpendBudgetLoadingItsParameter), [], instructionLimit: budget);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(budget, run.Instructions);
    }

    // spec: VM-EXEC-004(3)
    [Fact]
    public async Task ACallerKeepsAnOperandAcrossACall()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function right(n: number): number { return n + 1; }
            function sum(n: number): number { return n * 10 + right(n); }
            console.log(sum(3));
            """);

        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("34\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: VM-LOAD-019(5)
    [Fact]
    public async Task AnOversizedFrameNamesTheFunctionAtCompileTime()
    {
        // Publish the function so its frame must exist even without a caller.
        var parameters = string.Join(", ", Enumerable.Range(0, 2048).Select(index => $"slot{index}: string"));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "Large", null, [],
            ("large.ts", $"export function oversized({parameters}): string {{ return slot2047; }}"));

        Assert.Null(compilation.Image);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(
            "Function 'oversized' needs 2049 frame slots (1 registers and 2048 locals). VM-LOAD-019(5) allows at most 2048 registers plus locals.",
            diagnostic.Message);
    }

    // spec: VM-VAL-002
    [Fact]
    public async Task ConditionalArmsWriteTheSameResultRegister()
    {
        var compilation = await Toolchain.CompileAsync("""
            function pick(n: number): number { return n > 0 ? n + 1 : -n; }
            console.log(pick(2), pick(-7));
            """);
        Assert.NotNull(compilation.Image);
        var pick = compilation.Image.Functions.Single(function => function.Identity.Name == "pick");
        var instructions = Instructions.Of(pick.Body.Code);
        var destination = instructions.Single(instruction => instruction.OpCode == OpCode.Return).Operands[0];
        Assert.Equal(destination, instructions.Single(instruction => instruction.OpCode == OpCode.F64Add).Operands[0]);
        Assert.Equal(destination, instructions.Single(instruction => instruction.OpCode == OpCode.F64Negate).Operands[0]);
        Assert.DoesNotContain(instructions, instruction => instruction.OpCode == OpCode.Move);

        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 7\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: VM-EXEC-004(3)
    // spec: VM-EXEC-006(2)
    [Fact]
    public async Task AnUnaddressedVariableStaysInItsRegisterAcrossACall()
    {
        var compilation = await Toolchain.CompileAsync("""
            function twice(n: number): number { return n + n; }
            function choose(n: number): number {
              let positive: boolean = n > 0;
              let result: number = twice(n);
              return positive ? result : n;
            }
            console.log(choose(3), choose(-4));
            """);
        Assert.NotNull(compilation.Image);
        var choose = compilation.Image.Functions.Single(function => function.Identity.Name == "choose").Body;
        var instructions = Instructions.Of(choose.Code);
        var condition = instructions.Single(instruction => instruction.OpCode == OpCode.F64GreaterThan).Operands[0];
        Assert.Equal(condition, instructions.Single(instruction => instruction.OpCode == OpCode.BranchFalse).Operands[0]);
        Assert.Contains(instructions, instruction => instruction.OpCode == OpCode.CallWindow);
        Assert.DoesNotContain(instructions, instruction =>
            instruction.OpCode == OpCode.LoadLocal && choose.Frame.Locals[(int)instruction.Operands[1]].Kind == CompilerValueKind.Bool ||
            instruction.OpCode == OpCode.StoreLocal && choose.Frame.Locals[(int)instruction.Operands[0]].Kind == CompilerValueKind.Bool);
        var twice = compilation.Image.Functions.Single(function => function.Identity.Name == "twice").Body;
        Assert.Single(Instructions.Of(twice.Code), instruction => instruction.OpCode == OpCode.LoadLocal);

        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("6 -4\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: VM-GC-004(3), VM-VAL-002
    [Fact]
    public async Task ReferencesInRegistersSurviveCollectionsAndSwaps()
    {
        // 6,000 calls allocate past the collection threshold twice, while the only roots of
        // the two nodes and of the boxed generic value are the registers they move between.
        var compilation = await Toolchain.CompileAsync("""
            class Item { constructor(readonly value: number, readonly name: string) {} }
            function make(value: number): Item { return new Item(value, `item ${value}`); }
            function hold<T>(value: T): T {
              let kept: T = value;
              for (let i = 0; i < 3000; i++) make(i);
              return kept;
            }
            function churn(): string {
              let first: Item = make(1);
              let second: Item = make(2);
              for (let i = 0; i < 6001; i++) {
                const other: Item = make(i);
                const kept: Item = first;
                first = second;
                second = kept;
                if (other.name !== `item ${i}`) return "lost";
              }
              return first.name + ", " + second.name;
            }
            console.log(churn(), hold(12.5), hold(make(7)).name);
            """);
        Assert.NotNull(compilation.Image);
        var churn = compilation.Image.Functions.Single(function => function.Identity.Name == "churn").Body;
        Assert.Empty(churn.Frame.Locals);

        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("item 2, item 1 12.5 item 7\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: OPCODE-006(1)
    [Fact]
    public async Task AMethodLoadsItsReceiverOnce()
    {
        var compilation = await Toolchain.CompileAsync("""
            function twice(n: number): number { return n + n; }
            class Pair {
              constructor(readonly a: number, readonly b: number) {}
              sum(): number { return this.a + twice(this.b) + this.a; }
            }
            console.log(new Pair(1, 2).sum());
            """);
        Assert.NotNull(compilation.Image);
        var sum = compilation.Image.Functions.Single(function => function.Identity.Name.EndsWith(".sum", StringComparison.Ordinal)).Body;
        Assert.Single(Instructions.Of(sum.Code), instruction => instruction.OpCode == OpCode.LoadLocal);

        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("6\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-IR-007, OPCODE-006(1)
    [Fact]
    public async Task ATurnOfALoopTakesOneBranchAndLeavesAsBefore()
    {
        var compilation = await Toolchain.CompileAsync("""
            function turns(limit: number): string {
              let text = "";
              for (let i = 0; i < limit; i += 3) {
                if (i === 6) continue;
                if (i > 11) break;
                text += i + ",";
              }
              let down = 3;
              while (down > 0 && limit > 0) down -= 1;
              return text + down;
            }
            console.log(turns(0), turns(NaN), turns(1), turns(9), turns(99));
            """);
        Assert.NotNull(compilation.Image);
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 3 0,0 0,3,0 0,3,9,0\n", run.StandardOutput.ReplaceLineEndings("\n"));

        var turns = Instructions.Of(compilation.Image.Functions.Single(function => function.Identity.Name == "turns").Body.Code);
        for (var i = 0; i + 1 < turns.Count; i++)
            if (turns[i].OpCode == OpCode.Branch)
                Assert.True(turns[i].Operands[^1] >= 0, "An unconditional branch goes back.");
    }

    // spec: CMP-IR-018(3)
    [Fact]
    public async Task NestedBitwiseOperationsConvertOnlyWhatIsNotAlreadyAnInteger()
    {
        var compilation = await Toolchain.CompileAsync("""
            function mix(n: number): number { return (((n >>> 0) ^ 0xedb88320) >>> 3) + 0; }
            function fold(n: number): number { return ((n << 13) ^ (n >> 17) ^ -0) & ~0x0f0f; }
            console.log(mix(-1), mix(4294967301), mix(1.9), mix(NaN));
            console.log(fold(-1), fold(2147483648), fold(-123456.7), fold(9007199254740991));
            """);
        Assert.NotNull(compilation.Image);
        var mix = Instructions.Of(compilation.Image.Functions.Single(function => function.Identity.Name == "mix").Body.Code);
        Assert.Single(mix, instruction => instruction.OpCode == OpCode.F64ToI32Wrap);
        Assert.Single(mix, instruction => instruction.OpCode is OpCode.I32ToF64 or OpCode.U32ToF64);

        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        // The same as Node prints.
        Assert.Equal("38334363 498536548 498536548 498536548\n4336 -16384 1011347696 4336\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
