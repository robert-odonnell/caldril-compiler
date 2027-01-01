namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ArrayPatternContextTests
{
    [Fact]
    public async Task DeclarationAndAssignmentSkipTheSameElementAndCopyIndependentTails()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            let calls = 0;
            const items = [2, 3, 4, 5];
            function source(): number[] { calls++; return items; }
            const [first, , ...tail] = source();
            let assigned = 0;
            let rest: number[] = [];
            [assigned, , ...rest] = source();
            console.log(calls, first, assigned, tail.join(","), rest.join(","));
            tail[0] = 7;
            rest[1] = 8;
            console.log(items.join(","), tail.join(","), rest.join(","));
            """);
        Assert.Equal("2 2 2 4,5 4,5\n2,3,4,5 7,5 4,8\n", run.StandardOutput);
    }
}
