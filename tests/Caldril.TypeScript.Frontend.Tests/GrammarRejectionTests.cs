using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

// First syntax diagnostic from the pinned parser at 502a981. Exercise
// SyntaxParser directly so no AST or later check can supply a missing error.
public sealed class GrammarRejectionTests
{
    [Fact]
    public void APrimitiveKeywordIsAnIdentifierInQualifiedNamesAndValues()
    {
        (string Word, Kind Kind)[] cases =
        [
            ("any", Kind.AnyKeyword), ("unknown", Kind.UnknownKeyword), ("string", Kind.StringKeyword),
            ("number", Kind.NumberKeyword), ("bigint", Kind.BigIntKeyword), ("symbol", Kind.SymbolKeyword),
            ("boolean", Kind.BooleanKeyword), ("undefined", Kind.UndefinedKeyword),
            ("never", Kind.NeverKeyword), ("object", Kind.ObjectKeyword),
        ];
        foreach (var (word, keyword) in cases)
        {
            var text = $"const {word} = 1; const x = {word}; type T = {word}.Box<{word}>;";
            var diagnostics = new DiagnosticBag();
            var parsed = ParsedSources.Parse([new("main.ts", text)], diagnostics);
            Assert.Empty(diagnostics.Freeze().Items);
            var statements = Assert.Single(parsed.Files).Statements();
            var declaration = Assert.Single(statements[0].DeclarationListSlot!.DeclarationsList!);
            var read = Assert.Single(statements[1].DeclarationListSlot!.DeclarationsList!).Initializer()!;
            Assert.Equal(word, declaration.Name()!.Text);
            Assert.Equal(Kind.Identifier, read.Kind);
            Assert.Equal(word, read.Text);
            var type = statements[2].Type()!;
            Assert.Equal(Kind.TypeReference, type.Kind);
            Assert.Equal(Kind.QualifiedName, type.Name()!.Kind);
            Assert.Equal(word, type.Name()!.LeftSlot!.Text);
            Assert.Equal("Box", type.Name()!.RightSlot!.Text);
            Assert.Equal(keyword, Assert.Single(type.TypeArguments()).Kind);
        }
    }

