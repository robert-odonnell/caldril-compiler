namespace Caldril.Hil.Tests;

// Values whose type says less than the object does: `{}`, the groups of a literal selector, `constructor` and a claimed tuple.
public sealed partial class VmTests
{
    // spec: CMP-HIL-009(4,6)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AnEmptyObjectInAVariableIsADictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function count(r: Record<string, number>): number { return Object.keys(r).length; }
            function read(r: Record<string, number>): number { return r["a"] ?? 7; }
            function run(o: { depth?: number }): number { return o.depth ?? 3; }
            const c = {}; let e = {};
            console.log(count(c), read(c), run(c), run({}), count(e), Object.keys(e).length);
            e = { a: 5 };
            console.log(count(e), read(e), JSON.stringify(e), JSON.stringify(c));
            """));
        await CheckLinkedOutput(app, "0 7 3 3 0 0\n1 5 {\"a\":5} {}\n");
    }

    // spec: CMP-HIL-009(6,7)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task GroupsOfALiteralSelectorAreReadByName(int level)
    {
        var app = ImageOf(AtLevel(level, """
            type Item = { type: "fruit" | "veg" | "nut"; n: string };
            const items: Item[] = [{ type: "fruit", n: "a" }, { type: "veg", n: "b" }, { type: "fruit", n: "c" }];
            const { fruit = [], veg, nut } = Object.groupBy(items, i => i.type);
            console.log(fruit.map(i => i.n).join(), veg?.[0]?.n, nut === undefined, fruit[0] === items[0]);
            const g = Object.groupBy([1, 2, 3], n => n % 2 === 0 ? "even" : "odd");
            g.odd?.push(5);
            console.log(JSON.stringify(g), "even" in g);
            """));
        await CheckLinkedOutput(app, "a,c b true true\n{\"odd\":[1,3,5],\"even\":[2]} true\n");
    }

    // spec: CMP-HIL-014(3)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AnInstanceKnowsTheClassThatMadeIt(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Shape { area(): number { return 0; } describe(): string { return `${this.constructor.name} ${this.area()}`; } }
            class Square extends Shape { constructor(readonly s: number) { super(); } override area(): number { return this.s * this.s; } }
            class Failure extends Error { kind(): string { return this.constructor.name; } }
            class Box<T> { constructor(readonly v: T) {} }
            const all: Shape[] = [new Shape(), new Square(3)];
            for (const s of all) console.log(s.describe(), s.constructor === Square, s.constructor === Shape);
            console.log(new Failure("x").kind(), new Box("s").constructor === Box, all.map(s => s.constructor.name).join());
            """));
        await CheckLinkedOutput(app, "Shape 0 false true\nSquare 9 true false\nFailure true Shape,Square\n");
    }

    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData("[\"a\",1]", "a 2\n", null)]
    [InlineData("[1,\"a\"]", "", "PredicateHolds")]
    [InlineData("[\"a\"]", "", "PredicateHolds")]
    [InlineData("[\"a\",1,2]", "", "PredicateHolds")]
    public async Task AClaimedTupleIsCheckedAtEachPosition(string text, string output, string? trap)
    {
        var app = ImageOf(AtLevel(2, $$"""
            function isPair(x: unknown): x is [string, number] { return Array.isArray(x); }
            const u: unknown = JSON.parse({{System.Text.Json.JsonSerializer.Serialize(text)}});
            if (isPair(u)) console.log(u[0], u[1] + 1);
            """));
        if (trap == null) await CheckLinkedOutput(app, output); else await CheckLinkedOutput(app, output, trap);
    }
}
