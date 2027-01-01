namespace Caldril.TypeScript.Frontend.Tests.Core;

// An error that only cases compiled together meet fails their area, though each holds by itself.
public sealed class CoreRunnerTests
{
    private const string Printing = """
        //# one
        console.log("first");
        //= first
        //# two
        console.log(2);
        //= 2
        //# three
        console.log("third");
        //= third
        //# four
        console.log(4);
        //= 4
        //# five
        console.log(5);
        //= 5
        """;

    private const string Refused = """
        //# one
        const first: number = "a";
        //! TS2322
        //# two
        const second: string = 2;
        //! TS2322
        //# three
        const third: boolean = 3;
        //! TS2322
        """;

    private static bool Holds(TypeScriptProject project, string text) => project.Files.Any(file => file.Text.Contains(text, StringComparison.Ordinal));

    private static async Task<List<string>> FailuresAsync(string text, Func<TypeScriptProject, TypeScriptCompilation>? compile)
    {
        IReadOnlyList<CoreCase> cases = [.. CoreCase.Read("made", text)];
        var results = await new CoreRunner("made", cases, compile).RunAsync();
        Assert.Equal(cases.Count, results.Count);
        return [.. cases.Where(@case => results[@case] is not null).Select(@case => $"{@case.Name}: {results[@case]}")];
    }

    [Theory]
    [InlineData(Printing)]
    [InlineData(Refused)]
    [InlineData("""
        //# one
        console.log("first");
        //= first
        //# two
        import * as me from "./a.ts";
        console.log(me.x);
        //@ a.ts
        let x;
        x = 5;
        export { x };
        //= 5
        """)]
    public async Task CasesThatHoldTogetherPass(string text) => Assert.Empty(await FailuresAsync(text, null));

    [Theory]
    [InlineData(Printing, 7)]
    [InlineData(Refused, 7)]
    public async Task TheCasesThatEndACompileOnlyTogetherAreNamedWithItsError(string text, int line)
    {
        var failures = await FailuresAsync(text, static project => Holds(project, "first") && Holds(project, "third")
            ? throw new InvalidOperationException("Internal compiler error: made here.") : Toolchain.CompileProject(project));
        Assert.Equal(
        [
            $"one: holds by itself, but not in one program with 'three' (Core/made.ts:{line}):\nInternal compiler error: made here.",
            "three: holds by itself, but not in one program with 'one' (Core/made.ts:1):\nInternal compiler error: made here.",
        ], failures);
    }

    [Fact]
    public void ExplicitLevelsApplyToRunsAndRefusals()
    {
        var cases = CoreCase.Read("levels", """
            //# level 2 local
            console.log(1);
            //= 1
            //# level 4 incompatible
            const n: string = 1;
            //! TS2322
            //# ordinary
            console.log(2);
            //= 2
            """).ToArray();
        Assert.Equal(TestLevel.Level2, cases[0].Level);
        Assert.True(cases[0].Alone);
        Assert.Equal(TestLevel.Level4, cases[1].Level);
        Assert.Equal(CoreOutcome.Refused, cases[1].Outcome);
        Assert.Equal("incompatible", cases[1].Intent);
        Assert.True(cases[1].Alone);
        Assert.False(cases[2].Alone);
        Assert.Null(cases[2].Level);
    }

    [Fact]
    public void LibraryCasesKeepTheLevelAndIntent()
    {
        var item = Assert.Single(CoreCase.Read("modules", """
            //# level 3 alone exported getter
            import {n} from "Lib/lib";
            console.log(n);
            //@ Lib/lib.ts
            export const n = 1;
            //= 1
            """));
        Assert.True(item.MultiModule);
        Assert.True(item.Alone);
        Assert.Equal(TestLevel.Level3, item.Level);
        Assert.Equal("exported getter", item.Intent);
    }

    [Fact]
    public async Task ResolutionAdviceIsAttachedToTheMissingImport()
    {
        const string missing = """
            //# alone missing
            import { x } from "./absent.ts";
            console.log(x);
            //! TS2307
            """;
        Assert.Empty(await FailuresAsync(missing, null));
        Assert.Single(await FailuresAsync(missing + "\n//! note: The project lists the files other.ts.", null));
        Assert.Empty(await FailuresAsync(missing + "\n//! note: The project lists the files main.ts.", null));
    }

    [Fact]
    public async Task ThreeCasesThatFailOnlyTogetherAreAllNamed()
    {
        var failures = await FailuresAsync(Printing, static project => Holds(project, "first") && Holds(project, "third") && Holds(project, "log(5)")
            ? throw new InvalidOperationException("Internal compiler error: made here.") : Toolchain.CompileProject(project));
        Assert.Equal(["one", "three", "five"], failures.Select(static failure => failure[..failure.IndexOf(':', StringComparison.Ordinal)]));
    }

    // The error comes back as a diagnostic at no file of a case: no case is to blame for it.
    [Fact]
    public async Task AnErrorAtNoCaseFailsTheCasesToo()
    {
        var failures = await FailuresAsync(Printing, static project => Holds(project, "first") && Holds(project, "third")
            ? Toolchain.CompileProject(project with { Files = [.. project.Files.Select(static file => file.Path == "main.ts" ? new TypeScriptSourceFile("main.ts", "const wrong: number = \"\";\n") : file)] })
            : Toolchain.CompileProject(project));
        Assert.Equal(2, failures.Count);
        Assert.All(failures, static failure => Assert.Contains("TS2322", failure, StringComparison.Ordinal));
    }
}
