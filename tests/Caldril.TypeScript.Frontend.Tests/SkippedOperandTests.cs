namespace Caldril.TypeScript.Frontend.Tests;

// `if (a ?? b)` with `a` false: `b` does not run and the condition fails. TypeScript, before its change #65409, narrows
// as if `b` had run. Its narrowing decides which programs are accepted (Profile/SkippedOperands.cs): a value it is wrong
// about traps where it is read. Direct reads of variables or fields wrongly taken to be assigned are refused.
// A closure can capture a variable before assignment and checks it at the read.
// The same holds for a default in an assignment pattern, `[a = (y = 5)] = xs`, which TypeScript takes to run always.
public sealed class SkippedOperandTests
{
    [Theory]
    [InlineData("function f(a: boolean | undefined, b: boolean): string { if (a ?? b) { return \"yes\"; } const x: undefined = a; return x === undefined ? \"undef\" : \"other\"; } console.log(f(false, true));", "TypeMismatch", "Unchanged for undefined", "")]
    [InlineData("function g(a: boolean | undefined, b: string | undefined): string { if (a ??= b === undefined) { return \"yes\"; } const s: string = b; return s + s.length; } console.log(g(false, undefined));", "TypeMismatch", "expected String", "")]
    [InlineData("function f(a: boolean | undefined, b: 0 | 1): 1 { if (a ?? (b !== 1)) { return 1; } return b; } const r: 1 = f(false, 0); console.log(r);", "TypeMismatch", "Unchanged for 1", "")]
    [InlineData("interface T { k: 0 | 1 } function f(a: boolean | undefined, t: T): 1 { if (a ?? (t.k !== 1)) { return 1; } return t.k; } const r: 1 = f(false, { k: 0 }); console.log(r);", "TypeMismatch", "Unchanged for 1", "")]
    [InlineData("class A { n = 1; } class B { s = \"b\"; } function f(a: boolean | undefined, v: A | B): number { if (a ?? v instanceof B) { return -1; } return v.n; } console.log(f(false, new B()));", "TypeMismatch", "expected Class", "")]
    [InlineData("function f(a: boolean | undefined, v: string | string[]): string { if (a ?? typeof v === \"string\") { return \"s\"; } return v.join(\"-\"); } console.log(f(false, \"abc\"));", "TypeMismatch", "expected an array", "")]
    [InlineData("function f(a: boolean | undefined, v: string | number): number { if (a ?? typeof v === \"string\") { return 0; } return v + 1; } console.log(f(false, \"abc\"));", "TypeMismatch", "expected Number", "")]
    [InlineData("class A { n = 1; } function f(a: boolean | undefined, v: A | null): number { if (a ?? v === null) { return 0; } return v.n; } console.log(f(false, null));", "TypeMismatch", "expected Class", "")]
    [InlineData("function f(a: boolean | undefined, v: \"x\" | \"y\"): string { if (a ?? v === \"x\") { return \"1\"; } if (v === \"y\") { return \"2\"; } const n: never = v; return n; } console.log(f(false, \"x\"));", "TypeMismatch", "Unchanged for never", "")]
    [InlineData("function f(a: boolean, b: boolean): number { while (a ?? (b || true)) { if (b) return 3; b = true; } } console.log(f(false, false));", "FellOffEnd", "the function ended without a value", "")]
    [InlineData("function f(a: boolean | undefined, v: string | undefined): string { if (a ?? v === undefined) { return \"r\"; } const g = [v]; g.push(\"z\"); return g.join(); } console.log(f(false, undefined));", "TypeMismatch", "expected String", "")]
    [InlineData("function f(a: boolean | undefined, v: 1 | 2): 2 { if (a ?? v === 1) { return 2; } const o: { v: 2 } = { v }; return o.v; } console.log(f(false, 1));", "TypeMismatch", "Unchanged for 2", "")]
    [InlineData("function f(a: boolean | undefined): number { let y!: number; if (a ?? ((y = 5), false)) { return 0; } return y; } console.log(f(false));", "NullDeref", "FirstValue of y", "")]
    [InlineData("function isU(x: unknown): x is undefined { return true; } function f(v: string | undefined) { if (isU(v)) { const u: undefined = v; console.log(u === undefined); } } f(\"a\");", "TypeMismatch", "PredicateHolds", "")]
    [InlineData("function is2(x: number): x is 2 { return true; } function f(v: 1 | 2) { if (is2(v)) { const o: { v: 2 } = { v }; console.log(o.v); } } f(1);", "TypeMismatch", "PredicateHolds", "")]
    [InlineData("function f(a: boolean | undefined) { let y: number; if (a ?? ((y = 5), false)) { return () => 0; } return () => y; } console.log(f(false)());", "NullDeref", "FirstValue of y", "")]
    [InlineData("function f(l: number[]) { let y: number; let a: number; [a = (y = 5)] = l; console.log(a); return () => y; } console.log(f([1])());", "NullDeref", "FirstValue of y", "1\n")]
    [InlineData("function f(a:boolean|undefined,b:1|2):2{if(a??(b===1))return 2;return b} console.log(f(false,1));", "TypeMismatch", "Unchanged for 2", "")]
    public async Task AValueOutsideItsNarrowedTypeTraps(string source, string trap, string message, string printed)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: trap);
        Assert.Equal((1, printed), (run.ExitCode, run.StandardOutput));
        Assert.Matches($@"^trap {trap}: main\.ts:1:\d+: {System.Text.RegularExpressions.Regex.Escape(message)}\r?\n", run.StandardError);
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData("function f(a: boolean | undefined): number { let y: number; if (a ?? ((y = 5), false)) { return 0; } return y; } console.log(f(false));", false)]
    [InlineData("class A { n = 1; } function f(a: boolean | undefined): number { let y: A; if (a ?? ((y = new A()), false)) { return 0; } return y.n; } console.log(f(false));", false)]
    [InlineData("function f(a: boolean | undefined): boolean { let y: boolean; if (a ?? ((y = true), false)) { return true; } return y; } console.log(f(false));", false)]
    [InlineData("function f(a: boolean | undefined): string { let y: string | number; if (a ?? ((y = 1), false)) { return \"r\"; } return typeof y; } console.log(f(false));", false)]
    [InlineData("class C { n: number; constructor(a: boolean | undefined) { if (a ?? ((this.n = 5), false)) { this.n = 1; } else { console.log(this.n + 1); this.n = 3; } } } console.log(new C(false).n);", true)]
    [InlineData("const a = [false, undefined][0]; let y: number; if (a ?? ((y = 5), false)) { y = 1; } else { console.log(y); }", false)]
    [InlineData("class C { n: number; constructor(a: boolean | undefined) { if (a ?? ((this.n = 5), false)) { this.n = 1; return; } } } console.log(new C(false).n);", true)]
    public async Task WhatMayBeUnassignedIsRefused(string source, bool field)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal(field
            ? "Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read."
            : "Reading 'y' after a condition that can skip its assignment is not in Caldril at level 4. Initialize 'y' before the condition or assign it on every path.", error.Message);
    }

    // A default in a pattern can be skipped. Level 4 refuses the read of a variable that it may leave
    // unassigned, and level 3 checks the first read. A field is checked at both.
    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData("function f(l: number[]): number { let y: number; let a: number; [a = (y = 5)] = l; return y + a; } console.log(f([1]));", "")]
    [InlineData("function f(o: { a?: number }): number { let y: number; let a: number; ({ a = (y = 5) } = o); return y + a; } console.log(f({ a: 1 }));", "")]
    [InlineData("function f(o: { n?: { a: number } }): number { let y: number; let a: number; ({ n: { a } = (y = 5, { a: 1 }) } = o); return y + a; } console.log(f({ n: { a: 1 } }));", "")]
    [InlineData("function f(l: { a?: number }[]): boolean { let y: boolean; let a: number; for ({ a = (y = true, 5) } of l) return y; return a! > 1; } console.log(f([{ a: 1 }]));", "")]
    [InlineData("class C { y: number; constructor(l: number[]) { let a: number; [a = (this.y = 5)] = l; console.log(a); } } console.log(new C([1]).y);", "1\n")]
    public async Task ASkippedPatternDefaultLeavesTheBindingUnassigned(string source, string printed)
    {
        var field = source.StartsWith("class ", StringComparison.Ordinal);
        if (!field)
        {
            var compilation = await Toolchain.CompileAsync(source);
            Assert.Null(compilation.Image);
            Assert.Equal("Reading 'y' after a condition that can skip its assignment is not in Caldril at level 4. Initialize 'y' before the condition or assign it on every path.",
                Assert.Single(compilation.Diagnostics.Items).Message);
        }
        var run = await Toolchain.RunAtLevelAsync(field ? Toolchain.Level4.Value : Toolchain.Level3.Value, source, expectedTrap: "NullDeref");
        Assert.Equal((1, printed), (run.ExitCode, run.StandardOutput));
        Assert.Contains("FirstValue of y", run.StandardError);
    }

    [Theory]
    [InlineData("function f(a: boolean | undefined, k: \"a\" | \"b\", b: boolean): number { if (a ?? b) { console.log(\"t\"); } let y: number; switch (k) { case \"a\": y = 1; break; case \"b\": y = 2; break; } if (a ?? b) { y++; } return y; } console.log(f(false, \"b\", true), f(undefined, \"a\", true));",
        "t\n2 2\n")]
    [InlineData("function g(): number { return 7; } function f(a: boolean | undefined, b: boolean): number { let y: number; try { if (a ?? b) { console.log(\"t\"); } y = g(); } finally { console.log(\"f\"); } return y; } console.log(f(false, true));",
        "f\n7\n")]
    [InlineData("function fail(): never { throw new Error(\"no\"); } function f(a: boolean | undefined, n: number): number { let y: number; if (a ?? n > 1) { y = 1; } else if (n === 0) { y = 2; } else { fail(); } return y; } console.log(f(false, 0), f(undefined, 5));",
        "2 1\n")]
    [InlineData("function f(a: string[] | undefined): number { let y: number; if (a ?? ((y = 5), undefined)) { return 0; } return y; } console.log(f(undefined));",
        "5\n")]
    [InlineData("function f(xs: (boolean | undefined)[]): number { let t = 0; for (const x of xs) { let y: number; if (x ?? true) { y = 1; } else { y = 2; } t += y; } return t; } console.log(f([true, false, undefined]));",
        "4\n")]
    [InlineData("function f(a: string | undefined, b: boolean | undefined) { if (a === undefined) { const x: undefined = a; const o: { a: undefined } = { a }; console.log(x, o.a); } if (b ?? a !== undefined) { return; } const z = { a }; console.log(z.a); } f(undefined, undefined);",
        "undefined undefined\nundefined\n")]
    [InlineData("class A { n = 1; } function f(a: A | null, b: A | undefined) { if (a) { return a.n; } const x: null = a; if (!b) { const y = b; console.log(y); } return x; } console.log(f(null, undefined));",
        "undefined\nnull\n")]
    [InlineData("function f(l: number[]): number { let y: number; let a: number; [a = (y = 5)] = l; y = 7; return y + a; } console.log(f([1]), f([]));",
        "8 12\n")]
    [InlineData("function f(o: { a?: number }): number { let y = 0; let a: number; ({ a = (y = 5) } = o); return y * 10 + a; } console.log(f({ a: 1 }), f({}));",
        "1 55\n")]
    [InlineData("function f(l: number[]): number { let a = 0; let b = 0; [a = 1, b = a] = l; return a * 10 + b; } console.log(f([]), f([2]), f([2, 3]));",
        "11 22 23\n")]
    [InlineData("function f(a: boolean | undefined) { let y: number; if (a ?? ((y = 5), false)) { return () => 0; } return () => y; } console.log(f(undefined)());",
        "5\n")]
    [InlineData("function f(l: number[]) { let y: number; let a: number; [a = (y = 5)] = l; return () => y; } console.log(f([])());",
        "5\n")]
    public async Task WhatIsAssignedAnywayRuns(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected, run.StandardOutput);
    }

    // A call may have stored another value since the assignment that TypeScript narrows by.
    [Fact]
    public async Task AReadNarrowedToAbsenceGivesWhatTheVariableHoldsWhereThePlaceTakesIt()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const show = (a: number | undefined): string => String(a);
            const same = (a: unknown, b: unknown): boolean => a === b;
            let value: number | undefined;
            const refill = (n: number): void => { value = n; };
            value = undefined;
            console.log(show(value), same(value, undefined));
            refill(5);
            console.log(show(value), same(value, 5));
            const held: { v?: number } = { v: value };
            console.log(held.v);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("undefined true\n5 true\n5\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AReadNarrowedToAbsenceTrapsWhereThePlaceTakesNothingElse()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            let value: number | undefined;
            const refill = (n: number): void => { value = n; };
            value = undefined;
            refill(5);
            const nothing: undefined = value;
            console.log(nothing === undefined);
            """, expectedTrap: "TypeMismatch");
        Assert.Contains("main.ts:5:28: Unchanged for undefined", run.StandardError);
    }
}
