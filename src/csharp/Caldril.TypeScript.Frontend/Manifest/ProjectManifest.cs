using System.Collections.Immutable;
using Caldril.Core;

namespace Caldril.Compiler.Driver;

public sealed record ProjectManifest(
    ModuleIdentity Module,
    string ProjectDirectory,
    ImmutableArray<string> SourceFiles,
    ImmutableArray<string> References)
{
    // `main:` (D2): the program file, one of SourceFiles, or null for a library.
    public string? MainFile { get; init; }
}
