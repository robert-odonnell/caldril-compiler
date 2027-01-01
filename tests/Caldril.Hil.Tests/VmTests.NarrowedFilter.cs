namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // The result has a narrower member than the items it came from, and still holds the same objects.
    // spec: VM-LOAD-016(1)
    [Theory]
    [InlineData("const k = xs.filter(x => has(x));", "k.map(x => x.a).join()", "2")]
    [InlineData("const k = xs.filter(hasB);", "k.map(x => x.a + x.b).join()", "2t")]
    [InlineData("const k = xs.filter(hasB); for (const x of k) x.a = 9;", "xs.map(x => x.a).join()", "1,9,3")]
    [InlineData("const k = xs.filter(hasB);", "k[0] === xs[1]", "true")]
    [InlineData("const k: T[] = xs.filter(hasB); k.push({ a: 4 });", "JSON.stringify(k)", "[{\"a\":2,\"b\":\"t\"},{\"a\":4}]")]
    [InlineData("const ys: (T | null)[] = [null, ...xs]; const k = ys.filter((x): x is T & { b: string } => x !== null && x.b !== undefined);", "k.map(x => x.b).join()", "t")]
    [InlineData("const ro: readonly T[] = xs; const k = ro.filter(hasB);", "k.map(x => x.b).join()", "t")]
    [InlineData("const cs = [new C(1), new C(2, \"t\")]; const k = cs.filter((c): c is C & { b: string } => c.b !== undefined); for (const c of k) c.a = 5;", "k.map(c => c.b + c.up()).join() + cs[1].a", "t65")]
    [InlineData("const us: U[] = [{ k: \"a\" }, { k: \"b\", w: \"q\" }, { k: \"a\", v: 3 }]; const k = us.filter((x): x is { k: \"a\"; v: number } => x.k === \"a\" && x.v !== undefined);", "k.map(x => x.v + 1).join()", "4")]
    public async Task AFilterCanNarrowAMemberOfTheItemsItKeeps(string made, string read, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                type T = { a: number; b?: string };
                type U = { k: "a"; v?: number } | { k: "b"; w: string };
                class C { constructor(public a: number, public b?: string) {} up(): number { return this.a + 1; } }
                const xs: T[] = [{ a: 1 }, { a: 2, b: "t" }, { a: 3, b: undefined }];
                function has<X extends { b?: string }>(x: X): x is X & { b: string } { return x.b !== undefined; }
                function hasB(x: T): x is T & { b: string } { return x.b !== undefined; }
                {{made}}
                console.log({{read}});
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }
}
