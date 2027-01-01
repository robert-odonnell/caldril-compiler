using System.Collections.Immutable;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Projects;

// One file of the program being compiled: a single source, or one of a TypeScript project's
// files (27-modules.md sections 3 and 4).
internal sealed class ProjectFile(int index, string path, string text, SourceFile file, bool isProgram, ImmutableArray<string> @namespace)
{
    // Its place in the manifest's `files:` list.
    public int Index { get; } = index;

    // Its project-relative path, `/`-separated, as the manifest spells it.
    public string Path { get; } = path;

    public string Text { get; } = text;

    public SourceFile File { get; } = file;

    // The program file: its top-level code is the module's entry, `main`, which runs once, last.
    public bool IsProgram { get; } = isProgram;

    // The RMOD namespace of its declarations: [path] in a project, [] for a single source.
    public ImmutableArray<string> Namespace { get; } = @namespace;

    public override string ToString() => Path;
}

// The source files and their resolved import specifiers.
internal sealed class ProjectLayout
{
    private readonly Dictionary<SourceFile, ProjectFile> byFile = new(ReferenceEqualityComparer.Instance);

    public ProjectLayout(string moduleName, ImmutableArray<ProjectFile> files, bool isSingleSource, ImmutableArray<string> referenceIdentities)
    {
        ModuleName = moduleName;
        Files = files;
        IsSingleSource = isSingleSource;
        ReferenceIdentities = referenceIdentities;
        foreach (var file in files)
            byFile.Add(file.File, file);
        Program = files.FirstOrDefault(static file => file.IsProgram);
    }

    public string ModuleName { get; }

    public ImmutableArray<ProjectFile> Files { get; }

    // A single source compiled alone (`caldril-compile --lang typescript app.ts`): the program file, in
    // the root namespace, with bare specifiers resolved against the linked modules.
    public bool IsSingleSource { get; }

    // The module identities the manifest's references name.
    public ImmutableArray<string> ReferenceIdentities { get; }

    // The program file, or null for a library (a project without `main:`).
    public ProjectFile? Program { get; }

    public bool IsPublishing => !IsSingleSource && Program is null;

    public Dictionary<Node, ProjectFile> Resolved { get; } = new(ReferenceEqualityComparer.Instance);

    // Each specifier that names no module of the project, with what the project offers instead: the error is the checker's
    // (TS2307 and its kin), and carries this as its note. One that names a module the program cannot link is a link error
    // (CheckerTypes.ReportCheckedDiagnostics).
    public Dictionary<Node, ImportProblem> Unresolved { get; } = new(ReferenceEqualityComparer.Instance);

    // The files the module's initializer constructs, in order (ConstructionPlan.cs): every
    // file but the program file, which `main` constructs.

    public ProjectFile? FileOf(SourceFile? file) => file is not null && byFile.TryGetValue(file, out var found) ? found : null;

    public ProjectFile? FileOf(Node node) => FileOf(Utilities.GetSourceFileOfNode(node));

    // The file a module specifier names: a file of the project, or a linked
    // library's file (from a program file or another library file).
    internal Dictionary<SourceFile, string>? HilScopes { get; set; }

    public SourceFile? Resolve(Node specifier) =>
        Resolved.TryGetValue(specifier, out var file) ? file.File : null;
}
