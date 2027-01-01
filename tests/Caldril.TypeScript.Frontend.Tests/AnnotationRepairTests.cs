namespace Caldril.TypeScript.Frontend.Tests;

// The repair `annotate` (Repairs/AnnotationRepairs.cs): a mutable container is declared with the type of the place it goes to.
// The edited program is compiled and run, and prints what JavaScript prints for the program as it was written.
public sealed class AnnotationRepairTests
{
    private static async Task<RepairSession> SessionAsync(params (string Name, string Text)[] files) =>
        new(new("main", [.. files.Select(static file => new TypeScriptSourceFile(file.Name, file.Text))], files[0].Name, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });

    [Theory]
    [InlineData("const xs = [1, 2]; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length, ys.join());",
        "const xs: (string | number)[] = [1, 2]; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length, ys.join());", "3 1,2,a")]
    [InlineData("const xs: number[] = [1]; function add(ys: (number | string)[]) { ys.push(\"a\"); } add(xs); console.log(xs.join());",
        "const xs: (string | number)[] = [1]; function add(ys: (number | string)[]) { ys.push(\"a\"); } add(xs); console.log(xs.join());", "1,a")]
    [InlineData("const xs = []; xs.push(1); const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length);",
        "const xs: (string | number)[] = []; xs.push(1); const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length);", "2")]
    [InlineData("const xs = [] as number[]; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length);",
        "const xs = [] as (string | number)[]; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length);", "1")]
    [InlineData("const xs: number[] | undefined = [1].length > 0 ? [1] : undefined; const ys: (number | null)[] = xs ?? []; ys.push(null); console.log(xs?.length);",
        "const xs: (number | null)[] | undefined = [1].length > 0 ? [1] : undefined; const ys: (number | null)[] = xs ?? []; ys.push(null); console.log(xs?.length);", "2")]
    [InlineData("const t: [number, number] = [1, 2]; const u: [number | null, number] = t; u[0] = null; console.log(t[0], t[1]);",
        "const t: [number | null, number] = [1, 2]; const u: [number | null, number] = t; u[0] = null; console.log(t[0], t[1]);", "null 2")]
    [InlineData("const d: Record<string, number> = { a: 1 }; const e: Record<string, number | string> = d; e.b = \"x\"; console.log(Object.keys(d).join());",
        "const d: Record<string, string | number> = { a: 1 }; const e: Record<string, number | string> = d; e.b = \"x\"; console.log(Object.keys(d).join());", "a,b")]
    [InlineData("const m = new Map<string, number>([[\"a\", 1]]); const n: Map<string, number | string> = m; n.set(\"b\", \"x\"); console.log(m.size);",
        "const m = new Map<string, string | number>([[\"a\", 1]]); const n: Map<string, number | string> = m; n.set(\"b\", \"x\"); console.log(m.size);", "2")]
    [InlineData("const m = new Map([[\"a\", 1]]); const n: Map<string, number | string> = m; n.set(\"b\", \"x\"); console.log(m.size);",
        "const m = new Map<string, string | number>([[\"a\", 1]]); const n: Map<string, number | string> = m; n.set(\"b\", \"x\"); console.log(m.size);", "2")]
    [InlineData("const s = new Set<number>([1]); const t: { all: Set<number | null> } = { all: s }; t.all.add(null); console.log(s.size);",
        "const s = new Set<number | null>([1]); const t: { all: Set<number | null> } = { all: s }; t.all.add(null); console.log(s.size);", "2")]
    [InlineData("const a = { v: 1 }; const b: { v: number | null } = a; b.v = null; console.log(a.v);",
        "const a: { v: number | null; } = { v: 1 }; const b: { v: number | null } = a; b.v = null; console.log(a.v);", "null")]
    [InlineData("class A { v = 1; } const a = new A(); const b: { v: number | null } = a; b.v = null; console.log(a.v);",
        "class A { v: number | null = 1; } const a = new A(); const b: { v: number | null } = a; b.v = null; console.log(a.v);", "null")]
    [InlineData("class Box { items: number[] = [1]; } const b = new Box(); const ys: (number | string)[] = b.items; ys.push(\"a\"); console.log(b.items.length);",
        "class Box { items: (string | number)[] = [1]; } const b = new Box(); const ys: (number | string)[] = b.items; ys.push(\"a\"); console.log(b.items.length);", "2")]
    [InlineData("class C { constructor(private list: number[]) {} all(): (number | string)[] { return this.list; } } const c = new C([1]); c.all().push(\"x\"); console.log(c.all().length);",
        "class C { constructor(private list: (string | number)[]) {} all(): (number | string)[] { return this.list; } } const c = new C([1]); c.all().push(\"x\"); console.log(c.all().length);", "2")]
    [InlineData("interface S { items?: number[] } const s: S = { items: [] }; if (s.items) { s.items.push(1); const ys: (number | string)[] = s.items; ys.push(\"a\"); } console.log(s.items?.length);",
        "interface S { items?: (string | number)[] } const s: S = { items: [] }; if (s.items) { s.items.push(1); const ys: (number | string)[] = s.items; ys.push(\"a\"); } console.log(s.items?.length);", "2")]
    [InlineData("function f(xs?: number[]) { if (!xs) return 0; const ys: (number | string)[] = xs; ys.push(\"a\"); return xs.length; } console.log(f([1]), f());",
        "function f(xs?: (string | number)[]) { if (!xs) return 0; const ys: (number | string)[] = xs; ys.push(\"a\"); return xs.length; } console.log(f([1]), f());", "2 0")]
    [InlineData("const rows: number[][] = [[1], [2]]; function add(ys: (number | string)[]) { ys.push(\"z\"); } for (const row of rows) add(row); console.log(rows.at(0)?.join(), rows.at(1)?.join());",
        "const rows: (string | number)[][] = [[1], [2]]; function add(ys: (number | string)[]) { ys.push(\"z\"); } for (const row of rows) add(row); console.log(rows.at(0)?.join(), rows.at(1)?.join());", "1,z 2,z")]
    [InlineData("const rows: number[][] = [[1], [2]]; const ys: (number | string)[] = rows[1]; ys.push(\"z\"); console.log(rows.at(1)?.join());",
        "const rows: (string | number)[][] = [[1], [2]]; const ys: (number | string)[] = rows[1]; ys.push(\"z\"); console.log(rows.at(1)?.join());", "2,z")]
    [InlineData("function f(): (number | string)[] { const xs = [1]; return xs; } const r = f(); r.push(\"q\"); console.log(r.join());",
        "function f(): (number | string)[] { const xs: (string | number)[] = [1]; return xs; } const r = f(); r.push(\"q\"); console.log(r.join());", "1,q")]
    [InlineData("function outer<T>(x: T) { const xs = [x]; const ys: (T | null)[] = xs; ys.push(null); return xs.length; } console.log(outer(1), outer(\"a\"));",
        "function outer<T>(x: T) { const xs: (T | null)[] = [x]; const ys: (T | null)[] = xs; ys.push(null); return xs.length; } console.log(outer(1), outer(\"a\"));", "2 2")]
    [InlineData("const a = [1]; const b = a; const ys: (number | string)[] = b; ys.push(\"a\"); console.log(a.length);",
        "const a: (string | number)[] = [1]; const b: (string | number)[] = a; const ys: (number | string)[] = b; ys.push(\"a\"); console.log(a.length);", "2")]
    [InlineData("const xs = [1]; const o = { items: xs }; const w: { items: (number | null)[] } = o; w.items.push(null); console.log(xs.length);",
        "const xs: (number | null)[] = [1]; const o: { items: (number | null)[]; } = { items: xs }; const w: { items: (number | null)[] } = o; w.items.push(null); console.log(xs.length);", "2")]
    [InlineData("async function load() { const xs = [1]; return xs; } async function main() { const ys: (number | string)[] = await load(); ys.push(\"a\"); console.log(ys.join()); } await main();",
        "async function load(): Promise<(string | number)[]> { const xs: (string | number)[] = [1]; return xs; } async function main() { const ys: (number | string)[] = await load(); ys.push(\"a\"); console.log(ys.join()); } await main();", "1,a")]
    [InlineData("const a = [1]; const b = [\"q\"]; const ys: (number | string)[] = a.length > 0 ? a : b; ys.push(\"a\", 3); console.log(a.length, b.length);",
        "const a: (string | number)[] = [1]; const b: (string | number)[] = [\"q\"]; const ys: (number | string)[] = a.length > 0 ? a : b; ys.push(\"a\", 3); console.log(a.length, b.length);", "3 1")]
    public async Task AContainerIsDeclaredWithTheTypeOfItsPlace(string source, string repaired, string expected)
    {
        var session = await SessionAsync(("main.ts", source));
        // One mistake can have an error of the relation and one of the value's flow, with one repair.
        var repairs = session.Repairs.Where(static repair => repair.Name == "annotate").ToList();
        Assert.NotEmpty(repairs);
        foreach (var repair in repairs)
        {
            Assert.True(session.Check(repair, new(50)) is { State: RepairState.Valid }, session.Check(repair, new(50)).Reason);
            Assert.False(session.IsTheFix(repair, new(50)));   // it changes a type
            Assert.Equal(repaired, session.Apply([repair], new(50)).Files[0].Text);
        }
        await PrintsAsync(expected, ("main.ts", repaired));
    }

