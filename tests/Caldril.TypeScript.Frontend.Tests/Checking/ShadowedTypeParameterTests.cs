using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ShadowedTypeParameterTests
{
    private static string[] PrintedNames(string text, string name)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("test.ts", text, tree);
        Binder.BindSourceFile(file);
        var checker = new Checker([ProfileLibrary.Instance.File, file], new CompilerOptions { Strict = true });
        Assert.Empty(checker.GetDiagnostics(file));
        return TypeWriter.Nodes(file).Where(n => n.Kind == Kind.Identifier && n.Text == name)
            .Select(n => TypeWriter.Write(checker, file, n, false, static _ => 0)!.Type).ToArray();
    }

    [Fact]
    public void EachOverloadHasItsOwnScopeForGeneratedNames()
    {
        const string text = """
            declare function fx<T>(x: T): T;
            declare function fx<T>(x: T, n: number): T;
            declare function fx<T, U>(x: T, y: U): U;
            """;
        var names = PrintedNames(text, "fx");
        Assert.Equal("{ <T>(x: T): T; <T_1>(x: T_1, n: number): T_1; <T_1, U>(x: T_1, y: U): U; }", names[0]);
        Assert.Equal("{ <T_1>(x: T_1): T_1; <T>(x: T, n: number): T; <T_1, U>(x: T_1, y: U): U; }", names[1]);
    }

    [Fact]
    public void InferredMemberUsesTheInstantiatingScopesParameter()
    {
        const string text = """
            function make<T>(value: T) { return { value }; }
            type Payload<T> = ReturnType<typeof make<T>>;
            """;
        Assert.Equal(["{ value: T; }"], PrintedNames(text, "Payload"));
        Assert.Equal("<T_1>(value: T_1) => { value: T_1; }", PrintedNames(text, "make")[1]);
    }

    [Fact]
    public void ConditionalPredicatePreservesQualifiedNamesUntilSpecialization()
    {
        const string text = """
            declare function matches<T>(x: unknown): x is (
                T extends globalThis.Function ? T extends (abstract new () => infer U) ? U : never : T
            );
            const checkString = matches<new () => string>;
            """;
        Assert.Equal("<T>(x: unknown) => x is (T extends globalThis.Function ? T extends (abstract new () => infer U) ? U : never : T)",
            PrintedNames(text, "matches")[0]);
        Assert.Equal("(x: unknown) => x is string", PrintedNames(text, "checkString")[0]);
    }

    [Fact]
    public void ReusedAnnotationsRespectAllVisibleTypeParameterNames()
    {
        const string text = """
            declare function fn<T>(value: T): T;
            type Alias<T, T_1> = typeof fn<T>;
            """;
        Assert.Equal(["<T>(value: T) => T", "<T_2>(value: T_2) => T_2"], PrintedNames(text, "fn"));
    }
}
