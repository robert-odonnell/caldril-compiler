namespace Caldril.TypeScript.Frontend.Tests.Profiling;

// CMP-HIL-007. Read-only uses can keep the original array. A write through
// an incompatible alias must be diagnosed, including in a called function.
public sealed class ProfileRelationDetectorTests
{
    private const string Animals = """
        class Animal { name: string = "animal"; }
        class Dog extends Animal { bark(): string { return "woof"; } }
        const dogs: Dog[] = [new Dog()];
        const animals: Animal[] = [new Animal()];

        """;

    private static async Task<(string Place, string Message)[]> RefusalsAsync(string source)
    {
        var text = Animals + source;
        var diagnostics = await CompileDiagnostics.CheckAsync(text);
        return [.. TypeScriptCompiler.InSourceOrder(diagnostics).Items.Where(static item => item.IsError)
            .Select(item => (text[item.Span.Start..item.Span.End], item.Message))];
    }

    [Theory]
    [InlineData("function r(...xs: [Animal[], number]): void { }\nr(dogs, 1);")]
    [InlineData("function r(x: Animal[], n: number): void { }\nconst t: [Dog[], number] = [dogs, 1];\nr(...t);")]
    [InlineData("function r(...xs: Animal[][]): void { }\nconst t: Dog[][] = [dogs];\nr(...t);")]
    [InlineData("function tag(s: TemplateStringsArray, x: Animal[]): string { return \"\"; }\ntag`a${dogs}b`;")]
    [InlineData("class B { constructor(x: Animal[]) { } }\nclass D extends B { constructor() { super(dogs); } }\nnew B(dogs);")]
    [InlineData("const c = (d: Dog[] | undefined) => (d || animals).length;\nconst e = (on: boolean) => (on && dogs) || animals;")]
    [InlineData("async function r(c: boolean) { if (c) return dogs; return animals; }")]
    [InlineData("class G { get all() { if (dogs.length > 1) return dogs; return animals; } }")]
    [InlineData("const rows: Dog[][] = [dogs];\nconst x = [...rows, animals];")]
    [InlineData("const x = [...new Set([dogs]), animals];\nconst m = new Map<string, Dog[]>([[\"a\", dogs]]);\nconst y = [...m.values(), animals];")]
    [InlineData("function* g(c: boolean) { yield dogs; yield animals; yield* [dogs]; }\nfunction* r(c: boolean) { yield 1; if (c) return dogs; return animals; }")]
    [InlineData("async function* d() { yield dogs; }\nasync function* g() { yield Promise.resolve(dogs); yield* d(); yield animals; }")]
    [InlineData("interface M { m: Animal[] }\nclass C implements M { m = dogs; }")]
    [InlineData("class B { put(y: Animal): void { } }\nconst D = class extends B { override put(y: Dog): void { } };")]
    public async Task ReadOnlyUsesRun(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(Animals + source + "\nconsole.log(dogs[0].bark());");
        Assert.Equal("", run.StandardError);
        Assert.Equal("woof\n", run.StandardOutput);
    }

