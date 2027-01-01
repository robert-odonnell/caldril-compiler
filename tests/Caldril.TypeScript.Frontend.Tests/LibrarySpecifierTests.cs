namespace Caldril.TypeScript.Frontend.Tests;

// The specifier of another TypeScript project's file: the module's identity,
// then the file as a relative import names one.
public sealed class LibrarySpecifierTests
{
    private static (string Path, string Text) File(string path, string text) => (path, text);

    private static Task<TypeScriptLibrary> AcmeAsync() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@acme", [],
        File("parts.ts", "export interface Part { readonly name: string; }\nexport function part(name: string): Part { return { name }; }"),
        File("shapes/index.ts", "export const shape = 'index';"),
        File("both.ts", "export const from = 'both.ts';"),
        File("both/index.ts", "export const from = 'both/index.ts';"),
        File("parts/bolt.ts", "export interface Bolt { readonly size: number; }\nexport function bolt(size: number): Bolt { return { size }; }"));

    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task AFileIsNamedWithoutItsExtension()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await AcmeAsync()],
        [
            File("again.ts", "export { shape } from '@acme/shapes';\nexport * from '@acme/parts';\nexport type { Part as Named } from '@acme/parts';"),
            File("app.ts", """
                import { part } from "@acme/parts";
                import type { Part } from "@acme/parts.ts";
                import * as parts from "@acme/parts.js";
                import { from } from "@acme/both.ts";
                import { from as inner } from "@acme/both/";
                import { shape as direct } from "@acme/shapes/index";
                import { shape, part as again, type Named } from "./again.ts";
                const a: Part = part("a");
                const b: Named = parts.part("b");
                console.log(a.name, b.name, again("c").name, from, inner, shape, direct);
                """),
        ]);
        Assert.Equal(("", "a b c both.ts both/index.ts index index\n"), (run.StandardError, run.StandardOutput));
    }

    [Theory]
    [InlineData("@acme/none", "The TypeScript project '@acme' has no file 'none'. It has: both.ts, both/index.ts, parts.ts, parts/bolt.ts, shapes/index.ts.")]
    [InlineData("@acme/shapes.ts", "has no file 'shapes.ts'")]
    [InlineData("@acme/../parts", "has no file '../parts'")]
    [InlineData("@acme/parts/", "has no file 'parts/'")]
    [InlineData("@acme", "'@acme' is a TypeScript project; name one of its files")]
    [InlineData("@acme/", "'@acme' is a TypeScript project; name one of its files")]
    [InlineData("@acmeparts", "Cannot find module '@acmeparts'")]
    [InlineData("@acme/app/other", "A project's own files are imported by relative specifiers, such as './other'")]
    public async Task ASpecifierThatNamesNoFileIsRefused(string specifier, string message)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "@acme/app", "app.ts", [(await AcmeAsync()).Module],
            File("app.ts", $"import {{ part }} from '{specifier}';\npart('a');"), File("other.ts", "export const part = 1;"));
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal) ||
            d.Notes.Any(note => note.Message.Contains(message, StringComparison.Ordinal)));
    }

    // A missing reference has a single diagnostic. The offered files are
    // resolution advice on that diagnostic, not a second link failure.
    [Fact]
    public async Task MissingImportKeepsTheLanguageDiagnostic()
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "WorkspaceParts", null, [],
            File("probe.ts", "import { Fs } from \"Std/Std\";\nexport function f(): string { return Fs.readAllText(\"a\"); }"));
        var missing = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2307", missing.ExternalCode);
        Assert.Equal("The project lists the files probe.ts.", Assert.Single(missing.Notes).Message);
        Assert.Equal(19, missing.Span.Start);
    }

    // A single linked image cannot assign the same source identity to two
    // libraries. Distinct files still resolve by their complete owner names.
    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task TheLongestModuleIdentityNamesTheModule()
    {
        var acme = await AcmeAsync();
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@acme/parts", [], File("bolt.ts", "export function bolt(size: string): string { return 'own ' + size; }"),
            File("nut.ts", "export { bolt } from './bolt.ts';"));
        var user = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "User", [acme],
            File("user.ts", "import { bolt, type Bolt } from '@acme/parts/bolt';\nexport function made(): Bolt { return bolt(3); }"));
        Assert.StartsWith("import { type Bolt } from '@acme/parts/bolt';", user.Module.Declarations.Single(file => file.Path == "user.ts").Text, StringComparison.Ordinal);
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [acme.Module, parts.Module], File("app.ts", "import { bolt } from '@acme/parts/bolt';\nbolt('M4');"));
        Assert.Null(refused.Image);
        var error = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticCode.ReferenceReadFailed, error.Code);
        Assert.Contains("@acme/parts/bolt.ts", error.Message, StringComparison.Ordinal);
        var distinct = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@acme/parts", [],
            File("named.ts", "export function bolt(size: string): string { return 'own ' + size; }"),
            File("nut.ts", "export { bolt } from './named.ts';"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [acme, distinct, user], [File("app.ts", """
            import { bolt } from "@acme/parts/nut";
            import { made } from "User/user";
            console.log(bolt("M4"), made().size);
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(("", "own M4 3\n"), (run.StandardError, run.StandardOutput));
    }
}
