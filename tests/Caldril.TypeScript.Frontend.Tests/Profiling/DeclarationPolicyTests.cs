namespace Caldril.TypeScript.Frontend.Tests.Profiling;

public sealed class DeclarationPolicyTests
{
    private const string Parts = """
        export interface Part { size: number; }
        export const Parts: Provision<Part> = Symbol("parts");
        export class A implements Part { size: number = 1; }

        """;

    // spec: CMP-TOKEN-002(1,2), CMP-TOKEN-004(2,3).
    public static TheoryData<string, string> Refused { get; } = new()
    {
        { "TS2554", Parts + "provide(Parts);" },
        { "provision-token-use", Parts + "const other = Symbol(\"o\"); provide(other, A);" },
        { "provision-token-use", Parts + "provide(Parts as Provision<Part>, A);" },
        { "provide-declaration", Parts + "provide(Parts, class { size: number = 1; });" },
        { "provide-declaration", Parts + "class C implements Part { size: number = 1; } provide(Parts, C);" },
        { "provide-declaration", Parts + "export abstract class C implements Part { size: number = 1; } provide(Parts, C);" },
        { "provide-declaration", Parts + "export class C<T> implements Part { size: number = 1; } provide(Parts, C);" },
        { "provide-declaration", Parts + "export class C implements Part { size: number = 1; private constructor() {} } provide(Parts, C);" },
        { "provide-declaration", Parts + "export class C implements Part { constructor(public size: number) {} } provide(Parts, C);" },
        { "provide-declaration", Parts + "provide(Parts, A); provide(Parts, A);" },
        { "provide-declaration", Parts + "provide(Parts, A); console.log(1);" },
        { "provide-declaration", Parts + "export class C { size: number = 1; } provide(Parts, C);" },
        { "providers-argument", Parts + "export function f(): void { for (const p of providers(Parts as Provision<Part>)) { console.log(1); } }" },
        { "providers-argument", Parts + "export function f(b: boolean): void { for (const p of providers(b ? Parts : Parts)) { console.log(1); } }" },
        { "provision-token-use", Parts + "let p: Provision<Part>;" },
        { "provision-token-use", Parts + "export function f(x: unknown): void { x as Provision<Part>; }" },
        { "provision-token-use", Parts + "const p = null as never as Provision<Part>;" },
        { "provision-token-use", Parts + "const xs: Provision<Part>[] = [];" },
        { "provision-token-use", Parts + "const m = new Map<string, Provision<Part>>();" },
        { "provision-token-use", Parts + "export function f(): Provision<Part> { throw new Error(); }" },
        { "provision-token-use", Parts + "export function* g(): Generator<Provision<Part>, void, unknown> {}" },
        { "provision-token-use", Parts + "export class C { p?: Provision<Part>; }" },
        { "provision-token-use", Parts + "export type U = Provision<Part> | null; export let u: U = null;" },
        { "provision-token-use", Parts + "function id<T>(x: T): T { return x; } id(Parts);" },
        { "provision-token-use", Parts + "export async function f(): Promise<unknown> { return Parts; }" },
        { "provision-token-interface", "const t: Provision<number> = Symbol(\"t\");" },
        { "provision-token-interface", "interface I<T> { x: T; } export const t: Provision<I<number>> = Symbol(\"t\");" },
        { "provision-token-use", Parts + "const q = Parts;" },
        { "provision-token-use", Parts + "Parts;" },
        { "provision-token-use", Parts + "console.log(typeof Parts);" },
        { "provision-token-use", Parts + "const o = { Parts };" },
        { "provision-token-use", Parts + "console.log(\"x\", [Parts].length);" },
        { "provision-token-use", Parts + "export function f(): boolean { return Parts === Parts; }" },
        { "provision-token-use", Parts + "export function f(p: Provision<Part>): void {}" },
        { "provision-token-use", Parts + "type Q = typeof Parts; export class C { q: Q | null = null; }" },
        { "provision-token-use", Parts + "function f(x = Parts): void {}" },
        { "provide-declaration", Parts + "let B = A; provide(Parts, B);" },
        { "provide-declaration", Parts + "const B = A; provide(Parts, B); provide(Parts, A);" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task RefusesInvalidProvisionDeclarations(string rule, string source)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => (d.Rule ?? d.ExternalCode) == rule);
    }

