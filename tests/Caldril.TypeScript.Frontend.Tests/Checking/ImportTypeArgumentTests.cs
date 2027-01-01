namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportTypeArgumentTests
{
    private const string Library = """
        export interface Box<T> { value: T }
        export interface Constrained<T extends number> { value: T }
        """;

    // Reduced from compiler/declarationEmitIsolatedDeclarationErrorNotEmittedForNonEmittedFile.ts.
    [Fact]
    public void ImportTypeResolvesDeferredIndexWhenInstantiated()
    {
        const string source = """
            type Wrapped<T> = import('./lib').Box<T['ctx']>;
            declare const box: Wrapped<{ ctx: number }>;
            const value = box.value;
            """;
        var result = TypeScriptCompiler.Analyze([new("main.ts", source), new("lib.ts", Library)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("main.ts", source.IndexOf("value", StringComparison.Ordinal))?.Display);
    }

    [Theory]
    [InlineData("import type { Box } from './lib'; type Wrapped<T> = Box<T['ctx']>;", "TS2536", "T['ctx']")]
    [InlineData("type Wrapped = import('./lib').Constrained<string>;", "TS2344", "string")]
    [InlineData("type Wrapped = import('./lib').Box<Missing>;", "TS2304", "Missing")]
    public void OrdinaryReferencesAndInvalidImportArgumentsStillReportErrors(string source, string code, string text)
    {
        var result = TypeScriptCompiler.Analyze([new("main.ts", source), new("lib.ts", Library)]);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(text, source[error.Span.Start..error.Span.End]);
    }
}
