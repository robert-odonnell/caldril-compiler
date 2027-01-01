using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SymbolLocationTests
{
    private static (Checker Checker, SourceFile File) Check(string source, string library = "", string path = "use.ts")
    {
        var diagnostics = new DiagnosticBag();
        var options = new CompilerOptions();
        var program = ParsedSources.ParseForAnalysis([new("lib.ts", library), new(path, source)], diagnostics, options);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        var checker = new Checker(program.Files, options,
            moduleHost: new(specifier => specifier.Text == "./lib" ? program.Files[0] : null));
        checker.GetDiagnostics(program.Files[1]);
        return (checker, program.Files[1]);
    }

    [Fact]
    public void NewTargetInheritsTheConstructorOrOrdinaryFunctionAcrossArrows()
    {
        var (checker, file) = Check("""
            class Box { constructor() { const get = () => new.target; } }
            function make() { const copy = new.target; }
            """);
        var targets = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.MetaProperty).ToArray();
        Assert.Equal(2, targets.Length);
        Assert.Equal("typeof Box", checker.TypeToString(checker.GetTypeAtLocation(targets[0])));
        Assert.Equal("Box", checker.GetSymbolAtLocationOf(targets[0])?.Name);
        Assert.Equal("make", checker.GetSymbolAtLocationOf(targets[1])?.Name);
        Assert.All(targets, target => Assert.Same(checker.GetSymbolAtLocationOf(target), checker.GetSymbolAtLocationOf(target.Name()!)));
    }

    [Fact]
    public void NewTargetOutsideAFunctionReportsTheEntireExpression()
    {
        const string source = "const x = new.target;";
        var (checker, file) = Check(source);
        var error = Assert.Single(checker.GetDiagnostics(file), d => d.Code == 17013);
        Assert.Equal(source.IndexOf("new.target", StringComparison.Ordinal), error.Pos);
        Assert.Equal(source.Length - 1, error.End);
    }

    [Fact]
    public void ImportMetaHasAnInterfaceTypeAndASharedSyntheticMember()
    {
        var (checker, file) = Check("const a = import.meta; const b = import.meta;", "interface ImportMeta { url: string; }");
        var expressions = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.MetaProperty).ToArray();
        Assert.Equal(2, expressions.Length);
        Assert.Equal("ImportMeta", checker.GetSymbolAtLocationOf(expressions[0])?.Name);
        var member = checker.GetSymbolAtLocationOf(expressions[0].Name()!);
        Assert.NotNull(member);
        Assert.Equal("meta", member.Name);
        Assert.Equal("ImportMetaExpression", member.Parent?.Name);
        Assert.Null(member.Declarations);
        Assert.Same(member, checker.GetSymbolAtLocationOf(expressions[1].Name()!));
    }

    [Fact]
    public void ModuleSpecifiersNavigateToTheModuleButAreNotNamedIndexEntries()
    {
        const string library = "export const value = 1;";
        const string source = """
            import { value } from './lib';
            export { value as v } from './lib';
            type Value = typeof import('./lib').value;
            const request = import('./lib');
            """;
        var (checker, file) = Check(source, library);
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind is Kind.StringLiteral or Kind.ImportType).ToArray();
        Assert.Equal(5, names.Length);
        var module = checker.GetSymbolAtLocationOf(names[0]);
        Assert.NotNull(module);
        Assert.Equal("lib.ts", Assert.IsType<SourceFile>(Assert.Single(module.Declarations!)).FileName);
        Assert.All(names, n => Assert.Same(module, checker.GetSymbolAtLocationOf(n)));

        var analysis = TypeScriptCompiler.Analyze([new("lib.ts", library), new("use.ts", source)]);
        Assert.Null(analysis.SymbolAt("use.ts", source.IndexOf("./lib", StringComparison.Ordinal)));
    }

    [Fact]
    public void DirectElementNamesHaveCheckerSymbolsAndTheIndexAlsoTracksParenthesizedNames()
    {
        const string source = "const obj = { prop: 1 }; obj['prop']; obj[('prop')];";
        var (checker, file) = Check(source);
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.StringLiteral).ToArray();
        Assert.Equal(2, names.Length);
        Assert.Equal("prop", checker.GetSymbolAtLocationOf(names[0])?.Name);
        Assert.Null(checker.GetSymbolAtLocationOf(names[1]));
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source)]);
        Assert.Equal("prop", analysis.SymbolAt("use.ts", source.LastIndexOf("prop", StringComparison.Ordinal))?.Name);
    }

    [Fact]
    public void WithSuppressesSemanticQueriesOnlyInsideItsBody()
    {
        var (checker, file) = Check("let v = 1; with ({}) { v; } v;");
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.Identifier && n.Text == "v").ToArray();
        Assert.Equal(3, names.Length);
        Assert.Null(checker.GetSymbolAtLocationOf(names[1]));
        Assert.True(checker.IsErrorTypeOf(checker.GetTypeAtLocation(names[1])));
        Assert.NotNull(checker.GetSymbolAtLocationOf(names[2]));
        Assert.Same(checker.GetSymbolAtLocationOf(names[0]), checker.GetSymbolAtLocationOf(names[2]));
    }

    [Fact]
    public void APrivateBrandTestNavigatesToThePrivateField()
    {
        var (checker, file) = Check("class C { #value = 1; has(o: object) { return #value in o; } }");
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.PrivateIdentifier).ToArray();
        Assert.Equal(2, names.Length);
        Assert.NotNull(checker.GetSymbolAtLocationOf(names[1]));
        Assert.Same(checker.GetSymbolAtLocationOf(names[0]), checker.GetSymbolAtLocationOf(names[1]));
    }

    [Fact]
    public void ReferencesToANamedDefaultExportUseTheExportSymbol()
    {
        var (checker, file) = Check("""
            declare module "bar" {
                var before: typeof func;
                export default function func(): typeof func;
                var after: typeof func;
            }
            """);
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.Identifier && n.Text == "func").ToArray();
        Assert.Equal(4, names.Length);
        var symbol = checker.GetSymbolAtLocationOf(names[1]);
        Assert.Equal(InternalSymbolName.Default, symbol?.Name);
        Assert.All(names, name => Assert.Same(symbol, checker.GetSymbolAtLocationOf(name)));
    }

    [Fact]
    public void JsxAttributeValuesAndTheirContextualIndexEntriesRemainDistinct()
    {
        const string source = "const view = <div title='hi' mode='bar' />;";
        const string library = """
            declare namespace JSX {
                interface Element {}
                interface IntrinsicElements { div: { title?: string; mode?: 'foo' | 'bar' } }
            }
            """;
        var (checker, file) = Check(source, library, "view.tsx");
        var names = SymbolLocator.Preorder(file).Where(n => n.Parent?.Kind == Kind.JsxAttribute && n.Kind == Kind.Identifier).ToArray();
        Assert.Equal(2, names.Length);
        Assert.All(names, name => Assert.Same(name.Parent, checker.GetSymbolAtLocationOf(name)?.ValueDeclaration));
        Assert.Equal("string", checker.TypeToString(checker.GetTypeAtLocation(names[0])));
        Assert.Equal("\"bar\"", checker.TypeToString(checker.GetTypeAtLocation(names[1])));

        var analysis = TypeScriptCompiler.Analyze([new("jsx.d.ts", library), new("view.tsx", source)], AnalysisFixtures.Jsx);
        var pos = source.IndexOf("title", StringComparison.Ordinal);
        Assert.Equal("jsx.d.ts", analysis.SymbolAt("view.tsx", pos)?.Key.Path);
        Assert.Equal("string | undefined", analysis.TypeAt("view.tsx", pos)?.Display);
    }

    [Fact]
    public void IntrinsicTagNamesUseLexicalExpressionTypesButIndexTheirAttributeType()
    {
        const string source = "const box = 42; const page = <box size={1}/>;";
        const string library = """
            declare namespace JSX {
                interface Element {}
                interface IntrinsicElements { box: { size: number } }
            }
            """;
        var (checker, file) = Check(source, library, "page.tsx");
        var tag = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.JsxSelfClosingElement).Expression()!;
        Assert.Equal("42", checker.TypeToString(checker.GetTypeAtLocation(tag)));
        Assert.Equal(Kind.PropertySignature, checker.GetSymbolAtLocationOf(tag)?.ValueDeclaration?.Kind);
        var analysis = TypeScriptCompiler.Analyze([new("jsx.d.ts", library), new("page.tsx", source)], AnalysisFixtures.Jsx);
        var pos = source.LastIndexOf("box", StringComparison.Ordinal);
        Assert.Equal("{ size: number; }", analysis.TypeAt("page.tsx", pos)?.Display);
        Assert.Equal("jsx.d.ts", analysis.SymbolAt("page.tsx", pos)?.Key.Path);
    }

    [Fact]
    public void IntrinsicNamesPreferDeclaredPropertiesAndOtherwiseUseTheStringIndexSignature()
    {
        var (checker, file) = Check("const view = <div><custom /></div>;", """
            declare namespace JSX {
                interface Element {}
                interface IntrinsicElements { div: {}; [name: string]: {} }
            }
            """, "view.tsx");
        var tags = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.Identifier && n.Text is "div" or "custom").ToArray();
        Assert.Equal(3, tags.Length);
        Assert.Equal("div", checker.GetSymbolAtLocationOf(tags[0])?.Name);
        Assert.Equal(Kind.IndexSignature, checker.GetSymbolAtLocationOf(tags[1])?.ValueDeclaration?.Kind);
        Assert.Same(checker.GetSymbolAtLocationOf(tags[0]), checker.GetSymbolAtLocationOf(tags[2]));
    }

    [Fact]
    public void MissingHeritageNamesHaveNoSymbolEvenWhenAnnotationsHavePlaceholders()
    {
        const string source = "interface View extends Missing.Base {} type A = Missing.Base;";
        var (checker, file) = Check(source);
        var names = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.QualifiedName).ToArray();
        Assert.Equal(2, names.Length);
        Assert.Null(checker.GetSymbolAtLocationOf(names[0]));
        Assert.Null(checker.GetSymbolAtLocationOf(names[0].RightSlot!));
        var placeholder = checker.GetSymbolAtLocationOf(names[1]);
        Assert.NotNull(placeholder);
        Assert.NotEqual(0, (int)(checker.GetCheckFlags(placeholder) & CheckFlags.Unresolved));
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source)]);
        Assert.Null(analysis.SymbolAt("use.ts", source.IndexOf("Base", StringComparison.Ordinal)));
        Assert.Null(analysis.SymbolAt("use.ts", source.LastIndexOf("Base", StringComparison.Ordinal)));
    }

    [Fact]
    public void UndeclaredPropertyNamesNavigateToTheirSharedIndexSignature()
    {
        var (checker, file) = Check("interface Bag { [key: string]: number } declare const x: Bag; x.a; x.b;");
        var accesses = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.PropertyAccessExpression).ToArray();
        Assert.Equal(2, accesses.Length);
        var member = checker.GetSymbolAtLocationOf(accesses[0]);
        Assert.NotNull(member);
        Assert.Equal(InternalSymbolName.Index, member.Name);
        Assert.Equal(Kind.IndexSignature, member.ValueDeclaration?.Kind);
        Assert.Same(member, checker.GetSymbolAtLocationOf(accesses[1].Name()!));
    }
}
