namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ViewsAndRecursionTests
{
    private const string InterfaceHierarchy = """
        export interface NodeFilter { readonly prefix?: string; }
        export interface RuleFilter extends NodeFilter { readonly strength?: readonly string[]; }
        function prefixOf(f: NodeFilter): string { return f.prefix ?? "(none)"; }
        export function rules(f: RuleFilter): string { return prefixOf(f); }
        """;

    [Theory]
    [InlineData("console.log(rules({ prefix: 'VM-LOAD' }));")]
    [InlineData("const filter: RuleFilter = { prefix: 'VM-LOAD' }; console.log(rules(filter));")]
    [InlineData("class Filter implements RuleFilter { declare readonly strength?: readonly string[]; readonly prefix = 'VM-LOAD'; } console.log(rules(new Filter()));")]
    public async Task DerivedInterfaceCanBeReadAsItsBase(string program)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Filters", [], ("filters.ts", InterfaceHierarchy));
        var acrossModules = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library],
            [("app.ts", "import { rules } from 'Filters/filters.ts'; import type { RuleFilter } from 'Filters/filters.ts';\n" + program)]);
        Assert.Equal("VM-LOAD\n", acrossModules.StandardOutput.ReplaceLineEndings("\n"));

        var sameModule = await Toolchain.CompileAndRunAsync(InterfaceHierarchy + "\n" + program);
        Assert.Equal("VM-LOAD\n", sameModule.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task InterfaceAncestryUsesClosedTypeArgumentsAndReachesTransitiveBases()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Hierarchy", [], ("filters.ts", """
            interface Base<T> { readonly prefix?: T; }
            interface Middle<T> extends Base<T> { readonly weight?: number; }
            interface Filter extends Middle<string> { readonly strict?: boolean; }
            function read(f: Base<string>): string { return f.prefix ?? "(none)"; }
            export function rules(f: Filter): string { return read(f); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { rules } from "Hierarchy/filters.ts";
            console.log(rules({ prefix: "VM-LOAD" }));
            """)]);
        Assert.Equal("VM-LOAD\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task FreshSpreadsConvertElementsAndReadonlyViewsObserveWrites()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Named { readonly name: string }
            class Entry { name: string = "first"; }
            const original = new Entry();
            const entries = new Map<string, Entry>();
            entries.set("one", original);
            const copied: Named[] = [...entries.values()];
            entries.clear();
            original.name = "second";
            console.log(copied[0].name);
            const rows: [number, number][] = [[1, 2]];
            const view: readonly (readonly [number, number])[] = rows;
            rows[0][0] = 3;
            rows.push([4, 5]);
            console.log(view[0][0] + view[1][1]);
            function fresh(): readonly Named[] { return [{name: "fresh"}]; }
            console.log(fresh()[0].name);
            function copy<T>(values: T[]): unknown[] { return [...values]; }
            console.log(copy([7])[0] === 7);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("second\n8\nfresh\ntrue\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task StampedInterfaceSlotsKeepTheInstanceAndItsField()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Cell<T> { value: T; read(): T; }
            class Store<T> implements Cell<T> {
              value: T;
              constructor(x: T) { this.value = x; }
              read(): T { return this.value; }
              view(): Cell<T> { return this; }
            }
            class Label extends Store<string> {
              override read(): string { return this.value + "!"; }
            }
            class Tagged<U> extends Store<string> {
              readonly tag: U;
              constructor(text: string, tag: U) { super(text); this.tag = tag; }
            }
            function nullable(value: Store<string> | null): Cell<string> | null { return value; }
            const store = new Store(2);
            const cell: Cell<number> = store;
            cell.value = 7;
            console.log(cell === store);
            console.log(store.read());
            console.log(new Store("hello").view().read());
            console.log(new Label("label").view().read());
            console.log(nullable(new Store("present"))!.read());
            console.log(new Tagged("tagged", 1).view().read());
            console.log(nullable(null) === null);
            const create = (): Store<number> => store;
            const factory: () => Cell<number> = create;
            console.log(factory === create);
            console.log(factory() === store);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n7\nhello\nlabel!\npresent\ntagged\ntrue\ntrue\ntrue\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task GenericMapKeyIsReadAtItsStampedTypeAfterNarrowing()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Lookup<K, V> {
              values = new Map<K, V[]>();
              first(keys: K[]): number {
                const key = keys.at(0);
                if (key === undefined) return 0;
                const values = this.values.get(key) ?? [];
                return values.length;
              }
            }
            const numbers = new Lookup<number, string>();
            numbers.values.set(7, ["a", "b"]);
            console.log(numbers.first([7]));
            console.log(numbers.first([8]));
            console.log(numbers.first([]));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\n0\n0\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task NestedContainerMethodsInstantiateAtTheirCalls()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Seq<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              chunk(): Seq<T[]> { return new Seq<T[]>([this.value]); }
              zip<U>(other: U): Seq<[T, U]> { return new Seq<[T, U]>([this.value, other]); }
            }
            const seq = new Seq(3);
            console.log(seq.chunk().chunk().value[0][0]);
            console.log(seq.zip(4).value[1]);
            console.log(seq.zip("five").value[1]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n4\nfive\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A method with type parameters of
    // its own is requested by its calls. Its signature names its class at a larger argument
    // (`Seq<T[]>`) without stamping that class whenever `Seq<T>` is stamped.
    [Fact]
    public async Task OwnGenericMethodAtALargerClassArgumentIsStampedByItsCalls()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Seq<T> {
              readonly items: T[];
              constructor(items: T[]) { this.items = items; }
              split<S>(separator: S, equals: (item: T, separator: S) => boolean): Seq<T[]> {
                const groups: T[][] = [[]];
                for (const item of this.items) {
                  if (equals(item, separator)) groups.push([]);
                  else groups[groups.length - 1].push(item);
                }
                return new Seq<T[]>(groups);
              }
            }
            const words = new Seq(["a", "b", "|", "c"]).split("|", (item, separator) => item === separator);
            console.log(words.items.length, words.items[0].join(""), words.items[1].join(""));
            const nested = words.split(0, (group, size) => group.length === size);
            console.log(nested.items.length, nested.items[0][1][0]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 ab c\n1 c\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ADispatchSlotAtALargerClassArgumentUsesTheOverride()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Seq<T> {
              readonly items: T[];
              constructor(items: T[]) { this.items = items; }
              wrap<S>(tag: S): Seq<T[]> { return new Seq<T[]>([this.items]); }
            }
            class Tagged<T> extends Seq<T> {
              override wrap<S>(tag: S): Seq<T[]> { return new Seq<T[]>([]); }
            }
            const seq: Seq<number> = new Tagged([1]);
            console.log(seq.wrap("x").items.length);
            """);
        Assert.Equal((0, "0\n"), (run.ExitCode, run.StandardOutput));
    }
}
