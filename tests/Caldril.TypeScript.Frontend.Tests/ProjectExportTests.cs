using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Exports between TypeScript projects (27-modules.md section 16; profile section 8.7).
public sealed class ProjectExportTests
{
    private static (string, string) File(string path, string text) => (path, text);

    // spec: CMP-HIL-005. Level 4 must prove each assertion, while level 3
    // can check the class at run time, including across the object boundary.
    [Fact]
    public async Task CheckedAssertionsUseImportedClassAncestry()
    {
        var parts = File("part.ts", """
            export class First { a = 2; }
            export class Second { a = 3; }
            export class Box<T> { a = 3; }
            export class OtherBox<T> { a = 3; }
            """);
        var checkedLibrary = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Parts", [], parts);
        const string source = """
            import { First, Second, Box, type OtherBox } from "Parts/part.ts";
            class Local { a = 4; }
            function read(value: First | string): void { const result = value as Second; }
            function fromImport(value: First | string): void { const result = value as Local; }
            function toImport(value: Local | string): void { const result = value as Second; }
            function otherBox(value: Box<number> | string): void { const result = value as OtherBox<number>; }
            function otherArguments(value: Box<number> | string): void { const result = value as Box<string>; }
            console.log(new First().a, new Second().a, new Box<number>().a);
            """;
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [checkedLibrary.Module], File("app.ts", source));
        Assert.False(refused.Succeeded);
        Assert.All(refused.Diagnostics.Items, diagnostic =>
        {
            Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
            Assert.StartsWith("Asserting a narrower object type is not in Caldril at level 4.", diagnostic.Message, StringComparison.Ordinal);
        });
        Assert.Equal(["value as Second", "value as Local", "value as Second", "value as OtherBox<number>", "value as Box<string>"],
            refused.Diagnostics.Items.Select(diagnostic => source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)));

        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], parts);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { First } from "Parts/part.ts";
            class Derived extends First { b = 5; }
            function down(value: First | string): number { return (value as Derived).b; }
            function up(value: Derived | string): number { return (value as First).a; }
            console.log(down(new Derived()), up(new Derived()));
            """)]);
        Assert.Equal("5 2\n", run.StandardOutput);
    }

    // Profile sections 8.2 and 8.7: `import "Loud/loud.ts"` runs the library's top-level code first, and
    // a library may write it too.
    [Fact]
    public async Task ASideEffectImportRunsTheLibrary()
    {
        var loud = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Loud", [], File("loud.ts", "console.log(\"loud\");\nexport const x = 1;"));
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [loud], File("middle.ts", "import \"Loud/loud.ts\";\nconsole.log(\"middle\");\nexport const y = 2;"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [loud, middle], [File("app.ts", "import \"Middle/middle.ts\";\nconsole.log(\"app\");")]);
        Assert.Equal("loud\nmiddle\napp\n", run.StandardOutput);
    }

    // Profile section 8.3: the property is read once, and another project reads the field.
    [Fact]
    public async Task ADefaultExportOfAPropertyReadIsPublished()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            class Source { get value(): number { console.log("read"); return 7; } }
            const source = new Source();
            export default source.value;
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import value from "Parts/part.ts";
            console.log(value, value);
            """)]);
        Assert.Equal("read\n7 7\n", run.StandardOutput);
    }

    // spec: CMP-HIL-015(1). The declaration gives the inferred type.
    // JSON reads the actual keys and values of the linked object.
    [Fact]
    public async Task InferredObjectExportHasAnExactTypeAcrossProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [],
            File("part.ts", "export const part = { n: 1 };"));
        Assert.Equal("export declare const part: { n: number; };\n",
            Assert.Single(lib.Module.Declarations, d => d.Path == "part.ts").Text);

        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { part } from "Parts/part.ts";
            part.n = 2;
            console.log(part.n, JSON.stringify(part));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 {\"n\":2}\n", run.StandardOutput);
    }

    // Profile §8.7, CMP-OWNERSHIP-002(1). A declaration takes no initializer but a widening
    // literal, so what an importer reads of a constant's value is a tag the compiler writes.
    [Fact]
    public async Task AConstantsValueIsReadAcrossProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            export const plain = "a";
            export const fixedKey = "b" as const;
            export const typed: "c" = "c";
            export const copy = plain;
            export const words = /[a-z]+/g, first = new RegExp("a", "i"), none = /b/;
            const id = 7;
            export const item: { name: string; "a * / */ b": number; id: number } = { id, name: "x", "a * / */ b": 1 };
            export const some = item.id > 1 ? "x" : "y";
            """));
        var text = Assert.Single(lib.Module.Declarations, d => d.Path == "part.ts").Text;
        Assert.Contains("export declare const plain = \"a\";", text, StringComparison.Ordinal);
        Assert.Contains(" * @literal\n */\nexport declare const fixedKey: \"b\";", text, StringComparison.Ordinal);
        Assert.Contains(" * @literal\n */\nexport declare const typed: \"c\";", text, StringComparison.Ordinal);
        Assert.Contains("export declare const copy = \"a\";", text, StringComparison.Ordinal);
        Assert.Contains(" * @regexFlags g\n */\nexport declare const words: RegExp;", text, StringComparison.Ordinal);
        Assert.Contains("export declare const some: \"x\" | \"y\";", text, StringComparison.Ordinal);

        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { plain, fixedKey, typed, words, item, some } from "Parts/part.ts";
            class Keys { [plain] = 1; [fixedKey] = 2; [typed] = 3; }
            const keys = new Keys();
            console.log(keys.a, keys.b, keys.c, some);
            console.log(JSON.stringify(item));
            console.log("ab cd".match(words)?.length ?? 0);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 2 3 x\n{\"id\":7,\"name\":\"x\",\"a * / */ b\":1}\n2\n", run.StandardOutput);
    }

    // Profile §§8.7 and 9. The receiver supplies class arguments, the call supplies method
    // arguments, and a virtual generic slot still selects the actual receiver's override.
    [Fact]
    public async Task LibraryMethodsStampTheirOwnArguments()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            export class Box<T> {
                echo<U>(item: U): U { return item; }
                static make<V>(item: V): Box<V> { return new Box<V>(); }
            }
            export class Pick {
                choose<U>(first: U, last: U): U { return first; }
            }
            class Last extends Pick {
                override choose<U>(first: U, last: U): U { return last; }
            }
            export function last(): Pick { return new Last(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Box, last } from "Parts/part.ts";
            console.log(Box.make(0).echo<string>("first") + " " + last().choose(3, 7));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("first 7\n", run.StandardOutput);
    }

    // Profile §8.7. Both projects access the same field at the receiver's type arguments.
    [Fact]
    public async Task LibraryGenericFieldsShareTheirStampedStorage()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Boxes", [], File("box.ts", """
            export class Box<T> {
                value: T;
                constructor(x: T) { this.value = x; }
                read(): T { return this.value; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Box } from "Boxes/box.ts";
            const count = new Box<number>(1.5);
            count.value += 2;
            const text = new Box<string>("first");
            text.value = "second";
            console.log(count.read(), text.value, text.read());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3.5 second second\n", run.StandardOutput);
    }

    // Profile §§8.7 and 9. A property read and write invoke the declaring slots on the same object.
    [Fact]
    public async Task LibraryAccessorsKeepTheirDispatchAndStaticState()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            export class Dim {
                private n = 1;
                get value(): number { return this.n; }
                set value(v: number) { this.n = v * 2; }
                private static count = 0;
                static get total(): number { return Dim.count; }
                static set total(v: number) { Dim.count = v; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Dim } from "Parts/part.ts";
            class Length extends Dim {
                override get value(): number { return super.value; }
                override set value(v: number) { super.value = v; }
            }
            const len = new Length();
            len.value = 3;
            const dim: Dim = len;
            dim.value += 1;
            Dim.total = dim.value;
            console.log(len.value, Dim.total);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("14 14\n", run.StandardOutput);
    }

    // §§8.3, 8.7 and 9. Both projects see one initialized field. The old value
    // is read before the RHS runs, and a reference read keeps its identity.
    [Fact]
    public async Task ImportedStaticFieldsReadAndWriteTheDeclaringState()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            export class Part<T> {
                static readonly step = 2;
                static total = Part.step;
                static readonly items: number[] = [1];
                protected static hidden = 4;
            }
            export function change(): number { Part.total = 20; return 3; }
            export function items(): number[] { return Part.items; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Part, change, items } from "Parts/part.ts";
            console.log(Part.step, Part.total += change(), Part.total, Part.items === items());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 5 5 true\n", run.StandardOutput);
        var invalid = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [lib.Module], File("app.ts", """
            import { Part } from "Parts/part.ts";
            Part.step = 3;
            console.log(Part.hidden);
            """));
        Assert.Contains(TypeScriptProjects.Messages(invalid), message => message.StartsWith("TS2540:", StringComparison.Ordinal));
        Assert.Contains(TypeScriptProjects.Messages(invalid), message => message.StartsWith("TS2445:", StringComparison.Ordinal));
        Assert.Contains("static", Assert.Single(lib.Module.Declarations).Text, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-014(9). The inherited getter reads Part, but its setter
    // and the method update their actual receiver, even when it is imported.
    [Fact]
    public async Task InheritedLibraryStaticsUseThePublishedReceiverEvidence()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("part.ts", """
            export class Part {
                static count = 2;
                static get total(): number { return Part.count; }
                static set total(n: number) { this.count = n; }
                static twice(): number { return Part.total * 2; }
                static own(): number { return this.count++; }
            }
            export class Sub extends Part {}
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Sub, Part } from "Parts/part.ts";
            class Client extends Part {}
            Part.total = 3;
            console.log(Sub.count, Sub.twice(), Client.total);
            Sub.count = 7;
            console.log(Sub.own(), Sub.count, Part.count);
            Sub.total = 9;
            console.log(Sub.own(), Sub.count, Sub.total, Part.twice());
            const own = Sub.own;
            try { own(); } catch (e) { console.log(e instanceof TypeError); }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 6 3\n7 8 3\n9 10 3 6\ntrue\n", run.StandardOutput);
        var part = Assert.Single(lib.Module.Declarations, scope => scope.Path == "part.ts").Text;
        Assert.Contains("static twice(): number;", part, StringComparison.Ordinal);
        Assert.Contains("static set total(n: number);", part, StringComparison.Ordinal);
        Assert.Contains("static own(): number;", part, StringComparison.Ordinal);
    }

    // The facts the declarations state in tags are the compiler's to write.
    [Theory]
    [InlineData("export class Part {\n    static x = 1;\n    /** @receiver none */\n    static own(): number { return this.x; }\n}", "Remove the tag '@receiver none'")]
    [InlineData("export class Part {}\n/** Another name.\n * @classAlias */\nexport const Other: typeof Part = Part;", "Remove the tag '@classAlias'")]
    [InlineData("/** @inert */\nexport function f(): number { return 1; }", "Remove the tag '@inert'")]
    [InlineData("export class Part {\n    /** @inert */\n    static f(): number { return 1; }\n}", "Remove the tag '@inert'")]
    [InlineData("/** @inert */\nexport const f = (): number => 1;", "Remove the tag '@inert'")]
    public async Task ACompilerWrittenTagInSourceIsRefused(string source, string message)
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Parts", null, [], File("part.ts", source));
        Assert.False(compilation.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetiredDeclarationTagsRemainReserved()
    {
        string[] names = ["typeOnlyField", "inert", "readsArray", "measures", "memberUses", "jsonKeys", "parameters", "copies", "enumKeys"];
        var source = string.Join("\n", names.Select((name, i) => $"/** @{name} */\nexport const item{i} = 1;"));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Parts", null, [], File("part.ts", source));
        Assert.False(compilation.Succeeded);
        var errors = TypeScriptProjects.Describe(compilation);
        Assert.All(names, name => Assert.Contains($"Remove the tag '@{name}'", errors, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConversionValuesShareIdentityAcrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Conversions", [], File("values.ts", """
            export class Word { x = 3; y = 4; toString(): string { return "word"; } }
            export function same(n: (x: string) => number, s: (x: string) => string, b: (x: string) => boolean): boolean {
                return n === Number && s === String && b === Boolean;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { same, Word } from "Conversions/values.ts";
            console.log(same(Number, String, Boolean));
            function edit(w: Word, k: "x" | "y") { w[k]++; return w[k]; }
            console.log(edit(new Word(), "y"));
            console.log([new Word()].map(String).join());
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n5\nword\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task PublishedConversionsStateTypeScriptsTypes()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Conversions", [], File("values.ts", """
            export const text = String;
            export const held = { number: Number };
            export function choose() { return String; }
            """));
        var published = Assert.Single(library.Module.Declarations, d => d.Path == "values.ts").Text;
        Assert.Contains("StringConstructor", published);
        Assert.DoesNotContain("StringConversion", published);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { choose, held, text } from "Conversions/values.ts";
            class Word { toString(): string { return "word"; } }
            console.log(text(new Word()), held.number("3"), choose()(null), text === String);
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("word 3 null true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ImportedGenericJoinUsesItsDeclaredConstraint()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Labels", [], File("labels.ts", """
            export interface Label { toString(): string; }
            export function show<T extends Label>(xs: T[]): string { return xs.join("|"); }
            export class Labels<T extends Label> { line(xs: T[]): string { return xs.join("|"); } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { Labels, show } from "Labels/labels.ts";
            class A { toString(): string { return "a"; } }
            class B extends A { override toString(): string { return "b"; } }
            console.log(show<A>([new B(), new A()]));
            class Other { toString(): string { return "other"; } }
            console.log(new Labels<Other>().line([new Other()]));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("b|a\nother\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AProgramExtendsAnImportedAbstractClass()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("base.ts", """
            export abstract class Base {
                value: number;
                constructor(x: number) { this.value = x; }
                describe(): string { return "base"; }
                abstract total(): number;
            }
            export function show(b: Base): string { return b.describe() + ":" + b.total(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { Base, show } from "Core/base.ts";
            class Child extends Base {
                extra = 2;
                constructor(x: number) { super(x + 1); }
                override describe(): string { return super.describe() + "!"; }
                total(): number { return this.value + this.extra; }
            }
            console.log(show(new Child(4)));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("base!:7\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnImportedBaseKeepsItsAncestorsFieldsAndVirtualSlots()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tree", [], File("tree.ts", """
            export abstract class Root {
                abstract amount: number;
                title(): string { return "root"; }
            }
            export abstract class Branch extends Root {
                step = 2;
                override title(): string { return super.title() + "/branch"; }
            }
            export function show(r: Root): string { return r.title() + "=" + r.amount; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Branch, show } from "Tree/tree.ts";
            class Leaf extends Branch {
                override amount = 5;
                override title(): string { return super.title() + "/" + this.step; }
            }
            console.log(show(new Leaf()));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("root/branch/2=5\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnImportedBaseKeepsItsInterfaceAccessorsAndOverriddenMethods()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Views", [], File("view.ts", """
            export interface View { value: number; text(): string; }
            export class Base implements View { value = 7; text(): string { return "base"; } }
            export function update(v: View): string { v.value += 2; return v.text(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Base, update } from "Views/view.ts";
            class Child extends Base { override text(): string { return "child"; } }
            const child = new Child();
            console.log(update(child) + "/" + child.value);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("child/9\n", run.StandardOutput);
    }

    // spec: CMP-HIL-014(6), RMOD-SECTIONS-012(2)
    [Fact]
    public async Task AnImportedConstructorCannotReadAnUninitializedSubclassFieldThroughAnOverride()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tree", [], File("tree.ts", """
            export abstract class Base {
                constructor() { this.read(); }
                abstract read(): number;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Base } from "Tree/tree.ts";
            class Leaf extends Base {
                value = 7;
                read(): number { return this.value; }
            }
            new Leaf();
            """)], expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.StartsWith("trap NullDeref: app.ts:4:29: FirstValue of value", run.StandardError, StringComparison.Ordinal);
    }

    // A class of this program over another project's base is a value of that base wherever one is
    // expected, an element of the base's array included (gaps item 7; for example a workspace
    // `class Machine extends Numbers` in a `Numbers[]`).
    [Fact]
    public async Task ASubclassOfAnImportedBaseConvertsToTheBase()
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("numbers.ts", """
            export abstract class Numbers {
                private readonly held: Numbers[] = [];
                constructor(readonly n?: number) {}
                name(): string { return "numbers"; }
                hold(x: Numbers): string { this.held.push(x); return x.name(); }
            }
            export function show(n: Numbers): string { return n.name(); }
            export function showAll(ns: readonly Numbers[]): string { return ns.map(x => x.name()).join(","); }
            export function tableOf<T extends Numbers>(make: () => T): T { return make(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parts], [File("app.ts", """
            import { Numbers, show, showAll, tableOf } from "Parts/numbers.ts";
            class Machine extends Numbers { k = 2; override name(): string { return "machine"; } }
            const m = new Machine(1);
            const xs: Numbers[] = [m, tableOf(() => new Machine(3))];
            console.log(`${show(m)} ${showAll([m])} ${showAll(xs)} ${xs[1].n} ${m.hold(m)}`);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("machine machine machine,machine 3 machine\n", run.StandardOutput);
    }

    [Fact]
    public async Task AProgramExtendsAnImportedGenericClass()
    {
        var boxes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Boxes", [], File("box.ts", """
            export class Box<T> {
                item: T;
                constructor(item: T) { this.item = item; }
                get(): T { return this.item; }
            }
            export function read(box: Box<string>): string { return box.get(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [boxes], [File("app.ts", """
            import { Box, read } from "Boxes/box.ts";
            class Label extends Box<string> {
                suffix = "!";
                override get(): string { return super.get() + this.suffix; }
            }
            class Child<T> extends Box<T> {
                override get(): T { return super.get(); }
            }
            const child = new Child("open");
            console.log(read(child) + " " + child.item);
            const label = new Label("tag");
            console.log(label.item + " " + read(label));
            function isBox(value: unknown): boolean { return value instanceof Box; }
            console.log(isBox(child) + "/" + isBox(label) + "/" + isBox("box"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("open open\ntag tag!\ntrue/true/false\n", run.StandardOutput);
    }

    [Fact]
    public async Task ImportedOverloadsUseTheSelectedSignature()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Labels", [], File("labels.ts", """
            export function sum([x, y]: [number, number]): number { return x + y; }
            export function label(x: string): string;
            export function label(x: number): number;
            export function label(x: number | string): number | string { return x; }
            export function size(a: number, b: number): number;
            export function size(...xs: number[]): number;
            export function size(...xs: number[]): number { return xs.length; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { label, size, sum } from "Labels/labels.ts";
            const xs = [1, 2, 3];
            console.log(label(2) + 1, label("ab").length, size(1, 2), size(...xs), sum([3, 4]));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 2 2 3 7\n", run.StandardOutput);
    }

    // spec: CMP-OWNERSHIP-002(3)
    // A method's overloads are one method of the library's module, whose types hold each of theirs.
    [Fact]
    public async Task AnImportedMethodsOverloadsAreHeldInItsOwnTypes()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Labels", [], File("labels.ts", """
            export class Cat { constructor(readonly name: string) {} }
            export class Dog { constructor(readonly age: number) {} }
            export class Labels {
              over(a: number): number;
              over(a: string): string;
              over(a: number | string): number | string { return a; }
              pad(a: string): string;
              pad(a: string, by: string): string;
              pad(a: string, by?: string): string { return a + (by ?? "-"); }
              pet(a: Cat): string;
              pet(a: Dog): number;
              pet(a: Cat | Dog): string | number { return a instanceof Cat ? a.name : a.age; }
              find(key: "all"): string[];
              find(key: "one"): string;
              find(key: string): string[] | string { return key === "all" ? ["x", "y"] : "z"; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { Cat, Dog, Labels } from "Labels/labels.ts";
            const l = new Labels();
            console.log(l.over(2) + 1, l.over("ab").length, l.pad("a"), l.pad("a", "b"), l.pet(new Cat("c")), l.pet(new Dog(3)) + 1, l.find("all").length, l.find("one"));
            const over: (a: number) => number = l.over;
            const pad: (a: string) => string = l.pad;
            console.log(over(4), pad("q"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 2 a- ab c 4 2 z\n4 q-\n", run.StandardOutput);
    }

    // spec: RMOD-SECTIONS-009(1)
    // Profile §8.7. The importer sees inferred types, including the local
    // name of a renamed type import, through the same contract as an annotation.
    [Fact]
    public async Task InferredDeclarationsAndDefaultExportsCrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Inferred", [],
            File("points.ts", "export interface Point { x: number } export function make(x: number): Point { return { x }; }"),
            File("lib.ts", """
                import { make, type Point as Position } from './points.ts';
                export const { x: left } = make(3);
                export function sample(xs = [4]) { return make(xs[0]); }
                export function same<T>(x: T) { return x; }
                export default make(5);
                """),
            File("class.ts", "export default class { point = 6; }"),
            File("function.ts", "export default function(x: number) { return x + 1; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import value, { left, sample, same } from 'Inferred/lib.ts';
            import Counter from 'Inferred/class.ts';
            import next from 'Inferred/function.ts';
            console.log(left, sample().x, value.x, new Counter().point, next(6), same(8));
            """)], nameof(InferredDeclarationsAndDefaultExportsCrossProjects));
        Assert.Equal("3 4 5 6 7 8\n", run.StandardOutput);
    }

    // spec: RMOD-SECTIONS-009(1)
    [Fact]
    public async Task ALibraryWritesItsContractAndDeclarations()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            File("length.ts", """
                import { type Scale, factor } from "./scale.ts";
                export interface Measured { readonly size: number; describe(): string; }
                export class Metre {
                    readonly value: number;
                    private note = "m";
                    constructor(value: number) { this.value = value; }
                    scaled(by: Scale): Metre { return new Metre(this.value * factor(by)); }
                    describe(): string { return this.value + this.note; }
                }
                export class Box<T> { item: T; constructor(item: T) { this.item = item; } get(): T { return this.item; } }
                export let made = 0;
                export const unit = "m";
                export function make(value: number): Metre { made = made + 1; return new Metre(value); }
                export function identity<T>(item: T): T { return item; }
                function helper(): number { return 1; }
                """),
            File("scale.ts", """
                export enum Scale { Unit = 1, Kilo = 1000 }
                export function factor(scale: Scale): number { return scale; }
                """));
        var declarations = units.Module.Declarations;
        Assert.Equal(["length.ts", "scale.ts"], declarations.Select(static scope => scope.Path));
        var length = declarations[0].Text;
        Assert.Contains("import { type Scale } from \"Units/scale.ts\";", length, StringComparison.Ordinal);
        Assert.Contains("export interface Measured { readonly size: number; describe(): string; }", length, StringComparison.Ordinal);
        Assert.Contains("export declare class Metre {\n    readonly value: number;\n    private note;\n    constructor(value: number);\n    scaled(by: Scale): Metre;\n", length, StringComparison.Ordinal);
        Assert.Contains("export declare class Box<T> {\n    item: T;\n", length, StringComparison.Ordinal);
        Assert.Contains("export declare let made: number;", length, StringComparison.Ordinal);
        Assert.Contains("export declare const unit = \"m\";", length, StringComparison.Ordinal);
        Assert.Contains("export declare function identity<T>(item: T): T;", length, StringComparison.Ordinal);
        Assert.DoesNotContain("helper", length, StringComparison.Ordinal);   // not exported, and no export names it
        Assert.DoesNotContain("factor", length, StringComparison.Ordinal);   // used only in a body
        Assert.Contains("export declare enum Scale { Unit = 1, Kilo = 1000 }", declarations[1].Text, StringComparison.Ordinal);

        var result = await TypeScriptProjects.RunAsync(TestLevel.Level3, [units], [File("app.ts", """
            import { identity, make, made, unit } from "Units/length.ts";
            import { Scale } from "Units/scale.ts";
            console.log(identity(make(2)).value, unit, made, Scale.Kilo);
            """)]);
        Assert.Equal("2 m 1 1000\n", result.StandardOutput);
    }

    // spec: TypeScript profile section 8.2
    [Fact]
    public async Task AReExportedValueBesideATypeOfTheSameNameCrossesProjects()
    {
        var oracle = File("oracle.ts", "export const Cat = { one(n: number): number { return n; } };");
        var index = File("index.ts", """
            export { Cat } from "./oracle.ts";
            export type Cat = { readonly id: string };
            export function name(cat: Cat): string { return cat.id; }
            """);
        const string use = """
            const cat: Cat = { id: "x" };
            const other: all.Cat = { id: "y" };
            console.log(Cat.one(1), all.Cat.one(2), Cat === all.Cat, name(cat), all.name(other));
            """;
        var local = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [oracle, index,
            File("app.ts", "import { Cat, name } from \"./index.ts\";\nimport * as all from \"./index.ts\";\n" + use)]);
        Assert.Equal("1 2 true x y\n", local.StandardOutput);
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Cats", [], oracle, index);
        var linked = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library],
            [File("app.ts", "import { Cat, name } from \"Cats/index.ts\";\nimport * as all from \"Cats/index.ts\";\n" + use)], "LinkedCats");
        Assert.Equal("1 2 true x y\n", linked.StandardOutput);
    }

    // spec: RMOD-SECTIONS-009(3), CMP-SOURCE-005(6)
    [Fact]
    public async Task AProgramCallsALibrarysFunctionsClassesAndBindings()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            File("length.ts", """
                export class Metre {
                    readonly value: number;
                    label: string;
                    constructor(value: number) { this.value = value; this.label = "m"; }
                    describe(): string { return this.value + this.label; }
                    plus(other: Metre): Metre { return new Metre(this.value + other.value); }
                    static zero(): Metre { return new Metre(0); }
                }
                export let made = 0;
                export const unit = "m";
                export function make(value: number): Metre { made = made + 1; return new Metre(value); }
                export function identity<T>(item: T): T { return item; }
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [units], [File("app.ts", """
            import { Metre, made, unit, make, identity } from "Units/length.ts";
            import * as length from "Units/length.ts";
            const a = make(2);
            const b = new Metre(3);
            console.log(a.plus(b).describe() + " " + unit);
            console.log(made + " " + length.made);
            make(1);
            console.log(made);
            b.label = "metres";
            console.log(b.describe() + " " + b.value + " " + Metre.zero().describe());
            console.log(identity<number>(4) + identity("x"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5m m\n1 1\n2\n3metres 3 0m\n4x\n", run.StandardOutput);
    }

    [Fact]
    public async Task AGenericClassIsInstantiatedAcrossProjects()
    {
        var boxes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Boxes", [],
            File("box.ts", """
                export class Box<T> {
                    private item: T;
                    constructor(item: T) { this.item = item; }
                    get(): T { return this.item; }
                    set(item: T): void { this.item = item; }
                    swap(item: T): T { const old = this.item; this.item = item; return old; }
                }
                export function boxed(value: number): Box<number> { return new Box<number>(value); }
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [boxes], [File("app.ts", """
            import { Box, boxed } from "Boxes/box.ts";
            const numbers = new Box<number>(1);
            numbers.set(numbers.get() + 41);
            const words = new Box<string>("old");
            console.log(numbers.get() + " " + words.swap("new") + " " + words.get());
            const made: Box<number> = boxed(7);
            console.log(made.get() * 2);
            function unbox(box: Box<string>): string { return box.get(); }
            console.log(unbox(words));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("42 old new\n14\nnew\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnInterfaceIsAShapeBothProjectsShare()
    {
        var shapes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [],
            File("shape.ts", """
                export interface Shape { readonly name: string; area(): number; }
                export class Square implements Shape {
                    readonly name: string = "square";
                    side: number;
                    constructor(side: number) { this.side = side; }
                    area(): number { return this.side * this.side; }
                }
                export function unit(): Shape { return new Square(1); }
                export function describe(shape: Shape): string { return shape.name + "=" + shape.area(); }
                export function larger(a: Shape, b: Shape): Shape { return a.area() >= b.area() ? a : b; }
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [shapes], [File("app.ts", """
            import { type Shape, describe, unit, larger } from "Shapes/shape.ts";
            class Circle implements Shape {
                readonly name: string = "circle";
                readonly radius: number;
                constructor(radius: number) { this.radius = radius; }
                area(): number { return 3 * this.radius * this.radius; }
            }
            const mine: Shape = new Circle(2);
            console.log(describe(mine));
            const theirs = unit();
            console.log(theirs.name + " " + theirs.area());
            console.log(larger(theirs, mine).name + " " + describe(larger(mine, unit())));
            console.log(describe(new Circle(1)));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("circle=12\nsquare 1\ncircle circle=12\ncircle=3\n", run.StandardOutput);
    }

    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task ThreeProjectsInitializeInReferenceOrder()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [],
            File("vec.ts", """
                export class Vec {
                    readonly x: number;
                    readonly y: number;
                    constructor(x: number, y: number) { this.x = x; this.y = y; }
                    plus(other: Vec): Vec { return new Vec(this.x + other.x, this.y + other.y); }
                }
                export interface Named { readonly name: string; }
                export let created = 0;
                export function vec(x: number, y: number): Vec { created = created + 1; return new Vec(x, y); }
                console.log("core");
                """));
        var geo = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geo", [core],
            File("path.ts", """
                import { type Vec, vec, type Named } from "Core/vec.ts";
                export class Path implements Named {
                    readonly name: string;
                    private points: Vec[] = [];
                    constructor(name: string) { this.name = name; }
                    add(point: Vec): Path { this.points.push(point); return this; }
                    end(): Vec { let at = vec(0, 0); for (const point of this.points) at = at.plus(point); return at; }
                }
                export const origin: Vec = vec(0, 0);
                console.log("geo");
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [geo, core], [File("app.ts", """
            import { Path, origin } from "Geo/path.ts";
            import { vec, created, type Named } from "Core/vec.ts";
            console.log("app " + created);
            const path = new Path("walk").add(vec(1, 2)).add(vec(3, 4));
            const end = path.end();
            const named: Named = path;
            console.log(named.name + " " + end.x + "," + end.y + " " + origin.x + " " + created);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("core\ngeo\napp 1\nwalk 4,6 0 4\n", run.StandardOutput);
    }

    // A library's enums are their members' values in the importer, as in the library; its type
    // aliases and constants are what its declarations say. Each referenced project's
    // initialization precedes the importer's (MODULE_INIT's dependencies).
    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task EnumsAliasesAndConstantsCrossAsTheirDeclarationsSay()
    {
        var palette = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Palette", [],
            File("colour.ts", """
                export enum Colour { Red = 1, Green = 2, Blue = 4 }
                export const enum Mode { Light = "light", Dark = "dark" }
                export type Channel = "r" | "g" | "b";
                export const all = 7;
                export function has(set: number, colour: Colour): boolean { return set % (colour * 2) >= colour; }
                export function pick(channel: Channel): Colour { return channel === "r" ? Colour.Red : channel === "g" ? Colour.Green : Colour.Blue; }
                export function label(mode: Mode): string { return "mode " + mode; }
                """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [palette.Module], File("app.ts", """
            import { Colour, Mode, type Channel, all, has, pick, label } from "Palette/colour.ts";
            const channel: Channel = "g";
            console.log(Colour.Blue + " " + has(all, Colour.Green) + " " + has(Colour.Red, pick(channel)) + " " + label(Mode.Dark));
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.Empty(compilation.Image!.References);
        Assert.Contains(compilation.Image.Origins, origin => origin.Identity.Value == "Palette");
        var run = await Toolchain.RunImageAsync(compilation.Image, nameof(EnumsAliasesAndConstantsCrossAsTheirDeclarationsSay), []);
        Assert.Equal("", run.StandardError);
        Assert.Equal("4 true false mode dark\n", run.StandardOutput);
    }

    // spec: CMP-HIL-011(3). Error declares the two fields. Fault also
    // declares a method. Both views must dispatch to the same instance.
    [Fact]
    public async Task AProgramCatchesALibraryErrorWithItsOriginalFieldsAndDispatch()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("errors.ts", """
            export class Fault extends RangeError {
                code = 42;
                override toString(): string { return super.toString() + "!"; }
            }
            export function fail(): void { throw new Fault("bad"); }
            export function send(error: Error): void { throw error; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Fault, fail, send } from "Lib/errors.ts";
            try { fail(); } catch (e) {
                if (e instanceof Error) {
                    const view: { name: string; message: string } = e;
                    console.log(view.name + "/" + view.message + "/" + view.toString());
                    view.message = "changed";
                }
                if (e instanceof Fault) {
                    const detail: { code: number; message: string; toString(): string } = e;
                    console.log(detail.code + "/" + detail.message + "/" + detail.toString());
                }
            }
            class AppFault extends Fault {
                override toString(): string { return super.toString() + "/app"; }
            }
            const original = new AppFault("again", { cause: 42 });
            console.log(original.cause === 42);
            try { send(original); } catch (e) {
                if (e instanceof AppFault) console.log((e === original) + "/" + e.toString());
            }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("RangeError/bad/RangeError: bad!\n42/changed/RangeError: changed!\ntrue\ntrue/RangeError: again!/app\n", run.StandardOutput);
    }

    [Fact]
    public async Task AProgramIteratesAndMutatesALibraryMapAndSet()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("tables.ts", """
            export const keys: Set<number> = new Set<number>([0 / 0, -0, 3]);
            export function table(): Map<number, string> {
                const m = new Map<number, string>();
                m.set(0 / 0, "nan"); m.set(-0, "zero"); m.set(0 / 0, "updated");
                return m;
            }
            export function contains(k: number): boolean { return keys.has(k); }
            export class Store {
                values: Map<number, string> = table();
            }
            export function lookup<K extends string>(m: Map<K, number>, k: K): number {
                return m.get(k) ?? 0;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { keys, table, contains, Store, lookup } from "Lib/tables.ts";
            const m = table();
            for (const [k, v] of m) console.log(k + "=" + v);
            keys.delete(0); keys.add(5);
            for (const k of keys) console.log(k);
            console.log(contains(5));
            const store = new Store();
            store.values.set(3, "three");
            console.log(store.values.get(3));
            const counts = new Map<string, number>();
            counts.set("key", 9);
            console.log(lookup(counts, "key"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("NaN=updated\n0=zero\nNaN\n3\n5\ntrue\nthree\n9\n", run.StandardOutput);
    }

    // Profile §§3 and 8.7. An alias of an object type supplies the same
    // listing as an interface across projects.
    // spec: CMP-OWNERSHIP-002(3)
    [Fact]
    public async Task AnObjectTypeAliasCanBeAnImplementedListing()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sizes", [],
            File("sizes.ts", "export type Sized = { size: number }; export class Tile implements Sized { size = 12; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [File("app.ts", """
            import { Tile, type Sized } from 'Sizes/sizes.ts';
            const tile: Sized = new Tile();
            console.log(tile.size);
            """)], nameof(AnObjectTypeAliasCanBeAnImplementedListing));
        Assert.Equal("12\n", run.StandardOutput);
    }

    // Another project's class is viewed as a shape its declaration implements, as the library
    // lists it (section 16.4): the same instance, through the library's own dispatch.
    [Fact]
    public async Task AnotherProjectsClassIsViewedAsAShapeItImplements()
    {
        var shapes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [],
            File("shape.ts", """
                export interface Shape { area(): number; }
                export class Square implements Shape {
                    side: number;
                    constructor(side: number) { this.side = side; }
                    area(): number { return this.side * this.side; }
                }
                export class Cube extends Square {
                    override area(): number { return 6 * this.side * this.side; }
                }
                export function total(shapes: Shape[]): number { let sum = 0; for (const shape of shapes) sum = sum + shape.area(); return sum; }
                """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [shapes], [File("app.ts", """
            import { type Shape, Square, Cube, total } from "Shapes/shape.ts";
            class Circle implements Shape { area(): number { return 3; } }
            const square = new Square(3);
            const shape: Shape = square;
            const cube: Shape = new Cube(1);
            console.log(shape.area() + " " + cube.area() + " " + total([square, new Cube(2), new Circle()]) + " " + (shape === square));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("9 6 36 true\n", run.StandardOutput);
    }

    // Profile §8.7, "Unions". The generator programming model's dimension API: `Scalar = number |
    // Dim` held as the library holds it (Object, a number in its box), passed, returned, stored
    // and narrowed by an importer, including through an imported base's protected method and a
    // class the importer derives from `Dim`.
    [Fact]
    public async Task AUnionOfANumberAndAnotherProjectsClassCrossesAsTheLibraryHoldsIt()
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("parts.ts", """
            export class Dim {
                constructor(readonly value: number) {}
                plus(b: Scalar): Dim { return new Dim(this.value + toValue(b)); }
            }
            export type Scalar = number | Dim;
            export function toValue(a: Scalar): number { return typeof a === "number" ? a : a.value; }
            export function sum(...terms: Scalar[]): Dim { let total = 0; for (const term of terms) total += toValue(term); return new Dim(total); }
            export function div(a: Scalar, b: Scalar): Dim { return new Dim(toValue(a) / toValue(b)); }
            export function half(a: Scalar): Scalar { return typeof a === "number" ? a / 2 : new Dim(a.value / 2); }
            export class Part {
                readonly dims: Scalar[] = [];
                last?: Scalar;
                protected mm(name: string, value: Scalar, note?: string): Dim {
                    this.dims.push(value);
                    this.last = value;
                    return new Dim(toValue(value));
                }
                fits(value: Scalar): boolean { return toValue(value) <= 100; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parts], [File("app.ts", """
            import { Dim, type Scalar, toValue, sum, div, half, Part } from "Parts/parts.ts";
            class Wide extends Dim {}
            class Bracket extends Part {
                build(): Dim {
                    const width = this.mm("width", 40);
                    const depth = this.mm("depth", new Dim(25), "inner");
                    const lip = this.mm("lip", new Wide(5));
                    return this.fits(width) && this.fits(lip) ? sum(width, depth, lip, 2) : sum();
                }
            }
            function show(s: Scalar | undefined): string {
                if (s === undefined) return "none";
                if (typeof s === "number") return `n${s}`;
                return s instanceof Wide ? `wide${s.value}` : `dim${s.value}`;
            }
            const part = new Bracket();
            const total = part.build();
            const halves: Scalar[] = [half(8), half(total)];
            const byName = new Map<string, Scalar>([["one", 1], ["total", total]]);
            const kinds = new Set<Scalar>([1, total, 1, total]);
            console.log(total.value, div(total, 4).value, div(6, new Dim(3)).value, total.plus(1).value);
            console.log(`${show(part.last)} ${part.dims.map(d => show(d)).join(" ")} ${halves.map(h => show(h)).join(" ")} ${show(byName.get("total"))}`);
            console.log(toValue(3), sum().value, sum(...halves).value, kinds.size, part.last === part.dims[2]);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("72 18 2 73\nwide5 n40 dim25 wide5 n4 dim36 dim72\n3 0 40 2 true\n", run.StandardOutput);
    }

    // Profile §8.7, "Unions". A union of a library's classes is held as their nearest common base
    // among that library's classes, by every project: the library, and another library that
    // names the same union, publish the same parameter type.
    [Fact]
    public async Task AUnionOfAnotherProjectsClassesIsHeldAsItsCommonBaseEverywhere()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", """
            export class Quantity { constructor(readonly value: number) {} }
            export class Length extends Quantity {}
            export class Angle extends Quantity {}
            export function size(q: Length | Angle): number { return q.value; }
            """));
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [core], File("middle.ts", """
            import { Length, type Angle } from "Core/core.ts";
            export function twice(q: Length | Angle): number { return q instanceof Length ? 2 * q.value : -2 * q.value; }
            export function mixed(q: Length | number): number { return typeof q === "number" ? q : q.value; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core, middle], [File("app.ts", """
            import { Length, Angle, size } from "Core/core.ts";
            import { twice, mixed } from "Middle/middle.ts";
            console.log(size(new Length(1)), twice(new Angle(2)), mixed(3), mixed(new Length(4)));
            """)]);
        Assert.Equal("1 -4 3 4\n", run.StandardOutput);
    }

    // Profile §§11 and 8.7, "Unions". A generic class is a carrier only at its type arguments, so
    // a union of classes that extend it, at the same or other arguments, is held as the nearest
    // closed class above it, or in Object when there is none, in the library and in the importer
    // alike (it was an internal error: "Generic class 'Box' is used without type arguments").
    [Fact]
    public async Task AUnionOfClassesOverAGenericBaseIsHeldAsTheNearestClosedClass()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", """
            export class Root { constructor(readonly id: number) {} }
            export class Box<T> extends Root { constructor(id: number, readonly v: T) { super(id); } }
            export class A extends Box<number> {}
            export class B extends Box<string> {}
            export class Plain<T> { constructor(readonly v: T) {} }
            export class C extends Plain<number> {}
            export class D extends Plain<number> {}
            export function rooted(x: A | B): number { return x.id; }
            export function plain(x: C | D): string { return x instanceof C ? `c${x.v}` : `d${x.v}`; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { A, B, C, D, rooted, plain } from "Core/core.ts";
            function mine(x: A | B): string { return x instanceof A ? `a${x.id}` : `b${x.id}`; }
            function own(x: C | D): string { return x instanceof C ? "c" : "d"; }
            const a: A | B = new A(1, 2);
            const b: A | B = new B(3, "s");
            console.log(`${rooted(a)} ${rooted(b)} ${mine(a)} ${mine(b)} ${plain(new D(4))} ${own(new C(5))}`);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 3 a1 b3 d4 c\n", run.StandardOutput);
    }

    // Profile §8.7, "Unions". A narrowing of another project's class, to a class of its project
    // or of the importer derived from it, is a checked cast: a type guard that lies traps
    // instead of calling another class's slot ('Angle' has 'secret' where 'Length' has
    // 'label'). A union of the library's classes held as their common base reads and calls a
    // member that base declares through it.
    [Fact]
    public async Task ANarrowingOfAnotherProjectsClassIsACheckedCast()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", """
            export class Quantity { constructor(readonly value: number) {} show(): string { return `q${this.value}`; } }
            export class Length extends Quantity { readonly unit: string = "mm"; label(): string { return `${this.value}${this.unit}`; } }
            export class Angle extends Quantity { readonly turns: number = 2; secret(): string { return "secret"; } label(): string { return `${this.turns}turn`; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { Quantity, Length, Angle } from "Core/core.ts";
            class Wide extends Quantity { wide(): number { return this.value * 10; } }
            function unit(q: Quantity): string { return q instanceof Length ? q.unit : q instanceof Wide ? `${q.wide()}` : "-"; }
            function size(q: Length | Angle): string { return `${q.value} ${q.show()}`; }
            function lies(q: Quantity): q is Length { return q.value > 0; }
            console.log(`${unit(new Length(2))} ${unit(new Wide(3))} ${unit(new Angle(4))} ${size(new Angle(5))}`);
            const angle: Quantity = new Angle(6);
            if (lies(angle)) console.log(angle.label());
            """)], expectedTrap: "TypeMismatch");
        Assert.Equal("mm 30 - 5 q5\n", run.StandardOutput);
        Assert.Contains("trap TypeMismatch", run.StandardError, StringComparison.Ordinal);
    }

    // Profile §8.7, "What crosses". An optional call of another project's method holds the
    // method's own result, a number or boolean unboxed, generic or not; the chain adds the
    // absent value outside it.
    [Fact]
    public async Task AnOptionalCallOfAnotherProjectsMethodKeepsItsResult()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", """
            export class Row {
                constructor(readonly name: string, private readonly v: number) {}
                value(): number { return this.v; }
                pick<T>(x: T): T { return x; }
            }
            export function find(rows: Row[], name: string): Row | undefined { return rows.find(row => row.name === name); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { Row, find } from "Core/core.ts";
            const rows = [new Row("hub", 10)];
            const hub = find(rows, "hub");
            const none = find(rows, "none");
            console.log(`${hub?.value()} ${none?.value()} ${(hub?.value() ?? 0) + 1} ${hub?.pick(7)} ${hub?.pick(true)}`);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("10 undefined 11 7 true\n", run.StandardOutput);
    }

    // Profile §8.7, "Imported base classes" and "Interfaces". An
    // imported base's protected constructor, methods, fields and accessor whose types are
    // interfaces or type literals have the types the library declares, held as the library's
    // own shapes. The importer calls them with object literals and its own lookalike interface,
    // and overrides a method that takes an interface and an accessor pair of a type literal; the
    // library's calls reach the overrides. A private `Record` of a union is stored in the form
    // the contract states, and a private method that takes an interface keeps its slot in the
    // contract's form (its declaration is `private input;`).
    [Fact]
    public async Task AnImportedBasesInterfaceTypedMembersHaveTheTypesTheLibraryDeclares()
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("parts.ts", """
            export class Dim { constructor(readonly name: string, readonly v: number) {} value(): number { return this.v; } }
            export interface GeneratorArguments { readonly numbers: Map<string, number>; readonly label?: string; }
            export interface InputOptions { readonly min?: number; readonly max?: number; readonly note?: string; }
            export type Limits = { readonly low: number; readonly high: number };
            export abstract class Numbers {
                private readonly given: GeneratorArguments | undefined;
                private readonly recorded: Record<string, number | Dim | undefined> = {};
                readonly seen: InputOptions[] = [];
                protected last?: InputOptions;
                limitsHeld: Limits = { low: 0, high: 100 };
                protected constructor(document?: string, name?: string, args?: GeneratorArguments) { this.given = args; }
                protected inputLength(name: string, fallback: number, o?: InputOptions): Dim { return this.input(name, fallback, o); }
                private input(name: string, fallback: number, o?: InputOptions): Dim {
                    const v = this.given?.numbers.get(name) ?? fallback;
                    if (o !== undefined) { this.seen.push(o); this.last = o; }
                    const low = o?.min ?? this.limitsHeld.low;
                    const row = new Dim(name, v < low ? low : v);
                    this.recorded[name] = row;
                    return row;
                }
                recordedAt(name: string): number { const r = this.recorded[name]; return r === undefined ? -1 : typeof r === "number" ? r : r.value(); }
                protected describe(o: InputOptions): string { return `${o.min ?? "-"}..${o.max ?? "-"}`; }
                get limits(): Limits { return this.limitsHeld; }
                set limits(l: Limits) { this.limitsHeld = l; }
                args(): GeneratorArguments { return this.given ?? { numbers: new Map<string, number>() }; }
                report(): string { return this.seen.map(o => this.describe(o)).join(" "); }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parts], [File("app.ts", """
            import { type Dim, Numbers, type GeneratorArguments, type InputOptions, type Limits } from "Parts/parts.ts";
            interface Bounds { readonly min?: number; readonly max?: number; readonly note?: string; }
            class GearNumbers extends Numbers {
                readonly module = this.inputLength("module", 1.5, { min: 0.5, note: "mm" });
                readonly bore = this.inputLength("bore", 5, { min: 2, max: 9 });
                readonly teeth = this.inputLength("teeth", 20);
                constructor(args?: GeneratorArguments) { super(undefined, "gear", args); }
                protected override describe(o: InputOptions): string { return `[${super.describe(o)}${o.note === undefined ? "" : " " + o.note}]`; }
                override get limits(): Limits { return super.limits; }
                override set limits(l: Limits) { super.limits = { low: l.low * 2, high: l.high }; }
                lastNote(): string { return this.last?.note ?? "none"; }
                widen(b: Bounds): Dim { return this.inputLength("wide", 0, b); }
            }
            const gear = new GearNumbers({ numbers: new Map([["bore", 1], ["teeth", 24]]), label: "spur" });
            const wide = gear.widen({ min: 3 });
            const limits: Limits = gear.limits;
            gear.limits = { low: limits.low + 1, high: 50 };
            console.log(gear.module.value(), gear.bore.value(), gear.teeth.value(), wide.value(), gear.lastNote());
            console.log(`${gear.report()} ${gear.seen.length} ${gear.args().label} ${gear.limits.low} ${gear.limits.high}`);
            console.log(new GearNumbers().args().numbers.size, new GearNumbers().teeth.value(), gear.recordedAt("bore"), gear.recordedAt("none"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1.5 2 24 3 none\n[0.5..- mm] [2..9] [3..-] 3 spur 2 50\n0 20 2 -1\n", run.StandardOutput);
    }

    // spec: CMP-OWNERSHIP-001(4)
    [Fact]
    public async Task ProjectsAwaitEachOthersTasksThroughFunctionsAndVirtualMethods()
    {
        var core = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Core", [], File("core.ts", """
            export class Box { constructor(public n: number) {} }
            export async function later(n: number): Promise<Box> { return new Box(n + 1); }
            export type Done = void;
            export async function fail(): Promise<Done> { throw new Error("from library"); }
            export interface Job { run(): Promise<number>; }
            export async function start(job: Job): Promise<number> { return await job.run(); }
            export class Base {
                async step(): Promise<number> { return 1; }
            }
            export async function drive(value: Base): Promise<number> { return await value.step(); }
            export class Hidden { private async p(): Promise<void> {} sync(): number { return 5; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [core], [File("app.ts", """
            import { later, start, drive, Base, Hidden, fail } from "Core/core.ts";
            class Gear extends Base { override async step(): Promise<number> { return 2; } }
            class Quiet extends Hidden {}
            const task = later(2);
            const box = await task;
            box.n = 7;
            console.log((await task).n);
            console.log(await start({ run: async () => 3 }));
            console.log(await drive(new Gear()));
            console.log(new Quiet().sync());
            try { await fail(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("7\n3\n2\n5\nfrom library\n", run.StandardOutput);
    }

    // A library's class derived from an instantiation of its generic class, where that
    // instantiation is expected: the base's arguments follow from the derived class's own.
    [Fact]
    public async Task ALibrarysDerivedInstanceIsAnInstanceOfItsGenericBase()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Bases", [], ("lib.ts", """
            export class Base<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
            export class Der<T> extends Base<T> {}
            export class Pair<A, B> extends Der<B[]> { constructor(readonly a: A, b: B[]) { super(b); } }
            export class Opt extends Base<number | undefined> {}
            export function read(b: Base<number>): number { return b.get(); }
            export function first(b: Base<number[]> | null): number { return b === null ? 0 : b.get()[0]; }
            export function present(b: Base<number | undefined>): boolean { return b.get() !== undefined; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { type Base, Der, Pair, Opt, read, first, present } from "Bases/lib.ts";
            function up<U>(d: Der<U>): Base<U> { return d; }
            const list: Base<number>[] = [new Der<number>(3)];
            console.log(read(new Der<number>(2)), list[0].v, up(new Der<string>("s")).get());
            console.log(first(new Pair<string, number>("p", [4])), first(null), present(new Opt(undefined)));
            const b: Base<string | number> = new Der<number>(1);
            console.log(b.v, b.get());
            """)]);
        Assert.Equal("2 3 s\n4 0 false\n1 1\n", run.StandardOutput);
    }

    // Profile §2.1 and §8.7. A library's function used as a value is the one closure the library
    // holds, whichever project or file names it.
    [Fact]
    public async Task AnImportedFunctionIsOneValueInEveryProject()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("lib.ts", """
            export interface P { a: number }
            export function twice(x: number): number { return x * 2; }
            export default function half(x: number): number { return x / 2; }
            export function make(a: number): P { return { a }; }
            export function read(p: P): number { return p.a; }
            export function count(x: number, ...rest: number[]): number { return x + rest.length; }
            export async function later(x: number): Promise<number> { await Promise.resolve(); return x + 1; }
            export function isTwice(f: (x: number) => number): boolean { return f === twice; }
            const handlers = new Set<(x: number) => number>([twice]);
            export function off(f: (x: number) => number): boolean { return handlers.delete(f); }
            export function apply(f: (x: number) => number, x: number): number { return f(x); }
            """));
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [lib], File("middle.ts", """
            import { twice } from "Lib/lib.ts";
            export { twice } from "Lib/lib.ts";
            export const held: (x: number) => number = twice;
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib, middle], [File("app.ts", """
            import half, { twice, make, read, count, later, isTwice, off, apply } from "Lib/lib.ts";
            import * as L from "Lib/lib.ts";
            import { twice as again, held } from "Middle/middle.ts";
            const f = twice;
            console.log(f(2), apply(twice, 4), [1, 2].map(twice).join(), apply(half, 3));
            console.log(f === twice, L.twice === f, again === f, held === f, isTwice(f), isTwice(half));
            console.log([1, 2].map(make).map(read).join(), off(L.twice), off(twice));
            const o = { twice, g: (count) };
            console.log(o.twice(5), o.g(1, 7, 8), await [later][0]!(1));
            """)]);
        Assert.Equal("4 8 2,4 1.5\ntrue true true true true false\n1,2 true false\n10 3 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // Another project's functions, statics and classes held at a type derived from them: the value read is
    // the one written, never the declaration's.
    [Fact]
    public async Task LibraryMembersThroughAValueOfADerivedTypeAreTheValues()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Geo", [], File("lib.ts", """
            export interface Source { readonly name: string; build(): number; }
            export class Point {
                static readonly Unit: number = 1.5;
                constructor(readonly x: number) {}
                static origin(): Point { return new Point(0); }
            }
            export function make(x: number): Point { return new Point(x); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Point, make, type Source } from "Geo/lib.ts";
            const o: Pick<typeof Point, "origin" | "Unit"> = { origin: (): Point => { console.log("user"); return new Point(5); }, Unit: 7 };
            console.log(Point.origin().x, o.origin().x, Point.Unit, o.Unit);
            interface Maker extends Readonly<Pick<typeof Point, "origin">> { }
            function through(maker: Maker): number { return maker.origin().x; }
            console.log(make(1).x, through(o));
            class First implements Source { readonly name = "first"; build(): number { return 17; } }
            class Second implements Source { readonly name = "second"; build(): number { return 29; } }
            const rows: readonly [string, readonly string[], Source][] = [["a", ["x"], new First()], ["b", ["y"], new Second()]];
            for (const [id, names, source] of rows) console.log(id, names[0], source.name, source.build());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("user\n0 5 1.5 7\nuser\n1 5\na x first 17\nb y second 29\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // Profile section 6. An imported class's instances are found by identity, as `===` compares them.
    [Fact]
    public async Task ArraysOfImportedInstancesAreSearchedByIdentity()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts",
            "export class A { constructor(public name: string) {} } export class Box<T> { constructor(public value: T) {} }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { A, Box } from "Lib/lib";
            class B extends A {}
            const a = new A("a"), b = new A("a"), c = new B("c"), x = new Box(1);
            const plain: A[] = [a, c, a];
            console.log(plain.includes(a), plain.includes(b), plain.indexOf(c), plain.lastIndexOf(a), plain.indexOf(a, 1));
            const optional: (A | undefined)[] = [a, undefined];
            console.log(optional.includes(undefined), optional.includes(a), optional.includes(b), optional.indexOf(undefined));
            const nullable: readonly (A | null)[] = [null, a];
            console.log(nullable.includes(null), nullable.indexOf(a), nullable.lastIndexOf(b));
            console.log([x].includes(x), [x].indexOf(new Box(1)));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true false 1 2 2\ntrue true false 1\ntrue 1 -1\ntrue -1\n", run.StandardOutput);
    }
}
