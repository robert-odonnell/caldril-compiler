using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: TS-OBJECT-010(5), TS-SYNTAX-005(11). Function objects retain
// their name and arity, including when read through a pattern.
public sealed class FunctionTypeTests
{
    private static async Task Prints(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("f.name", "f")]
    [InlineData("f['name']", "f")]
    [InlineData("f.length", "1")]
    [InlineData("C.name", "C")]
    [InlineData("f?.name", "f")]
    [InlineData("new C().m.name", "m")]
    public Task ADeclaredFunctionHasItsNameAndLength(string use, string name) =>
        Prints($"class C {{ m() {{}} }} function f(a: number) {{ return a; }} const r = {use}; console.log(r);", name);

    [Theory]
    [InlineData("f.toString()", "`Function.toString`")]
    [InlineData("f.prototype", "a member of a Function")]
    [InlineData("f.call(null, 1)", "`CallableFunction.call`")]
    [InlineData("f.apply(null, [1])", "`CallableFunction.apply`")]
    [InlineData("f.bind(null, 1)", "`CallableFunction.bind`")]
    [InlineData("'name' in f", "membership on a library type")]
    public async Task UnsupportedFunctionOperationsAreIdentified(string use, string operation)
    {
        var error = Assert.Single((await CompileDiagnostics.CheckAsync($"function f(a: number) {{ return a; }} const r = {use};")).Items);
        Assert.Equal((null, DiagnosticRefusal.NotBuiltYet), (error.ExternalCode, error.Refusal));
        Assert.StartsWith($"Caldril cannot yet compile {operation}.", error.Message);
    }

    [Theory]
    [InlineData("const { name } = f; console.log(name);", "f")]
    [InlineData("const { length: n } = f; console.log(n);", "1")]
    [InlineData("let n = ''; ({ name: n } = f); console.log(n);", "f")]
    public Task AFunctionsOwnMembersCanBeDestructured(string use, string expected) =>
        Prints("function f(a: number) { return a; } " + use, expected);

    [Fact]
    public Task AMemberTheProgramDeclaresIsItsOwn() => Prints("""
        class C { static name = "n"; static length = 3; static call() { return 1; } }
        const o = { name: "x", length: 2, bind: () => 4 };
        const { name, length } = o;
        console.log(C.name, C.length, C.call(), name, length, o.bind());
        """, "n 3 1 x 2 4");

    // A Function is held, compared and passed on. It says nothing of how to call it.
    [Fact]
    public Task AFunctionIsHeldAsItIs() => Prints("""
        const k = () => 1;
        function on(cb?: Function | null): boolean { return !cb ? false : typeof cb === "function"; }
        class Holder { constructor(readonly f: Function) {} }
        const g: Function = k;
        const all: Function[] = [k, (a: number) => a];
        const calls = new Map<Function, number>([[k, 2]]);
        const mixed: unknown[] = [1, () => 2, "a"];
        console.log(typeof g, g === k, new Holder(k).f === k, on(), on(null), on(k), all.length, calls.get(g));
        console.log(mixed.filter(x => typeof x === "function").length, typeof mixed.find(x => typeof x === "function"));
        """, "function true true false false true 2 2\n1 function");

    [Fact]
    public Task AConstantRetainsItsKnownImplementation() => Prints(
        "const g: Function = () => { console.log(1); }; g(1, 2);", "1");

    [Fact]
    public Task AFunctionTestNarrowsBothBranches() => Prints("""
        function show(v: { name: string } | (() => string)) {
            console.log(typeof v === "function" ? v() : v.name);
        }
        show({ name: "a" }); show(() => "b");
        """, "a\nb");

    [Theory]
    [InlineData("function f(cb?: Function) { cb?.(); } f();", DiagnosticRefusal.NotBuiltYet, "a call without a function signature")]
    [InlineData("const g: Function = () => 1; console.log(`${g}`);", DiagnosticRefusal.OutOfProfile, "Implicitly converting an object to text or a number")]
    [InlineData("const g: Function = () => 1; const h = g as () => number; console.log(h());", DiagnosticRefusal.OutOfProfile, "Asserting that a value is callable")]
    public async Task WhatAFunctionDoesNotSayIsRefused(string source, DiagnosticRefusal kind, string message)
    {
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal((null, kind), (error.ExternalCode, error.Refusal));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public Task TheObjectIsTestedFirst() => Prints("""
        const text = (v: { name: string } | (() => string)) => typeof v === "object" ? v.name : v();
        console.log(text({ name: "a" }), text(() => "b"));
        """, "a b");

    [Fact]
    public Task AConditionalTypeTellsAFunctionFromOtherTypes() => Prints("""
        type Kind<T> = T extends Function ? "function" : "value";
        type Data<T> = { [K in keyof T as T[K] extends Function ? never : K]: T[K] };
        const a: Kind<() => void> = "function"; const b: Kind<number> = "value";
        const d: Data<{ a: number; m(): void }> = { a: 1 };
        console.log(a, b, d.a);
        """, "function value 1");

    [Fact]
    public Task AnErrorClassIsReachedThroughGlobalThis() => Prints("""
        const e = new globalThis.RangeError("x");
        console.log(e.message, e instanceof globalThis.RangeError, e instanceof Error);
        """, "x true true");
}
