using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

// A reference is an object on disk. Only the finished program runs in the VM.
internal sealed record TypeScriptLibrary(string Name, ObjectLibrary Module, string Path)
{
    public BuiltModule AsReference => new(Module, Path);
}

// A module a test built, and where it wrote it.
internal sealed record BuiltModule(ObjectLibrary Module, string Path);

// spec: CMP-HIL-007(4). Every caller chooses one writer, including for dependencies.
internal enum TestLevel { Level2 = 2, Level3, Level4 }

internal static class TypeScriptProjects
{
    private static readonly string Root = TestDirectories.Shared("projects");

    internal static TypeScriptCompilation Compile(TestLevel level, TypeScriptProject project, CancellationToken? cancellation = null) => level switch
    {
        TestLevel.Level4 => Toolchain.CompileAtLevel(Toolchain.Level4.Value, project, cancellation),
        TestLevel.Level3 => Toolchain.CompileAtLevel(Toolchain.Level3.Value, project, cancellation),
        TestLevel.Level2 => Toolchain.CompileAtLevel(Toolchain.Level2.Value, project, cancellation),
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    public static async Task<TypeScriptCompilation> CompileAsync(TestLevel level, string name, string? main, ObjectLibrary[] references, params (string Path, string Text)[] files) =>
        Compile(level, new TypeScriptProject(
            name,
            [.. files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))],
            main,
            [.. references])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        });

    // A library contains HIL. Select its exported functions as roots when
    // a test needs to run an entry or inspect the emitted instructions.
    internal static async Task<TypeScriptCompilation> LinkHostAsync(TestLevel level, string name,
        ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<string> entries = default)
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var library = Compile(level, new TypeScriptProject(name, files, null, []) { RuntimeLibrary = runtime });
        Assert.True(library.Succeeded, Describe(library));
        var host = Compile(level, new TypeScriptProject(name, [], null, [library.Library!])
        {
            RuntimeLibrary = runtime,
            Host = new(name, entries),
        });
        Assert.True(host.Succeeded, Describe(host));
        return host;
    }

    // A library project, compiled and written to disk; its compilation must succeed.
    public static async Task<TypeScriptLibrary> LibraryAsync(TestLevel level, string name, TypeScriptLibrary[] references, params (string Path, string Text)[] files)
    {
        var compilation = await CompileAsync(level, name, null, [.. references.Select(static reference => reference.Module)], files);
        Assert.True(compilation.Succeeded, Describe(compilation));
        var bytes = compilation.Library!.Bytes;
        var directory = Directory.CreateDirectory(System.IO.Path.Combine(Root, $"{name.Replace('/', '-')}-{Guid.NewGuid():N}")).FullName;
        var path = System.IO.Path.Combine(directory, name.Replace('/', '-') + ".rhil");
        await File.WriteAllBytesAsync(path, bytes);
        return new TypeScriptLibrary(name, ObjectLibrary.Read(bytes), path);
    }

    // The VM must be able to run this image on its own.
    public static async Task<ToolRun> RunAsync(TestLevel level, TypeScriptLibrary[] references, (string Path, string Text)[] files, [CallerMemberName] string test = "", string? expectedTrap = null)
    {
        var compilation = await CompileAsync(level, "app", "app.ts", [.. references.Select(static reference => reference.Module)], files);
        Assert.True(compilation.Succeeded, Describe(compilation));
        return await Toolchain.RunImageAsync(compilation.Image!, test, [], expectedTrap: expectedTrap);
    }

    public static string Describe(TypeScriptCompilation compilation) =>
        string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(diagnostic =>
            $"{(diagnostic.Span.Source.Value is var id && id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] : "?")}: " +
            $"{(diagnostic.ExternalCode is { } code ? code + ": " : "")}{diagnostic.Message}"));

    public static ImmutableArray<string> Messages(TypeScriptCompilation compilation) =>
        [.. compilation.Diagnostics.Items.Select(static diagnostic => (diagnostic.ExternalCode is { } code ? code + ": " : "") + diagnostic.Message)];
}
