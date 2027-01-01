namespace Caldril.TypeScript.Frontend.Tests;

// Overloads of a library's static method, called from another project (profile section 8.7).
public sealed class StaticOverloadProjectTests
{
    private const string Library = """
        export class Point {
            constructor(readonly x: number, readonly y: number) {}
            static of(x: number, y: number): Point;
            static of(text: string): Point;
            static of(first: number | string, y?: number): Point {
                if (typeof first === "string") { const parts = first.split(","); return new Point(Number(parts[0]), Number(parts[1])); }
                return new Point(first, y!);
            }
            static size(value: string): number;
            static size(value: number, scale?: number): string;
            static size(value: string | number, scale = 2): number | string {
                return typeof value === "string" ? value.length : `n${value * scale}`;
            }
            static note(text: string): void;
            static note(count: number): void;
            static note(value: string | number): void { console.log("note", value); }
        }
        export class Pair<T> {
            constructor(readonly first: T) {}
            static make(value: number): Pair<number>;
            static make(value: number, twice: boolean): Pair<number>;
            static make(value: number, twice?: boolean): Pair<number> { return new Pair(twice === true ? value * 2 : value); }
        }
        export function own(): string { return `${Point.of("5,6").y} ${Point.size("ab")} ${Point.size(1)}`; }
        """;

    // spec: CMP-HIL-004(4), TS-MODULE-014(30)
    [Fact]
    public async Task NamespaceUsesPublishedStaticOverloads()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("lib.ts", """
            export class C {
                static f(x: string): number;
                static f(x: number): string;
                static f(x: string | number): string | number { return typeof x === "string" ? x.length : String(x); }
            }
            export function own() { return C.f("abc") + 1; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import * as m from "Parts/lib.ts";
            console.log(m.C.f("a"), m.own());
            """)]);
        Assert.Equal("1 4\n", run.StandardOutput);
    }

    [Fact]
    public async Task AProgramCallsEachOverload()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("point.ts", Library));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { own, Pair, Point } from "Shapes/point.ts";
            import * as shapes from "Shapes/point.ts";
            class Near extends Point {}
            const a = Point.of(1, 2), b = Point.of("3,4");
            console.log(a.x, a.y, b.x + b.y, own());
            const length: number = Point.size("abc"), text: string = Point.size(4), scaled: string = Point.size(4, 3);
            console.log(length + 1, text, scaled, Pair.make(3).first, Pair.make(3, true).first);
            Point.note("a");
            Point.note(2);
            console.log(shapes.Point.of("7,8").x, Near.of(9, 1).x);
            """)]);
        Assert.Equal("1 2 7 6 2 n2\n4 n8 n12 3 6\nnote a\nnote 2\n7 9\n", run.StandardOutput);
    }

    // spec: TS-FUNCTION-007(29)
    [Fact]
    public async Task AnInterfaceWithGenericOverloadsHoldsTheLibrarysObject()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sources", [], ("source.ts", """
            export interface Source { get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F; }
            class Environment {
                get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F;
                get<F>(key: string, fallback?: F): string | F | undefined { return key === "home" ? "/root" : fallback; }
            }
            export function environment(): Source { return new Environment(); }
            export function port(source: Source): string | number { return source.get("port", 80); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { environment, port, type Source } from "Sources/source.ts";
            class Own {
                get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F;
                get<F>(key: string, fallback?: F): string | F | undefined { return key === "own" ? "mine" : fallback; }
            }
            const s = environment(), own: Source = new Own(), n = s.get("n", 1);
            console.log(s.get("home"), s.get("x"), typeof n === "number" ? n + 1 : n, port(s), port(own), own.get("own"));
            """)]);
        Assert.Equal("/root undefined 2 80 80 mine\n", run.StandardOutput);
    }
}
