using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SignatureHelpTests
{
    private static (Checker Checker, SourceFile File, Node Call) Parse(string source)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("main.ts", source)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var call = Assert.Single(SymbolLocator.Preorder(file), node => node.Kind is Kind.CallExpression or Kind.NewExpression);
        return (new Checker([file], new CompilerOptions { Strict = true }), file, call);
    }

    [Theory]
    [InlineData("declare function f(x: number): void; f('x');")]
    [InlineData("declare class C { constructor(x: number); } new C('x');")]
    public void CandidatesDoNotReplaceTheOrdinaryCallCheck(string source)
    {
        var (checker, file, call) = Parse(source);
        var preview = checker.GetResolvedSignatureForSignatureHelp(call);
        Assert.Single(preview.Candidates);
        Assert.Null(checker.SignatureLinksOf(call).ResolvedSignature);
        Assert.DoesNotContain(checker.Diagnostics, d => d.Code == 2345);
        Assert.Single(checker.GetDiagnostics(file), d => d.Code == 2345);
        var checkedSignature = checker.GetResolvedSignatureAt(call);
        _ = checker.GetResolvedSignatureForSignatureHelp(call);
        Assert.Same(checkedSignature, checker.GetResolvedSignatureAt(call));
    }

    [Fact]
    public void ATrailingCommaRequestsAnotherParameterOnlyDuringSignatureHelp()
    {
        var (checker, file, call) = Parse("""
            declare function f(x: number): 1;
            declare function f(x: number, y: number): 2;
            f(1 /* end */,);
            """);
        var ordinary = checker.GetResolvedSignatureAt(call);
        Assert.Single(ordinary.Parameters);
        var help = checker.GetResolvedSignatureForSignatureHelp(call);
        Assert.Equal(2, help.Candidates.Count);
        Assert.Equal(2, help.Signature.Parameters.Count);
        Assert.Same(ordinary, checker.GetResolvedSignatureAt(call));
        Assert.Empty(checker.GetDiagnostics(file));
    }

    [Fact]
    public async Task PublicAnalysisAndCompilationCheckInvalidCallsNormally()
    {
        const string text = "function f(x: number): number { return x; } f('x');";
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2345");
        Assert.Equal("'x'", text[error.Span.Start..error.Span.End]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "test", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2345");
        Assert.Equal((error.Span.Start, error.Span.End), (diagnostic.Span.Start, diagnostic.Span.End));
    }

    // compiler/signatureHelpInferenceQueryOrder.ts at the pinned revision.
    // The editor first resolves each argument's candidates. The resulting
    // contextual callbacks change the inferred U during the later normal check.
    [Theory]
    [InlineData("default", "B", true)]
    [InlineData("editorfirst", "A", false)]
    public void EditorRequestsAffectInferenceThroughActualQueries(string checkOrder, string secondType, bool hasError)
    {
        const string text = """
            interface Array<T> { length: number; [n: number]: T; }
            function f<T, U>(y: T, y1: U, p: (z: U) => T, p1: (x: T) => U): [T, U] { return [y, p1(y)]; }
            interface A { a: A; }
            interface B extends A { b; }
            declare var a: A, b: B;
            var d = f(a, b, x => x, x => x);
            """;
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, strict = false },
            checkOrder,
            libs = Array.Empty<string>(),
            files = new[] { new { path = "/main.ts", text } },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(config));
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var call = Assert.Single(facts.GetProperty("signatures").EnumerateArray(), row => row[1].GetInt32() == text.Length - 1);
        Assert.Equal(secondType, call[5][1].GetString());
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 2741);
        Assert.Equal(hasError ? 1 : 0, errors.Count());
    }

    // compiler/unusedTypeParameterQueryOrder.ts, plus controls for a method
    // parameter and a returned arrow whose syntax is not used by hover.
    [Theory]
    [InlineData("default", "TUV")]
    [InlineData("editorfirst", "UV")]
    public void HoverResolvesOnlyReusedReturnTypeNames(string checkOrder, string expected)
    {
        const string text = """
            class A {
                f() { return <T>() => {}; }
                ordinary<U>() {}
                annotated(): () => void { return <V>() => {}; }
            }
            """;
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, noUnusedLocals = true, noUnusedParameters = true },
            checkOrder,
            libs = Array.Empty<string>(),
            files = new[] { new { path = "/main.ts", text } },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(config));
        Assert.Empty(result.GetProperty("files")[0].GetProperty("facts").GetProperty("errors").EnumerateArray());
        var names = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 6196)
            .Select(row => text[row[2].GetInt32()..row[3].GetInt32()]);
        Assert.Equal(expected, string.Concat(names));
    }
}
