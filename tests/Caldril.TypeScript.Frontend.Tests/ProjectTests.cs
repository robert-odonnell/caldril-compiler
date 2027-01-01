using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// TypeScript multi-file projects.
// every listed file compiled as one program into the project's
// one RMOD module, run on the native VM. Each module run is kept with RILL_TS_KEEP_DIR, so the
// WASM VM is held to the same output (wasm-parity.sh).
// Imports are live bindings. Each file is
// evaluated once, after the files it imports.
public sealed class ProjectTests
{
    [Fact]
    public async Task ASpecifierDoesNotFitTwoFiles()
    {
        (string, string)[] files = [("gear.ts", "export const size = 1;"), ("gear/index.ts", "export const size = 2;")];
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], [("app.ts", "import { size } from './gear'; console.log(size);"), .. files]);
        var found = Assert.Single(refused.Diagnostics.Items);
        Assert.Null(refused.Image);
        Assert.Equal((DiagnosticCode.HirLoweringError, "'./gear' fits more than one file: 'gear.ts' and 'gear/index.ts'. Name the one that is meant, as in './gear.ts' or './gear/index.ts'."), (found.Code, found.Message));
        Assert.Equal(DiagnosticRefusal.OutOfProfile, found.Refusal);
        Assert.Equal("1 2 2\n", await RunAsync([("app.ts", "import { size } from './gear.ts'; import { size as b } from './gear/index'; import { size as c } from './gear/'; console.log(size, b, c);"), .. files]));
    }

    // spec: CMP-SOURCE-005(6). The longest complete module identity
    // wins before either file spelling is tried.
    [Fact]
    public async Task AReferenceUsesTheLongestMatchingProjectName()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            ("metric/size/index.ts", "export const size = 1;"),
            ("metric/height.ts", "export const height = 2;"),
            ("metrics/size.ts", "export const size = 3;"));
        var metric = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units/metric", [],
            ("size.ts", "export const size = 4;"),
            ("height/index.ts", "export const height = 5;"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [units, metric], [("app.ts", """
            import { size } from "Units/metric/size";
            import { size as exact } from "Units/metric/size.ts";
            import { height } from "Units/metric/height";
            import { size as other } from "Units/metrics/size";
            console.log(size, exact, height, other);
            """)]);
        Assert.Equal("4 4 5 3\n", run.StandardOutput);
    }

    // spec: CMP-SOURCE-005(6). A shorter prefix cannot supply the
    // missing file, nor can a project name alone select a file.
    [Theory]
    [InlineData("Units/metric/size.ts", "The TypeScript project 'Units/metric' has no file 'size.ts'. It has: other.ts.")]
    [InlineData("Units/metric", "'Units/metric' is a TypeScript project; name one of its files: 'Units/metric/other.ts'.")]
    public async Task AReferenceCannotFallBackToAShorterProject(string specifier, string message)
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            ("metric/size.ts", "export const size = 1;"), ("metric.ts", "export const size = 2;"));
        var metric = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units/metric", [], ("other.ts", "export const size = 3;"));
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [metric.Module, units.Module],
            ("app.ts", $"import {{ size }} from '{specifier}'; console.log(size);"));
        ProjectRefusalTests.UnresolvedImport(refused, message, "app.ts");
    }

    // spec: CMP-SOURCE-005(6). A new client dependency cannot shadow
    // a declaration's reference to a file in its own library.
    [Fact]
    public async Task ADeclarationResolvesWithinItsOwnReferences()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            ("metric/item.ts", "export interface Item { size: number }"),
            ("api.ts", "import { type Item } from './metric/item.ts'; export function read(item: Item): number { return item.size; }"));
        var metric = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units/metric", [], ("extra.ts", "export const n = 6;"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [metric, units], [("app.ts", """
            import { read } from "Units/api.ts";
            import { n } from "Units/metric/extra.ts";
            console.log(read({ size: n }));
            """)]);
        Assert.Equal("6\n", run.StandardOutput);
    }

    // spec: CMP-SOURCE-005(6). An inferred export can name a type
    // from the library that supplied its dependency's result.
    [Fact]
    public async Task ADeclarationCanNameAnInferredTypeFromATransitiveReference()
    {
        var low = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Base", [],
            ("base.ts", "export interface Part { n: number } export function make(): Part { return { n: 3 }; }"));
        var mid = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Mid", [low],
            ("mid.ts", "import { make } from 'Base/base.ts'; export const other = () => make();"));
        var top = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Top", [mid, low],
            ("top.ts", "import { other } from 'Mid/mid.ts'; export const part = other();"));
        Assert.Contains("Base/base.ts", Assert.Single(top.Module.Declarations).Text, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [top, mid, low],
            [("app.ts", "import { part } from 'Top/top.ts'; console.log(part.n);")]);
        Assert.Equal("3\n", run.StandardOutput);
    }

    // spec: CMP-SOURCE-005(6). Both file candidates in the chosen
    // project still need an explicit spelling.
    [Fact]
    public async Task AReferenceCannotNameTwoFilesOfItsChosenProject()
    {
        var metric = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units/metric", [],
            ("gear.ts", "export const size = 1;"), ("gear/index.ts", "export const size = 2;"));
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [metric.Module],
            ("app.ts", "import { size } from 'Units/metric/gear'; console.log(size);"));
        var found = Assert.Single(refused.Diagnostics.Items);
        Assert.Null(refused.Image);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, found.Refusal);
        Assert.Equal("'Units/metric/gear' fits more than one file: 'Units/metric/gear.ts' and 'Units/metric/gear/index.ts'. " +
            "Name the one that is meant, as in 'Units/metric/gear.ts' or 'Units/metric/gear/index.ts'.", found.Message);
    }

    // spec: RMOD-ORIGINS-001(2). The same file scope cannot have two
    // owners in the linked image.
    [Fact]
    public async Task TwoLibrariesCannotPublishTheSameFileScope()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("metric/size.ts", "export const size = 1;"));
        var metric = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units/metric", [], ("size.ts", "export const size = 2;"));
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [units.Module, metric.Module],
            ("app.ts", "import { size } from 'Units/metric/size.ts'; console.log(size);"));
        Assert.Null(refused.Image);
        var found = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.ReferenceReadFailed, found.Code);
        Assert.Contains("The libraries 'Units' and 'Units/metric' publish the same file scope 'Units/metric/size.ts'.",
            found.Message, StringComparison.Ordinal);
    }

    private static async Task<string> RunAsync((string Path, string Text)[] files, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files, test);
        Assert.Equal("", run.StandardError);
        Assert.Equal(0, run.ExitCode);
        return run.StandardOutput;
    }

    // spec: CMP-SOURCE-003(2), CMP-SOURCE-001(1)
    [Theory]
    [InlineData(null, "project/")]
    [InlineData("a.ts", "")]
    public async Task EachFileIsOneSourceNumberedInTheProjectsOrder(string? main, string prefix)
    {
        var result = await Toolchain.CompileProjectAsync(main, ("b.ts", "let x: number = 'b';"), ("a.ts", "let y: number = 'a';"), ("c.ts", "let z: number = 'c';"));
        Assert.Equal([prefix + "b.ts", prefix + "a.ts", prefix + "c.ts"], result.SourcePaths);
        Assert.Equal([1, 2, 3], result.Diagnostics.Items.Select(static error => error.Span.Source.Value).Order());
    }

    // Namespace aliases share identity and read live exports,
    // including through a structural parameter. A spread copies the values at the spread.
    [Fact]
    public async Task NamespaceValueRetainsIdentityAndLiveBindings()
    {
        Assert.Equal("true object\n1 2 2 true\n", (await TypeScriptProjects.RunAsync(TestLevel.Level3, [],
        [
            ("app.ts", """
                import * as m from "./a.ts";
                import { ns } from "./hub.ts";
                function pass(value: typeof m): typeof m { return value; }
                function read(value: { readonly count: number }): number { return value.count; }
                const copy = pass(m);
                const snapshot = { ...copy };
                console.log(copy === ns, typeof m);
                copy.bump();
                console.log(snapshot.count, copy["count"], read(copy), copy.bump === m.bump);
                """),
            ("hub.ts", "export * as ns from './a.ts';"),
            ("a.ts", "export let count = 1; export function bump(): void { count++; }"),
        ])).StandardOutput);
    }

    // Export spellings select live bindings, while each
    // exporting file (including a barrel) has its own namespace identity.
    [Fact]
    public async Task NamespaceBarrelForwardsAliasesDefaultAndNestedIdentity()
    {
        Assert.Equal("true false 5 5 7\n", await RunAsync(
        [
            ("app.ts", """
                import * as api from "./hub.ts";
                import * as source from "./a.ts";
                import * as other from "./b.ts";
                const obj = api;
                source.inc();
                const key: "renamed" = "renamed";
                console.log(obj.child === source, source === other, obj[key], obj.child.n, obj.default);
                """),
            ("a.ts", "export interface Erased { x: number } export let n = 4; export function inc(): void { n++; }"),
            ("b.ts", "export let n = 4; export function inc(): void { n++; }"),
            ("hub.ts", "export * as child from './a.ts'; export { n as renamed } from './a.ts'; export default 7;"),
        ]));
    }

    // Holding the namespace introduces no
    // ordering dependency between its importer and an unrelated effectful file.
    [Fact]
    public async Task StoringANamespaceInAnInitializerIsInert()
    {
        Assert.Equal("initialized\n2\n", await RunAsync(
        [
            ("app.ts", "import { value } from './holder.ts'; import './log.ts'; console.log(value.n);"),
            ("holder.ts", "import * as ns from './a.ts'; export const value = ns;"),
            ("log.ts", "console.log('initialized');"),
            ("a.ts", "export let n = 2;"),
        ]));
    }

    // An empty export surface still has per-file identity.
    [Fact]
    public async Task EmptyNamespacesRemainDistinctSetKeys()
    {
        Assert.Equal("true false 2\n", await RunAsync(
        [
            ("app.ts", """
                import * as a from "./a.ts";
                import * as again from "./a.ts";
                import * as b from "./b.ts";
                const keys = new Set<object>();
                keys.add(a);
                keys.add(again);
                keys.add(b);
                console.log(a === again, a === b, keys.size);
                """),
            ("a.ts", "export interface A { x: number }"),
            ("b.ts", "export {};"),
        ]));
    }

    // spec: VM-EXEC-016(1), VM-EXEC-016(4), VM-EXEC-016(5)
    [Fact]
    public async Task FilesImportFunctionsClassesAndLiveBindings()
    {
        Assert.Equal("12\n2\n[log] done\n", await RunAsync(
        [
            ("app.ts", """
                import { area, Circle, count, bump } from "./geometry/circle.ts";
                import * as log from "./log.ts";
                console.log(area(new Circle(2)));
                bump();
                bump();
                console.log(count);
                log.say("done");
                """),
            ("geometry/circle.ts", """
                export class Circle { r: number; constructor(r: number) { this.r = r; } }
                export function area(c: Circle): number { return c.r * c.r * 3; }
                export let count = 0;
                export function bump(): void { count = count + 1; }
                """),
            ("log.ts", """
                export const prefix = "[log]";
                export function say(text: string): void { console.log(prefix + " " + text); }
                """),
        ]));
    }

    // Each file is built once, after every file it value-imports; `main` runs last.
    [Fact]
    public async Task FilesAreConstructedInImportOrderOnceEach()
    {
        Assert.Equal("z\na 1\nb 1\nmain 1\n", await RunAsync(
        [
            ("app.ts", "import \"./b.ts\";\nimport { a } from \"./a.ts\";\nconsole.log(\"main \" + a);"),
            ("a.ts", "import { z } from \"./z.ts\";\nexport const a = z;\nconsole.log(\"a \" + a);"),
            ("b.ts", "import { a } from \"./a.ts\";\nconsole.log(\"b \" + a);"),
            ("z.ts", "export const z = 1;\nconsole.log(\"z\");"),
        ]));
    }

    [Fact]
    public async Task DefaultPropertyReadEvaluatesOnceAtModuleInitialization()
    {
        Assert.Equal("read\n7 7\n", await RunAsync(
        [
            ("app.ts", "import snapshot from './value.ts'; console.log(snapshot, snapshot);"),
            ("value.ts", """
                class Source {
                    get value(): number { console.log("read"); return 7; }
                }
                const source = new Source();
                export default source.value;
                """),
        ]));
    }

    // An importer sees the type TypeScript gives the import: the property's, not what the exporting
    // file had narrowed it to. A class named through a namespace is that class.
    [Theory]
    [InlineData("class Source { value: string | null = null; }\nconst source = new Source();\nsource.value = 'x';\nexport default source.value;",
        "if (value !== null) { console.log(value.length); }", "1\n")]
    [InlineData("class Source { value: string | null = null; }\nconst source = new Source();\nexport default source.value;",
        "console.log(value === null);", "true\n")]
    [InlineData("enum E { A = 1, B = 2 }\nexport default E.B;", "const same: value = value; console.log(same);", "2\n")]
    [InlineData("import * as parts from './parts.ts';\nexport default parts.Part;",
        "const part: value = new value(); console.log(part.size);", "3\n")]
    public async Task ADefaultExportOfAMemberHasTypeScriptsType(string exporter, string use, string expected)
    {
        Assert.Equal(expected, await RunAsync(
        [
            ("app.ts", "import value from './value.ts';\n" + use),
            ("value.ts", exporter),
            ("parts.ts", "export class Part { size = 3; }"),
        ]));
    }

    // Default exports, renamed exports and re-exports are views of the target's members.
    [Fact]
    public async Task DefaultExportsRenamesAndReExportsResolveToTheirTargets()
    {
        Assert.Equal("42\n4\n41\n6\n7\n", await RunAsync(
        [
            ("app.ts", """
                import d from "./answer.ts";
                import twice from "./twice.ts";
                import * as m from "./answer.ts";
                import { x, y, ns, renamed } from "./hub.ts";
                console.log(d + 1);
                console.log(twice(2));
                console.log(m.default);
                console.log(x + y + ns.z);
                console.log(renamed);
                """),
            ("answer.ts", "export default 41;"),
            ("twice.ts", "export default function twice(n: number): number { return n * 2; }"),
            ("hub.ts", "export * from \"./a.ts\";\nexport { y } from \"./b.ts\";\nexport * as ns from \"./c.ts\";\nexport { seven as renamed } from \"./c.ts\";"),
            ("a.ts", "export const x = 1;"),
            ("b.ts", "export const y = 2;"),
            ("c.ts", "export const z = 3;\nconst local = 7;\nexport { local as seven };"),
        ]));
    }

    // Two files may declare the same names: each file's declarations are its own (item 39), and
    // two classes so declared are distinct nominal types.
    [Fact]
    public async Task TwoFilesMayDeclareTheSameNames()
    {
        Assert.Equal("1 2\ntrue\n", await RunAsync(
        [
            ("app.ts", """
                import { make as makeA, Point as PointA } from "./a.ts";
                import { make as makeB, type Point as PointB } from "./b.ts";
                const p: PointA = makeA();
                const q: PointB = makeB();
                console.log(p.x + " " + q.y);
                console.log(p instanceof PointA);
                """),
            ("a.ts", "export class Point { x: number = 1; }\nexport function make(): Point { return new Point(); }"),
            ("b.ts", "export class Point { y: number = 2; }\nexport function make(): Point { return new Point(); }"),
        ]));
    }

    // A module-level `let` (P-5, lifted): functions, closures and async functions of its file
    // read and write its module object's field, and importers see each write.
    [Fact]
    public async Task ModuleLevelLetIsSharedByFunctionsClosuresAndTasks()
    {
        Assert.Equal("27\n", await RunAsync(
        [
            ("app.ts", "import { total, add, later, counter } from \"./acc.ts\";\nadd(2);\nconst f = counter();\nf();\nf();\nawait later(5);\nconsole.log(total);"),
            ("acc.ts", """
                export let total = 0;
                export function add(n: number): void { total += n; }
                export function counter(): () => void { return () => { total = total + 10; }; }
                export async function later(n: number): Promise<void> { total = total + n; }
                """),
        ]));
    }

    // Generic classes and functions, and a base class, from other files.
    [Fact]
    public async Task GenericsAndBasesComeFromOtherFiles()
    {
        Assert.Equal("3x\nwoof\n", await RunAsync(
        [
            ("app.ts", """
                import { Box, first } from "./generic.ts";
                import { Dog } from "./dog.ts";
                const b = new Box<number>(3);
                console.log(b.value + first<string>("x", "y"));
                console.log(new Dog().speak());
                """),
            ("generic.ts", "export class Box<T> { value: T; constructor(v: T) { this.value = v; } }\nexport function first<T>(a: T, b: T): T { return a; }"),
            ("animal.ts", "export class Animal { speak(): string { return \"...\"; } }"),
            ("dog.ts", "import { Animal } from \"./animal.ts\";\nexport class Dog extends Animal { override speak(): string { return \"woof\"; } }"),
        ]));
    }

    // Type-only imports are erased: they order nothing, and two files may import each other's
    // types.
    [Fact]
    public async Task TypeOnlyImportsFormNoEdgesAndMayBeMutual()
    {
        Assert.Equal("3\n", await RunAsync(
        [
            ("app.ts", "import { total } from \"./sum.ts\";\nimport type { Item } from \"./item.ts\";\nconst items: Item[] = [{ n: 1 }, { n: 2 }];\nconsole.log(total(items));"),
            ("item.ts", "import type { Total } from \"./sum.ts\";\nexport interface Item { n: number }\nexport type Either = Item | Total;"),
            ("sum.ts", "import { type Item } from \"./item.ts\";\nexport interface Total { value: number }\nexport function total(items: Item[]): number { let t = 0; for (const i of items) t += i.n; return t; }"),
        ]));
    }

    // An interface or a type alias is a type-only import by what it names, with `type` or without.
    [Theory]
    [InlineData("import { Shape, area } from './shapes.ts'; const s: Shape = { side: 2 }; console.log(area(s));", "shapes\n4\n")]
    [InlineData("import { area as size, Shape as Form } from './shapes.ts'; const s: Form = { side: 3 }; console.log(size(s));", "shapes\n9\n")]
    [InlineData("import './shapes.ts'; import { Shape, Side } from './hub.ts'; const s: Shape = { side: 5 }, n: Side = s.side; console.log(n);", "shapes\n5\n")]
    [InlineData("import Named, { area } from './named.ts'; const s: Named = { side: 1 }; console.log(area(s));", "shapes\n1\n")]
    [InlineData("import { area, Shape, Side } from './shapes.ts'; console.log(area({ side: 1 }));", "shapes\n1\n")]
    public async Task AnInterfaceIsImportedWithoutTheTypeModifier(string source, string expected)
    {
        Assert.Equal(expected, await RunAsync(
        [
            ("app.ts", source),
            ("shapes.ts", "export interface Shape { side: number }\nexport type Side = number;\nexport function area(s: Shape): number { return s.side * s.side; }\nconsole.log('shapes');"),
            ("hub.ts", "export type { Shape, Side } from './shapes.ts';"),
            ("named.ts", "import { Shape, area } from './shapes.ts';\nexport default interface Named extends Shape {}\nexport { area };"),
        ]));
    }

    // Also in a library's declarations, and from the project that references it.
    [Fact]
    public async Task ALibrarysInterfaceIsImportedWithoutTheTypeModifier()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geometry", [],
            ("shape.ts", "export interface Shape { side: number }\nexport type Side = number;"),
            ("area.ts", "import { Shape, Side } from './shape.ts';\nexport function area(s: Shape): Side { return s.side * s.side; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts",
            "import { Shape } from 'Geometry/shape';\nimport { area } from 'Geometry/area';\nconst s: Shape = { side: 3 };\nconsole.log(area(s));")]);
        Assert.Equal("9\n", run.StandardOutput);
    }

    // spec: CMP-HIL-024(2). A type alone does not request the file's effects.
    [Fact]
    public async Task AFileWithEffectsIsNotImportedForItsInterfaces()
    {
        const string use = "import { Shape } from './shapes.ts';\nconst s: Shape = { side: 1 };\nconsole.log(s.side);";
        const string shapes = "export interface Shape { side: number }\nconsole.log('shapes');";
        var fixedFiles = await ProjectRefusalTests.WithRequiredImportAsync("unreached-effectful-file", ("app.ts", use), ("shapes.ts", shapes));
        Assert.Equal("shapes\n1\n", await RunAsync(fixedFiles));
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Shapes", [], ("shapes.ts", shapes));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library],
            [("app.ts", use.Replace("./shapes.ts", "Shapes/shapes.ts", StringComparison.Ordinal))]);
        Assert.Equal("1\n", run.StandardOutput);
    }

    // Such an import orders nothing: these two files with effects import each other's types, which a value edge would make a cycle.
    [Fact]
    public async Task AnImportOfInterfacesAloneAddsNoEdge()
    {
        Assert.Equal("a\nb\n3\n", await RunAsync(
        [
            ("app.ts", "import { b } from './b.ts';\nconsole.log(b.n);"),
            ("a.ts", "import { B } from './b.ts';\nexport interface A { n: number }\nexport const a: A = { n: 2 };\nexport type Both = A | B;\nconsole.log('a');"),
            ("b.ts", "import { A, a } from './a.ts';\nexport interface B { n: number }\nconst from: A = a;\nexport const b: B = { n: from.n + 1 };\nconsole.log('b');"),
        ]));
    }

    // spec: RMOD-SECTIONS-012(2), CMP-HIL-005(8)
    // A read of a module binding before its declaration has run traps NullDeref, naming it; it
    // never sees a zero value.
    [Fact]
    public async Task AReadBeforeTheDeclarationHasRunTraps()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts",
        [
            ("app.ts", "import { early } from \"./a.ts\";\nconsole.log(early);"),
            ("a.ts", "function f(): number { return x; }\nexport const early = f();\nconst x = 1;"),
        ], expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.StartsWith("trap NullDeref: a.ts:1:31: 'x' is read before its declaration has run (FirstValue)", run.StandardError, StringComparison.Ordinal);
    }

    // A closure the top-level code makes before a binding is declared reads the module object's
    // field, checked: after the declaration has run it sees the value, before it traps.
    [Fact]
    public async Task AClosureMadeBeforeATopLevelBindingReadsItOnceDeclared()
    {
        var run = await Toolchain.CompileAndRunAsync("const f = (): number => x;\nlet x = 1;\nconsole.log(f());\nx = 2;\nconsole.log(f());");
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\n2\n", run.StandardOutput);
        var early = await Toolchain.CompileAndRunAsync("const f = (): number => x;\nconsole.log(f());\nlet x = 1;", expectedTrap: "NullDeref");
        Assert.StartsWith("trap NullDeref: program.ts:1:25: 'x' is read before its declaration has run (FirstValue)", early.StandardError, StringComparison.Ordinal);
    }

    // A write before the declaration has run traps the same way.
    [Fact]
    public async Task AWriteBeforeTheDeclarationHasRunTraps()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts",
        [
            ("app.ts", "function reset(): void { level = 0; }\nreset();\nlet level = 1;\nconsole.log(level);"),
        ], expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.StartsWith("trap NullDeref: app.ts:1:26: FirstValue of 'level' is assigned before its declaration has run", run.StandardError, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-024(1,2,7), CMP-HIL-007(7), RMOD-ORIGINS-001(1)
    [Fact]
    public async Task AProgramPublishesItsStateAndTheLinkedLibrarysEffect()
    {
        const string app = "import { k } from './lib.ts';\nconsole.log(k);";
        const string lib = "export const k = 2;\nconsole.log(\"lib\");";
        var executable = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", app), ("lib.ts", lib));
        Assert.True(executable.Succeeded, TypeScriptProjects.Describe(executable));
        var image = executable.Image!;
        var init = Assert.IsType<ModuleInitialization>(image.Initialization);
        // The executable publishes state in <init> and runs the required files in main.
        Assert.Equal(ModuleInitializationEffect.Inert, init.Effect);
        Assert.Equal("", init.Reason);
        Assert.Empty(image.References);
        Assert.Empty(init.Dependencies);
        Assert.Equal("<init>", image.Functions[(int)init.Initializer.Value].Identity.Name);
        Assert.Equal(new ModuleTypeIdentity.Nominal(new ModuleIdentity("project"), new ModuleNamespace([]), "<>state", 0), image.Types[init.StateType]);
        Assert.Contains(image.Functions, static function => function.Identity.Name == "main");
        var spans = image.Functions.SelectMany(static function => function.Body.DebugSpans);
        Assert.Contains(spans, span => image.Strings[span.Source.Document] == "lib.ts");
        Assert.Contains(spans, span => image.Strings[span.Source.Document] == "app.ts");
        Assert.Equal("lib\n2\n", await RunAsync([("app.ts", app), ("lib.ts", lib)]));

        // Only the program emits an image. Its origin records the effect
        // and identifies the precise object that provided it.
        var library = await Toolchain.CompileProjectAsync(null, ("lib.ts", lib));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        Assert.Null(library.Image);
        var published = Frontend.TypeScriptLibrary.Read(library.Library!.Bytes);
        var linked = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "App", "app.ts", [published],
            ("app.ts", "import { k } from 'project/lib.ts'; console.log(k);"));
        Assert.True(linked.Succeeded, TypeScriptProjects.Describe(linked));
        var origin = Assert.Single(linked.Image!.Origins, item => item.Identity.Value == "project");
        Assert.Equal(ModuleInitializationEffect.Effectful, origin.Effect);
        Assert.Equal(published.Digest, Convert.ToHexString(origin.Digest.ToArray()));
        Assert.Equal(["lib.ts"], origin.Files);
        Assert.Equal("lib\n2\n", (await Toolchain.RunImageAsync(linked.Image)).StandardOutput);
    }

    // spec: CMP-HIL-007(7), RMOD-ORIGINS-001(1). An inert object
    // contributes its definitions and no independent executable.
    [Fact]
    public async Task ALibraryOfInertFilesIsInert()
    {
        var compilation = await Toolchain.CompileProjectAsync(null,
            ("lib.ts", "export function f(): number { return 1; }\nexport const k = 2;"),
            ("other.ts", "import { k } from \"./lib.ts\";\nexport const j = k + 1;\nexport const o: { a: number; s: string } = { a: -k, s: `t${k}` };"));
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        Assert.Null(compilation.Image);
        var published = Frontend.TypeScriptLibrary.Read(compilation.Library!.Bytes);
        var linked = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "App", "app.ts", [published],
            ("app.ts", "import { j, o } from 'project/other.ts'; console.log(j, o.a, o.s);"));
        Assert.True(linked.Succeeded, TypeScriptProjects.Describe(linked));
        var origin = Assert.Single(linked.Image!.Origins, item => item.Identity.Value == "project");
        Assert.Equal(ModuleInitializationEffect.Inert, origin.Effect);
        Assert.Equal(published.Digest, Convert.ToHexString(origin.Digest.ToArray()));
        Assert.Equal(["lib.ts", "other.ts"], origin.Files);
        Assert.Equal("3 -2 t2\n", (await Toolchain.RunImageAsync(linked.Image)).StandardOutput);
    }

    // A sibling binding with no uses adds no initialization edge.
    [Fact]
    public async Task AnUnusedBindingBesideAValueUseIsAccepted()
    {
        Assert.Equal("1\n", await RunAsync([
            ("app.ts", "import { a, b } from './a.ts'; console.log(a);"),
            ("a.ts", "export const a = 1; export const b = 2;"),
        ]));
    }

    // Only the logging file has initialization effects.
    [Fact]
    public async Task ImmutableReadsAndTransitiveFactoriesLeaveSiblingFilesUnordered()
    {
        Assert.Equal("loading\n5\n", await RunAsync([
            ("app.ts", "import { row } from './row.ts'; import './log.ts'; console.log(row.n);"),
            ("log.ts", "console.log('loading');"),
            ("make.ts", "export function make(n: number): { n: number } { return { n }; }"),
            ("row.ts", "import { make } from './make.ts'; export const four = 4; const factory = make; function next() { return factory(four + 1); } next(); export const row = next();"),
        ]));
    }

    [Fact]
    public async Task FreshAllocationsLeaveSiblingFilesUnordered()
    {
        Assert.Equal("loaded\n5 0\n", await RunAsync([
            ("app.ts", "import { Points } from './points.ts'; import { cache } from './cache.ts'; import './log.ts'; console.log(Points.ORIGIN.x, cache.size);"),
            ("points.ts", """
                function offset(x: number): number { return x + 1; }
                class Base {
                    x: number;
                    constructor(x: number) { this.x = offset(x); }
                }
                class Point extends Base {
                    tag = new Error("point");
                    constructor(x = 4) { super(x); }
                }
                const defaults = { x: 4 };
                export class Points { static readonly ORIGIN = new Point(defaults.x); }
                """),
            ("cache.ts", "export const cache = new Map<string, number>();"),
            ("log.ts", "console.log('loaded');"),
        ]));
    }

    // Allocating a fresh receiver does not hide effects
    // in the inherited construction path.
    [Fact]
    public async Task EffectsInBaseFieldsStillNeedOrdering()
    {
        var files = await ProjectRefusalTests.WithRequiredImportAsync("unordered-effectful-files",
            ("app.ts", "import './a.ts'; import './b.ts';"),
            ("a.ts", "function log(): number { console.log('base'); return 0; } class Base { x = log(); } class Derived extends Base {} const point = new Derived();"),
            ("b.ts", "console.log('other');"));
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files);
        Assert.Equal((0, "base\nother\n", ""), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    // A store to an auto-accessor is a setter call, which a
    // derived class can override with an effectful setter.
    [Fact]
    public async Task AutoAccessorStoresStillNeedOrdering()
    {
        var files = await ProjectRefusalTests.WithRequiredImportAsync("unordered-effectful-files",
            ("app.ts", "import './a.ts'; import './b.ts';"),
            ("a.ts", """
                class Base { accessor x: number; constructor() { this.x = 1; } }
                class Derived extends Base {
                    override get x(): number { return 0; }
                    override set x(v: number) { console.log("set", v); }
                }
                const d = new Derived();
                """),
            ("b.ts", "console.log('other');"));
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files);
        Assert.Equal((0, "set 1\nother\n", ""), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    // A captured binding read before initialization can trap.
    [Fact]
    public async Task TransitiveReadsBeforeInitializationStillNeedOrdering()
    {
        var files = await ProjectRefusalTests.WithRequiredImportAsync("unordered-effectful-files",
            ("app.ts", "import './a.ts'; import './b.ts';"),
            ("a.ts", "const n = outer(); const k = 4; function outer(): number { return inner(); } function inner(): number { return k; }"),
            ("b.ts", "console.log('other');"));
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files, expectedTrap: "NullDeref");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.StartsWith("trap NullDeref: a.ts:1:112: 'k' is read before its declaration has run", run.StandardError, StringComparison.Ordinal);
    }

    // Passing through an imported helper or a map callback keeps its effects.
    [Theory]
    [InlineData("const value = outer(1);")]
    [InlineData("const values = [1].map(n => outer(n));")]
    public async Task InitializationSeesEffectsThroughImportedHelpers(string initializer)
    {
        var files = await ProjectRefusalTests.WithRequiredImportAsync("unordered-effectful-files",
            ("app.ts", "import './a.ts'; import './b.ts';"),
            ("lib.ts", "function inner(n: number): number { console.log(n); return n; } export function outer(n: number): number { return inner(n); }"),
            ("a.ts", "import { outer } from './lib.ts'; " + initializer),
            ("b.ts", "console.log('other');"));
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files);
        Assert.Equal((0, "1\nother\n", ""), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    // spec: VM-LOAD-018(1). A stateless executable needs no publication.
    [Fact]
    public async Task ASingleSourceWithoutModuleStateWritesNoInitializer()
    {
        var compilation = await Toolchain.CompileAsync("1 + 2;");
        Assert.True(compilation.Succeeded);
        Assert.Null(compilation.Image!.Initialization);
        Assert.DoesNotContain(compilation.Image.Functions, static function => function.Identity.Name == "<init>");
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.Equal((0, "", ""), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    // spec: CMP-HIL-024(1). When top-level bindings need storage the
    // initializer publishes it before main executes the call.
    [Fact]
    public async Task ASingleSourcePublishesItsTopLevelBindingsBeforeMain()
    {
        var compilation = await Toolchain.CompileAsync("const n = 2;\nfunction f(x: number): number { return x * 2; }\nconsole.log(f(n));");
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var init = Assert.IsType<ModuleInitialization>(compilation.Image!.Initialization);
        Assert.Equal(ModuleInitializationEffect.Inert, init.Effect);
        Assert.Equal("4\n", (await Toolchain.RunImageAsync(compilation.Image)).StandardOutput);
    }

    // A single source's functions may use its top-level bindings too (P-5, lifted).
    [Fact]
    public async Task ASingleSourcesFunctionsUseItsTopLevelBindings()
    {
        var run = await Toolchain.CompileAndRunAsync("let count = 0;\nconst step = 2;\nfunction inc(): void { count += step; }\ninc();\ninc();\nconsole.log(count);");
        Assert.Equal("", run.StandardError);
        Assert.Equal("4\n", run.StandardOutput);
    }

    // `export` changes nothing a single source runs.
    [Fact]
    public async Task ASingleSourceMayExport()
    {
        var run = await Toolchain.CompileAndRunAsync("export const x = 1;\nexport function f(): number { return x + 1; }\nconsole.log(f());");
        Assert.Equal("", run.StandardError);
        Assert.Equal("2\n", run.StandardOutput);
    }
    // A shorthand property `{ name }` reads `name` exactly as `name: name` does.
    // A module constant read from a field initializer and from a function, an
    // imported binding, and a local captured by a closure. The nearest invalid case: a shorthand
    // naming a type-only import is a value use of it, refused as `name: name` is.
    // spec: VM-EXEC-016(1)
    [Fact]
    public async Task AShorthandPropertyReadsItsVariable()
    {
        Assert.Equal("teeth 1\nteeth\nhorn\nlocal\n", await RunAsync(
        [
            ("app.ts", """
                import { label } from "./labels.ts";
                const name = "teeth";
                class G { readonly spec: { name: string; n: number } = { name, n: 1 }; }
                function named(): { name: string } { return { name }; }
                function labelled(): { label: string } { return { label }; }
                function captured(): () => { name: string } { const name = "local"; return () => ({ name }); }
                const g = new G();
                console.log(g.spec.name + " " + g.spec.n);
                console.log(named().name);
                console.log(labelled().label);
                console.log(captured()().name);
                """),
            ("labels.ts", "export const label = \"horn\";\n"),
        ]));

        var refused = await Toolchain.CompileProjectAsync("app.ts",
            ("app.ts", """
                import type { Label } from "./labels.ts";
                function labelled(): { Label: string } { return { Label }; }
                console.log(labelled().Label);
                """),
            ("labels.ts", "export const Label = \"horn\";\nexport type Label = string;\n"));
        Assert.False(refused.Succeeded);
        Assert.Single(TypeScriptProjects.Messages(refused), message => message.StartsWith("TS1361", StringComparison.Ordinal));
    }
}
