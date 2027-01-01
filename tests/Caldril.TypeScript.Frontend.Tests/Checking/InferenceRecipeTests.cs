using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Query bound declarations directly without an upstream checkout, project compilation or VM.
[Trait("Area", "FrontendRecipes")]
public sealed class InferenceRecipeTests
{
    private static (Checker Checker, SourceFile File) Bind(string source)
    {
        var options = new CompilerOptions { Strict = true, Target = "ESNext" };
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("recipes.ts", source)], diagnostics, options);
        Assert.False(diagnostics.HasErrors);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        return (new Checker([file], options), file);
    }

    [Fact]
    public void AnnotatedAndMeasuredParametersKeepDeclarationOrder()
    {
        var (checker, file) = Bind("""
            interface Mixed<in A, out B, in out C, D, E, F, G> {
                read(): D;
                write: (value: E) => void;
                update: (value: F) => F;
            }
            """);
        var type = checker.GetDeclaredTypeOfSymbol(Assert.Single(file.Statements()).Symbol()!);
        var measured = checker.GetVariances(type);
        Assert.Equal([
            VarianceFlags.Contravariant, VarianceFlags.Covariant, VarianceFlags.Invariant,
            VarianceFlags.Covariant, VarianceFlags.Contravariant, VarianceFlags.Invariant, VarianceFlags.Independent,
        ], measured);
        Assert.Same(measured, checker.GetVariances(type));
    }

    [Theory]
    [InlineData("A", false)]
    [InlineData("B", false)]
    [InlineData("A", true)]
    [InlineData("B", true)]
    public void CircularVarianceRespectsTheRelationFromEitherEntry(string entry, bool strictFirst)
    {
        var (checker, file) = Bind($$"""
            interface A<T> { next: B<T>; get(): T; set(value: T): void }
            interface B<T> { next: A<T>; get(): T; set(value: T): void }
            type Narrow = {{entry}}<"narrow">;
            type Wide = {{entry}}<string>;
            """);
        CheckerType Declared(string name) =>
            checker.GetDeclaredTypeOfSymbol(file.Statements().Single(node => node.Name()?.Text == name).Symbol()!);

        var narrow = Declared("Narrow");
        var wide = Declared("Wide");
        bool Strict() => checker.IsTypeProfileAssignableTo(narrow, wide, ProfileRules.MethodParameters);
        if (strictFirst)
            Assert.False(Strict());
        Assert.True(checker.IsTypeAssignableTo(narrow, wide));
        Assert.False(Strict());
        Assert.True(checker.IsTypeProfileAssignableTo(narrow, wide, ProfileRules.None));
        Assert.False(Strict());
        Assert.True(checker.IsTypeAssignableTo(narrow, wide));
        foreach (var name in new[] { "A", "B" })
            Assert.Equal(VarianceFlags.Covariant, Assert.Single(checker.GetVariances(Declared(name))));
    }

    [Theory]
    [InlineData("instance", "shared")]
    [InlineData("#instance", "#shared")]
    public void FirstNonNullableStaticExitMatchesTheConstructor(string instance, string shared)
    {
        var (checker, file) = Bind($$"""
            class Example {
                {{instance}};
                static {{shared}};
                constructor() { this.{{instance}} = 42; }
                static { this.{{shared}} = null; }
                static { this.{{shared}} = 42; }
                static { this.{{shared}} = "later"; }
            }
            """);
        var members = Assert.Single(file.Statements()).Members();
        Assert.Same(checker.NumberType, checker.GetTypeOfSymbol(members[0].Symbol()!));
        Assert.Same(checker.NumberType, checker.GetTypeOfSymbol(members[1].Symbol()!));
    }

    [Fact]
    public void NullableOnlyExitsReportEachImplicitAnyOnceInSourceOrder()
    {
        var (checker, file) = Bind("""
            class Example {
                instance;
                static shared;
                constructor() { this.instance = null; }
                static { this.shared = null; }
                static { this.shared = undefined; }
            }
            """);
        var errors = checker.GetDiagnostics(file).Where(d => d.Code == 7008);
        Assert.Equal(["instance", "shared"], errors.Select(d => file.SourceText[d.Pos..d.End]));
    }

    [Fact]
    public void InferredTrueBranchAndDirectFalseChildPreserveTheirMappers()
    {
        var (checker, file) = Bind("""
            type Leaf<T> = T extends { inner: infer U } ? Leaf<U> : T extends string ? T : 0;
            type Result = Leaf<{ inner: { inner: "value" | 1 } }>;
            """);
        var result = checker.GetDeclaredTypeOfSymbol(file.Statements()[1].Symbol()!);
        var expected = checker.GetUnionType([checker.GetStringLiteralType("value"), checker.GetNumberLiteralType(0)]);
        Assert.True(checker.IsTypeIdenticalTo(expected, result));
    }

    [Theory]
    [InlineData(999, false)]
    [InlineData(1000, true)]
    public void TailRecursionChargesEachAliasExactlyOnce(int steps, bool exhausted)
    {
        var (checker, file) = Bind($$"""
            type Strip<T> = T extends `x${infer R}` ? Strip<R> : T;
            type Result = Strip<"{{new string('x', steps)}}end">;
            """);
        var errors = checker.GetDiagnostics(file);
        if (exhausted)
            Assert.Single(errors, error => error.Code == 2589);
        else
        {
            Assert.DoesNotContain(errors, error => error.Code == 2589);
            Assert.Same(checker.GetStringLiteralType("end"), checker.GetDeclaredTypeOfSymbol(file.Statements()[1].Symbol()!));
        }
    }

    [Fact]
    public void FalseBranchTailAlsoStopsAtTheRecursionLimit()
    {
        var (checker, file) = Bind("""
            type Loop<T> = T extends string ? T : Loop<T>;
            type Result = Loop<1>;
            """);
        Assert.Single(checker.GetDiagnostics(file), error => error.Code == 2589);
    }

    [Theory]
    [InlineData("Known")]
    [InlineData("Structural")]
    public void AsyncIterationAwaitsOnlyOutputValuesOfTheSyncFallback(string source)
    {
        var (checker, file) = Bind("""
            declare const Symbol: { readonly iterator: "sync"; readonly asyncIterator: "async" };
            interface Promise<T> { value: T }
            interface Iterable<Y, R, N> {}
            interface Iterator<Y, R, N> {}
            type Known = Iterable<Promise<number>, Promise<string>, Promise<number>>;
            interface Structural { sync(): Iterator<Promise<number>, Promise<string>, Promise<number>> }
            """);
        var type = checker.GetDeclaredTypeOfSymbol(file.Statements().Single(node => node.Name()?.Text == source).Symbol()!);
        var sync = checker.GetIterationTypesOfIterable(type, IterationUse.ForOf, null);
        Assert.Same(checker.NumberType, checker.GetPromisedTypeOfPromise(sync.YieldType!));
        Assert.Same(checker.StringType, checker.GetPromisedTypeOfPromise(sync.ReturnType!));
        Assert.False(checker.GetIterationTypesOfIterable(type, IterationUse.AsyncGeneratorReturnType, null).HasTypes());
        var expected = new IterationTypes(checker.NumberType, checker.StringType, sync.NextType);
        Assert.Equal(expected, checker.GetIterationTypesOfIterable(type, IterationUse.ForAwaitOf, null));
        Assert.Equal(expected, checker.GetIterationTypesOfIterable(type, IterationUse.AsyncYieldStar, null));
        Assert.Equal(sync, checker.GetIterationTypesOfIterable(type, IterationUse.ForOf, null));
    }

    [Fact]
    public void AsyncProbePrecedesSyncWhenBothMethodsArePresent()
    {
        var (checker, file) = Bind("""
            declare const Symbol: { readonly iterator: "sync"; readonly asyncIterator: "async" };
            interface Iterator<Y, R, N> {}
            interface AsyncIterator<Y, R, N> {}
            interface Both {
                sync(): Iterator<number, string, boolean>;
                async(): AsyncIterator<string, number, boolean>;
            }
            """);
        var type = checker.GetDeclaredTypeOfSymbol(file.Statements()[^1].Symbol()!);
        Assert.Same(checker.StringType, checker.GetIterationTypesOfIterable(type, IterationUse.ForAwaitOf, null).YieldType);
        Assert.Same(checker.NumberType, checker.GetIterationTypesOfIterable(type, IterationUse.ForOf, null).YieldType);
    }

    [Fact]
    public void DeclarationOrderPrecedesSymbolNamesAndMissingDeclarationsSortLast()
    {
        var checker = new Checker([], new CompilerOptions { Strict = true });
        var parent = new Node(Kind.Block, 0, 20);
        var first = new Symbol(SymbolFlags.Function, "z") { Declarations = [new Node(Kind.FunctionDeclaration, 1, 8) { Parent = parent }] };
        var second = new Symbol(SymbolFlags.Function, "a") { Declarations = [new Node(Kind.FunctionDeclaration, 10, 16) { Parent = parent }] };
        var missing = new Symbol(SymbolFlags.Function, "a") { Declarations = [] };
        Assert.True(checker.CompareSymbols(first, second) < 0);
        Assert.True(checker.CompareSymbols(first, missing) < 0);
        Assert.True(checker.CompareSymbols(missing, second) > 0);
        Assert.True(checker.CompareSymbols(missing, null) < 0);

        InstantiationExpressionType Instantiation(Symbol? symbol) => new()
        {
            Checker = checker, Flags = TypeFlags.Object, ObjectFlags = ObjectFlags.InstantiationExpressionType, Symbol = symbol,
        };
        Assert.True(Checker.CompareTypes(Instantiation(first), Instantiation(second)) < 0);
        Assert.True(Checker.CompareTypes(Instantiation(first), Instantiation(null)) < 0);
        Assert.True(Checker.CompareTypes(Instantiation(null), Instantiation(first)) > 0);
    }
}
