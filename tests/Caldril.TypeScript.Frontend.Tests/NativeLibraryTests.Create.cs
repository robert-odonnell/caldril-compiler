using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// A library that exports the profile's 'create' beside its native interfaces (profile section 8.9).
public sealed partial class NativeLibraryTests
{
    private const string Sample = """
        /** The root of the modelling API.
         * @library sample.modelling
         * @namespace Sample */
        export interface IModelling { box(width: number): string; }
        """;

    private static Task<TypeScriptLibrary> SampleAsync(string exports = "export { create };") =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@sample", [], ("modelling.ts", Sample + "\n" + exports));

    private static async Task<List<string>> RunAsync(TypeScriptLibrary[] libraries, string source, params (string Path, string Text)[] others)
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(libraries, source, machine =>
        {
            var modelling = new RillNativeLibrary("sample.modelling", 1);
            modelling.Interface("IModelling", create: call => call.Return(call.NewHost(call.ResultType, 7)))
                .Method("IModelling.box", call =>
                {
                    lines.Add(FormattableString.Invariant($"box {call.Argument(1).AsDouble()} of {call.HostId(call.Argument(0))}"));
                    call.Return(call.NewString("made"));
                }, slots: "s:od");
            machine.RegisterNatives(modelling, 0);
        }, others);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        return lines;
    }

    // The native library exports its interface and the factory used to create a handle.
    // spec: CMP-SOURCE-005(6), CMP-NATIVE-001(1)
    [Fact]
    public async Task AProgramImportsCreateBesideTheInterface() =>
        Assert.Equal(["box 2 of 7", "box 4 of 7"], await RunAsync([await SampleAsync()], """
            import { create, type IModelling } from '@sample/modelling';
            const m = create<IModelling>();
            if (m.box(2) === "made") m.box(4);
            """));

    // Each part takes its own handle at the top level. The parts can initialize in either order
    // (section 8.5).
    // spec: TypeScript profile section 8.5
    [Fact]
    public async Task EachPartOfAProjectTakesItsOwnHandle()
    {
        static (string, string) Part(string path, int width) => (path, $$"""
            import { create, type IModelling } from '@sample/modelling';
            const model = create<IModelling>();
            export function build(): string { return model.box({{width}}); }
            """);
        Assert.Equal(["box 1 of 7", "box 2 of 7"], await RunAsync([await SampleAsync()], """
            import { build as j } from "./j.ts";
            import { build as k } from "./k.ts";
            j();
            k();
            """, Part("j.ts", 1), Part("k.ts", 2)));
    }

    // Section 8.2. An interface is imported beside 'create' without 'type'.
    [Fact]
    public async Task TheInterfaceBesideCreateNeedsNoMark()
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [(await SampleAsync()).Module],
            ("app.ts", "import { create, IModelling } from '@sample/modelling';\ncreate<IModelling>().box(2);"));
        Assert.Empty(compiled.Diagnostics.Items);
    }

    // Every name is the global itself, so each makes the one factory import.
    [Theory]
    [InlineData("export { create as open };", "import { open, type IModelling } from '@sample/modelling';\nopen<IModelling>().box(1);")]
    [InlineData("export { create as open };", "import { open as make, type IModelling } from '@sample/modelling';\nmake<IModelling>().box(1);")]
    [InlineData("export { create };", "import * as k from '@sample/modelling';\nk.create<k.IModelling>().box(1);")]
    [InlineData("export { create };", "import { create as open, type IModelling } from 'Second/api';\nopen<IModelling>().box(1);")]
    [InlineData("export { create };", "import { again, type IModelling } from 'Second/api';\nagain<IModelling>().box(1);")]
    [InlineData("export { create };", "import { kernel } from 'Second/api';\nkernel.create<kernel.IModelling>().box(1);")]
    public async Task CreateKeepsItsMeaningUnderEveryName(string exports, string source)
    {
        var sample = await SampleAsync(exports);
        TypeScriptLibrary[] libraries = [sample];
        if (source.Contains("Second", StringComparison.Ordinal))
            libraries = [sample, await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Second", [sample], ("api.ts", """
                import { create as local } from "@sample/modelling";
                export * from "@sample/modelling";
                export * as kernel from "@sample/modelling";
                export { local as again };
                """))];
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [.. libraries.Select(static library => library.Module)], ("app.ts", source));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(["", "IModelling.box"], compiled.Image!.Imports.OfType<ModuleImport.Native>().Select(static native => native.Symbol).Order(StringComparer.Ordinal));
        Assert.Equal(["box 1 of 7"], await RunAsync(libraries, source));
    }

    [Theory]
    [InlineData("import { create } from '@sample/modelling';\nconst c = create;", "'create' can only be called")]
    [InlineData("import { create as open } from '@sample/modelling';\nconst c = open;", "'create' can only be called")]
    [InlineData("import { create as open } from '@sample/modelling';\nconst c = { open };", "'create' can only be called")]
    [InlineData("import * as k from '@sample/modelling';\nconst c = k.create;", "'create' can only be called")]
    [InlineData("import * as k from '@sample/modelling';\nk['create']<k.IModelling>();", "'create' can only be called")]
    [InlineData("import * as k from '@sample/modelling';\nk?.create<k.IModelling>();", "'create' can only be called")]
    [InlineData("import * as k from '@sample/modelling';\nconst { create: c } = k;", "'create' can only be called")]
    [InlineData("import { create as open } from '@sample/modelling';\nopen<{ x: number }>();", "makes the host's handle of one native interface")]
    [InlineData("import type { create, IModelling } from '@sample/modelling';\ncreate<IModelling>();", "cannot be used as a value")]
    public async Task AnImportedCreateIsOnlyCalled(string source, string message)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [(await SampleAsync()).Module], ("app.ts", source));
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }
}
