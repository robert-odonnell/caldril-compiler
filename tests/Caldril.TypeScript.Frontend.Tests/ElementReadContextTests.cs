namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ElementReadContextTests
{
    [Fact]
    public async Task PresentLinksReadTheSameElementAndAbsentLinksSkipTheIndex()
    {
        static string Case(string type, string value) => $$"""
            {
                let keys = 0;
                function key(): number { keys++; return 1; }
                function show(x: number | string | undefined) { return typeof x === "string" ? x.charCodeAt(0) : x; }
                function read(source: {{type}} | undefined) {
                    if (source !== undefined) console.log(show(source[key()]), show(source?.[key()]));
                    console.log(show(source?.[key()]), keys);
                }
                read({{value}});
                read(undefined);
            }
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            Case("number[]", "[3, 7]") +
            Case("Uint8Array | Float32Array", "new Uint8Array([3, 7])") +
            Case("string", "'a😀'") +
            """
            function tuple(x: [string, number?] | undefined) {
                console.log(x?.[0].length, x?.[1] ?? -1);
            }
            tuple(["abc"]);
            tuple(["x", 9]);
            tuple(undefined);
            """);
        Assert.Equal("7 7\n7 3\nundefined 3\n7 7\n7 3\nundefined 3\n55357 55357\n55357 3\nundefined 3\n3 -1\n1 9\nundefined -1\n",
            run.StandardOutput);
    }
}