    [Fact]
    public void JsxSpreadIsNotAnAttributeInitializer()
    {
        var diagnostics = new DiagnosticBag();
        const string text = "const a: any\n<X a={...a} />";
        SyntaxParser.Parse(new SourceId(1), text, diagnostics, path: "a.tsx");
        var error = diagnostics.Freeze().Items[0];
        var start = text.IndexOf("...", StringComparison.Ordinal);
        Assert.Equal(("TS1109", start, start + 3, "Expression expected."),
            (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));

        diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), "<X {...a} a={a}>{...a}</X>", diagnostics, path: "a.tsx");
        Assert.Empty(diagnostics.Freeze().Items);
    }

    [Theory]
    [InlineData("type M = { (): number <T>(a:T): T };", "TS1005", 22, 23, "';' expected.")]
    [InlineData("type T = { a: number b: string };", "TS1005", 21, 22, "';' expected.")]
    [InlineData("type T = { [k in keyof T]: number a:string }", "TS1005", 34, 35, "';' expected.")]
    [InlineData("interface T { a: string /* note */ b(): void; }", "TS1005", 35, 36, "';' expected.")]
    [InlineData("function () {}", "TS1003", 9, 10, "Identifier expected.")]
    [InlineData("function", "TS1003", 8, 8, "Identifier expected.")]
    [InlineData("function 123() {}", "TS1003", 9, 12, "Identifier expected.")]
    [InlineData("function *() {}", "TS1003", 10, 11, "Identifier expected.")]
    [InlineData("async function <T>() {}", "TS1003", 15, 16, "Identifier expected.")]
    [InlineData("declare function (): void;", "TS1003", 17, 18, "Identifier expected.")]
    [InlineData("export function () {}", "TS1003", 16, 17, "Identifier expected.")]
    [InlineData("new X?.y;", "TS1209", 5, 7, "Invalid optional chain from new expression. Did you mean to call 'X()'?")]
    [InlineData("new /*a*/ A.B<string>?.foo;", "TS1209", 21, 23, "Invalid optional chain from new expression. Did you mean to call 'A.B()'?")]
    [InlineData("new A [x] ?.();", "TS1209", 10, 12, "Invalid optional chain from new expression. Did you mean to call 'A [x]()'?")]
    [InlineData("a?.#x;", "TS18030", 3, 5, "An optional chain cannot contain private identifiers.")]
    [InlineData("a?.b.#x;", "TS18030", 5, 7, "An optional chain cannot contain private identifiers.")]
    [InlineData("a?.b.c().d!.#value;", "TS18030", 12, 18, "An optional chain cannot contain private identifiers.")]
    [InlineData("a?.b[0].#x;", "TS18030", 8, 10, "An optional chain cannot contain private identifiers.")]
    [InlineData("a?.b<T>().#x;", "TS18030", 10, 12, "An optional chain cannot contain private identifiers.")]
    [InlineData("a?.b?.c.#x;", "TS18030", 8, 10, "An optional chain cannot contain private identifiers.")]
    [InlineData("class C extends x(y)?.c(a).#x {}", "TS18030", 27, 29, "An optional chain cannot contain private identifiers.")]
    public void GrammarReportsTheFirstError(string text, string code, int start, int end, string message)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal((code, start, end, message), (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));
    }

    [Theory]
    [InlineData(@"class C { constr\u0075ctor() {} }", 10, 26)]
    [InlineData(@"class C { constr\u0075ctor: number }", 10, 26)]
    [InlineData(@"class C { static constr\u0075ctor = 1; }", 17, 33)]
    public void AnEscapedConstructorIsAKeywordOnlyAtTheDeclarationSite(string text, int start, int end)
    {
        var diagnostics = new DiagnosticBag();
        ParsedSources.Parse([new("main.ts", text)], diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal(("TS1260", start, end, "Keywords cannot contain escape characters."),
            (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));
    }

    [Theory]
    [InlineData("type T = { a: number\nb: string };")]
    [InlineData("type M = { (): number\n<T>(a:T): T };")]
    [InlineData("type M = { (): number; <T>(a:T): T };")]
    [InlineData("interface M extends number<T> {}")]
    [InlineData("const x = 1 as number < 2;")]
    [InlineData("interface T { a: number,b: string; }")]
    [InlineData("export default function() {}")]
    [InlineData("export default async function*() {}")]
    [InlineData("const f = function() {};")]
    [InlineData("new A(arg)?.x;")]
    [InlineData("class C extends x(y)?.c(a).d {}")]
    [InlineData("(a?.b).#x;")]
    [InlineData("class C { constructor() {} }")]
    [InlineData("class C { 'constructor': number; }")]
    [InlineData("const constructor = 42; constructor;")]
    [InlineData(@"const obj = { constr\u0075ctor() {} };")]
    [InlineData(@"class C { get constr\u0075ctor() {} }")]
    [InlineData(@"class C { *constr\u0075ctor() {} }")]
    [InlineData(@"class C { #constr\u0075ctor() {} }")]
    [InlineData(@"class C { [constr\u0075ctor]() {} }")]
    public void ValidAlternativesStillProduceTrees(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("main.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(Assert.Single(parsed.Trees));
    }

    // parseAssignmentExpressionOrHigher returns a yield expression whole: it is no
    // operand of a tighter operator (TS1109 at `yield`), and nothing continues after it.
    [Theory]
    [InlineData("function* f() { let a = 1 + yield 0; }")]
    [InlineData("function* f() { let a = 2 * yield 0; }")]
    [InlineData("function* f() { const b = (yield 1) === yield 2; }")]
    [InlineData("function* f() { -yield 0; }")]
    [InlineData("function* f() { typeof yield 0; }")]
    [InlineData("function* f() { <number> yield 0; }")]
    [InlineData("async function* f() { await yield 0; }")]
    public void AYieldExpressionIsNotAnOperand(string text)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var error = diagnostics.Freeze().Items[0];
        var start = text.LastIndexOf("yield", StringComparison.Ordinal);
        Assert.Equal(("TS1109", start, start + 5, "Expression expected."),
            (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));
    }

    // The first error is where the pinned parser reports its first (its offsets).
    [Theory]
    [InlineData("function* f() { yield || 1; }", 22, 24)]
    [InlineData("function* f() { yield ? 1 : 2; }", 22, 23)]
    [InlineData("function* f() { let a; a = yield ?? 1; }", 33, 35)]
    [InlineData("function* f() { yield.x; }", 21, 22)]
    public void NothingContinuesAfterAYieldExpression(string text, int start, int end)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var error = diagnostics.Freeze().Items[0];
        Assert.Equal((DiagnosticSeverity.Error, start, end), (error.Severity, error.Span.Start, error.Span.End));
    }

    // An arrow function is an AssignmentExpression too: the reference parser reads its head
    // as an operand and stops at `=>`, or at the `:` of a typed head. The first error is
    // where the pinned parser reports its first (its offsets).
    [Theory]
    [InlineData("declare const g: any; const f = g ?? (x) => x;", 41)]
    [InlineData("declare const g: any; const f = g ?? (x: number) => x;", 39)]
    [InlineData("declare const g: any; const f = g ?? async (x) => x;", 47)]
    [InlineData("declare const g: any; const f = g + x => x;", 38)]
    [InlineData("const f = -(x) => x;", 15)]
    [InlineData("async function h() { const f = await (x) => x; }", 41)]
    [InlineData("class C extends (x: any) => x {}", 18)]
    public void AnArrowFunctionIsNotAnOperand(string text, int start)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var error = diagnostics.Freeze().Items[0];
        Assert.Equal((DiagnosticSeverity.Error, start), (error.Severity, error.Span.Start));
    }

    [Theory]
    [InlineData("function* f() { let a; a = yield 0; a = yield yield 1; }")]
    [InlineData("function* f() { let a; a ? yield 0 : yield 1; [yield 0]; f(yield 0); }")]
    [InlineData("function* f() { let a; a = (yield 0) + 1; a = <number>(yield 0); a = (yield) || 1; }")]
    [InlineData("function* f() { let a: any; for (yield in a) {} }")]
    [InlineData("declare let a: any; a = <T>(x: T) => x; a = a ? (x: any) => x : (y: any) => y;")]
    [InlineData("declare let a: any; a ??= (x: any) => x; a = (x: any) => x, (y: any) => y;")]
    [InlineData("declare let a: any; a = a ?? ((x: any) => x); a = -((x: any) => x);")]
    public void AssignmentExpressionsStandWhereTypeScriptTakesThem(string text)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
    }

    // Profile §1 rule 4: neither form produced a module before the operand check.
    [Theory]
    [InlineData("export function* f(): Generator<number, number, number> {\n    let a = 1 + yield 0;\n    return a;\n}\n", "TS1109", "Expression expected.")]
    [InlineData("function g(): ((x: number) => number) | undefined { return undefined; }\nexport const f = g() ?? (x: number) => x;\n", "TS1005", "';' expected.")]
    public async Task AnInvalidAssignmentExpressionOperandProducesNoModule(string source, string code, string message)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, d => d.ExternalCode == code && d.Message == message);
    }

    [Fact]
    public void ALineBreakAfterDeclareTypeIsReportedAtTheName()
    {
        const string text = "declare type /*unexpected newline*/\nT1 = null;";
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        var start = text.IndexOf("T1", StringComparison.Ordinal);
        Assert.Equal(("TS1142", start, start + 2, "Line break not permitted here."),
            (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));
        // The reference parser still declares the alias, as the recovering adapter does.
        var alias = Assert.Single(AstBuilder.Build("main.ts", text, tree!).Statements());
        Assert.Equal(Kind.TypeAliasDeclaration, alias.Kind);
        Assert.Equal("T1", alias.Name()!.Text);
    }
}
