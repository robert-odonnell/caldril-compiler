using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Lowering over the upstream-shaped AST with the binder's symbols
// (engineering/typescript-evolution/phase-3/12-lowering-over-the-ast.html). These pin what the
// move from the raw parse tree changed: programs the old lowering compiled wrong or accepted
// against TypeScript's rules are now refused, and shapes the parse tree hid are now lowered.
// Expected output follows Caldril's TypeScript profile.
public sealed class LoweringOverTheAstTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // The old lowering compiled each of these and produced incorrect results.
    [Theory]
    // (It also kept only the first operand of a comma in a `for` head. That is now lowered:
    // StatementTests.ACommaInAForHeadRunsBothOperands.)
    // `++` on a string field joined "1" and produced "x1".
    [InlineData("class A { s: string = \"x\"; m(): void { this.s++; } } const a = new A(); a.m(); console.log(a.s);", "An arithmetic operand must be of type 'any', 'number', 'bigint' or an enum type.")]
    // A function expression has its own `this`; it took the method's.
    [InlineData("class A { x: number = 7; m(): () => number { return function (): number { return this.x; }; } } console.log(new A().m()());", "'this' implicitly has type 'any'")]
    // Redeclarations the binder reports, which the old scopes let shadow.
    [InlineData("let d = 1; let d = 2; console.log(d);", "Cannot redeclare block-scoped variable 'd'.")]
    [InlineData("function f(a: number, a: number): number { return a; } console.log(f(1, 2));", "Duplicate identifier 'a'.")]
    // A class used before its declaration, which JavaScript refuses at run time.
    [InlineData("const a = new A(); class A { }", "Class 'A' used before its declaration.")]
    [InlineData("class B extends A { } class A { }", "Class 'A' used before its declaration.")]
    public async Task ProgramsTheOldLoweringCompiledWrongAreRefused(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Says(message));
    }

    // Refusals the AST and the binder make precise, and the profile's own refusals.
    [Theory]
    [InlineData("console.log(y); let y = 1;", "Block-scoped variable 'y' used before its declaration.")]
    [InlineData("let x = x + 1;", "Block-scoped variable 'x' used before its declaration.")]
    [InlineData("function inc(x: number): number { return x + 1; } inc = (x: number) => x;", "Cannot assign to 'inc' because it is a function.")]
    // Generics are lowered (GenericsLoweringTests); a type parameter nothing infers is
    // `unknown`, a type argument since wave 9 (TypeRepresentationsContinuedTests). Optional
    // chaining on members is lowered (unions), and on an element access of an array or a string
    // (22-closing-the-wave-3-gaps.md); an unrestricted string cannot select a fixed slot.
    [InlineData("class A { x: number = 1; } const a = new A(); function get(k: string) { return a?.[k]; }", "can't be used to index type 'A'")]
    [InlineData("const o = [1]; for (const k in o) { console.log(k); }", "A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.")]
    [InlineData("class O { a?: number; } const o = new O(); delete o.a;", "Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.")]
    [InlineData("function f(): number { return arguments.length; }", "The implicit `arguments` object is not in Caldril at level 4. Declare a rest parameter.")]
    [InlineData("declare namespace N { export const x: number; } console.log(N.x);", "Using unbound 'N' is not in Caldril at level 4. Supply an implementation or import a declared binding.")]
    public async Task ConstructsAreRefusedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnusedAmbientNamespaceNeedsNoRuntimeValue()
    {
        var run = await Toolchain.RunLevel4Async("declare namespace N { export const x: number; } console.log(1);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    // A direct local capture becomes callable after the write,
    // including when the initializer itself could otherwise call it.
    [Fact]
    public async Task LocalClosureWaitsForTheInitializer()
    {
        const string source = "function g(): number { const f = () => x; let x: number = 2; return f(); } console.log(g());";
        Assert.Equal("2\n", await RunAsync(source));
        var early = await Toolchain.CompileAndRunAsync(source.Replace("number = 2", "number = f()"), expectedTrap: "NullDeref");
        Assert.Contains("FirstValue before declaration of x", early.StandardError);
    }

    // Forwarding a callback into a fresh object's field leaves the
    // captured cell unread until the first call. A later write shares that same cell.
    [Fact]
    public async Task ForwardedClosureReadsTheInitializedCell()
    {
        const string source = """
            class Reader {
                readonly read: () => number;
                constructor(read: () => number) { this.read = read; }
            }
            function store(read: () => number): Reader { return new Reader(() => read()); }
            function forward(read: () => number): Reader { return store(read); }
            function example(): number {
                const reader = forward(() => x);
                let x = 2;
                x += 3;
                return reader.read();
            }
            console.log(example());
            """;
        Assert.Equal("5\n", await RunAsync(source));
        var early = await Toolchain.CompileAndRunAsync(source.Replace("return store(read);", "read(); return store(read);"), expectedTrap: "NullDeref");
        Assert.Contains("FirstValue before declaration of x", early.StandardError);
    }

    // A refused declaration is reported once, not again at each use.
    [Fact]
    public async Task ARefusedDeclarationIsNotReportedAgainWhereItIsUsed()
    {
        var compilation = await Toolchain.CompileAsync("var x = 1; console.log(x); var y = 1; console.log(y);");
        Assert.Null(compilation.Image);
        Assert.Equal(2, compilation.Diagnostics.ErrorCount);
    }

    // Checker and profile errors point to the source construct before lowering.
    // spec: CMP-HIL-006(4)
    [Fact]
    public async Task StrictModeAndNameErrorsPrecedeProfileChecks()
    {
        const string source = "console.log(\"a\");\nwith (a) { }";
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Collection(compilation.Diagnostics.Items,
            error => Check(error, "TS1101", "with"),
            error => Check(error, "TS2410", "with (a)"),
            error => Check(error, "TS2304", "a"));

        static void Check(Caldril.Diagnostics.Diagnostic error, string code, string text)
        {
            Assert.Equal(code, error.ExternalCode);
            Assert.Equal(source.LastIndexOf(text, StringComparison.Ordinal), error.Span.Start);
            Assert.Equal(text.Length, error.Span.Length);
        }
    }

    // spec: CMP-HIL-006(4,8)
    [Theory]
    [InlineData("console.log(\"a\");\n@d class A { }", "d", "Cannot find name 'd'.")]
    [InlineData("console.log(\"a\");\nfunction d(value: Function): void {}\n@d class A { }", "@d",
        "Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.")]
    // The setter that the decorator is given has a signature that no file declares.
    [InlineData("class A { @((write, ctx) => { write(1); return write; })\nset size(value: number) { } }", "@",
        "Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.")]
    [InlineData("console.log(\"a\");\ntry { } catch (e = 1) { }", "1", "Catch clause variable cannot have an initializer.")]
    public async Task ShapesTheAdapterDoesNotBuildAreRefusedAtTheirSource(string source, string at, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.True(diagnostic.Says(message));
        Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), diagnostic.Span.Start);
    }

    // The type of a binding is known before its initializer is lowered, so a closure in
    // its own initializer can use it when its type does not depend on the closure's body.
    // The old lowering refused this without an annotation on the variable.
    [Fact]
    public async Task AClosureCanCallItselfThroughAnUnannotatedBinding()
    {
        Assert.Equal("3\n", await RunAsync("""
            let n = 0;
            let tick = (): void => { if (n < 3) { n++; tick(); } };
            tick();
            console.log(n);
            """));
    }

    [Fact]
    public async Task AnArrowFunctionInAMethodCallsTheBaseThroughSuper()
    {
        Assert.Equal("AB\n", await RunAsync("""
            class A { m(): string { return "A"; } }
            class B extends A {
              override m(): string { const f = () => super.m() + "B"; return f(); }
            }
            console.log(new B().m());
            """));
    }

    // Shapes the parse tree did not show as the old lowering expected: an empty class
    // element, a parenthesized type, and names spelled like contextual keywords.
    [Fact]
    public async Task ShapesTheParseTreeHidAreLowered()
    {
        Assert.Equal("1\n6\n6\n15\n", await RunAsync("""
            class A { ; x: number = 1; ; }
            console.log(new A().x);
            let n: (number) = 2;
            const f: ((x: number) => number) = (x) => x * n;
            console.log(f(3));
            class Store { get(): number { return 1; } set(v: number): number { return v; } of(): number { return 3; } }
            const store = new Store();
            console.log(store.get() + store.set(2) + store.of());
            let type = 4; let of = 5; let async = 6;
            console.log(type + of + async);
            """));
    }

    // spec: CMP-HIL-013(1,2)
    [Fact]
    public async Task OnlyACapturedBindingGetsACell()
    {
        const string shadow = "function run(): number { let n = 1; const f = (n: number) => n; const held = f; n++; return held(2) + n; } console.log(run());";
        const string capture = "function run(): number { let n = 1; const f = (m: number) => m + n; const held = f; n++; return held(2); } console.log(run());";
        var shadowed = await Toolchain.CompileAsync(shadow);
        Assert.DoesNotContain(Assert.IsType<ModuleImage>(shadowed.Image).TypeLayouts.Values, static layout => layout.IsCell);
        var captured = await Toolchain.CompileAsync(capture);
        Assert.Contains(Assert.IsType<ModuleImage>(captured.Image).TypeLayouts.Values, static layout => layout.IsCell);
        Assert.Equal("4\n", await RunAsync(shadow));
        Assert.Equal("4\n", await RunAsync(capture));
        Assert.Equal("3\n", await RunAsync("let n = 1; const f = (n: number) => n; console.log(f(2) + n);"));
    }
}