    public static TheoryData<string, string> Accepted { get; } = new()
    {
        // Assignment may follow capture. The value must be present at the read.
        { "1", "function f(): void { let x: number; const g = (): number => x; x = 1; console.log(g()); } f();" },
        { "1", "{ let x: number; const g = (): number => x; x = 1; console.log(g()); }" },
        { "1", "function f(): void { let x: number; const o = { m(): number { return x; } }; x = 1; console.log(o.m()); } f();" },
        { "1", "switch (1 as number) { case 1: let x: number; const g = (): number => x; x = 1; console.log(g()); }" },
        { "1", "let x: number; function f(): number { return x; } x = 1; console.log(f());" },
        { "1", "{ let x: number; class L { m(): number { return x; } } x = 1; console.log(new L().m()); }" },
        { "2", "class A { static n(): number { return 2; } static m(): number { return (this).n(); } } console.log(A.m());" },
        { "1", "{ const g = (): number => x; const x: number = 1; console.log(g()); }" },
        { "2 3", "const out: number[] = []; for (const i of [1, 2]) { const g = (): number => x + i; const x: number = 1; out.push(g()); } console.log(out.join(\" \"));" },
        { "2", "{ class L { v: number = 2; } function g(): number { return new L().v; } console.log(g()); }" },
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task ItRuns(string output, string program) =>
        Assert.Equal(output, (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program)).StandardOutput.Trim());

    [Theory]
    [InlineData("function f(): void { let x: number; function g(): number { return x; } console.log(g()); x = 1; } f();")]
    [InlineData("let x: number; function f(): number { return x; } console.log(f()); x = 1;")]
    [InlineData("{ let x: number; class L { m(): number { return x; } } console.log(new L().m()); x = 1; }")]
    public async Task EarlyReadsTrapAtTheRead(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        var reason = source.StartsWith("function", StringComparison.Ordinal) ? "FirstValue" : @"'x' is read before it is assigned \(FirstValue\)";
        Assert.Matches($@"^trap NullDeref: main\.ts:1:\d+: {reason}", run.StandardError);
        Assert.Empty(run.StandardOutput);
    }

    // Local classes are excluded even when a captured binding is assigned before construction.
    [Theory]
    [InlineData("function f(): void { let x: number; class L { v: number = x; } x = 1; console.log(new L().v); } f();")]
    [InlineData("function f(): void { let x: number; class L { v: number = x; } console.log(new L().v); x = 1; } f();")]
    [InlineData("function f() { let x: number | null; const L = class { v = x; }; console.log(new L().v); x = null; } f();")]
    [InlineData("function f() { let x: number; class L { constructor() { console.log(x); } } new L(); x = 1; } f();")]
    public async Task AClassInsideAFunctionIsRefused(string source)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(compilation.Image);
        Assert.Equal("Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task AClassCapturesTheCellAndDistinguishesNullFromAnUnsetValue()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            {
                let x: number | null;
                let y: number | undefined;
                class L {
                    value = x;
                    optional = y;
                    constructor() { console.log(x); }
                    read() { return x; }
                }
                x = null;
                const first = new L();
                x = 7;
                y = 8;
                const second = new L();
                console.log(first.value, first.optional, first.read(), second.value, second.optional);
            }
            """);
        Assert.Equal("null\n7\nnull undefined 7 7 8\n", run.StandardOutput);
    }

    // A library publishes a class its exports reach, exported or not.
    [Theory]
    [InlineData("export function make(): Hidden { return new Hidden(); }")]
    [InlineData("export class A extends Hidden {}")]
    [InlineData("export const h: Hidden[] = [];")]
    [InlineData("export interface I { h: Hidden; }")]
    public async Task AnExportMayNameAClassThatIsNotExported(string export)
    {
        var compilation = await Toolchain.CompileProjectAsync(null, ("a.ts", "class Hidden { v: number = 1; } " + export));
        Assert.True(!compilation.Diagnostics.HasErrors, TypeScriptProjects.Describe(compilation));
    }
}
