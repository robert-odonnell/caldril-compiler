using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

public sealed class ExpandoAssignmentTests
{
    private static SourceFile Bind(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("a.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        return Assert.Single(parsed.Files);
    }

    [Fact]
    public void AssignmentDeclarationsUseTheExportedFunctionAndMergeInSourceOrder()
    {
        var file = Bind("f.x = 1; export function f() {} f[('x')] = 'hi';");
        var owner = file.Locals()!.Get("f")!.ExportSymbol!;
        var property = owner.Exports!.Get("x")!;
        Assert.Same(owner, property.Parent);
        Assert.Equal(SymbolFlags.Property | SymbolFlags.Assignment, property.Flags);
        var assignments = SymbolLocator.Preorder(file).Where(node => node.Kind == Kind.BinaryExpression).ToList();
        Assert.Equal(assignments, property.Declarations);
        Assert.Same(assignments[0], property.ValueDeclaration);
        Assert.All(assignments, assignment => Assert.Same(property, assignment.Symbol()));
    }

    [Fact]
    public void LaterNamespaceMembersTakePrecedenceOverAssignments()
    {
        var file = Bind("function f() {} f.x = 2; namespace f { export let x = 1; }");
        var property = file.Locals()!.Get("f")!.Exports!.Get("x")!;
        Assert.Equal(Kind.VariableDeclaration, Assert.Single(property.Declarations!).Kind);
        Assert.Null(Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.BinaryExpression).Symbol());
    }

    [Theory]
    [InlineData("let f = () => 0; f.x = 1;")]
    [InlineData("const f = {}; f.x = 1;")]
    [InlineData("function f() {} f.x += 1;")]
    [InlineData("function f() {} Object.defineProperty(f, 'x', {value: 1});")]
    [InlineData("function f() {} function g() { f.x = 1; }")]
    public void OrdinaryWritesAndJavaScriptPatternsDoNotDeclareProperties(string text)
    {
        var file = Bind(text);
        var expression = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind is Kind.BinaryExpression or Kind.CallExpression);
        Assert.Null(expression.Symbol());
    }

    [Theory]
    [InlineData("function f() {}")]
    [InlineData("const f = () => 1;")]
    [InlineData("const f = function() {};")]
    public async Task FunctionPropertiesHaveStableDeclarationsAndStayOutsideTheProfile(string definition)
    {
        var text = definition + " f.count = 1; const n = f.count;";
        TypeScriptSourceFile input = new("a.ts", text);
        var analysis = TypeScriptCompiler.Analyze([input]);
        Assert.Empty(analysis.Diagnostics.Items);
        var count = Assert.Single(analysis.Symbols, s => s.Name == "count");
        Assert.Equal("f.count", count.QualifiedName);
        Assert.Equal(TypeScriptSymbolKind.Property, count.Kind);
        Assert.Equal(text.IndexOf("count", StringComparison.Ordinal), Assert.Single(count.Declarations).Start);
        var use = text.LastIndexOf("count", StringComparison.Ordinal);
        Assert.Equal(use, Assert.Single(count.References).Start);
        Assert.Same(count, analysis.SymbolAt(input.Path, use));
        Assert.Equal("number", analysis.TypeAt(input.Path, use)?.Display);
        var level4 = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "p", input.Path, [], (input.Path, text));
        Assert.Null(level4.Image);
        var refusal = Assert.Single(level4.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.NotBuiltYet);
        Assert.Equal("f.count = 1", text[refusal.Span.Start..refusal.Span.End]);
        Assert.StartsWith("Caldril cannot yet compile a member of a Function.", refusal.Message, StringComparison.Ordinal);

        Assert.DoesNotContain(level4.Diagnostics.Items, d => d.Code == DiagnosticCode.InternalCompilerError);
    }

    [Fact]
    public void ExportedFunctionPropertiesKeepTheirTypesAcrossImports()
    {
        const string declaration = "export function A() { return 'A'; } export enum C { C } A.a = C;";
        const string consumer = "import { A } from './lib'; const value = A.a.C;";
        var analysis = TypeScriptCompiler.Analyze([new("lib.ts", declaration), new("use.ts", consumer)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var member = Assert.Single(analysis.Symbols, s => s.QualifiedName == "A.a");
        Assert.Equal(declaration.IndexOf("a = C", StringComparison.Ordinal), Assert.Single(member.Declarations).Start);
        var use = consumer.IndexOf("a.C", StringComparison.Ordinal);
        Assert.Same(member, analysis.SymbolAt("use.ts", use));
        Assert.Equal("typeof C", analysis.TypeAt("use.ts", use)?.Display);
    }

    [Fact]
    public void ComputedKeysAreDeferredUntilTheirLiteralTypesAreKnown()
    {
        const string text = "const key = 'x'; const f = () => 1; f[key] = 42; const result: number = f.x;";
        var file = Bind(text);
        var arrow = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.ArrowFunction);
        var exports = arrow.Symbol()!.Exports!;
        var assignment = Assert.Single(exports.Get(InternalSymbolName.AssignmentDeclaration)!.Declarations!);
        Assert.Equal(InternalSymbolName.Computed, assignment.Symbol()!.Name);
        Assert.Null(exports.Get("x"));
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number", analysis.TypeAt("a.ts", text.LastIndexOf('x'))?.Display);
    }
}
