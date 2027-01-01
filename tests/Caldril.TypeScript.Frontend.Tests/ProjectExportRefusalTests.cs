using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Which uses cross a project boundary and which must be refused
// before a library or program is emitted.
public sealed class ProjectExportRefusalTests
{
    private static (string, string) File(string path, string text) => (path, text);

    private static async Task<Diagnostic> RefusedAsync(string name, string? main, TypeScriptLibrary[] references, string message, string? code,
        params (string Path, string Text)[] files)
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, name, main, [.. references.Select(static reference => reference.Module)], files);
        Assert.False(compilation.Succeeded);
        Assert.Null(compilation.Image);
        Assert.Null(compilation.Library);
        var found = compilation.Diagnostics.Items.FirstOrDefault(d => (d.Message.Contains(message, StringComparison.Ordinal) ||
            d.Notes.Any(note => note.Message.Contains(message, StringComparison.Ordinal))));
        Assert.True(found is not null, $"No diagnostic contains \"{message}\":\n{TypeScriptProjects.Describe(compilation)}");
        Assert.Equal(code, found.ExternalCode);
        return found;
    }

    private static Task<TypeScriptLibrary> CoreAsync(string body = "export function one(): number { return 1; }") =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", body));

    // ---- what a library writes ------------------------------------------------------------

    // spec: CMP-HIL-006(14). A local call does not constrain the
    // instantiations the client makes through the linked function.
    [Fact]
    public async Task AnImportedGenericJoinAlsoAcceptsTheCallersElementType()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("lib.ts", """
            function text<T>(xs: T[]): string { return xs.join(); }
            export function show<U>(xs: U[]): string { return text(xs); }
            export const label: string = show([2, 3]);
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { label, show } from "Lib/lib.ts";
            console.log(label, show(["a", "b"]), show([true, false]));
            """)]);
        Assert.Equal("2,3 a,b true,false\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnInstanceOfASubclassThatOverridesAGenericMethodIsExportedAsItsBase()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("lib.ts", """
            export class A { m<U>(x: U): U { return x; } }
            class B extends A { override m<U>(x: U): U { console.log("b"); return x; } }
            export const a: A = new B();
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", "import { a } from 'Lib/lib.ts';\nconsole.log(a.m(3));")]);
        Assert.Equal("b\n3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-HIL-011(3). The receiver's element type and a method's
    // own type argument both survive a call through a published interface.
    [Fact]
    public async Task AnImporterCallsAGenericJoinThroughAnInterface()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("lib.ts", """
            export interface S { j(): string }
            export interface G { j<T>(x: T[]): string }
            class A<T> implements S { constructor(readonly xs: T[]) {} j() { return this.xs.join(); } }
            class B implements G { j<T>(xs: T[]) { return xs.join(); } }
            export const n = new A([1]).j();
            export const s: S = new A([{ a: 1 }]);
            export const g: G = new B();
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { n, s, g } from "Lib/lib.ts";
            console.log(n, s.j(), g.j([1, 2]));
            """)]);
        Assert.Equal("1 [object Object] 1,2\n", run.StandardOutput);
    }

    // spec: CMP-HIL-006(14). Refuse the body before writing the object.
    [Fact]
    public async Task ALibraryCannotJoinAnArrayOfFunctions()
    {
        var refused = await RefusedAsync("Lib", null, [], "Joining an array containing a function is not in Caldril at level 3.", null,
            File("lib.ts", "export function show(xs: (() => number)[]): string { return xs.join(); }"));
        Assert.Equal(DiagnosticRefusal.OutOfProfile, refused.Refusal);
    }

    // spec: CMP-HIL-011(3). Inherited methods remain callable from the
    // importing project, including with its own element type.
    [Fact]
    public async Task AnExportedClassInheritsAGenericJoin()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("lib.ts", """
            class Items<T> { line(xs: T[]): string { return xs.join(); } }
            export class Derived<T> extends Items<T> {}
            export const example: string = new Derived<number>().line([1]);
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Derived, example } from "Lib/lib.ts";
            console.log(example, new Derived<string>().line(["a", "b"]));
            """)]);
        Assert.Equal("1 a,b\n", run.StandardOutput);
    }

    // Projection must have a name the declaration can resolve.
    [Fact]
    public async Task UnnameableDeclarationGetsAReason()
    {
        await RefusedAsync("Lib", null, [], "inaccessible", null,
            File("lib.ts", "function make() { class Hidden { n = 1; } return new Hidden(); } export const result = make();"));
    }

    [Fact]
    public async Task ANameThatOnlyTheCompilerWritesIsNotImported()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [],
            File("a.ts", "interface Hidden { n: number } export function make(): Hidden { return { n: 1 }; }"),
            File("b.ts", "import { make } from './a.ts'; export const made = make();"));
        await RefusedAsync("App", "app.ts", [library], "only the compiler writes a name that begins with '<>'", null,
            File("app.ts", "import type { \"<>Lib/a.ts/Hidden\" as Hidden } from \"Lib/a.ts\"; const h: Hidden | null = null; console.log(h);"));
    }

    // ---- what an importer may name --------------------------------------------------------

    [Fact]
    public async Task AProjectThatIsNotReferencedIsNotFound()
    {
        await RefusedAsync("App", "app.ts", [], "Cannot find module 'Core/core.ts'", "TS2307",
            File("app.ts", "import { one } from \"Core/core.ts\";\nconsole.log(one());"));
    }

    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task ATypeScriptProjectIsNamedByOneOfItsFiles()
    {
        var core = await CoreAsync();
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [core.Module],
            File("app.ts", "import * as core from \"Core\";\nconsole.log(core.one());"));
        ProjectRefusalTests.UnresolvedImport(compilation, "'Core' is a TypeScript project; name one of its files: 'Core/core.ts'.", "app.ts");
    }

    [Fact]
    public async Task AFileTheProjectDoesNotHaveIsRefused()
    {
        var core = await CoreAsync();
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [core.Module],
            File("app.ts", "import { one } from \"Core/other.ts\";\nconsole.log(one());"));
        ProjectRefusalTests.UnresolvedImport(compilation, "The TypeScript project 'Core' has no file 'other.ts'. It has: core.ts.", "app.ts");
    }

    [Fact]
    public async Task AProgramIsNotALibrary()
    {
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Tool", "tool.ts", [], File("tool.ts", "export function one(): number { return 1; }\nconsole.log(one());"));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        var bytes = Caldril.Modules.ModuleContentDigest.Serialize(program.Image!);
        Assert.Null(program.Library);
        Assert.Throws<InvalidDataException>(() => Frontend.TypeScriptLibrary.Read(bytes));
    }

    // A library's declarations name the modules it was built against: an importer links them
    // too, or it could not check the library's types.
    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task AModuleALibrarysDeclarationsNameMustBeReferenced()
    {
        var core = await CoreAsync("export class Vec { readonly x: number; constructor(x: number) { this.x = x; } }");
        var geo = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geo", [core],
            File("geo.ts", "import { Vec } from \"Core/core.ts\";\nexport function at(x: number): Vec { return new Vec(x); }"));
        await RefusedAsync("App", "app.ts", [geo], "Missing reference 'Core' required by 'Geo'", null,
            File("app.ts", "import { at } from \"Geo/geo.ts\";\nconsole.log(at(1).x);"));
    }

    // Projects cannot import each other in a cycle: a library that references the project being
    // compiled is refused.
    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task ACycleBetweenProjectsIsRefused()
    {
        var core = await CoreAsync();
        var geo = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geo", [core],
            File("geo.ts", "import { one } from \"Core/core.ts\";\nexport function two(): number { return one() + one(); }"));
        var refused = await RefusedAsync("Core", null, [geo], "Cyclic HIL dependency on 'Core' through 'Geo'.", null,
            File("core.ts", "import { two } from \"Geo/geo.ts\";\nexport function one(): number { return 1; }\nexport function three(): number { return two() + 1; }"));
        Assert.Equal(DiagnosticCode.ReferenceReadFailed, refused.Code);
    }

    // spec: CMP-SOURCE-005(6), CMP-SOURCE-006(3). The importer must rebuild
    // its library against the pinned object. Editing the program cannot do it.
    [Fact]
    public async Task ALibraryBuiltAgainstAnotherVersionOfAModuleIsRefused()
    {
        var core = await CoreAsync();
        var geo = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geo", [core],
            File("geo.ts", "import { one } from \"Core/core.ts\";\nexport function two(): number { return one() + one(); }"));
        var newer = await CoreAsync("export function one(): number { return 1; }\nexport function four(): number { return 4; }");
        var refused = await RefusedAsync("App", "app.ts", [geo, newer], "Conflicting HIL dependency 'Core'. Rebuild 'Geo'.", null,
            File("app.ts", "import { two } from \"Geo/geo.ts\";\nimport { four } from \"Core/core.ts\";\nconsole.log(two() + four());"));
        Assert.Equal(DiagnosticCode.ReferenceReadFailed, refused.Code);
        Assert.Empty(refused.Fixes);
    }

    // spec: CMP-HIL-023(6), VM-LOAD-018(5), CMP-SOURCE-006(3). Import
    // order in the client cannot settle two independent library effects.
    [Fact]
    public async Task TwoEffectfulLibrariesNeitherImportingTheOtherAreRefused()
    {
        var log = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Log", [], File("log.ts", "console.log(\"log\");\nexport function say(): number { return 1; }"));
        var audit = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Audit", [], File("audit.ts", "console.log(\"audit\");\nexport function check(): number { return 2; }"));
        var refused = await RefusedAsync("App", "app.ts", [log, audit],
            "The TypeScript projects 'Audit' and 'Log' both do something when they are loaded, and neither imports the other", null,
            File("app.ts", "import { say } from \"Log/log.ts\";\nimport { check } from \"Audit/audit.ts\";\nconsole.log(say() + check());"));
        Assert.Equal(DiagnosticCode.ReferenceReadFailed, refused.Code);
        Assert.Empty(refused.Fixes);
        Assert.Equal("Make one of them import the other, or move the code that runs in one of them into a function that the program calls.", Assert.Single(refused.Notes).Message);
    }

    // spec: CMP-HIL-023(3,4,6). An inert intermediate library still
    // orders the initializers. An unrequested file contributes no effect.
    [Fact]
    public async Task OnlyReachedLibraryInitializersNeedACommonOrder()
    {
        var log = await CoreAsync("console.log('log'); export const n = 1;");
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [log],
            File("middle.ts", "export { n } from 'Core/core.ts';"));
        var audit = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Audit", [middle, log],
            File("audit.ts", "import { n } from 'Middle/middle.ts'; console.log('audit', n);"));
        var extra = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Extra", [],
            File("idle.ts", "console.log('idle'); export const no = 3;"),
            File("value.ts", "export const value = 2;"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [audit, middle, extra, log], [File("app.ts", """
            import "Audit/audit.ts";
            import { value } from "Extra/value.ts";
            console.log(value);
            """)]);
        Assert.Equal("log\naudit 1\n2\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnImportedBindingIsReadOnly()
    {
        var core = await CoreAsync("export let count = 0;");
        await RefusedAsync("App", "app.ts", [core], "Cannot assign to 'count' because it is an import.", "TS2632",
            File("app.ts", "import { count } from \"Core/core.ts\";\ncount = 1;\nconsole.log(count);"));
    }

    // spec: CMP-HIL-006(14). A base value cannot enter an array or map
    // of a derived class just because their public members agree.
    [Fact]
    public async Task AnImportedBaseIsNotStoredAsADerivedClass()
    {
        var core = await CoreAsync("""
            export class Base { name(): string { return "base"; } }
            export class Derived extends Base { }
            export function base(): Base { return new Base(); }
            """);
        await RefusedAsync("App", "app.ts", [core], "The source type is 'Base' and the destination is 'Derived'. Construct an instance with new.", null,
            File("app.ts", "import { type Derived, base } from 'Core/core.ts';\nconst ds: Derived[] = [];\nds.push(base());\nconsole.log(ds.length);"));
        await RefusedAsync("App", "app.ts", [core], "The source type is 'Base' and the destination is 'Mine'. Construct an instance with new.", null,
            File("app.ts", "import { Base, base } from 'Core/core.ts';\nclass Mine extends Base { }\nconst m = new Map<string, Mine>();\nm.set('a', base());\nconsole.log(m.size);"));
    }

    [Fact]
    public async Task ATransitiveDependencyWithDifferentCodeMustBeRebuilt()
    {
        var core = await CoreAsync("export function one(): number { return 1; }");
        var other = await CoreAsync("export function one(): number { return 2; }");
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Intermediate", [core],
            File("middle.ts", "import { one } from 'Core/core.ts'; export function value(): number { return one(); }"));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts",
            [middle.Module, other.Module], File("app.ts", "import { value } from 'Intermediate/middle.ts'; console.log(value());"));
        Assert.False(compilation.Succeeded);
        Assert.Contains("Conflicting HIL dependency 'Core'", TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
    }

    // spec: CMP-HIL-011(3). A method with more type parameters than
    // a function value can have keeps its slot across an object boundary.
    [Fact]
    public async Task ASubclassUsesItsImportedBasesGenericSlot()
    {
        var core = await CoreAsync("export class Base { use<T, U, V, W, X, A, B, C, D, E, F, G, H, I, J, K, L>(x: T): T { return x; } } class Own extends Base { override use<T, U, V, W, X, A, B, C, D, E, F, G, H, I, J, K, L>(x: T): T { return x; } }");
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { Base } from "Core/core.ts";
            class Child extends Base {}
            const child = new Child();
            const base: Base = child;
            console.log(child.use(3), base.use("text"));
            """)]);
        Assert.Equal("3 text\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnInheritedInterfaceAccessorReadsTheBaseField()
    {
        var core = await CoreAsync("export interface View { value: number; } export class Base implements View { value = 7; }");
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { Base, type View } from "Core/core.ts";
            class Child extends Base {}
            const view: View = new Child();
            console.log(view.value);
            """)]);
        Assert.Equal("7\n", run.StandardOutput);
    }

    [Fact]
    public async Task ARuntimeClassMustDeclareTheOptionalFieldOfItsView()
    {
        await RefusedAsync("App", "app.ts", [], "Assuming an undeclared optional member has the requested type is not in Caldril at level 3. " +
            "The source type is 'Error' and the destination is 'Message'. Declare the optional member in the source type.", null,
            File("app.ts", "interface Message { message: string; readonly tag?: string; } const m: Message = new Error('text'); console.log(m.message);"));
    }

    // spec: CMP-HIL-011(3). The client can request a new view of the
    // library's class. Mutating a field through it changes the original.
    [Fact]
    public async Task AClientCanDeclareAViewOfAnImportedClass()
    {
        var shapes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [],
            File("shape.ts", """
                export interface Shape { area(): number; }
                export class Square implements Shape {
                    side: number;
                    constructor(side: number) { this.side = side; }
                    area(): number { return this.side * this.side; }
                }
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [shapes], [File("app.ts", """
            import { Square } from "Shapes/shape.ts";
            interface Sided { side: number; }
            const square = new Square(3);
            const sided: Sided = square;
            console.log(sided.side);
            sided.side++;
            console.log(square.area(), square === sided);
            """)]);
        Assert.Equal("3\n16 true\n", run.StandardOutput);
    }

    private const string Interfaces = """
        export interface Options { x?: number; readonly label: string; text(width: number): string }
        export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }

        """;

    private const string Held = "{ x?: number; readonly label: string = \"h\"; text(width: number): string { return `${width}`; } }\n";

    // The class and the interface from one library, or from two.
    private static async Task<TypeScriptLibrary[]> HeldAndOptionsAsync(bool two, bool listed)
    {
        var clause = listed ? "implements Options " : "";
        if (!two)
            return [await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Classes", [], File("held.ts", Interfaces + $"export class Held {clause}{Held}"))];
        var interfaces = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Interfaces", [], File("options.ts", Interfaces));
        return [interfaces, await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Classes", listed ? [interfaces] : [],
            File("held.ts", (listed ? "import { type Options } from \"Interfaces/options.ts\";\n" : "") + $"export class Held {clause}{Held}"))];
    }

    private static string UsingHeld(bool two, string body) =>
        $"import {{ type Options{(body.Contains("show(", StringComparison.Ordinal) ? ", show" : "")} }} from \"{(two ? "Interfaces/options.ts" : "Classes/held.ts")}\";\n" +
        $"import {{ Held }} from \"Classes/held.ts\";\nconst h = new Held();\n{body}";

    // spec: CMP-HIL-011(3). A class need not declare the interface. The
    // linked witness works wherever the value meets that interface, even
    // if the class and interface were compiled in separate projects.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUnlistedClassKeepsItsIdentityThroughStructuralViews(bool two)
    {
        var references = await HeldAndOptionsAsync(two, listed: false);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [File("app.ts", UsingHeld(two, """
            const o: Options = h;
            function give(): Options { return h; }
            const arrow = (): Options => h;
            const all: Options[] = [h];
            const nested: Options[][] = [[h]];
            const more: Options[] = [];
            more.push(h);
            const map = new Map<string, Options>();
            map.set("a", h);
            function* items(): Generator<Options> { yield h; }
            const choice: Options = h.label === "h" ? h : { label: "l", text: () => "" };
            const asserted = h as Options;
            console.log(show(h), o === h, give() === h, arrow() === h);
            console.log(all[0] === h, nested[0][0] === h, more[0] === h, map.get("a") === h);
            for (const item of items()) console.log(item === h, item.text(3));
            console.log(choice.text(4), asserted === h);
            """))]);
        Assert.Equal("true h 2 true true true\ntrue true true true\ntrue 3\n4 true\n", run.StandardOutput);
    }

    // spec: CMP-HIL-011(3). The structural arm keeps the original receiver.
    [Theory]
    [InlineData("const o: Options | undefined = h;")]
    [InlineData("const o: Options | string = h;")]
    public async Task AnUnlistedClassEntersAUnionThroughItsInterface(string use)
    {
        var references = await HeldAndOptionsAsync(two: false, listed: false);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references,
            [File("app.ts", UsingHeld(two: false, use + "\nconsole.log(o === h, o.text(2));"))]);
        Assert.Equal("true 2\n", run.StandardOutput);
    }

    // An explicitly declared implementation and an object literal also work.
    [Fact]
    public async Task BothWaysToMeetAnInterfaceWork()
    {
        foreach (var two in new[] { false, true })
        {
            var literal = await TypeScriptProjects.RunAsync(TestLevel.Level3, await HeldAndOptionsAsync(two, listed: false),
                [File("app.ts", UsingHeld(two, "console.log(show({ x: h.x, label: h.label, text: (width) => h.text(width) }));"))]);
            Assert.Equal("true h 2", literal.StandardOutput.Trim());
            var listed = await TypeScriptProjects.RunAsync(TestLevel.Level3, await HeldAndOptionsAsync(two, listed: true),
                [File("app.ts", UsingHeld(two, "const o: Options = h; const u: Options | undefined = o; const all: Options[] = [h]; all.push(h);\n" +
                    "console.log(show(h), show(h as Options), u === o, all[1] === o);"))]);
            Assert.Equal("true h 2 true h 2 true true", listed.StandardOutput.Trim());
        }
    }

    // spec: CMP-HIL-006(12). The declared writable parameter admits Dim.
    // At level 3 this particular body can read the original array.
    [Fact]
    public async Task AWiderWritableArrayParameterIsRefusedAtLevelFour()
    {
        var source = File("parts.ts", """
            export class Dim { constructor(readonly value: number) {} }
            export type Scalar = number | Dim;
            export function count(terms: Scalar[]): number { return terms.length; }
            """);
        var app = File("app.ts", "import { count } from \"Parts/parts.ts\";\nconst widths: number[] = [40, 25];\nconsole.log(count(widths));");
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Parts", [], source);
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "App", "app.ts", [parts.Module], app);
        Assert.False(refused.Succeeded);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Contains("Giving one object two incompatible writable types is not in Caldril at level 4. " +
            "The source type is 'number[]' and the destination is 'Scalar[]'.", diagnostic.Message, StringComparison.Ordinal);

        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], source);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [app]);
        Assert.Equal("2\n", run.StandardOutput);
    }

    // Two classes of a library that each declare 'label' have their own
    // slot for it, so an importer calls it on their union by the class the value has.
    [Fact]
    public async Task AMethodEachClassOfAUnionDeclaresIsCalledByTheValuesOwnClass()
    {
        var core = await CoreAsync("""
            export class Quantity { constructor(readonly value: number) {} }
            export class Length extends Quantity { label(): string { return "mm"; } }
            export class Angle extends Quantity { secret(): string { return "secret"; } label(): string { return "turn"; } }
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core],
            [File("app.ts", "import { Length, Angle } from \"Core/core.ts\";\nfunction show(q: Length | Angle): string { return q.label(); }\nconsole.log(show(new Angle(1)), show(new Length(1)));")]);
        Assert.Equal("turn mm", run.StandardOutput.Trim());
    }

    // An override of an imported base's method may take a wider object type than the library declares: the
    // library calls it with values its own classes build, which list only the shapes the library names, so the parameter is
    // held as the library's type. The same below an override in this program that passes the library's values on.
    [Theory]
    [InlineData("import { Numbers } from \"Core/core.ts\";\nclass Gear extends Numbers {")]
    [InlineData("import { Numbers, type InputOptions } from \"Core/core.ts\";\n" +
        "class Mid extends Numbers { protected override describe(o: InputOptions): string { return super.describe(o); } }\nclass Gear extends Mid {")]
    public async Task AnOverrideOfAnImportedBasesMethodTakesAWiderObjectType(string gear)
    {
        var core = await CoreAsync("""
            export interface InputOptions { readonly min?: number; readonly note?: string; }
            export abstract class Numbers {
                protected describe(o: InputOptions): string { return `${o.min}`; }
                report(): string { return this.describe({ min: 1, note: "mm" }); }
            }
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", $$"""
                {{gear}} protected override describe(o: { readonly min?: number }): string { return `gear ${o.min}`; } }
                console.log(new Gear().report());
                """)]);
        Assert.Equal("gear 1", run.StandardOutput.Trim());
    }

    // spec: CMP-HIL-004(4). A published overload supplies the call
    // signature even if the implementation accepts a wider input.
    [Fact]
    public async Task AnImportedFunctionIsAValueAtItsPublishedSignature()
    {
        var core = await CoreAsync("""
            export function add(x: number, y = 5): number { return x + y; }
            export function over(x: number): number;
            export function over(x: string): string;
            export function over(x: number | string): number | string { return x; }
            export function one(x: number): number;
            export function one(x: number | string): number { return typeof x === "string" ? 0 : x; }
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { add, over, one } from "Core/core.ts";
            import * as L from "Core/core.ts";
            const f: (x: number) => number = one;
            console.log(f(add(1) + over(1) + one(1) + L.add(1)), f === L.one);
            """)]);
        Assert.Equal("14 true\n", run.StandardOutput);
    }

    // spec: CMP-HIL-014(1). A receiver-independent generic method can
    // be taken by a binding pattern and called with either type.
    [Fact]
    public async Task APatternReadsAnotherProjectsStaticMembersByName()
    {
        var core = await CoreAsync("export class C { static count = 3; static readonly text = 't'; static add(a: number, b = 1): number { return a + b; } static pick<T>(x: T): T { return x; } }");
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { C } from "Core/core.ts";
            const { count, text, pick } = C;
            console.log(count, text, (C.add)(1), pick(4), pick("s"), pick === C.pick);
            """)]);
        Assert.Equal("3 t 2 4 s true\n", run.StandardOutput);
    }
}
