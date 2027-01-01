namespace Caldril.TypeScript.Frontend.Tests;

// A small schema library as an author writes it, in a project of its own, and a program that uses it (SchemaLibrary/). The
// library's generic code makes the objects of the program's types: it is given the schemas of an object's members, goes through
// them by name, and tests what JSON gave.
public sealed class SchemaLibraryTests
{
    [Fact]
    public async Task AProgramReadsItsTypesWithASchemaLibrary()
    {
        var schema = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Schema", [], ("schema.ts", Text("Schema", "schema.ts")));

        var run = await Toolchain.CompileProjectAndRunAsync("main.ts", [schema.AsReference], [("main.ts", Text("Program", "main.ts"))]);

        Assert.Equal("", run.StandardError);
        Assert.Equal(Text("Program", "expected.txt"), run.StandardOutput.ReplaceLineEndings("\n"));
    }

    private static string Text(string project, string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SchemaLibrary", project, file)).ReplaceLineEndings("\n");
}
