namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ScriptHelperRegressionTests
{
    [Fact]
    public async Task ModuleArrowDefaultsUseSavedEarlierArgumentsAndRunOnlyWhenOmitted()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class State { count: number = 0; }
            const state = new State();
            function next(): number { state.count++; return state.count; }
            const combine = (first: number, second: number = first + next()): number => first * 10 + second;
            const alias = combine;
            function main(): number {
                if (alias(next()) !== 13) return 1;
                if (combine(next(), 9) !== 39) return 2;
                if (state.count !== 3) return 3;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task LocalConstArrowsKeepTheirDefaultsThroughAliasesAndCaptures()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class State { count: number = 0; }
            const state = new State();
            function next(): number { state.count++; return state.count; }
            interface Row { name: string; comment?: string }
            function rows(): number {
                const combine = (first: number, second: number = first + next()): number => first * 1000 + second;
                const alias = combine;
                if (alias(next()) !== 1003) return 1;
                if (combine(next(), 9) !== 3009) return 2;
                const nested = (): number => combine(4);
                if (nested() !== 4008) return 3;
                if (state.count !== 4) return 4;
                const row = (name: string, comment?: string): Row => ({ name, comment });
                if (row('a').comment !== undefined) return 5;
                const given = row('b', 'c').comment;
                if (given === undefined || given !== 'c') return 6;
                return 0;
            }
            async function later(): Promise<number> {
                const row = (name: string, comment?: string): Row => ({ name, comment });
                const given = row('b', 'c').comment;
                return row('a').comment === undefined && given !== undefined && given === 'c' ? 0 : 7;
            }
            async function main(): Promise<number> {
                const result = rows();
                if (result !== 0) return result;
                return (await later());
            }
            const result = await main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task PrivateModuleArrowIsCallable()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const helper = (s: string) => s + "!"; console.log(helper("ok"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("ok!", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task EntryLocalCapturesStayLocalThroughHelperDependencies()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const outer = (base: number) => { const inner = () => base + 1; return inner(); }; console.log(outer(6));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task PrivateComputedConstantsAreVisibleAndInitializeOnceInScriptOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let n = 0; const read = () => ++n; const first = read(); console.log(first, first, n);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 1 1", run.StandardOutput.TrimEnd());
    }
}
