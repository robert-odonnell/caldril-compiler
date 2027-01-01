using System.Runtime.CompilerServices;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReadonlyMemberViewTests
{
    [Fact]
    public Task PrimitiveIntoUnionThroughReadonlyAndWritableFields() => Compare("""
        interface Filter { readonly kind: string | readonly string[]; }
        class ByName implements Filter { readonly kind: string = "a"; }
        class ByTags implements Filter { kind: string = "b"; }
        function show(f: Filter): string { return typeof f.kind === "string" ? f.kind : f.kind.join(","); }
        console.log(show(new ByName()));
        const tags = new ByTags();
        console.log(show(tags));
        tags.kind = "c";
        console.log(show(tags));
        """, "a\nb\nc\n");

    [Fact]
    public Task ClassIntoNullableAndLiteralIntoPrimitive() => Compare("""
        class Item { n = 3; }
        interface Wide { readonly item: Item | null; readonly kind: string; }
        class Narrow implements Wide { readonly item = new Item(); readonly kind = "a" as const; }
        function show(view: Wide, expected: Item): void {
            console.log(view.kind, view.item?.n ?? 0, view.item === expected);
        }
        const narrow = new Narrow();
        show(narrow, narrow.item);
        """, "a 3 true\n");

    [Fact]
    public Task ClassAndInterfaceArmsKeepTheOriginalObject() => Compare("""
        class Count { n = 3; }
        class Blank { blank = true; }
        interface Label { readonly label: string | number; }
        class Word { label = "word"; }
        interface Wrapped { readonly value: Count | Blank | Label; }
        class Counted implements Wrapped { readonly value = new Count(); }
        class Named implements Wrapped { readonly value = new Word(); }
        function show(box: Wrapped, expected: object): void {
            const value = box.value;
            const name = value instanceof Count ? String(value.n)
                : value instanceof Blank ? String(value.blank) : String(value.label);
            console.log(name, value === expected);
        }
        const a = new Counted();
        const b = new Named();
        show(a, a.value);
        show(b, b.value);
        """, "3 true\nword true\n");

    [Fact]
    public Task NestedObjectViewsKeepIdentityAndConvertEachRead() => Compare("""
        interface Leaf { readonly value: number | string; }
        interface Branch { readonly leaf: Leaf | null; }
        interface Tree { readonly branch: Branch; }
        const original = { branch: { leaf: { value: 8 } } };
        function show(t: Tree): void {
            console.log(t.branch === original.branch, t.branch.leaf === original.branch.leaf);
            console.log(t.branch.leaf?.value ?? "missing");
        }
        show(original);
        original.branch.leaf.value = 9;
        show(original);
        """, "true true\n8\ntrue true\n9\n");

    [Fact]
    public Task OptionalReadsAndDestructuringUseTheViewSlot() => Compare("""
        interface Maybe { readonly tag: string; readonly count?: number | string; }
        class Omitted implements Maybe { tag = "omitted"; declare readonly count?: number | string; }
        interface Narrow { tag: string; count?: number; }
        function show(m: Maybe): void {
            const { count = "default" } = m;
            console.log(m.tag, "count" in m, count);
        }
        const present: Narrow = { tag: "present", count: 4 };
        const absent: Narrow = { tag: "absent" };
        show(new Omitted());
        show(present);
        show(absent);
        """, "omitted false default\npresent true 4\nabsent false default\n");

    [Fact]
    public Task GenericInterfaceReadsTheInstantiatedNullableMember() => Compare("""
        interface Box<T> { readonly v: T | undefined; }
        class NumberBox implements Box<number> { v: number = 7; }
        function show(box: Box<number>): void { console.log(box.v ?? 0); }
        const number = new NumberBox();
        show(number);
        number.v = 11;
        show(number);
        """, "7\n11\n");

    [Fact]
    public Task GenericClassSuppliesTheNestedViewAtItsTypeArgument() => Compare("""
        interface Payload { readonly count: number | string; }
        interface Wide { readonly value: Payload; }
        class Count { count = 8; }
        class Holder<T> { constructor(readonly value: T) {} }
        function show(holder: Wide, count: Count): void {
            console.log(holder.value.count, holder.value === count);
        }
        const count = new Count();
        show(new Holder<Count>(count), count);
        """, "8 true\n");

    [Fact]
    public Task AccessorIsEvaluatedOncePerRead() => Compare("""
        interface Current { get value(): number | string; }
        class Counter implements Current {
            private next = 0;
            get value(): number { this.next++; return this.next; }
        }
        function show(current: Current): void {
            const { value } = current;
            console.log(value, current.value);
        }
        show(new Counter());
        """, "1 2\n");

    [Fact]
    public Task SpreadAndJsonProjectionUseTheViewSlot() => Compare("""
        interface Row { readonly key: string; readonly count: number | string; }
        const narrow = { key: "row", count: 2 };
        const row: Row = narrow;
        const copy = { ...row };
        console.log(copy.key, copy.count);
        console.log(JSON.stringify({ key: row.key, count: row.count }));
        """, "row 2\n{\"key\":\"row\",\"count\":2}\n", TestLevel.Level3);

    [Fact]
    public async Task ProviderBuildsTheSlotsForImportedAndEquivalentLocalViews()
    {
        const string provider = """
            export interface Value { readonly count: number | string; }
            export interface Wide { readonly value: Value | null; }
            export class Narrow { count: number; constructor(count: number) { this.count = count; } }
            export class Box implements Wide { readonly value: Narrow; constructor(value: Narrow) { this.value = value; } }
            """;
        const string app = """
            import { Box, Narrow } from "Views/provider.ts";
            import type { Wide } from "Views/provider.ts";
            interface Local { readonly value: { readonly count: number | string } | null; }
            function show(wide: Wide, local: Local, expected: Narrow): void {
                console.log(wide.value?.count ?? 0, local.value?.count ?? 0, wide.value === expected);
            }
            const payload = new Narrow(6);
            const box = new Box(payload);
            show(box, box, payload);
            """;
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Views", [], ("provider.ts", provider));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", app)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("6 6 true\n", run.StandardOutput);
    }

    [Fact]
    public async Task LinkedShapePayloadIsReadThroughAWiderReadonlyMember()
    {
        const string provider = """
            export interface Small { readonly n: number; }
            export function makeSmall(): Small { return { n: 5 }; }
            """;
        const string app = """
            import { makeSmall } from "Views/provider.ts";
            interface LocalSmall { readonly n: number; }
            interface Wide { readonly n: number | string; }
            interface Wrapped { readonly value: Wide; }
            const small: LocalSmall = makeSmall();
            const source = { value: small };
            const wrapped: Wrapped = source;
            console.log("viewed");
            console.log(wrapped.value.n);
            """;
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Views", [], ("provider.ts", provider));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", app)]);
        Assert.Equal((0, "", "viewed\n5\n"), (run.ExitCode, run.StandardError, run.StandardOutput));
    }

    // spec: CMP-HIL-006(12). A function that writes through the wider member, unlike the readers below.
    [Fact]
    public async Task AConsumerThatWritesAWiderMemberIsRefused()
    {
        var result = await CompileDiagnostics.CheckAsync("""
            interface Wide { v: number | string; }
            class Narrow implements Wide { v = 1; }
            function use(value: Wide): void { value.v = "text"; }
            use(new Narrow());
            """);
        Assert.Contains(result.Items, static diagnostic => diagnostic.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData("v: number | string", "v = 1", "value.v")]
    [InlineData("readonly v: ReadonlyMap<string, number | string>", "v = new Map<string, number>([['k', 1]])", "value.v.get('k')")]
    [InlineData("readonly v: ReadonlySet<number | string>", "v = new Set<number>([1])", "value.v.size")]
    [InlineData("readonly v: (() => number | string) | number", "v: (() => number) | number = 1", "typeof value.v === \"number\" ? value.v : value.v()")]
    [InlineData("readonly v: () => number | string", "v: () => number = () => 1", "value.v()")]
    public async Task AReadOnlyConsumerSeesTheNarrowValue(string member, string field, string read)
    {
        await Compare($$"""
            interface Wide { {{member}}; }
            class Narrow implements Wide { {{field}}; }
            function use(value: Wide): void { console.log({{read}}); }
            use(new Narrow());
            """, "1\n");
    }

    private static async Task Compare(string source, string expected, TestLevel level = TestLevel.Level4, [CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.Equal("", run.StandardError);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected, run.StandardOutput);
    }
}
