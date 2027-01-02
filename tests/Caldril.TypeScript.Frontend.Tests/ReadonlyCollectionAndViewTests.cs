namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReadonlyCollectionAndViewTests
{
    [Fact]
    public async Task ReadonlyCollectionsShareTheirRuntimeClassAcrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tables", [], ("tables.ts", """
            export class Index {
              readonly names: ReadonlyMap<string, number>;
              readonly ids: ReadonlySet<number>;
              constructor(names: ReadonlyMap<string, number>, ids: ReadonlySet<number>) {
                this.names = names;
                this.ids = ids;
              }
            }
            export function view<K extends string, V>(m: Map<K, V>): ReadonlyMap<K, V> { return m; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Index, view } from "Tables/tables.ts";
            const names = new Map<string, number>();
            const ids = new Set<number>();
            const index = new Index(view(names), ids);
            names.set("a", 3);
            ids.add(3);
            console.log(index.names === names, index.ids === ids);
            index.names.forEach((v, k, m) => console.log(`${k} ${v} ${m === names}`));
            console.log(index.ids.has(3), index.ids.size);
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true\na 3 true\ntrue 1\n", run.StandardOutput);
    }

    [Fact]
    public async Task OptionalMethodsTestPresenceBeforeEvaluatingArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Scale { n: number; scale?(x: number): number }
            class Fixed implements Scale { n = 2; declare scale?: (x: number) => number; }
            class Product implements Scale { n = 3; scale(x: number): number { return this.n * x; } }
            let calls = 0;
            function argument(): number { calls++; return 4; }
            function check(s: Scale): void {
              console.log("scale" in s, s.scale?.(argument()) ?? 0);
              if (s.scale !== undefined) console.log(s.scale(5));
            }
            check(new Fixed());
            check(new Product());
            check({ n: 4 });
            check({ n: 5, scale(x) { return this.n + x; } });
            console.log(calls);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("false 0\ntrue 12\n15\nfalse 0\ntrue 9\n10\n2\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnAbsentMethodUsesTheDestructuringDefault()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Action { call?(n: number): number }
            function result(a: Action): number {
                const { call = (n: number) => n + 2 } = a;
                return call(2);
            }
            console.log(result({}), result({ call(n: number) { return n + 4; } }));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4 6\n", run.StandardOutput);
    }

    [Fact]
    public async Task BrandedNumberParametersAndResultsCarryTheNumber()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Unit<D> = number & { readonly __brand: D };
            type Meters = Unit<"m">;
            function twice(x: Meters): Meters { return (2 * x) as Meters; }
            const x = twice(3 as Meters);
            console.log(typeof x, x + 1);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("number 7\n", run.StandardOutput);
    }

    [Fact]
    public async Task ReadonlyElementMembersPreserveTheArrayAndObserveWrites()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Field { readonly name: string; readonly value: number }
            function view(a: readonly Field[]): readonly Field[] { return a; }
            const fields = [{ name: "x", value: 1 }];
            const result = view(fields);
            fields[0].value = 9;
            fields.push({ name: "y", value: 2 });
            console.log(result === fields, result.length, result[0].value);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 2 9\n", run.StandardOutput);
    }

    [Fact]
    public async Task AFactoryResultEntersItsListedViewAsTheSameInstance()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Logger { write(): string }
            class FileLogger implements Logger { write(): string { return "file"; } }
            const instance = new FileLogger();
            const factory = (): FileLogger => instance;
            const viewed: () => Logger = factory;
            console.log(viewed === factory, viewed() === instance, viewed().write());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true file\n", run.StandardOutput);
    }

    [Fact]
    public async Task TaggedSpreadCopiesBeforeOverridesAndKeepsEachMember()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Item = { tag: "a"; data: number; label: string } | { tag: "b"; more: string; label: string };
            let count = 0;
            function source(i: Item): Item { count++; return i; }
            function change(i: Item): string {
              if (i.tag === "a") i.data = 99;
              return "new";
            }
            function copy(i: Item): Item { return { ...source(i), label: change(i) }; }
            function show(i: Item): void { console.log(`${i.tag} ${i.tag === "a" ? String(i.data) : i.more} ${i.label}`); }
            show(copy({ tag: "a", data: 4, label: "one" }));
            show(copy({ tag: "b", more: "two", label: "old" }));
            console.log(count);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("a 4 new\nb two new\n2\n", run.StandardOutput);
    }

    [Fact]
    public async Task TaggedSpreadConvertsTheOverrideAtEachMembersFieldType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Item = { tag: 1; value: number } | { tag: 2; value: string | number };
            function reset(i: Item): Item { return { ...i, value: 5 }; }
            for (const i of [reset({ tag: 1, value: 9 }), reset({ tag: 2, value: "old" })])
              console.log(i.tag, i.value);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 5\n2 5\n", run.StandardOutput);
    }

    [Fact]
    public async Task ALinkedFactoryUsesTheProvidersConformance()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Log", [], ("log.ts", """
            export interface Logger { write(): string }
            export class FileLogger implements Logger { write(): string { return "file"; } }
            export function make(): FileLogger { return new FileLogger(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { make } from "Log/log.ts";
            import type { Logger } from "Log/log.ts";
            const factory = () => make();
            const viewed: () => Logger = factory;
            console.log(viewed === factory, viewed().write());
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true file\n", run.StandardOutput);
    }

    [Fact]
    public async Task AClosureCanReadAndInitializeAnOptionalCapturedValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Point { x: number }
            function find(): void {
              let point: Point | undefined;
              function read(): number { return point?.x ?? -1; }
              console.log(read());
              [3].forEach(x => { point = { x }; });
              console.log(read());
            }
            find();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("-1\n3\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function f(m: ReadonlyMap<string, number>): void { m.forEach((v,k,table) => table.clear()); }", "does not exist")]
    [InlineData("type M = number & {readonly brand:'m'}; type S = number & {readonly brand:'s'}; function f(m: M): S { return m; }", "not assignable")]
    [InlineData("interface R { readonly x: number } function f(a: readonly R[]): readonly { x: number }[] { return a; }", "Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'readonly R[]' and the destination is 'readonly { x: number; }[]' at '[].x'. Write through the original type or make a separate copy.")]
    [InlineData("type M = number & {readonly tag:'m'}; function f(v: {n:M}): {n:number} { return v; }", "where it can be written")]
    [InlineData("type M = number & {readonly tag:'m'}; function f(v: {get: () => M}): {get: () => number} { return v; }", "where it can be written")]
    [InlineData("function f(v: {use(s: Set<number>): void}): {use(s: ReadonlySet<number>): void} { return v; }", "Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is '{ use(s: Set<number>): void; }' and the destination is '{ use(s: ReadonlySet<number>): void; }' at 'use'. Match the method parameter types at the declaration.")]
    [InlineData("function f(v: {s:Set<number>}): {s:ReadonlySet<number>} { return v; }", "Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ s: Set<number>; }' and the destination is '{ s: ReadonlySet<number>; }' at 's'. Expose a readonly view or copy the fields.")]
    [InlineData("interface S { f?(): number } function f(s: S): number { return s.f(); }", "possibly 'undefined'")]
    [InlineData("interface R { readonly x: number } const q: R = { x: 1 }; const a = [{ x: 1 }]; const b: R[] = a; b.push(q); for (const i of a) i.x = 6;", "Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ x: number; }[]' and the destination is 'R[]'")]
    [InlineData("function f(m: ReadonlyMap<string, number>): void { m.set('x', 1); }", "does not exist")]
    [InlineData("function f(s: ReadonlySet<number>): void { s.delete(1); }", "does not exist")]
    [InlineData("type M = number & {readonly brand:'m'}; const m: M = 1;", "not assignable")]
    [InlineData("interface I { x: number | string } class C { x = 1 } const f = (): C => new C(); const g: () => I = f;", "Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'C' and the destination is 'I' at 'x'. Expose a readonly view or copy the fields.")]
    public async Task InvalidViewsAreRefused(string source, string reason)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, item => item.Message.Contains(reason, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task AReadonlyDestinationMayWidenWhatItReads()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function view(s: Set<'x'>): ReadonlySet<string> { return s; }
            const names = view(new Set(['x'] as const));
            console.log(names.has('y'), [...names].join());
            interface R { readonly x: number }
            const a = [{ x: 1 }];
            const b: R[] = a;
            a[0].x = 2;
            console.log(b[0].x);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("false x\n2\n", run.StandardOutput);
    }

    // A brand is only in the type: no value carries it.
    [Theory]
    [InlineData("type M = number & {readonly brand:'m'}; function f(m: M): string { return m.brand; } console.log(f(1 as M));", "a member of a Number.")]
    [InlineData("type Flag = boolean & {readonly brand:'flag'}; function f(x: Flag): string { return x.brand; } console.log(f(true as Flag));", "a member of a Boolean.")]
    [InlineData("type M = number & {readonly brand:'m'}; function f(x:M): string { const {brand: b} = x; return b; } console.log(f(1 as M));", "a member of a Number.")]
    public async Task ABrandIsNotRead(string source, string reason)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, item => item.Message.Contains("Caldril cannot yet compile " + reason, StringComparison.Ordinal));
    }

    // Set operations keep the walked set's insertion order; intersection walks the smaller one, as in
    // JavaScript. entries repeats the element.
    [Fact]
    public async Task TypedSetOperations()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const a = new Set([3, 1, 2]);
            const b = new Set([1, 3, 4]);
            console.log(`${[...a.intersection(b)].join("")} ${[...a.symmetricDifference(b)].join("")} ${a.isSubsetOf(b)}`);
            console.log([...a.intersection(new Set([2, 3]))].join(), [...new Set([2, 3]).intersection(a)].join());
            for (const [k,v] of a.entries()) console.log(k, v);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("31 24 false\n2,3 2,3\n3 3\n1 1\n2 2\n", result.StandardOutput);
        var mixed = await Toolchain.CompileAndRunAsync("""
            const left = new Set([1, 2]), right = new Set(["x", "1"]);
            const union = left.union(right);
            union.add("y");
            console.log([...union].join(), left.size, right.size);
            """);
        Assert.Equal((0, "1,2,x,1,y 2 2\n"), (mixed.ExitCode, mixed.StandardOutput));
    }
}