    // spec: CMP-DRIVER-009(1). No edit for an accepted expression.
    [Theory]
    [InlineData("function make(): number[] { return [1]; } const ys: (number | string)[] = make(); ys.push(\"a\"); console.log(ys.join());",
        "function make(): (string | number)[] { return [1]; } const ys: (number | string)[] = make(); ys.push(\"a\"); console.log(ys.join());", "1,a")]
    public async Task UnreportedViewsKeepTheirOriginalMeaning(string source, string annotated, string expected)
    {
        var session = await SessionAsync(("main.ts", source));
        Assert.Empty(session.Repairs);
        await PrintsAsync(expected, ("main.ts", source));
        await PrintsAsync(expected, ("main.ts", annotated));
    }

    // spec: CMP-HIL-004(5), CMP-DRIVER-009(1). Preserve the array and its writable element type.
    [Fact]
    public async Task AContainerStoredAsJsonNeedsJsonStorage()
    {
        const string source = "const xs = [1, 2]; const j: JsonValue = xs; console.log(JSON.stringify(j));";
        var session = await SessionAsync(("main.ts", source));
        Assert.Equal(["copy", "annotate"], session.Repairs.Select(static edit => edit.Name));
        var copy = session.Repairs[0];
        Assert.False(session.IsTheFix(copy, new(50)));
        Assert.Equal(RepairState.Valid, session.Check(copy, new(50)).State);
        await PrintsAsync("[1,2]", ("main.ts", session.Apply([copy], new(50)).Files[0].Text));
        var repair = session.Repairs[1];
        Assert.False(session.IsTheFix(repair, new(50)));
        Assert.Equal(RepairState.Valid, session.Check(repair, new(50)).State);
        var text = session.Apply([repair], new(50)).Files[0].Text;
        Assert.StartsWith("const xs: JsonValue[] = [1, 2];", text, StringComparison.Ordinal);
        await PrintsAsync("[1,2]", ("main.ts", text));
    }

