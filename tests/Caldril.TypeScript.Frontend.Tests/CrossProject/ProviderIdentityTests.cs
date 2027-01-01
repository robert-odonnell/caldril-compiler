namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

public sealed class ProviderIdentityTests
{
    // spec: CMP-TOKEN-004(3). A provider key includes the file of the
    // declared class. Aliases do not add providers and declaration order
    // cannot rename another file's class.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SameNamedProvidersRetainTheirDeclaringFiles(bool reverse)
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Contract", [], ("part.ts", """
            export interface Part { get(): number }
            export const Parts: Provision<Part> = Symbol("parts");
            export const discover = providers;
            """));
        const string imports = """import { type Part, Parts } from "Contract/part.ts";""";
        (string Path, string Text)[] files =
        [
            ("multi.ts", imports + """
                export default class Default implements Part { get(): number { return 1; } }
                export class Fine implements Part { get(): number { return 2; } }
                export { Default as Alias };
                provide(Parts, Default);
                provide(Parts, Fine);
                """),
            ("single.ts", imports + """
                export class Fine implements Part { get(): number { return 3; } }
                provide(Parts, Fine);
                """),
        ];
        if (reverse) Array.Reverse(files);
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Workshop", [contract], files);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [contract, library], [("app.ts", """
            import { discover, Parts } from "Contract/part.ts";
            for (const p of discover(Parts)) {
                const key = p.key();
                console.log(key.moduleName(), key.typeName(), discover(Parts).get(key).create().get());
            }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("Workshop multi.ts/Default 1\nWorkshop multi.ts/Fine 2\nWorkshop single.ts/Fine 3\n", run.StandardOutput);
    }
}
