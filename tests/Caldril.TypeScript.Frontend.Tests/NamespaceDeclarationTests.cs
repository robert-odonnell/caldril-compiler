namespace Caldril.TypeScript.Frontend.Tests;

// Namespace blocks execute in order and share exported bindings.
public sealed class NamespaceDeclarationTests
{
    [Theory]
    [InlineData("namespace N {} console.log(1);", "1")]
    [InlineData("namespace N { const hidden = 2; export let x = hidden; export function read() { return x; } } namespace N { const hidden = 3; x += hidden; } N.x++; console.log(N.read());", "6")]
    [InlineData("namespace A.B { export const x = 4; } console.log(A.B.x);", "4")]
    [InlineData("function f() { return 3; } namespace f { export const x = 4; } console.log(f() + f.x);", "7")]
    [InlineData("class C { n = 2; } namespace C { export let extra = 5; } console.log(new C().n + C.extra);", "7")]
    [InlineData("class C {} namespace C { export let extra = 1; } C.extra += 5; console.log(C.extra);", "6")]
    [InlineData("enum E { A = 2 } namespace E { export const extra = 5; } console.log(E.A + E.extra);", "7")]
    [InlineData("namespace N { export const x = f(); export function f() { return 9; } } console.log(N.x);", "9")]
    [InlineData("namespace N { export const before = f; export function f() { return 1; } } console.log(N.before === N.f);", "true")]
    [InlineData("namespace N { export type Size = number; } const n: N.Size = 7; console.log(n);", "7")]
    [InlineData("namespace N { export let x = 4; } N['x'] = 6; console.log(N['x']);", "6")]
    [InlineData("namespace N { export const x = 1; } const a = N; console.log(a.x);", "1")]
    [InlineData("namespace N.M { export const x = 1; } const a = N.M; console.log(a.x);", "1")]
    [InlineData("namespace N { export const x = 3; } const k = 'x'; console.log(N[k]);", "3")]
    [InlineData("namespace N { export const x = 3; } console.log(N?.x);", "3")]
    public async Task RunsNamespaceDeclarations(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }

    [Theory]
    [InlineData("namespace N { export let __proto__ = 1; }", "Changing an object's prototype is not in Caldril at level 2. Declare the methods in a class body.")]
    [InlineData("function f() {} namespace f { export const length = 2; }", "Exporting 'length' on a function through its namespace is not in Caldril at level 2. Choose a different export name or use a separate namespace.")]
    public async Task RefusesReservedNamespaceMembers(string source, string message)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(compilation.Image);
        Assert.Equal(message, Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("module M { export const x = 1; }", "TS1540: A 'namespace' declaration should not be declared using the 'module' keyword. Please use the 'namespace' keyword instead.")]
    [InlineData("declare module 'other' { export const x: number; }", "TS2664: Invalid module name in augmentation, module 'other' cannot be found.")]
    [InlineData("namespace N { export type T = number; } const a = N;", "TS2708: Cannot use namespace 'N' as a value.")]
    public async Task RefusesInvalidOrTypeOnlyNamespaces(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Matches(message));
    }

    [Fact]
    public async Task ProjectImportsShareNamespaceState()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("main.ts", [
            ("source.ts", "export namespace N { export let x = 3; export function read() { return x; } }"),
            ("main.ts", "import { N } from './source.ts'; N.x += 4; console.log(N.read());")]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("7", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task EarlyNamespaceReadTraps()
    {
        var run = await Toolchain.CompileAndRunAsync(
            "function peek() { return N.x; } console.log(peek()); namespace N { export let x = 7; }", expectedTrap: "NullDeref");
        Assert.StartsWith("trap NullDeref: program.ts:1:26: FirstValue of N.x", run.StandardError, StringComparison.Ordinal);
    }
}