    [Fact]
    public async Task TheDeclarationCanBeInAnotherFile()
    {
        const string main = "import { xs } from \"./data.ts\"; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log(xs.length);";
        var session = await SessionAsync(("main.ts", main), ("data.ts", "export const xs = [1, 2];"));
        var files = session.Apply([session.Repairs.First(static repair => repair.Name == "annotate")], new(50)).Files;
        Assert.Equal([main, "export const xs: (string | number)[] = [1, 2];"], files.Select(static file => file.Text));
        await PrintsAsync("3", ("main.ts", files[0].Text), ("data.ts", files[1].Text));
    }

    // Another use needs the type the container has: the repair is declined, and says which error it would bring.
    [Theory]
    [InlineData("const xs = [1]; const ys: (number | string)[] = xs; ys.push(\"a\"); console.log((xs.at(0) ?? 0) + 1, ys.length);", "Operator '+' cannot be applied")]
    [InlineData("const xs = [1]; const a: (number | string)[] = xs; const b: (number | null)[] = xs; a.push(\"s\"); b.push(null); console.log(a.length, b.length);", "is not assignable to type")]
    [InlineData("function f(xs: number[]) { const ys: (number | string)[] = xs; ys.push(\"s\"); return ys.length; } const mine = [1]; console.log(f(mine));", "Writing or deleting a field through an incompatible type")]
    [InlineData("interface N { n: number } interface M { n: number; m: string } const ms: M[] = [{ n: 1, m: \"a\" }]; const ns: N[] = ms; ns.push({ n: 2 }); console.log(ns.length);", "'m' does not exist in type 'N'")]
    public async Task ItIsDeclinedWhereTheProgramWouldNotCompile(string source, string brings)
    {
        var session = await SessionAsync(("main.ts", source));
        var repairs = session.Repairs.Where(static repair => repair.Name == "annotate").ToList();
        Assert.NotEmpty(repairs);
        Assert.All(repairs, repair => Assert.Contains(session.Check(repair, new(50)).New, error => error.Message.Contains(brings, StringComparison.Ordinal)));
    }

    // The type comes from a type argument, from the library or from the shape of a literal, or cannot be written there.
    [Theory]
    [InlineData("class Box<T> { items: T[] = []; } const b = new Box<number>(); const ys: (number | string)[] = b.items; console.log(ys.length);", true)]
    [InlineData("const m = new Map<string, number[]>(); const ys: (number | string)[] = m.get(\"a\")!; console.log(ys.length);", false)]
    [InlineData("const groups = { a: [1] }; const ys: (number | string)[] = groups.a; console.log(ys.length);", true)]
    [InlineData("const [xs] = [[1, 2]]; const ys: (number | string)[] = xs; console.log(ys.length);", true)]
    [InlineData("const xs = [1]; function f() { class Own { n = 1; } const ys: (number | Own)[] = xs; return ys.length; } console.log(f());", false)]
    public async Task NothingIsOfferedWhereNoDeclarationSaysIt(string source, bool accepted)
    {
        var session = await SessionAsync(("main.ts", source));
        Assert.Equal(accepted, session.Compilation.Succeeded);
        Assert.DoesNotContain(session.Repairs, static repair => repair.Name == "annotate");
    }

    private static async Task PrintsAsync(string expected, params (string Name, string Text)[] files)
    {
        var result = (await SessionAsync(files)).Compilation;
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(result.Image!, nameof(AnnotationRepairTests));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.ReplaceLineEndings("\n").TrimEnd('\n'));
    }
}
