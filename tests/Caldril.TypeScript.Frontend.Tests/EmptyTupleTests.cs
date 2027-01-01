namespace Caldril.TypeScript.Frontend.Tests;

// The empty tuple (03-profile.md section 4, "Fixed tuples"; engineering/typescript-carriers-design.html,
// "Tuple lengths and positions"): an array of length zero with no readable position.
public sealed class EmptyTupleTests
{
    // Locals, results, a rest parameter and Parameters<F> of a function without parameters all
    // hold the canonical empty array; spreading one contributes no element.
    [Fact]
    public async Task TheEmptyTupleIsAnArrayOfLengthZero()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function none(): [] { return []; }
            function count(...args: []): number { return args.length; }
            type NoArguments = Parameters<() => void>;
            const empty: NoArguments = none();
            const joined = [...empty, 1, ...none()];
            let visits = 0;
            for (const item of empty) visits++;
            console.log(`${empty.length} ${count()} ${joined.length} ${joined[0]} ${visits}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0 0 1 1 0\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task RestBindingAfterTheLastTuplePositionCreatesAnEmptyArray()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function count([x, ...rest] = [1]) { return rest.length; }
            function countMore([x, ...rest] = [1, 2, 3]) { return rest.length; }
            console.log(count(), count([4]), countMore());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0 0 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AnEmptyTupleIsAReadonlyArrayOfAnyElementType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const empty: readonly [] = [];
            const numbers: readonly number[] = empty;
            console.log(`${numbers.length}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
