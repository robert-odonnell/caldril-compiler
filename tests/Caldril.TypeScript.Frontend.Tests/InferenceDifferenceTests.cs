namespace Caldril.TypeScript.Frontend.Tests;

// The profile's inference may differ from TypeScript's only by a type that holds every value of
// TypeScript's (Lowering/CheckerTypes.InferenceDifferences.cs), and a library publishes TypeScript's.
public sealed class InferenceDifferenceTests
{
    [Fact]
    public async Task AWiderInferenceIsOnlyARepresentation()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Row { name: string; from: string | undefined }
            const counts: Record<string, number> = { a: 1 };
            const n = counts["a"];
            console.log(`${n}`);
            const rows: Row[] = ["x", "y"].map(name => ({ name, from: undefined }));
            rows[0].from = "z";
            console.log(rows.map(r => r.name + (r.from ?? "-")).join());
            const mixed = [];
            mixed.push(1);
            mixed.push("two");
            console.log(`${mixed.length}`);
            function both<T>(value: T | null | undefined, other: T): T {
              if (value === null || value === undefined) return other;
              return value;
            }
            function present<T>(value: T | null | undefined): boolean { return value !== null && value !== undefined; }
            console.log(`${both<number>(undefined, 4)} ${both<number>(3, 4)} ${present<number>(null)}`);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\nxz,y-\n2\n4 3 false\n", run.StandardOutput);
    }

    // Negative zero's text is "0", in a constant's type and in the program.
    [Theory]
    [InlineData("const s = `${-0}` as const; console.log(s);", "0")]
    [InlineData("enum E { A = -0, B = 2 } console.log(`${E.A} ${E.B}`);", "0 2")]
    public async Task NegativeZeroHasTypeScriptsText(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task ALibraryPublishesTypeScriptsInferredType()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Store", [], ("store.ts", """
            const names: Record<string, string | null> = { a: "ann", b: null };
            export function find(key: string) { return names[key]; }
            """));
        Assert.Contains("declare function find(key: string): string | null;", library.Module.Declarations.Single(file => file.Path == "store.ts").Text);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { find } from "Store/store.ts";
            const a: string | null = find("a");
            console.log(a ?? "none");
            console.log(find("b") ?? "none");
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("ann\nnone\n", run.StandardOutput);
    }

    // An evolving array is held at the type of everything the function stores in it.
    [Fact]
    public async Task AnInferredExportHeldInAnotherFormIsRefused()
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Store", null, [], ("store.ts", """
            export function early() { const all = []; all.push(1); const first = all; all.push("two"); return first; }
            """));
        Assert.False(library.Succeeded);
        var error = Assert.Single(library.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Sharing the evolving array 'all' across incompatible element types is not in Caldril at level 3. Give the variable an explicit array type that includes every element.", error.Message);
    }
}
