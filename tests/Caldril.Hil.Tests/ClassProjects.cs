using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.Modules;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-TOKEN-004(2,3)
    [Fact]
    public void ProviderAliasNamesTheDeclaredClassInAnExecutable()
    {
        var app = ImageOf(Project(new("App", [new("main.ts", """
            export interface Part { size: number; }
            export const Parts: Provision<Part> = Symbol("parts");
            export class Plate implements Part { size: number = 4; }
            const A = Plate;
            const B: typeof Plate = A;
            provide(Parts, B);
            """)], "main.ts", [])));
        var row = Assert.Single(app.Image.Provisions);
        var witness = app.Image.InterfaceConformances[(int)row.WitnessRow];
        Assert.Equal("Plate", app.Image.Contract.Types[(int)witness.Export].Type.Name);
    }

    // spec: TS-LINK-001(5)
    [Fact]
    public async Task ClassContractCarriesThePublicMembers()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export class Count {
                static step = 2;
                static twice(n: number) { return 2 * n; }
                constructor(public n: number) {}
                bump(d: number) { return this.n += d; }
            }
            """)], null, [])));
        var type = HilLink.Create(Runtime, [lib]).Libraries[^1].Code.Modules.Single().Classes.Single(c => c.Called == "Count");
        Assert.Contains(type.Functions, m => m.Member == "bump" && !m.IsStatic);
        Assert.Contains(type.Fields, f => f.Name == "n" && !f.IsReadonly);
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { Count } from "Tools/lib";
            const counter = new Count(2);
            console.log(counter.bump(Count.step), counter.n, Count.twice(5));
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "4 4 10\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task SignaturesKeepTheSelectedOverloadAndTypeArguments()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export enum Size { Small = 3, Large = 4, Text = "size" }
            export function sizes(): typeof Size { return Size; }
            export interface Point { readonly x: number; readonly y: number; }
            export type Line = (p: Point) => number;
            export function read(p: Point): number { return p.x + p.y; }
            export function use(f: (x: number) => number): number { return f(8); }
            export function echo(x: number): number;
            export function echo(x: string): string;
            export function echo(x: number | string): number | string { return x; }
            export function id<T>(x: T): T { return x; }
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { Size, sizes, Point, read, use, echo, id } from "Tools/lib";
            const p: Point = { x: 2, y: 3 };
            console.log(Size.Small, sizes() === Size);
            console.log(read(p), use(n => n + 1), echo("yes"), echo(7), id(9), id("a"));
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        ImageOf(TypeScriptCompiler.CompileProject(app));
        await CheckLinkedOutput(ImageOf(Project(app)), "3 true\n5 9 yes 7 9 a\n");
    }

    // spec: TS-LINK-001(5), VM-VER-017(3)
    [Fact]
    public async Task ImportedBaseKeepsTheOverrideSlot()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export class Count {
                static step: number = 2;
                static twice(x: number): number { return x * 2; }
                constructor(public n: number) {}
                bump(x: number): number { return this.n += x; }
            }
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { Count } from "Tools/lib";
            class Triple extends Count {
                mark = 2;
                constructor(n: number) { super(n * 3); }
                override bump(x: number): number { return super.bump(x) + this.mark; }
            }
            const t = new Triple(4);
            function through(base: Count) { return base.bump(2); }
            console.log(through(t), t.n, t.bump(1));
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "16 14 17\n");
    }

    // spec: TS-LINK-001(5), VM-VER-017(3)
    [Fact]
    public async Task AConstructorParameterKeepsItsLibraryType()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export class Slot {
                constructor(public when: Date) {}
                value() { return this.when.getTime(); }
            }
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { Slot } from "Tools/lib";
            console.log(new Slot(new Date(4)).value());
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "4\n");
    }

    // spec: TS-LINK-001(5), VM-VER-017(3)
    [Fact]
    public async Task PublishedDerivedClassHasItsBasePrefix()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export class Base {
                constructor(public n: number) {}
                text(): number { return this.n; }
            }
            export class Derived extends Base {
                extra = 5;
                override text(): number { return super.text() + this.extra; }
            }
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import {Derived, Base} from "Tools/lib";
            const d = new Derived(7);
            function f(n: Base) { return n.text(); }
            console.log(f(d), d.n, d.extra, d.text());
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "12 7 5 12\n");
    }

    // spec: CMP-HIL-011(3), INTRINSIC-014
    [Fact]
    public async Task LibraryObjectsAndRestOverloadsKeepTheirStorage()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export const when = new Date(100);
            export const test = /^a/;
            export function add(x: string, ...ys: string[]): string;
            export function add(x: number, ...ys: number[]): number;
            export function add(x: number | string, ...ys: (number | string)[]): number | string {
                return typeof x === "string" ? x + ys.join("") : x + ys.length;
            }
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { when, test, add } from "Tools/lib";
            console.log(when.getTime(), test.test("a"), add(5, 1, 2), add("a", "b"));
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckLinkedOutput(ImageOf(TypeScriptCompiler.CompileProject(app)), "100 true 7 ab\n");
        await CheckLinkedOutput(ImageOf(Project(app)), "100 true 7 ab\n");
    }

    // spec: TS-LINK-007(3), CMP-IR-036(1)
    [Fact]
    public async Task ClassParametersSurviveFieldAndMethodAccess()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export class Box<T> {
                constructor(public value: T) {}
                get(): T { return this.value; }
                set(x: T): void { this.value = x; }
            }
            export function f(x = 7) { return x; }
            export function append(x: number, ...tail: number[]) { return x + tail.length; }
            export async function later(x: number) { return x + 3; }
            export const counts: Map<string, number> = new Map([["a", 1]]);
            """)], null, [])));
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { Box, f, append, later, counts } from "Tools/lib";
            const a = new Box<number>(f());
            const b = new Box<string>("two");
            a.set(append(3, 4, 5));
            b.value = "next";
            console.log(a.value, b.get(), await later(a.get()), counts.get("a"));
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "5 next 8 1\n");
    }

    // spec: TS-INIT-006(3), TS-TOKEN-006(9)
    [Fact]
    public async Task AnEffectfulFileHasItsOwnRunFunction()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            export const key = Symbol("key");
            export const bytes = new Uint8Array([3, 7]);
            export const add: (a: number) => number = a => a + 1;
            """), new("extra.ts", """
            import "./lib";
            console.log("unreached");
            export const name = "extra";
            """)], null, [])));
        var unit = HilLink.Create(Runtime, [lib]).Libraries[^1];
        Assert.Equal(2, unit.Code.Modules.Select(m => m.Start).Distinct().Count());
        Assert.Contains(("Tools/lib.ts", "key"), unit.Definitions.Keys);
        var app = new TypeScriptProject("App", [new("main.ts", """
            import { key, bytes, add } from "Tools/lib";
            console.log(add(bytes.length), key === key);
            """)], "main.ts", [lib]) { RuntimeLibrary = Runtime };
        await CheckClients(lib, app, "3 true\n");
    }

    // spec: TS-LINK-001(5), VM-LOAD-016(1)
    private static async Task CheckClients(TypeScriptLibrary library, TypeScriptProject app, string expected)
    {
        var client = app with { References = [library], RuntimeLibrary = Runtime };
        await CheckLinkedOutput(ImageOf(TypeScriptCompiler.CompileProject(client)), expected);
        await CheckLinkedOutput(ImageOf(Project(client)), expected);
    }
}
