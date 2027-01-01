using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;
using TsTokenKind = Caldril.TypeScript.Frontend.Syntax.Generated.TokenKind;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ParserCoverageTests
{
    private static ImmutableArray<Diagnostic> Diagnose(string source)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        return diagnostics.Freeze().Items;
    }

    [Fact]
    public void TheParserReportsItsWorkBudget()
    {
        const string text = "export function f(n: number): number { return n + 1; }";
        Assert.Empty(Diagnose(text));
        var diagnostics = new DiagnosticBag();
        Assert.Null(SyntaxParser.Parse(new SourceId(1), text, diagnostics, workLimit: 1));
        Assert.Contains("work budget", Assert.Single(diagnostics.Freeze().Items).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("export function f(m: number[], i: number, s: number): number { return m[i]! / s; }")]
    [InlineData("export function f(a: number, b: number): number { return a! / b / 2; }")]
    [InlineData("export function f(a: number, b: number): number { return (a)! / b; }")]
    [InlineData("export function f(a: { b: number }, c: number): number { return a.b! / c!; }")]
    [InlineData("export function f(a: number, b: number): boolean { return a! != b; }")]
    [InlineData("export function f(a: number, b: number): number { return a!\n  / b; }")]
    [InlineData("export function f(s: string): boolean { return !/x/.test(s); }")]
    [InlineData("export function f(s: string): boolean { return true && !/x/.test(s); }")]
    [InlineData("export function f(a: number, b: number): number { return a++ / b; }")]
    public void DivisionAndRegularExpressionsAroundNot(string source) =>
        Assert.Empty(Diagnose(source));

    [Fact]
    public void PostfixAndPrefixNotHaveDistinctTokenKinds()
    {
        var tokens = SyntaxParser.Lex(new SourceId(1), "a! / !b", new DiagnosticBag());

        Assert.Equal(
            [TsTokenKind.Identifier, TsTokenKind.NotAfterOperand, TsTokenKind.Divide, TsTokenKind.Not, TsTokenKind.Identifier, TsTokenKind.EndOfInput],
            tokens.Select(static token => token.Kind));
    }

    [Fact]
    public void NewContextualWordsStayNames()
    {
        var diagnostics = Diagnose(
            """
            export function f(source: number, out: number, using: number, defer: number): number {
              return source + out + using + defer;
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("export const x = <number>y;")]
    [InlineData("export const x = <const>[1];")]
    [InlineData("using x = f();")]
    [InlineData("await using x = f();")]
    [InlineData("for (using x of xs) {}")]
    [InlineData("export const C = class extends class extends class { a = 1 } { b = 2 } { c = 3 };")]
    [InlineData("class D extends (await p) {}")]
    [InlineData("class D extends f<number>() {}")]
    [InlineData("class D extends A, B {}")]
    [InlineData("class D extends mixin(A).B {}")]
    [InlineData("class D extends mixin(A), B {}")]
    [InlineData("type Ret<F> = F extends (...a: never[]) => infer R ? R : never;")]
    [InlineData("type X<T> = T extends [infer U extends string] ? U : never;")]
    [InlineData("type X<T> = T extends infer U extends string ? U : never;")]
    [InlineData("class C { #b = 1; has(v: object) { return #b in v; } }")]
    [InlineData("for (k in o) {}")]
    [InlineData("export const f = g<number>;")]
    [InlineData("export import X = N.M;")]
    [InlineData("import a from \"b\" with { type: \"json\" };")]
    [InlineData("import defer * as ns from \"./a.js\";")]
    [InlineData("async interface I {}")]
    [InlineData("@dec enum E {}")]
    [InlineData("class C { static const H = 1; }")]
    [InlineData("class C { get p(a: number) { return 1; } }")]
    [InlineData("interface E<out A, in out B> { a: A; b: B }")]
    [InlineData("class C<> {}")]
    [InlineData("var let = 10;")]
    [InlineData("function yield() {}")]
    [InlineData("let = 30;")]
    [InlineData("var x: { [key: string,]: string };")]
    [InlineData("var;")]
    [InlineData("global { }")]
    [InlineData("try {} catch (e = 1) {}")]
    [InlineData("function f(...x?: number[]) {}")]
    [InlineData("var v = { m?() {} };")]
    [InlineData("var x: this is string;")]
    [InlineData("type T = typeof import(\"x\");")]
    [InlineData("export * from Aaa;")]
    [InlineData("interface X { get foo(): number }")]
    [InlineData("interface X { public a: number }")]
    [InlineData("throw\na;")]
    [InlineData("new (f() as any)!.C();")]
    public void ValidUpstreamSyntaxParses(string source)
    {
        var diagnostics = Diagnose(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("const a = b<c>.d;")]                       // an instantiation expression cannot be followed by a property access
    [InlineData("import a from \"b\" assert { type: \"json\" };")] // import assertions are no longer syntax
    [InlineData("let x = <T;")]
    [InlineData("type X<T> = T extends ? 1 : 2;")]
    [InlineData("class C extends {")]
    [InlineData("for (x in) {}")]
    [InlineData("const x = ;")]
    [InlineData("const x = a! / ;")]
    [InlineData("export import = x;")]
    public void InvalidNeighboursAreStillSyntaxErrors(string source) =>
        Assert.NotEmpty(Diagnose(source));

    [Theory]
    [InlineData("var x = 10\nas\nvar y = x;")]
    [InlineData("var module = 1\nvar declare = 2\ndeclare\nmodule\n\"m\"\n{ }")]
    [InlineData("var type = 1\nvar Foo = 2\ntype\nFoo = 3;")]
    [InlineData("interface J { a: number\n  extends?: string }")]
    public void LineBreaksEndDeclarationsAndCastsAsInTypeScript(string source) =>
        Assert.Empty(Diagnose(source));

    [Theory]
    [InlineData("type R = ReturnType<<T>(x: T) => number>;", "type R = ReturnType< <T>(x: T) => number>;")]
    [InlineData("declare const f: import(\"m\").M<<T>(x: T) => T>;", "declare const f: import(\"m\").M< <T>(x: T) => T>;")]
    [InlineData("let v: A<B<<T>() => void>>;", "let v: A<B< <T>() => void> >;")]
    [InlineData("const d = f<<T>(x: T) => void>(1);", "const d = f< <T>(x: T) => void>(1);")]
    [InlineData("const d = f<<T>(x: T) => void>;", "const d = f< <T>(x: T) => void>;")]
    [InlineData("a?.<<T>() => void>();", "a?.< <T>() => void>();")]
    public void ShiftOpensTwoTypeArgumentListsAndMeansWhatTheSpacedFormMeans(string source, string spaced)
    {
        var diagnostics = Diagnose(source);
        Assert.Empty(diagnostics);

        // Not one diagnostic more or less than the same source written with a space.
        Assert.Equal(Diagnose(spaced).Select(static item => item.Message), diagnostics.Select(static item => item.Message));
    }

    [Theory]
    [InlineData("type Q = typeof z<<T>() => void>;")]
    [InlineData("const x = <<T>() => void>y;")]
    [InlineData("class K extends B<<T>() => void> {}")]
    [InlineData("x = y as A << 2;")]
    public void ShiftDoesNotOpenAListWhereTypeScriptKeepsIt(string source) =>
        Assert.NotEmpty(Diagnose(source));

    [Theory]
    [InlineData("const a = b << c;")]
    [InlineData("let e = 1; e <<= 2;")]
    [InlineData("const a = new A << 2;")]
    [InlineData("const a = new A<B> << 2;")]
    [InlineData("const x = a < b << c; const y = a << b > c;")]
    [InlineData("function f(a: A<<T>() => void>, b = c << d) {}")]
    [InlineData("const s = a >> b; const t = a >>> b; const u = a >= b; let v: A<B<C>>; let w: A<B<C<D>>>;")]
    [InlineData("let v: Array<Array<number>>= [];")]
    public void ShiftsAndClosersOutsideAListAreUnchanged(string source) =>
        Assert.Empty(Diagnose(source));

    [Fact]
    public void ShiftOpenedTypeArgumentsAfterNewParse()
    {
        var diagnostics = Diagnose("export const a = new A<<T>() => void>();");
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("const f = () => {}\n(g)()", "const f = () => {};\n(g)()")]
    [InlineData("const f = () => {}\n[1, 2].forEach(g)", "const f = () => {};\n[1, 2].forEach(g)")]
    [InlineData("let a; a = b = () => {}\n(c)", "let a; a = b = () => {};\n(c)")]
    [InlineData("const f = c ? () => {} : () => {}\n(b)", "const f = c ? () => {} : () => {};\n(b)")]
    [InlineData("const f = async () => {}\n`t`", "const f = async () => {};\n`t`")]
    [InlineData("x = () => {}\ny = () => {}", "x = () => {};\ny = () => {};")]
    public void AnArrowFunctionEndsItsExpression(string source, string separated)
    {
        var diagnostics = Diagnose(source);
        Assert.Empty(diagnostics);
        Assert.Equal(Diagnose(separated).Select(static item => item.Message), diagnostics.Select(static item => item.Message));
    }

    [Theory]
    [InlineData("const f = () => {} + 1;")]
    [InlineData("const f = () => {} as any;")]
    [InlineData("const f = () => {} (b);")]
    [InlineData("a = () => { } || a")]
    [InlineData("const f = () => {}\n.foo")]
    public void NothingContinuesAnArrowFunction(string source) =>
        Assert.NotEmpty(Diagnose(source));

    [Theory]
    [InlineData("const k = (() => { return 1; })();")]
    [InlineData("const k = (async () => {})().then;")]
    [InlineData("f(() => {}, 1)(2); [() => {}][0];")]
    [InlineData("const f = () => a\n(b)")]
    [InlineData("const f = () => ({})\n(b)")]
    [InlineData("const g = function () {}\n(b)")]
    public void OtherOperandsKeepTheirSuffixes(string source) =>
        Assert.Empty(Diagnose(source));

    [Theory]
    [InlineData("const a = b as Foo\n(c as Bar).baz()", "const a = b as Foo;\n(c as Bar).baz()")]
    [InlineData("const a = b as Foo\n[1, 2].forEach(g)", "const a = b as Foo;\n[1, 2].forEach(g)")]
    [InlineData("const a = b satisfies Foo\n(c)", "const a = b satisfies Foo;\n(c)")]
    [InlineData("let x = 1; const a = x++\n(c)", "let x = 1; const a = x++;\n(c)")]
    [InlineData("const a = b as Foo<T>\n(c)", "const a = b as Foo<T>;\n(c)")]
    public void ACastOrAPostfixOperatorIsNotCalledByTheNextLine(string source, string separated)
    {
        var diagnostics = Diagnose(source);
        Assert.Empty(diagnostics);
        Assert.Equal(Diagnose(separated).Select(static item => item.Message), diagnostics.Select(static item => item.Message));
    }

    [Theory]
    [InlineData("const a = b as Foo(c);")]
    [InlineData("a--.toString();")]
    [InlineData("const a = b++(c);")]
    public void ASuffixAfterACastOrAPostfixOperatorIsASyntaxError(string source) =>
        Assert.NotEmpty(Diagnose(source));

    [Theory]
    [InlineData("const k = b as Foo + 1;")]
    [InlineData("const k = (b as Foo)(c);")]
    [InlineData("const k = a + b as Foo;")]
    [InlineData("const k = b as Foo as Bar;")]
    [InlineData("const k = a.b(c)[d]!.e++;")]
    [InlineData("const k = a ? b : c as Foo;")]
    public void WhatBindsToACastStillDoes(string source) =>
        Assert.Empty(Diagnose(source));

    [Theory]
    [InlineData("x++ = 4;")]
    [InlineData("a + b = c;")]
    [InlineData("++a = 1;")]
    [InlineData("x as any = 1;")]
    public void AnOperatorDoesNotTakeALeftOperandItMayNotHave(string source) =>
        Assert.NotEmpty(Diagnose(source));

    [Theory]
    [InlineData("-1 ** 2;")]
    [InlineData("x = typeof t1 ** t2;")]
    [InlineData("x = !a ** 2;")]
    [InlineData("q = await p ** 2;")]
    [InlineData("void 0 ** 2;")]
    [InlineData("<number>1 ** 2;")]
    [InlineData("-1 as number satisfies number ** 2;")]
    public void ExponentiationReportsAnInvalidLeftOperand(string source)
    {
        var error = Assert.Single(Diagnose(source));
        Assert.True(error.ExternalCode is "TS17006" or "TS17007");
    }

    [Theory]
    [InlineData("(-1) as number ** 2")]
    [InlineData("(-1 as number) ** 2")]
    [InlineData("(<number>1) ** 2")]
    [InlineData("++x as number ** 2")]
    [InlineData("x++ satisfies number ** 2")]
    [InlineData("x! as number ** 2")]
    [InlineData("2 ** -1")]
    [InlineData("2 ** 3 ** 2")]
    public void LegalExponentiationOperandsRetainTheirGrouping(string expression)
    {
        var source = new TypeScriptSourceFile("main.ts", $"let x = 1; const result = {expression};");
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
    }

    [Theory]
    [InlineData("a.b = 1; a[0] += 2; a! = 3; (a) = 4; [a, b] = c; ({ d } = e); f().g = 1; a = b = c;")]
    [InlineData("x = ++y ** 2; z = y++ ** 2; w = (-1) ** 2; v = 2 ** -1; u = a ** b ** c;")]
    [InlineData("x = y as T ** 2; x = a ?? b ** 2; y = -a * b ** c;")]
    [InlineData("a ? b : c = d; x = y ? z : w = 1;")]
    [InlineData("for (a = 1, b = 2; ;) {} var o = { a = 1 }; ({ a = 1 } = o); [a = 1] = o;")]
    [InlineData("a ||= b; a &&= c; a ??= d; a **= 2; a >>>= 1;")]
    [InlineData("x = (a, b) => a = b; f(a = 1); this.x = 1; (a as any).b = 1;")]
    public void AssignmentsAndExponentsThatTypeScriptAcceptsStillParse(string source) =>
        Assert.Empty(Diagnose(source));

    [Theory]
    [InlineData("let x: Foo\n<T>y;")]
    [InlineData("declare function f(): Foo\n<T>(z);")]
    [InlineData("type L = { (a: string): Foo\n<T>(a: T): Bar };")]
    [InlineData("let v: A<\nB>;")]
    [InlineData("const n = new A < b;")]
    [InlineData("const n = new A<B> + 1;")]
    [InlineData("const n = new A<B>;")]
    [InlineData("const n = new A<B>(1) << 2;")]
    [InlineData("const n = new A<B>\n(1);")]
    [InlineData("const i = f<T> << 2;")]
    public void TypeArgumentsOpenWhereTypeScriptOpensThem(string source) =>
        Assert.Empty(Diagnose(source));

    [Fact]
    public void TheTypeArgumentsOfNewKeepTheirNode()
    {
        var diagnostics = Diagnose("export class Box<T> { v: T; constructor(v: T) { this.v = v; } }\nexport function f(): number { return new Box<number>(1).v; }");
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("function f(a: boolean, s: string) { if (a) /re/.test(s); }")]
    [InlineData("const f = () => {}\n/re/.test(s)")]
    [InlineData("function f(await = await) {}")]
    public void ContextResolvesSlashAndAwaitAmbiguities(string source) =>
        Assert.Empty(Diagnose(source));

    [Theory]
    [InlineData("type X<T> = T extends (T extends (T extends [infer A extends [infer B extends")]
    [InlineData("const f = (a = (b = (c = (d = <T>(e: T) =>")]
    [InlineData("class C extends f<g<h<i<j<")]
    [InlineData("for (using x of await using y of using")]
    [InlineData("@a @b export @c default @d abstract")]
    public void MalformedInputIsReportedAndEnds(string source)
    {
        var diagnostics = Diagnose(source);

        Assert.NotEmpty(diagnostics);
        Assert.InRange(diagnostics.Length, 1, 64);
    }
}
