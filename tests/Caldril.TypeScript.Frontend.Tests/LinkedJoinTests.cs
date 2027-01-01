namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LinkedJoinTests
{
    // spec: CMP-HIL-006(14). The array being joined may have been
    // supplied through another function, locally or in a linked body.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckTheElementsThatReachAJoin(bool imported)
    {
        const string api = """
            export function show<T>(xs: T[]): void {
                const values = xs;
                console.log(values.join("|"));
            }
            export function forward<T>(xs: T[]): void { show(xs); }
            export function label(xs: unknown[]): string { return xs.join(); }
            export function count<T>(xs: T[]): number { return xs.length; }
            """;
        TypeScriptLibrary[] libraries = imported
            ? [await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Display", [], ("display.ts", api))] : [];
        var scope = (imported ? "import { show, forward, label, count } from 'Display/display.ts';" : api) + "\n";
        var accepted = await TypeScriptProjects.RunAsync(TestLevel.Level4, libraries, [("app.ts", scope + """
            forward([1, 2]);
            console.log(count([() => 1]), label(["x", "y"]));
            """)]);
        Assert.Equal("1|2\n1 x,y\n", accepted.StandardOutput.ReplaceLineEndings("\n"));
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts",
            [.. libraries.Select(static library => library.Module)], ("app.ts", scope + """
            show([() => 1]);
            forward(...[], [() => 2]);
            console.log(label([() => 3]));
            """));
        var messages = TypeScriptProjects.Messages(refused);
        Assert.Equal(3, messages.Length);
        Assert.All(messages, message => Assert.Contains("Joining an array containing a function", message, StringComparison.Ordinal));
        Assert.Null(refused.Image);
    }
}
