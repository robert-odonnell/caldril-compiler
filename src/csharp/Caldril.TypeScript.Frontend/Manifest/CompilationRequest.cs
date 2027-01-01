using System.Collections.Immutable;

namespace Caldril.Compiler.Driver;

public sealed record CompilationRequest(
    CompilerInput Input,
    string? OutputPath,
    ImmutableArray<string> ReferencePaths,
    CompilationOptions Options);
