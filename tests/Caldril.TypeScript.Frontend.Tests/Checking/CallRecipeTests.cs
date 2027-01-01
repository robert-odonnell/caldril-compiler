using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class CallRecipeTests
{
    private static (Checker Checker, SourceFile File) Bind(string source)
    {
        var diagnostics = new DiagnosticBag();
        var options = new CompilerOptions { Strict = true, ExperimentalDecorators = true };
        var parsed = ParsedSources.Parse([new("call.ts", source)], diagnostics, options);
        Assert.False(diagnostics.HasErrors);
        parsed.Bind();
        return (new Checker(parsed.Files, options), Assert.Single(parsed.Files));
    }

    [Fact]
    public void ArityReadsOnlyDeclarationsAndDefaultsCanReferToEarlierArguments()
    {
        var (checker, file) = Bind("declare function f<A, B = A, C = B>(): C;");
        var signature = checker.GetSignatureFromDeclaration(Assert.Single(file.Statements()));
        var parameters = signature.TypeParameters!;
        var arity = Checker.GetTypeArgumentArity(parameters);
        Assert.False(arity.Accepts(0));
        Assert.True(arity.Accepts(1));
        Assert.True(arity.Accepts(2));
        Assert.True(arity.Accepts(3));
        Assert.False(arity.Accepts(4));
        Assert.All(parameters, parameter => Assert.Null(parameter.AsTypeParameter().ResolvedDefaultType));
        var supplied = new List<CheckerType> { checker.NumberType };
        var filled = checker.FillMissingTypeArguments(supplied, parameters, false);
        Assert.Single(supplied);
        Assert.Equal([checker.NumberType, checker.NumberType, checker.NumberType], filled);
        Assert.Same(filled, checker.FillMissingTypeArguments(filled, parameters, false));
    }

    [Fact]
    public void MissingRequiredTypeArgumentsRecoverAccordingToTheLanguage()
    {
        var checker = new Checker([], new CompilerOptions { Strict = true });
        var parameter = checker.NewTypeParameter(null);
        Assert.Same(checker.UnknownType, Assert.Single(checker.FillMissingTypeArguments(null, [parameter], false)));
        Assert.Same(checker.AnyType, Assert.Single(checker.FillMissingTypeArguments(null, [parameter], true)));
        Assert.True(Checker.GetTypeArgumentArity(null).Accepts(0));
        Assert.False(Checker.GetTypeArgumentArity(null).Accepts(1));
    }

    [Theory]
    [InlineData("interface Box<T> {}", 2314)]
    [InlineData("type Box<T> = T;", 2314)]
    [InlineData("interface Box<T, U = T> {}", 2707)]
    [InlineData("type Box<T, U = T> = U;", 2707)]
    public void ReferencesRequireExplicitArgumentsWhenThereIsNoInference(string declaration, int code)
    {
        var (checker, file) = Bind(declaration + " type Missing = Box;");
        Assert.Equal(code, Assert.Single(checker.GetDiagnostics(file)).Code);
    }

    [Theory]
    [InlineData("declare const f: any; f<string>(missing);", new int[] { 2347, 2304 })]
    [InlineData("declare const f: any; f`value ${missing}`;", new int[] { 2304 })]
    [InlineData("declare const f: any; @f class C {}", new int[] { })]
    [InlineData("class C {} C(missing);", new int[] { 2348, 2304 })]
    [InlineData("unknownCallee(missing);", new int[] { 2304, 2304 })]
    public void UntypedAndErroneousTargetsStillVisitArgumentsInOrder(string source, int[] codes)
    {
        var (checker, file) = Bind(source);
        Assert.Equal(codes, checker.GetDiagnostics(file).Select(error => error.Code));
    }

    [Fact]
    public void ContextualRetryUsesTheInferredTupleAndExplicitInstantiationRechecksArity()
    {
        var (checker, file) = Bind("""
            interface Array<T> { length: number; [i: number]: T }
            declare function pass<T extends unknown[]>(fn: (...args: T) => void, ...args: T): void;
            pass((x, y) => {}, 1, "ok");
            pass<[number, string]>((x, y) => {}, 1);
            """);
        Assert.Equal(2554, Assert.Single(checker.GetDiagnostics(file)).Code);
    }

    [Theory]
    [InlineData("declare function f(x: string): void;", 2345)]
    [InlineData("declare function f(x: string): void; declare function f(x: number): void;", 2769)]
    public void FailedProbesReportOnlyTheFinalApplicabilityDiagnostic(string overloads, int expected)
    {
        var (checker, file) = Bind(overloads + " f(false);");
        Assert.Equal(expected, Assert.Single(checker.GetDiagnostics(file)).Code);
    }
}
