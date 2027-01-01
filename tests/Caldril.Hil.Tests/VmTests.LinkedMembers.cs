using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-009(2), TS-FUNCTION-009(13)
    [Fact]
    public async Task LinkedMembersUseSelectedOverloadAndLibraryDefaults()
    {
        await CheckLayouts("""
            export class Box {
                constructor(public n: number = 4) {}
                add(x: number, y?: number): number { return this.n + x + (y ?? 0); }
                static pick(x: string): string;
                static pick(x: number, y: number): number;
                static pick(x: string | number, y?: number): string | number {
                    return typeof x === 'string' ? x : x + (y ?? 0);
                }
                static echo<T>(x: T): T { return x; }
                static show(s: string | null = 'd'): string { return s === null ? 'null' : s; }
            }
            """, """
            import { Box } from 'Parts/lib';
            const b = new Box();
            console.log(b.add(2), new Box(undefined).add(3, 4), Box.pick("a"), Box.pick(3, 5), Box.echo(42), Box.echo("ok"));
            console.log(Box.show(), Box.show(undefined), Box.show(null), Box.show("v"));
            """, "6 11 a 8 42 ok\nd d null v\n");
    }

    // spec: CMP-HIL-005(6), CMP-HIL-008(4)
    [Fact]
    public async Task LinkedMembersKeepRecordPresenceAndWritableArrayIdentity()
    {
        await CheckLayouts("""
            export interface Row { x: number; note?: string | undefined; }
            export class Rows {
                static pass(row: Row): Row { return row; }
                static edit(rows: Row[]): Row[] {
                    if (rows.length > 0) rows[0].x += 1;
                    rows.push({x: 7});
                    return rows;
                }
                static read(rows: Row[]): number {
                    if (rows.length > 1) return rows[1].x;
                    throw new Error("missing row");
                }
            }
            """, """
            import { Rows, Row } from 'Parts/lib';
            const a: Row[] = [{x: 2}];
            const b = Rows.edit(a);
            if (a.length > 1) a[1] = {x: 8};
            const r = Rows.pass({x: 1});
            const s = Rows.pass({x: 1, note: undefined});
            console.log(a === b, b.at(0)?.x, Rows.read(a), "note" in r, "note" in s, s.note === undefined);
            """, "true 3 8 false true true\n");
    }

    // spec: TS-FUNCTION-009(13), CMP-HIL-014(6)
    [Fact]
    public async Task LinkedMembersImplicitConstructorForwardsOmission()
    {
        await CheckLayouts("""
            import { Count } from 'Base/lib';
            export class Child extends Count {}
            export function run(): number { const c = new Child(); return c.bump(); }
            """, """
            import { run, Child } from 'Parts/lib';
            console.log(run(), new Child(2).bump(4));
            """, "5 6\n", dependency: """
            export class Count {
                constructor(public n: number = 4) {}
                bump(x: number = 1): number { return this.n + x; }
            }
            """);
    }

    // spec: TS-LINK-007(3), CMP-HIL-008(4)
    [Fact]
    public async Task LinkedMembersUseCallbackBinderAndContextualDictionary()
    {
        await CheckLayouts("""
            import { Factory, sum } from 'Base/lib';
            export function run(): number { return Factory.get(() => 5) + sum({ a: 3 }); }
            """, """
            import { run } from 'Parts/lib';
            console.log(run());
            """, "8\n", dependency: """
            export class Factory {
                static get<T>(fn: () => T): T { return fn(); }
            }
            export function sum(values: Record<string, number | string>): number {
                const v = values["a"];
                return typeof v === "number" ? v : 0;
            }
            """);
    }

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-003(1)
    [Fact]
    public void LinkedMembersBindRootAndEntriesFactories()
    {
        var compiled = Project(new("Parts", [new("lib.ts", """
            /** @library sample */
            export interface Root { readonly n: number; }
            /** @library sample */
            export interface Args { readonly [key: string]: number | undefined; }
            /** @library sample */
            export declare const Args: { fromEntries(entries: readonly (readonly [string, number])[]): Args; };
            export function root(): Root { return create<Root>(); }
            export function make(): Args { return {z: 2, missing: undefined, a: 3}; }
            """)], null, []));
        var parts = LibraryOf(compiled);
        var app = ImageOf(Project(new("App", [new("main.ts", "import { root, make } from 'Parts/lib'; root(); make();")], "main.ts", [parts])));
        var imports = app.Image.Imports.OfType<ModuleImport.Native>().ToList();
        Assert.Contains(imports, i => i is { Interface: "Root", IsCreate: true, Symbol: "" });
        Assert.Contains(imports, i => i is { Interface: "Args", IsStatic: true, Symbol: "Args.fromEntries" });
    }

    // spec: TS-LINK-001(5), CMP-HIL-005(8)
    [Fact]
    public async Task LinkedMembersCheckArgumentsBeforeCalling()
    {
        var library = Project(new("Parts", [new("lib.ts", """
            export class Check {
                static number(x: number): number { return x + 1; }
            }
            """)], null, []));
        var parts = LibraryOf(library);
        var client = TypeScriptCompiler.CompileHil(new TypeScriptProject("App", [new("main.ts", """
            import { Check } from 'Parts/lib';
            const bad: unknown = "wrong";
            console.log(Check.number(bad as number));
            """)], "main.ts", [parts]) { RuntimeLibrary = Runtime },
            2, HilTests.Library.Value, TestContext.Current.CancellationToken);
        var app = ImageOf(client);
        await CheckLinkedOutput(app, "", expectedTrap:
            "trap TypeMismatch: main.ts:3:26: expected a value of type number");
    }
}
