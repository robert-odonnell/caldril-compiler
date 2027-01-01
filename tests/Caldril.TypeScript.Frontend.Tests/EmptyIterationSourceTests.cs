using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class EmptyIterationSourceTests
{
    // compiler/modulePreserveTopLevelAwait1.ts with Caldril's project settings.
    [Fact]
    public async Task MainModuleCanAwaitAFreshEmptyArray()
    {
        const string source = """
            for await (const x of []) {}
            await Promise.resolve();

            export {};
            """;
        var run = await Toolchain.CompileProjectAndRunAsync("main.ts", [("main.ts", source)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardOutput);
    }

    // The first next() of a for-await loop is awaited even when the iterator is already done.
    [Fact]
    public async Task FreshEmptyArraysExhaustWithoutVisitingAndForAwaitSuspends()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function work(): Promise<number> { await Promise.resolve(); console.log("task"); return 42; }
            const pending = work();
            for await (const x of []) { console.log("unexpected async visit"); }
            for (const x of []) { console.log("unexpected sync visit"); }
            for (const x of ([])) { console.log("unexpected visit in parentheses"); }
            console.log("exhausted");
            console.log(await pending);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("task\nexhausted\n42\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("console.log([].length);")]
    [InlineData("console.log(([]).slice().length);")]
    [InlineData("const b: number[] = [].concat([]); console.log(b.length);")]
    public async Task AnEmptyArrayReadInPlaceIsEmpty(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("0\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // 03-profile.html sections 4 and 10: [] beside an array takes that array's element type, also
    // where a parameter such as Iterable<T> or unknown offers no array.
    [Fact]
    public async Task AnEmptyFallbackTakesTheElementTypeOfTheWholeExpression()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function texts(given: boolean): string[] | undefined { return given ? ["a", "b"] : undefined; }
            function entries(given: boolean): [string, number][] | undefined { return given ? [["a", 1]] : undefined; }
            function mixed(): (string | number)[] | undefined { return undefined; }
            const some = texts(true), none = texts(false);
            const fresh = new Set(none ?? []);
            fresh.add("later");
            console.log(new Set(some ?? []).size, fresh.size, new Set(some ? some : []).size, new Set(none ? none : (texts(false) ?? [])).size);
            const wide = new Set(mixed() ?? []);
            wide.add("a").add(1);
            console.log(wide.size, new Map(entries(true) ?? []).get("a") ?? -1, new Map(entries(false) ?? []).size);
            console.log(Array.from(some ?? [], text => text + "!").join(), Array.from(none ?? []).length);
            console.log([...(some ?? [])].join(), [...(none ?? [])].length);
            function copy<T>(items: T[]): T[] { return [...items]; }
            function unique<T>(items: T[] | undefined): Set<T> { return new Set(items ?? []); }
            function kind(value: unknown): string { return typeof value; }
            console.log(copy(some ?? []).join(), copy(none ?? []).length, unique(some).size, unique<number>(undefined).size, kind(none ?? []));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 1 2 0\n2 1 0\na!,b! 0\na,b 0\na,b 0 2 0 object\n", run.StandardOutput);
    }
}
