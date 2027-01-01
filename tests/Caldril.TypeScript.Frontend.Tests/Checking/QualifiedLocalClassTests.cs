using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class QualifiedLocalClassTests
{
    private static (Checker Checker, Node Creation) Check(string source, string module = "")
    {
        var diagnostics = new DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([
            new("/lib.d.ts", "interface Array<T> { [index: number]: T; length: number }"),
            new("/factory.ts", module), new("/main.ts", source),
        ], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        var checker = new Checker(program.Files, new CompilerOptions { Target = "ES2015", Strict = true },
            moduleHost: new(specifier => specifier.Text == "./factory" ? program.Files[1] : null));
        var file = program.Files[2];
        Assert.Empty(checker.GetDiagnostics(file));
        return (checker, Assert.Single(TypeWriter.Nodes(file), n => n.Kind == Kind.NewExpression));
    }

    // conformance/classes/mixinClassesAnonymous.ts and compiler/mixinIntersectionIsValidbaseType.ts
    [Theory]
    [InlineData("function Tagged<T extends Constructor>(Super: T) { class Item extends Super {} return Item; }",
        "Tagged", "Tagged.Item")]
    [InlineData("const Printable = <T extends Constructor>(Super: T) => class extends Super {};",
        "Printable", "Printable.(Anonymous class)")]
    public void MixinConstructorAndPrototypeUseTheSameQualifier(string source, string owner, string expected)
    {
        var (checker, creation) = Check($$"""
            class Base {}
            type Constructor = new (...args: any[]) => {};
            {{source}}
            const Mixed = {{owner}}(Base);
            const value = new Mixed();
            """);
        var ctor = checker.GetTypeAtLocation(creation.Expression()!);
        Assert.Equal("{ new (...args: any[]): " + expected + "; prototype: " + expected + "; } & typeof Base",
            checker.TypeToString(ctor, creation, TypeFormatFlags.NoTruncation));
        Assert.Equal("new (): " + expected + " & Base", checker.SignatureToString(checker.GetResolvedSignatureAt(creation)));
    }

    private const string Factory = """
        function factory<A>(x: A) {
            class Box<B> { outer = x; constructor(public inner: B) {} }
            return Box;
        }
        """;

    // conformance/types/localTypes/localTypes3.ts
    [Fact]
    public void OnlyHoverIncludesTheOuterInstantiation()
    {
        var (checker, creation) = Check(Factory + "const BoxType = factory<number>(1); const item = new BoxType<string>('s');");
        var type = checker.GetTypeAtLocation(creation);
        Assert.Equal("factory.Box<string>", checker.TypeToString(type, creation, TypeFormatFlags.None));
        Assert.Equal("factory<number>.Box<string>", checker.TypeToString(type, creation, TypeFormatFlags.UseInstantiationExpressions));
    }

    [Fact]
    public void ImportTypeRetainsOnlyTheFinalArgumentsEvenForHover()
    {
        var (checker, creation) = Check("import { BoxType } from './factory'; const item = new BoxType<string>('s');",
            "export " + Factory + "export const BoxType = factory<number>(1);");
        var type = checker.GetTypeAtLocation(creation);
        Assert.Equal("import(\"./factory\").factory.Box<string>",
            checker.TypeToString(type, creation, TypeFormatFlags.UseInstantiationExpressions));
    }
}
