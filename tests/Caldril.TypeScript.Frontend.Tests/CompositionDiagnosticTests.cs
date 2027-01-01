using System.Collections.Immutable;
using Caldril.Backend.Links;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// Which compositions the compiler refuses or warns about, and which it leaves to the check at run
// time. TypeScriptCompositionTests covers the composition itself.
public sealed class CompositionDiagnosticTests
{
    private static readonly Lazy<Task<TypeScriptLibrary>> Contract = new(() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Contract", [], ("contract.ts", """
        export interface Input { readonly name: string; }
        export interface IGenerator { readonly inputs: readonly Input[]; build(): string; }
        /** @composes generator */
        export async function compose(generator: IGenerator): Promise<string> { return generator.build(); }
        /** @composes generator */
        export async function composeAs(id: string, generator: IGenerator): Promise<string> { return id + generator.build(); }
        """)));

    // spec: CMP-SOURCE-009(5)
    [Theory]
    [InlineData("constructor(n: number) {}", "", "composeAs(\"child\", new Child(1))", "has a constructor, and it is made without one")]
    [InlineData("readonly state = 1;", "", "compose(new Child())", "instance field 'state'")]
    [InlineData("get size(): number { return 1; }", "", "compose(new Child())", "has an accessor")]
    [InlineData("readonly inputs: readonly Input[] = new Machine().inputs();", "class Machine { inputs(): Input[] { return []; } }", "compose(new Child())", "written in the class, without anything that runs")]
    [InlineData("readonly inputs: readonly Input[] = [...shared];", "const shared: Input[] = [];", "compose(new Child())", "reads a constant that others can change")]
    [InlineData("inputs: readonly Input[] = [];", "", "compose(new Child())", "public 'readonly' field")]
    public async Task ARefusalNamesTheRuleAtTheCall(string member, string declarations, string call, string rule)
    {
        var project = await Project(member, declarations, $"await {call};");
        AssertRefusal(TypeScriptCompiler.CompileProject(project, metadataOnly: true), project.Files[0].Text, "Child", call, rule);
        AssertRefusal(TypeScriptCompiler.CompileProject(project), project.Files[0].Text, "Child", call, rule);
    }

    // spec: CMP-SOURCE-006(2)
    [Theory]
    [InlineData("const on: boolean = 1 > 2; if (on) { await", "compose(new Child())", "}")]
    [InlineData("""
        async function guarded(flag: boolean): Promise<void> {
            const child: IGenerator = flag ? new Child() : new Child();
            if (flag) await
        """, "composeAs(\"child\", child)", "}")]
    public async Task AKnownConstructionInGuardedCodeIsWarnedAbout(string before, string call, string after) =>
        AssertWarning(await Project("readonly state = 1;", "", $"{before} {call}; {after}"), call, "Child", "instance field 'state'");

    // spec: CMP-SOURCE-006(2)
    [Theory]
    [InlineData("function publisher(): IGenerator { return new Child(); }", "await", "publisher()", "publisher()", "")]
    [InlineData("export class Machine { static publisher(): IGenerator { return new Child(); } }",
        "const child = Machine.publisher(); await", "child", "Machine.publisher()", "")]
    [InlineData("export class Machine { private publisher(): IGenerator { const child = new Child(); return child; }",
        "async publish(): Promise<void> { await", "this.publisher()", "Machine.publisher()", "} }")]
    [InlineData("export class Machine { #publisher(): IGenerator { return new Child(); }",
        "async publish(): Promise<void> { await", "this.#publisher()", "Machine.#publisher()", "} }")]
    public async Task AFixedCalleeIsFollowed(string declaration, string before, string argument, string path, string after)
    {
        var call = $"compose({argument})";
        AssertWarning(await Project("readonly state = 1;", "", $"{declaration}\n{before} {call}; {after}"), call, "Child", "instance field 'state'", path);
    }

    [Fact]
    public async Task ComputedInputsReturnedFromAnUnexportedClassMethodWarnAndTrap()
    {
        const string call = "compose(this.publisher())";
        var project = await Project("readonly inputs: readonly Input[] = new Machine().inputs();", "// π", $$"""
            class Machine {
                inputs(): Input[] { return []; }
                publisher(): IGenerator { return new MachineNumbers(); }
                async publish(): Promise<void> { await {{call}}; }
            }
            await new Machine().publish();
            """, "MachineNumbers");
        var result = AssertWarning(project, call, "MachineNumbers", "written in the class, without anything that runs", "Machine.publisher()");
        var run = await Toolchain.RunImageAsync(result.Image!, nameof(ComputedInputsReturnedFromAnUnexportedClassMethodWarnAndTrap),
            [(await Contract.Value).Path], expectedTrap: "TypeMismatch");
        Assert.Contains("written in the class, without anything that runs", run.StandardError, StringComparison.Ordinal);
    }

    private static readonly string[] RouteParts = ["The class 'MachineNumbers' (machine.ts:4)", "via Machine.publisher()", "written in the class, without anything that runs",
        "the call resolves to that implementation in this project"];

    [Fact]
    public async Task AnExportedClassMethodIsFollowedAcrossFilesInSourceOrder()
    {
        var project = await Project([new("part.ts", """
            import { Machine } from "./machine.ts";
            import { compose, composeAs } from "Contract/contract.ts";
            const m = new Machine();
            await composeAs("first", m.publisher());
            await compose(m.publisher());
            """), new("machine.ts", """
            import type { IGenerator, Input } from "Contract/contract.ts";
            import { compose } from "Contract/contract.ts";

            class MachineNumbers implements IGenerator {
                readonly inputs: readonly Input[] = new Machine().inputs();
                build(): string { return "numbers"; }
            }
            export class Machine {
                inputs(): Input[] { return []; }
                publisher(): IGenerator { return new MachineNumbers(); }
                async publish(): Promise<void> { await compose(this.publisher()); }
            }
            """)]);
        AssertWarnings(project);
        AssertWarnings(project with { Files = [.. project.Files.Reverse()] });

        static void AssertWarnings(TypeScriptProject input)
        {
            var compilation = TypeScriptCompiler.CompileProject(input);
            Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
            var locations = compilation.Diagnostics.Items.Select(warning =>
            {
                Assert.Equal((DiagnosticCode.IneligibleGenerator, DiagnosticSeverity.Warning), (warning.Code, warning.Severity));
                foreach (var part in RouteParts)
                    Assert.Contains(part, warning.Message, StringComparison.Ordinal);
                var file = input.Files[warning.Span.Source.Value - 1];
                return (file.Path, file.Text.Substring(warning.Span.Start, warning.Span.Length));
            });
            var expected = new Dictionary<string, string[]>
            {
                ["machine.ts"] = ["compose(this.publisher())"],
                ["part.ts"] = ["composeAs(\"first\", m.publisher())", "compose(m.publisher())"],
            };
            Assert.Equal(input.Files.SelectMany(file => expected[file.Path].Select(text => (file.Path, text))), locations);
        }
    }

    // A subclass in another file counts even when the caller never imports it; an interface or an
    // abstract class names no implementation. The run-time check decides.
    [Theory]
    [InlineData("export class Machine { publisher(): IGenerator { return new Child(); } }", """
        import type { IGenerator, Input } from "Contract/contract.ts";
        import { Machine } from "./part.ts";
        class Good implements IGenerator { readonly inputs: readonly Input[] = []; build(): string { return "good"; } }
        class Derived extends Machine { override publisher(): IGenerator { return new Good(); } }
        """)]
    [InlineData("interface Machine { publisher(): IGenerator; } class Maker implements Machine { publisher(): IGenerator { return new Child(); } }", null)]
    [InlineData("abstract class Machine { publisher(): IGenerator { return new Child(); } }", null)]
    public async Task AnOpenReceiverIsLeftToTheRunTimeCheck(string declarations, string? other)
    {
        var project = await Project("readonly state = 1;", "", declarations + "\nasync function publish(m: Machine): Promise<void> { await compose(m.publisher()); }");
        if (other is not null)
            project = project with { Files = project.Files.Add(new("derived.ts", other)), MainFile = null };
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        Assert.DoesNotContain(result.Diagnostics.Items, static d => d.Code == DiagnosticCode.IneligibleGenerator);
    }

    // spec: CMP-SOURCE-009(5)
    [Fact]
    public async Task AWarningCarriesItsClassRouteAndDeclaration()
    {
        var project = await Project("", "import { publisher } from './factory.ts';", "await compose(publisher());");
        project = project with { Files = project.Files.Add(new("factory.ts", """
            import type { IGenerator, Input } from "Contract/contract.ts";

            class Bad implements IGenerator { readonly inputs: readonly Input[] = []; readonly state = 1; build(): string { return "bad"; } }
            export function publisher(): IGenerator { return new Bad(); }
            """)) };
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.IneligibleGenerator, diagnostic.Code);
        var data = Assert.IsType<CompositionDiagnosticData>(diagnostic.Data);
        Assert.Equal(("Bad", new CompositionDeclaration("factory.ts", 3, 1)), (data.Class, data.Declaration));
        Assert.Equal(["publisher()"], data.Route);
        foreach (var part in new[] { "The class 'Bad' (factory.ts:3)", "via publisher()", data.Contract, data.Reason })
            Assert.Contains(part, diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConstConstructionsAreRefusedAtEachComposingFunction()
    {
        var project = await Project("readonly state = 1;", "", """
            const flag = true;
            const first: IGenerator = flag ? new Child() : new Child();
            const second: IGenerator = new Child();
            await composeAs("child", first);
            await compose(second);
            """);
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.Null(result.Image);
        Assert.Equal(["composeAs(\"child\", first)", "compose(second)"], result.Diagnostics.Items
            .Where(static d => d.Message.Contains("The class 'Child' cannot be given to", StringComparison.Ordinal))
            .Select(d => project.Files[0].Text.Substring(d.Span.Start, d.Span.Length)));
    }

    // spec: CMP-SOURCE-009(5). A local class that crosses the
    // compose boundary through an interface needs an eligibility slot.
    [Fact]
    public async Task LocalClassPublishesEligibility()
    {
        var project = await Project("", "", """
            function choose(): IGenerator { return new Child(); }
            console.log(await compose(choose()));
            """);
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!, nameof(LocalClassPublishesEligibility), [(await Contract.Value).Path]);
        Assert.Equal("child", run.StandardOutput.Trim());
    }

    // What is composed is known only where the program runs, or the call never runs.
    [Theory]
    [InlineData("""
        let b: IGenerator = new Child();
        while (true) { try { break; } finally { b = new Good(); } }
        await compose(b);
        """, false)]
    [InlineData("""
        let b: IGenerator = new Child();
        for (let i = 0; i < 2; i++) { try { continue; } finally { b = new Good(); } }
        await compose(b);
        """, false)]
    [InlineData("""
        let b: IGenerator = new Child();
        exit: { try { break exit; } finally { b = new Good(); } }
        await compose(b);
        """, false, true)]
    [InlineData("""
        let b: IGenerator = new Child();
        for (let i = 0; i < 2; i++) { const alias: IGenerator = b; b = alias; }
        await compose(b);
        """, true)]
    [InlineData("""
        async function run(): Promise<void> {
            let b: IGenerator = new Child();
            const alias: IGenerator = b;
            const replace = (): void => { b = new Good(); };
            replace();
            await compose(alias);
        }
        await run();
        """, true)]
    [InlineData("""
        if ((false)) { await compose(new Child()); }
        function enabled(): boolean { return false; }
        if (enabled()) { await composeAs("child", new Child()); }
        const disabled = false;
        if (disabled) { await compose(new Child()); }
        if (1 > 2) { await compose(new Child()); }
        async function unused(): Promise<void> { await compose(new Child()); }
        """, false)]
    public async Task ACompositionWithoutAStaticProofUsesTheRunTimeCheck(string body, bool traps, bool labelled = false)
    {
        var project = await Project("readonly state = 1;", "class Good implements IGenerator { readonly inputs: readonly Input[] = []; build(): string { return 'good'; } }", body);
        var result = TypeScriptProjects.Compile(labelled ? TestLevel.Level2 : TestLevel.Level4, project);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!, nameof(ACompositionWithoutAStaticProofUsesTheRunTimeCheck),
            [(await Contract.Value).Path], expectedTrap: traps ? "TypeMismatch" : null);
        Assert.Equal(traps, run.ExitCode != 0);
    }

    private static async Task<TypeScriptProject> Project(ImmutableArray<TypeScriptSourceFile> files) =>
        new("Parts", files, files[0].Path, [(await Contract.Value).Module])
        { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };

    // The class stands at line 5 of part.ts.
    private static Task<TypeScriptProject> Project(string member, string declarations, string body, string name = "Child") =>
        Project([new("part.ts", $$"""
            import type { IGenerator, Input } from "Contract/contract.ts";
            import { compose, composeAs } from "Contract/contract.ts";

            {{declarations}}
            class {{name}} implements IGenerator {
                {{member}} {{(member.Contains("inputs: ", StringComparison.Ordinal) ? "" : "readonly inputs: readonly Input[] = [];")}}
                build(): string { return "child"; }
            }
            {{body}}
            """)]);

    private static void AssertRefusal(TypeScriptCompilation result, string source, string generator, string call, string rule)
    {
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.Message.Contains($"The class '{generator}' cannot be given to", StringComparison.Ordinal));
        Assert.Equal((DiagnosticCode.HirLoweringError, DiagnosticSeverity.Error), (diagnostic.Code, diagnostic.Severity));
        var data = Assert.IsType<CompositionDiagnosticData>(diagnostic.Data);
        Assert.Equal(generator, data.Class);
        Assert.Empty(data.Route);
        foreach (var part in new[] { data.Contract, data.Reason, rule })
            Assert.Contains(part, diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal(call, source.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
    }

    private static TypeScriptCompilation AssertWarning(TypeScriptProject project, string call, string generator, string rule, string? path = null)
    {
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal((DiagnosticCode.IneligibleGenerator, DiagnosticSeverity.Warning), (diagnostic.Code, diagnostic.Severity));
        foreach (var part in new[] { $"The class '{generator}' (part.ts:5) cannot be given to", rule, path is null ? "" : $"via {path}" })
            Assert.Contains(part, diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal(call, project.Files[0].Text.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        return result;
    }
}
