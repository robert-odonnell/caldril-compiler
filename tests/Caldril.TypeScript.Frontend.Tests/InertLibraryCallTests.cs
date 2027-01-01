using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Module-level calls that have no effect need no order between files:
// `create<T>()`, and a function or static method whose body is inert, in the project or in a
// TypeScript library. The linked bodies prove this for both.
public sealed class InertLibraryCallTests
{
    private const string App = "import { value as j } from \"./j.ts\";\nimport { value as k } from \"./k.ts\";\nconsole.log(j, k);";

    private const string Maths = """
        const HALF_TURN = 180;
        export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
        export const twice = (n: number): number => n * 2;
        export class V2 {
          static made = 0;
          constructor(readonly x: number, readonly y: number) {}
          static create(x: number, y: number): V2 { return new V2(x, y); }
          static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
          length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
        }
        export function logged(n: number): number { console.log(n); return n; }
        export function called(f: () => number): number { return f(); }
        export function pick(n: number): number;
        export function pick(n: string): string;
        export function pick(n: number | string): number | string { return n; }
        """;

    private static Task<TypeScriptLibrary> MathsAsync(string text = Maths) => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Maths", [], ("maths.ts", text));

    // Two files, each with the statement at its top level, and neither importing the other.
    private static (string, string)[] Pair(string source) => [("app.ts", App), ("j.ts", source), ("k.ts", source)];