    [Fact]
    public async Task SpreadArgumentsKeepTheirIdentity()
    {
        var run = await Toolchain.CompileAndRunAsync(Animals + """
            function fixed(x: Animal[], n: number) { console.log(x === dogs, x.at(0)?.name, n); }
            function rest(n: number, ...xs: Animal[][]) { const first = xs.at(0); console.log(xs.length, first === dogs, first?.at(0)?.name, n); }
            const pair: [Dog[], number] = [dogs, 1];
            const rows: Dog[][] = [dogs];
            fixed(...pair);
            rest(2, ...rows);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true animal 1\n1 true animal 2\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const o: { a: Animal[]; b: { c: Animal[] }[] } = { a: dogs, b: [{ c: dogs }] };", "dogs", "dogs")]
    [InlineData("const src = { a: dogs };\nconst o: { a: Animal[] } = src;", "src")]
    [InlineData("const src: Record<string, Dog[]> = { a: dogs };\nconst o: Record<string, Animal[]> = src;", "src")]
    [InlineData("let xs: Animal[] = [];\nlet n = 0;\n[xs, n] = [dogs, 1];\nconst { p = dogs }: { p?: Animal[] } = {};", "xs", "dogs")]
    [InlineData("const r: { v: Animal[] }[] = dogs.map(d => ({ v: [d] }));\nconst w: { v: Animal[] }[] = dogs.map(d => ({ v: dogs }));", "dogs.map(d => ({ v: [d] }))", "dogs.map(d => ({ v: dogs }))")]
    [InlineData("class Z { private x: Animal[] = dogs; static z: Animal[] = dogs; }\nclass W { constructor(private q: Animal[] = dogs) { } }", "dogs", "dogs")]
    [InlineData("const ns: string[] = [\"a\"];\nlet m: JsonValue[] = ns;\nm = ns;", "ns", "ns")]
    public async Task EachIncompatibleWritableTypeIsRefusedOnce(string source, params string[] places) =>
        await AssertRefusalsAsync(source, "Giving one object two incompatible writable types", places);

    [Theory]
    [InlineData("enum E { A = 1, B = 2 }\nfunction f(e: E): void { }\nlet n: number = 3;\nf(n);\nlet e: E = n;\nconst l: { e: E }[] = [{ e: n }];", "n", "n", "n")]
    public async Task EachUnknownEnumValueIsRefusedOnce(string source, params string[] places) =>
        await AssertRefusalsAsync(source, "Using a number as an enum member", places);

    [Theory]
    [InlineData("const view: Animal[] = dogs; view.push(new Animal());", "dogs")]
    [InlineData("function change(view: Animal[]): void { view.push(new Animal()); } change(dogs);", "dogs")]
    [InlineData("const p: [Dog, number?] = [new Dog()]; const q: [Animal, number?] = p; q[0] = new Animal();", "p")]
    [InlineData("function change(view: Animal[], n: number) { view.push(new Animal()); } const t: [Dog[], number] = [dogs, 1]; change(...t);", "...t")]
    [InlineData("function change(...xs: Animal[][]) { xs.at(0)?.push(new Animal()); } const t: Dog[][] = [dogs]; change(...t);", "...t")]
    [InlineData("function change(a: number, b: number, x: Animal[]) { x.push(new Animal()); } const pair: [number, number] = [1, 2]; const t: [Dog[]] = [dogs]; change(...pair, ...t);", "...t")]
    public async Task EachIncompatibleWriteIsRefusedOnce(string source, params string[] places) =>
        await AssertRefusalsAsync(source, "Writing or deleting a field through an incompatible type", places);

    private static async Task AssertRefusalsAsync(string source, string form, string[] places)
    {
        var errors = await RefusalsAsync(source);
        Assert.All(errors, error => Assert.StartsWith(form + " is not in Caldril at level 4.", error.Message, StringComparison.Ordinal));
        Assert.Equal(places, errors.Select(static refusal => refusal.Place));
    }

    [Fact]
    public async Task AConstraintNamesTheIncompatibleTypes()
    {
        var refusal = Assert.Single(await RefusalsAsync("function add<T extends Animal[]>(xs: T): void { xs.push(new Animal()); }\nadd(dogs);"));
        Assert.Equal("add", refusal.Place);
        Assert.Contains("under the writable array constraint 'Animal[]'", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(await RefusalsAsync("function count<T extends Animal[]>(xs: T): number { return xs.length; }\ncount(dogs);"));
    }

    // Elements that need no conversion, or are new to the array, are accepted.
    [Fact]
    public async Task AnIterablesElementsOfOneTypeAreKept()
    {
        var run = await Toolchain.CompileAndRunAsync(Animals + """
            function* one() { yield dogs; yield dogs; }
            let count = [...new Set([dogs]), dogs].length + [...new Set([new Dog()]), new Animal()].length + [...new Set([1, 2]), "a"].length;
            for (const each of one()) count += each.length;
            console.log(count);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("9\n", run.StandardOutput);
    }

    // A program of several files is checked as one, each file for its own places.
    [Fact]
    public async Task EachFileIsChecked()
    {
        var (_, diagnostics) = CompileDiagnostics.Check(new TypeScriptProject("app", [
            new("main.ts", "import { dogs, Animal } from \"./kennel.ts\";\nconst view: Animal[] = dogs;\nview.push(new Animal());"),
            new("kennel.ts", Animals.Replace("const dogs", "export const dogs", StringComparison.Ordinal).Replace("class Animal", "export class Animal", StringComparison.Ordinal) + "const own: Animal[] = dogs;\nown.push(new Animal());")], "main.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        });
        Assert.Equal(2, diagnostics.Items.Count(static item => item.Message.StartsWith("Writing or deleting a field through an incompatible type", StringComparison.Ordinal)));
    }
}
