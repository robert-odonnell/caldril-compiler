namespace Caldril.TypeScript.Frontend.Tests;

// An array of objects that generic code makes keeps the element storage of its definition. Where the call's type arguments
// are known, it is the same array under another name, and each member read from it converts.
public sealed class GenericObjectArrayTests
{
    private const string Generic = """
        function get<T>(v: T) { return [{ v }]; }
        async function later<T>(v: T) { return [{ v }]; }
        class Items<T> {
            xs: T[] = [];
            add(x: T) { this.xs.push(x); return this; }
            all() { return this.xs.map((x, i) => ({ x, i })); }
            async later() { return this.xs.map((x, i) => ({ x, i })); }
        }
        function present<T>(xs: T[]): NonNullable<T>[] { const made: NonNullable<T>[] = []; for (const x of xs) if (x != null) made.push(x); return made; }
        class Present<T> {
            xs: NonNullable<T>[] = [];
            add(x: NonNullable<T>) { this.xs.push(x); return this; }
            all(): NonNullable<T>[] { return this.xs; }
            async later(): Promise<NonNullable<T>[]> { return this.xs; }
        }

        """;

    [Theory]
    [InlineData("an element's member", """
        console.log(get(4)[0].v + 1, get("s")[0].v.length, (await later(4))[0].v + 1, (await later("s"))[0].v.length);
        """, "5 1 5 1")]
    [InlineData("a generic class's map", """
        const items = new Items<number>().add(4).add(6);
        console.log(items.all().map((o) => o.x * o.i).join(), (await items.later())[1].x + 1, new Items<string>().add("a").all()[0].x.length);
        """, "0,6 7 1")]
    [InlineData("writes through either side", """
        class Keeps<T> { kept: { v: T }[] = []; make(v: T) { const made = [{ v }]; this.kept = made; return made; } last(): T { return this.kept[this.kept.length - 1].v; } }
        const keeps = new Keeps<number>();
        const made = keeps.make(1);
        made.push({ v: 5 });
        const pushed = keeps.last();
        made[1].v = 8;
        const written = keeps.last();
        made[1] = { v: 2 };
        console.log(pushed, written, keeps.last(), keeps.kept.length, keeps.kept === made);
        """, "5 8 2 2 true")]
    [InlineData("in patterns", """
        for (const { v } of get(3)) console.log(v + 1);
        const [{ v }] = get(5);
        const [{ x, i }] = await new Items<number>().add(6).later();
        console.log(v + 1, x + i);
        """, "4\n6 6")]
    [InlineData("in places written without the type parameter", """
        const row: { v: number }[] = get(4);
        row.push({ v: 1 });
        const either: { v: number | string }[] = get<number | string>(4);
        either.push({ v: "a" });
        const byName = new Map<string, { v: number }[]>();
        byName.set("a", row);
        function sum(xs: { v: number }[]): number { return xs.reduce((total, each) => total + each.v, 0); }
        console.log(sum(row), sum([...get(1), { v: 5 }]), byName.get("a")![1].v, either.map((each) => typeof each.v).join());
        """, "5 6 1 number,string")]
    [InlineData("a promise of one", """
        const [a, b] = await Promise.all([later(1), later("b")]);
        const kept: Promise<{ v: number }[]> = later(8);
        console.log(a[0].v + 1, b[0].v, await later(2).then((r) => r[0].v + 1), (await kept)[0].v + 1);
        """, "2 b 3 9")]
    [InlineData("entries of a map", """
        function pairs<K, V>(m: Map<K, V>) { return [...m].map(([k, v]) => ({ k, v })); }
        const all = pairs(new Map([["a", 1], ["b", 2]]));
        all.sort((l, r) => r.v - l.v);
        for (const { k, v } of all) console.log(k, v + 1);
        """, "b 3\na 2")]
    [InlineData("parameters with different constraints", """
        function one<T extends number>(n: T) { return { n }; }
        function two<T extends string>(n: T) { return { n }; }
        function any<T>(n: T) { return { n }; }
        console.log(one<number>(4).n + 1, two("a").n, any(true).n);
        """, "5 a true")]
    [InlineData("elements that are never absent", """
        const names = present(["a", undefined, "b"]);
        names.push("c");
        const mixed = present<string | number | undefined>([1, undefined, "q"]);
        mixed.push("z");
        console.log(names.map((name) => name.toUpperCase()).join(), mixed.join(), mixed.map((each) => typeof each).join());
        console.log(present([1, undefined, 2]).map((n) => n + 1).join(), present([{ n: 1 }, null]).map((o) => o.n).join());
        """, "A,B,C 1,q,z number,string,string\n2,3 1")]
    [InlineData("elements that are never absent, in a class", """
        const held = new Present<string | number | undefined>().add(1);
        held.all().push("q");
        (await held.later()).push(3);
        const same = held.xs;
        same.push("r");
        console.log(held.all().join(), same === held.xs);
        held.xs = ["k", 2];
        console.log(held.all().join());
        """, "1,q,3,r true\nk,2")]
    public async Task Runs(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Generic + source + "\nexport {};\n");
        Assert.True(run.ExitCode == 0, $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("a function's", """
        import { get } from "Made/made.ts";
        const made = get(4);
        made.push({ v: 6 });
        const same: { v: number }[] = made;
        for (const { v } of same) console.log(v + 1);
        console.log(get("s")[0].v.length);
        """, "5\n7\n1")]
    [InlineData("a promise's", """
        import { later } from "Made/made.ts";
        const made = await later(4);
        console.log(made[0].v + 1, await later("s").then((r) => r[0].v));
        """, "5 s")]
    [InlineData("a class's", """
        import { Items } from "Made/made.ts";
        const items = new Items<number>().add(4).add(6);
        console.log(items.all().map((o) => o.x * o.i).join(), items.all()[1].x + 1);
        """, "0,6 7")]
    [InlineData("a function's that are never absent", """
        import { present } from "Made/made.ts";
        const names = present(["a", undefined]);
        names.push("b");
        console.log(names.join(), names[0].length);
        """, "a,b 1")]
    public async Task RunsOverAnotherProjects(string what, string source, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Made", [], ("made.ts", Generic.Replace("function get", "export function get").Replace("async function", "export async function")
            .Replace("class ", "export class ").Replace("function present", "export function present")));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.True(run.ExitCode == 0, $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The definition's storage has no place for what each would write.
    [Theory]
    [InlineData("""const row = get(4); const wide: { v: number | string }[] = row; wide.push({ v: "a" });""", "The source type is '{ v: number; }[]' and the destination is '{ v: string | number; }[]'.")]
    [InlineData("""const row = get<number | string>(4); const narrow = row as { v: number }[]; row[0].v = "q"; console.log(narrow.at(0)?.v);""", "Asserting an object type without a distinguishing tag is not in Caldril at level 4.")]
    [InlineData("""function hole<T>(x: NonNullable<T>, y: T): NonNullable<T>[] { const made: NonNullable<T>[] = [x]; const wide: T[] = made; wide.push(y); return made; } hole<string | undefined>("a", undefined);""",
        "The source type is 'NonNullable<T>[]' and the destination is 'T[]'.")]
    public async Task RefusesAWriteItCannotHold(string source, string message)
    {
        var run = await Toolchain.CompileAsync(Generic + source + "\nexport {};\n");
        Assert.Null(run.Image);
        Assert.Contains(run.Diagnostics.Items, diagnostic => diagnostic.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile &&
            diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }
}