    private static async Task<TypeScriptCompilation> PairAsync(TypeScriptLibrary library, string names, string value) =>
        await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], Pair($"import {{ {names} }} from \"Maths/maths.ts\";\nexport const value = {value};"));

    [Theory]
    [InlineData("export { create };", "import { create, type IModelling } from '@sample/modelling';\nconst model = create<IModelling>();")]
    [InlineData("export { create as open };", "import { open, type IModelling } from '@sample/modelling';\nconst model = open<IModelling>();")]
    [InlineData("export { create };", "import * as m from '@sample/modelling';\nconst model = m.create<m.IModelling>();")]
    [InlineData("", "import type { IModelling } from '@sample/modelling';\nconst model = create<IModelling>();")]
    [InlineData("export { create };\nexport class Part { constructor(readonly model: IModelling) {} }\nexport function hold(model: IModelling): Part { return new Part(model); }",
        "import { create, hold, type IModelling } from '@sample/modelling';\nconst part = hold(create<IModelling>());\nconst model = create<IModelling>();")]
    public async Task TwoPartsEachTakingTheirHandleCompile(string exports, string part)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@sample", [], ("modelling.ts", """
            /** @library sample.modelling
             * @namespace Sample */
            export interface IModelling { box(width: number): string; }

            """ + exports));
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module],
            ("app.ts", "import { build as j } from \"./j.ts\";\nimport { build as k } from \"./k.ts\";\nconsole.log(j(1), k(2));"),
            ("j.ts", part + "\nexport function build(n: number): string { return model.box(n); }"),
            ("k.ts", part + "\nexport function build(n: number): string { return model.box(n); }"));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Contains(compiled.Image!.Imports, import => import is ModuleImport.Native { Library: "sample.modelling", IsCreate: true });
    }

    // A method of the handle is the host's, which can do anything.
    [Fact]
    public async Task CallingAMethodOfTheHandleIsStillAnEffect()
    {
        const string source = """
            /** @library sample.modelling */
            export interface IModelling { box(width: number): string; }
            """;
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@sample", [], ("modelling.ts", source +
            "\nexport function boxed(model: IModelling): string { return model.box(1); }"));
        Assert.DoesNotContain("@inert", library.Module.Declarations.Single(file => file.Path == "modelling.ts").Text, StringComparison.Ordinal);
        foreach (var value in new[] { "create<IModelling>().box(1)", "boxed(create<IModelling>())" })
        {
            var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module],
                Pair($"import {{ boxed, type IModelling }} from '@sample/modelling';\nexport const value = {value};\nexport const other = boxed;"));
            Assert.Contains("'j.ts' and 'k.ts' both do something when they are loaded", TypeScriptProjects.Describe(refused), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TwoPartsCallingALibrarysPureFunctionsCompileAndRun()
    {
        var library = await MathsAsync();
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [
            ("app.ts", App),
            ("j.ts", "import { V2, degToRad } from \"Maths/maths.ts\";\nexport const axis = V2.create(1, 0);\nexport const value = degToRad(180);"),
            ("k.ts", "import * as maths from \"Maths/maths.ts\";\nexport const value = maths.twice(maths.pick(4));\nexport const held = maths.V2.create(maths.degToRad(3), 1);")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3.141592653589793 8\n", run.StandardOutput);
    }

    // Startup is determined by checked bodies, even if a declaration claims
    // that an effectful function is inert.
    [Fact]
    public async Task AnInertTagCannotHideALibraryEffect()
    {
        var library = await MathsAsync();
        var text = library.Module.Declarations.Single(file => file.Path == "maths.ts").Text;
        Assert.DoesNotContain("@inert", text, StringComparison.Ordinal);
        var tagged = await LibraryObjects.ChangeDeclarationAsync(library.Module, "maths.ts", declarations =>
            declarations.Replace("export declare function logged(", "/** @inert */\nexport declare function logged(", StringComparison.Ordinal));
        var refused = await PairAsync(library with { Module = tagged }, "logged", "logged(1)");
        Assert.Contains("both do something when they are loaded", TypeScriptProjects.Describe(refused), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("logged", "logged(1)")]
    [InlineData("called", "called(() => 1)")]
    [InlineData("V2", "V2.counted(1).x")]
    [InlineData("degToRad, logged", "degToRad(logged(1))")]
    public async Task ALibraryCallThatIsNotProvedInertStaysAnEffect(string names, string value)
    {
        var refused = await PairAsync(await MathsAsync(), names, value);
        Assert.Contains("'j.ts' and 'k.ts' both do something when they are loaded, and neither imports the other", TypeScriptProjects.Describe(refused), StringComparison.Ordinal);
    }

    // A function that a library builds from another library's inert ones is inert too.
    [Fact]
    public async Task InertnessCarriesAcrossLibraries()
    {
        var maths = await MathsAsync();
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [maths], ("m.ts", """
            import { V2, degToRad, logged } from "Maths/maths.ts";
            export { twice } from "Maths/maths.ts";
            export function turned(degrees: number): V2 { return V2.create(degToRad(degrees), 0); }
            export function noisy(n: number): number { return logged(n); }
            """));
        async Task<TypeScriptCompilation> Compile(string name) => await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [middle.Module, maths.Module],
            ("app.ts", "import \"./j.ts\";\nimport \"./k.ts\";"),
            ("j.ts", $"import {{ {name} }} from \"Middle/m.ts\";\nexport const j = {name}(1);"), ("k.ts", $"import {{ {name} }} from \"Middle/m.ts\";\nexport const k = {name}(2);"));
        foreach (var name in new[] { "turned", "twice" })
        {
            var compiled = await Compile(name);
            Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        }
        Assert.Contains("both do something when they are loaded", TypeScriptProjects.Describe(await Compile("noisy")), StringComparison.Ordinal);
    }

    // The first executable retains the original object. A rebuild must
    // check the changed body and refuse the files relying on its inertness.
    [Fact]
    public async Task ALibraryThatLosesTheFactIsCaughtWhenTheProgramIsRebuilt()
    {
        var before = await PairAsync(await MathsAsync(), "degToRad", "degToRad(3)");
        Assert.True(before.Succeeded, TypeScriptProjects.Describe(before));
        var changed = await MathsAsync(Maths.Replace("{ return degrees * Math", "{ console.log(degrees); return degrees * Math", StringComparison.Ordinal));
        var after = await PairAsync(changed, "degToRad", "degToRad(3)");
        Assert.Contains("j.ts:2:22: degToRad(3)", TypeScriptProjects.Describe(after), StringComparison.Ordinal);
        var run = await Toolchain.RunImageAsync(before.Image!, nameof(ALibraryThatLosesTheFactIsCaughtWhenTheProgramIsRebuilt), []);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0.05235987755982988 0.05235987755982988\n", run.StandardOutput);
    }

    // Within one project the bodies are read directly.
    [Theory]
    [InlineData("V2.create(1, 0)", true)]
    [InlineData("V3.create(1, 0)", true)]
    [InlineData("pick(1)", true)]
    [InlineData("degToRad(3)", true)]
    [InlineData("V2.counted(1)", false)]
    [InlineData("V2.self(1)", false)]
    [InlineData("again(1)", false)]
    public async Task ACallOfTheProjectsOwnFunctionIsAsInertAsItsBody(string call, bool inert)
    {
        var name = call[..call.IndexOfAny(['.', '('])];
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [],
            ("app.ts", "import \"./j.ts\";\nimport \"./k.ts\";"),
            ("lib.ts", Maths.Replace("static made = 0;", "static made = 0;\n  static self(n: number): V2 { return this.create(n, V2.made); }", StringComparison.Ordinal) +
                "\nexport class V3 extends V2 {}\nexport function again(n: number): number { return n > 0 ? again(n - 1) : 0; }"),
            ("j.ts", $"import {{ {name} }} from \"./lib.ts\";\nexport const j = {call};"), ("k.ts", $"import {{ {name} }} from \"./lib.ts\";\nexport const k = {call};"));
        Assert.True(inert == compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        if (!inert)
            Assert.Contains("both do something when they are loaded", TypeScriptProjects.Describe(compiled), StringComparison.Ordinal);
    }

    // The static method called is the one its class declares: nothing can replace it.
    [Fact]
    public async Task AStaticMethodCannotBeReplaced()
    {
        var compiled = await Toolchain.CompileAsync("class A { static f(): number { return 1; } }\nA.f = () => { console.log(\"x\"); return 2; };\nconsole.log(A.f());");
        Assert.False(compiled.Succeeded);
    }
}
