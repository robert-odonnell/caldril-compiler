using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SymbolTokenTests
{
    // spec: CMP-TOKEN-002(1), CMP-OWNERSHIP-002(3), VM-LOAD-018(5)
    [Fact]
    public async Task ATokenInAnInertFileCanBeUsedAcrossFilesAndProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "TokenLibrary", [],
            ("generator.ts", "export interface Generator { build(): string; }"),
            ("tokens.ts", """
                import type { Generator } from "./generator.ts";
                export const Parts: Provision<Generator> = Symbol("parts");
                """),
            ("reader.ts", """
                import { Parts } from "./tokens.ts";
                export function count(): number { return providers(Parts).count(); }
                """));
        var linked = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module],
            ("app.ts", "import { count } from 'TokenLibrary/reader.ts'; console.log(count());"));
        Assert.True(linked.Succeeded, TypeScriptProjects.Describe(linked));
        var image = linked.Image!;
        Assert.Contains(image.Origins, origin => origin.Identity.Value == "TokenLibrary" &&
            origin.Effect == ModuleInitializationEffect.Inert);
        var definition = Assert.Single(image.Tokens, token => token.Kind == TokenKind.Provision);
        Assert.Equal("Parts", definition.Identity.Name);
        Assert.IsType<ModuleTypeIdentity.Nominal>(definition.ServiceType.Identity);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Parts } from "TokenLibrary/tokens.ts";
            import { count } from "TokenLibrary/reader.ts";
            console.log(providers(Parts).count() === count());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true\n", run.StandardOutput);
        Assert.DoesNotContain(image.References, static reference => reference.Identity.Value is "Std" or "Prelude");
    }

    [Fact]
    public async Task ASymbolKeepsItsIdentityThroughAnotherLibrary()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "TokenSource", [],
            ("api/tokens.ts", """export const Parts = Symbol("same");"""));
        var bridge = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "TokenBridge", [library], ("bridge.ts", """
            import { Parts } from "TokenSource/api/tokens.ts";
            export const Other = Symbol("same");
            export function echo(): symbol { return Parts; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library, bridge], [("app.ts", """
            import { Parts } from "TokenSource/api/tokens.ts";
            import { Other, echo } from "TokenBridge/bridge.ts";
            const local: symbol = Other;
            const other: symbol = Parts;
            console.log(Parts === echo(), local === Other, other === local);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true false\n", run.StandardOutput);
    }

    [Fact]
    public async Task SameNameAndDescriptionInDifferentModulesGiveDistinctSymbols()
    {
        const string declaration = "export const Parts = Symbol('same');";
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "FirstTokens", [], ("tokens.ts", declaration));
        var second = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "SecondTokens", [], ("tokens.ts", declaration));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first, second], [("app.ts", """
            import { Parts as first } from "FirstTokens/tokens.ts";
            import { Parts as second } from "SecondTokens/tokens.ts";
            const one: symbol = first, two: symbol = second;
            console.log(one === two);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("false\n", run.StandardOutput);
    }

    // The description has no part in identity.
    [Fact]
    public async Task OrdinarySymbolsKeepIdentityAsValuesAndMapKeys()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const first: unique symbol = Symbol("same");
            const second = Symbol("same");
            function kind(value: unknown): string { return typeof value; }
            const alias: symbol = first;
            const table = new Map<symbol, number>();
            table.set(alias, 7);
            table.set(second, 9);
            console.log(alias === first, table.get(first), table.get(second), table.size, kind(first));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true 7 9 2 symbol\n", run.StandardOutput);
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016(1).
    [Fact]
    public async Task SymbolMembersCoexistWithTheirDescriptions()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const key: unique symbol = Symbol("name");
            interface Pair { name: number; [key]: number }
            const pair: Pair = { name: 1, [key]: 2 };
            const alias: typeof key = key;
            pair[alias] += 5;
            const copy: Pair = { ...pair };
            const dictionary: Record<string, number> = { ["þ@key@1"]: 4 };
            console.log(copy.name, copy[key], dictionary["þ@key@1"]);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 7 4\n", run.StandardOutput);
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016(1).
    [Fact]
    public async Task ImportedSymbolSelectsTheExportersMember()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "SymbolSource", [], ("keys.ts", """
            export const key: unique symbol = Symbol("value");
            export const read = Symbol("value");
            export class Counter { [key] = 10; [read](): number { return this[key] + 1; } }
            export function counter(): Counter { return new Counter(); }
            export interface Entry { [key]: number; value: number }
            export function entry(): Entry { return { [key]: 6, value: 2 }; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { key as alias, entry, counter, read, type Entry } from "SymbolSource/keys.ts";
            const object = entry();
            const k: typeof alias = alias;
            const copy: Entry = { [k]: 3, value: 4 };
            console.log(object[alias], object.value, counter()[alias], counter()[read](), copy[k]);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("6 2 10 11 3\n", run.StandardOutput);
    }

    // spec: RMOD-IDENTITY-005(1). Source spelling alone cannot satisfy a
    // declaration key, including inside a nested linked shape.
    [Fact]
    public async Task StringPropertyCannotStandForAnImportedSymbol()
    {
        var provider = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tagged", [], ("keys.ts", """
            export const key = Symbol();
            export interface Entry { [key]: number }
            export function read(value: { inner: Entry }): number { return value.inner[key]; }
            """));
        var importer = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "consumer", "main.ts", [provider.Module],
            ("main.ts", "import {read} from 'Tagged/keys.ts'; console.log(read({inner: {key: 1}}));"));
        Assert.False(importer.Succeeded);
        Assert.Contains(importer.Diagnostics.Items, item => item.ExternalCode is "TS2353" or "TS2741" or "TS2345");
    }

    [Fact]
    public async Task SymbolMethodOnAnObjectLiteralUsesInterfaceDispatch()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const invoke = Symbol("call");
            interface Action { [invoke](n: number): number }
            const object: Action = { [invoke](n: number): number { return n * 2; } };
            function apply(a: Action): number { return a[invoke](3); }
            console.log(apply(object));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("6\n", run.StandardOutput);
    }

    // Naming the implementation module explicitly
    // cannot create a symbol outside the declaration form.
    [Fact]
    public async Task ExplicitRuntimeReferenceCannotConstructAnOrdinarySymbol()
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "consumer", "main.ts", [await Toolchain.RuntimeLibraryAsync()], ("main.ts", """
            import { OrdinarySymbol } from "Caldril.TypeScript.Runtime/generic-functions.ts";
            const forged = new OrdinarySymbol();
            """));
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.ReferenceReadFailed, diagnostic.Code);
        Assert.Contains("reserved module identity 'Caldril.TypeScript.Runtime'", diagnostic.Message);
    }

    // Dispatch uses the key declaration even when descriptions repeat.
    [Fact]
    public async Task ClassOverrideKeepsItsSymbolSlot()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const field = Symbol("read");
            const method = Symbol("read");
            class Base {
                [field] = 3;
                [method](): number { return this[field]; }
            }
            class Child extends Base {
                override [method](): number { return this[field] + 5; }
            }
            function read(instance: Base): number { return instance[method](); }
            console.log(read(new Child()));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("8\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function fresh() { return Symbol(); } console.log(fresh() === fresh());", "false")]
    [InlineData("class C { static readonly purported: unique symbol = Symbol(); } console.log(C.purported === C.purported);", "true")]
    [InlineData("const a = Symbol(); const b = Symbol(); function read(o: { [a]: number; [b]: number }, k: typeof a | typeof b) { return o[k]; } const obj = { [a]: 1, [b]: 2 }; console.log(read(obj, a), read(obj, b));", "1 2")]
    [InlineData("const desc = 'x'; const bad: unique symbol = Symbol(desc); console.log(bad.description);", "x")]
    [InlineData("let x: symbol = Symbol('x'); console.log(typeof x);", "symbol")]
    [InlineData("function f(): symbol { return Symbol('x'); } console.log(f() === f());", "false")]
    [InlineData("const x = Symbol.for('x'); console.log(x === Symbol.for('x'));", "true")]
    [InlineData("function f(): void { console.log(Symbol['for']('x') === Symbol.for('x')); } f();", "true")]
    public async Task OrdinarySymbolValuesHaveJavaScriptIdentity(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AGeneralSymbolCannotIndexASpecificKey()
    {
        var result = await Toolchain.CompileAsync("const key = Symbol(); function read(o: { [key]: number }, k: symbol) { return o[k]; }");
        Assert.Null(result.Image);
        Assert.Equal("TS7053", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task AClaimDoesNotProveSymbolIdentity()
    {
        var result = await Toolchain.CompileAsync("const key = Symbol(); function fake(other: symbol) { return other as typeof key; }");
        Assert.Null(result.Image);
        Assert.Equal("Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("const x: Token<string> = Symbol('x'); console.log(x === x);")]
    [InlineData("export const x: Token<string> = Symbol('x'); function f(t: Token<number>): Token<number> { return t; } class C { t?: Token<C>; }")]
    [InlineData("type Alias = Token<string>; let x: Alias | undefined;")]
    public async Task AnUndeclaredTokenIsReportedAtEachUse(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var uses = System.Text.RegularExpressions.Regex.Matches(source, @"\bToken\b").Select(m => m.Index);
        Assert.Equal(uses, result.Diagnostics.Items.Select(d => d.Span.Start));
        Assert.All(result.Diagnostics.Items, diagnostic =>
        {
            Assert.Equal("TS2304", diagnostic.ExternalCode);
            Assert.Contains("Cannot find name 'Token'", diagnostic.Message);
            Assert.Equal("Token", source.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        });
    }

    // spec: CMP-TOKEN-002(1)
    [Theory]
    [InlineData("interface I { a: number; } const x: Provision<I> = Symbol();", "initialized with Symbol and a string literal")]
    [InlineData("interface I { a: number; } const s = 's'; const x: Provision<I> = Symbol(s);", "initialized with Symbol and a string literal")]
    public async Task ProvisionDescriptionsMustBeWrittenInTheCall(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, diagnostic =>
            diagnostic.Code == DiagnosticCode.HirLoweringError && diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }
}
