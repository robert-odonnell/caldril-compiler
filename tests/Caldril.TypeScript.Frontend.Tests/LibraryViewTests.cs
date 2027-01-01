namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LibraryViewTests
{
    // spec: CMP-HIL-014(9). Abstract methods, getters and generic
    // overrides resolve across two independently published objects.
    [Fact]
    public async Task AClassStructureIsReadThroughItsBasesModules()
    {
        var shapes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("shapes.ts", """
            export interface Named { readonly name: string; }
            export abstract class Shape implements Named {
              constructor(readonly name: string) {}
              abstract area(): number;
              get label(): string { return this.name; }
              describe(): string { return this.label + " " + this.area(); }
            }
            export class Box<T> {
              constructor(protected item: T) {}
              get(): T { return this.item; }
              kind(): string { return "box"; }
            }
            export class Crate<T> extends Box<T> { override kind(): string { return "crate"; } }
            export class Tin extends Box<number> { override kind(): string { return "tin"; } }
            """));
        var solids = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Solids", [shapes], ("solids.ts", """
            import { Shape } from "Shapes/shapes.ts";
            export class Square extends Shape {
              constructor(private readonly side: number) { super("square"); }
              override area(): number { return this.side * this.side; }
            }
            export class Tile extends Square { override describe(): string { return "tile " + super.describe(); } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [solids, shapes], [("app.ts", """
            import { Shape, Box, Crate, Tin, type Named } from "Shapes/shapes.ts";
            import { Tile } from "Solids/solids.ts";
            const tile: Shape = new Tile(3);
            const named: Named = tile;
            function use(x: Box<number>): string { return x.kind() + x.get(); }
            console.log(named.name, tile.describe(), use(new Tin(1)), use(new Crate(2)));
            """)]);
        Assert.Equal("square tile square 9 tin1 crate2\n", run.StandardOutput);
        var missing = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts",
            [solids.Module], ("app.ts", "export {};"));
        Assert.Contains("Missing reference 'Shapes'", TypeScriptProjects.Describe(missing), StringComparison.Ordinal);
    }
}
