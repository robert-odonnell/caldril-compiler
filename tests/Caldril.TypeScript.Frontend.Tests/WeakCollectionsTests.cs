namespace Caldril.TypeScript.Frontend.Tests;

public sealed class WeakCollectionsTests
{
    [Theory]
    [InlineData("const w = new WeakMap<object, number>();")]
    [InlineData("function f(w: WeakSet<object>): void { }")]
    [InlineData("const w = new WeakSet<never>();")]
    [InlineData("function f(w: WeakMap<object, number> | WeakMap<object, string>): void { }")]
    [InlineData("function f(w: WeakSet<object> | Record<string, number>): void { }")]
    public async Task PreviouslyRefusedWeakCollectionDeclarationsCompile(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded);
    }

    [Fact]
    public async Task AWeakReferenceKeepsIdentityAndWeakEntriesAreNotEnumerable()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const key = { n: 1 };
            const ref = new WeakRef(key);
            const set = new WeakSet<object>();
            set.add(key);
            console.log(ref.deref() === key, JSON.stringify(set), set.has(key));
            """);
        Assert.Equal((0, "true {} true\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    // VM-LOAD-016(4), VM-GC-006: classes, shapes and closure aliases use the same key.
    [Fact]
    public async Task WeakCollectionsUseIdentityAndDistinguishPresenceFromAbsentValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface View { n: number }
            class Key { n = 1; }
            const first = new Key();
            const view: View = first;
            const other = new Key();
            const map = new WeakMap<View, number | undefined>([[first, 3], [first, 4], [other, undefined]]);
            console.log(map.get(view), map.has(other), map.get(other), map.has({ n: 1 }));
            console.log(map.set(view, 5) === map, map.get(first));
            function fail(_key: View): number { throw new Error("computed on a hit"); }
            console.log(map.getOrInsertComputed(other, fail), map.getOrInsert(other, 8));
            console.log(map.delete(view), map.delete(first), map.get(first));
            console.log(map.getOrInsertComputed(first, key => key.n + 6));

            const key = [42];
            const set = new WeakSet<number[]>([key]);
            console.log(set.add(key) === set, set.has(key), set.has([42]), set.delete(key), set.has(key));
            const f = () => 1;
            const g = () => 1;
            const functions = new WeakSet<() => number>([f]);
            console.log(functions.has(f), functions.has(g));
            type Identity = <T>(value: T) => T;
            function same<T>(value: T): T { return value; }
            const alias: Identity = same;
            const generic = new WeakSet<Identity>([same]);
            console.log(generic.has(alias));
            const identity = new WeakSet<object>();
            const strong = new Map<string, string>();
            const nested = new Set<string>();
            const shape = { x: 1 };
            identity.add(strong).add(nested).add(shape).add(identity);
            console.log(identity.has(strong), identity.has(nested), identity.has(shape), identity.has(identity));
            const pairs: ReadonlyArray<readonly [Key, number]> = [[first, 20], [other, 21]];
            const source = new Map<Key, number>(pairs);
            console.log(new WeakMap(source).get(other));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("4 true undefined false\ntrue 5\nundefined undefined\ntrue false undefined\n7\n" +
            "true true false true false\ntrue false\ntrue\ntrue true true true\n21\n", run.StandardOutput);
    }

    [Fact]
    public async Task GenericWeakCollectionsCrossLibraryBoundariesAndLiveInFields()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "WeakCache", [], ("cache.ts", """
            export class Cache<K extends object, V> {
                private table = new WeakMap<K, V>();
                set(key: K, value: V): void { this.table.set(key, value); }
                get(key: K): V | undefined { return this.table.get(key); }
            }
            export function seen<K extends object>(key: K): WeakSet<K> {
                return new WeakSet<K>().add(key);
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Cache, seen } from "WeakCache/cache.ts";
            class Key { n = 1; }
            const key = new Key();
            const cache = new Cache<Key, string>();
            cache.set(key, "hit");
            console.log(cache.get(key), cache.get(new Key()), seen(key).has(key));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("hit undefined true\n", run.StandardOutput);
    }

    // An async result has both a table and its key.
    [Fact]
    public async Task AsyncReturnKeepsTheTableAndItsEntries()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Key { n = 1; }
            class Cache {
                key = new Key();
                table = new WeakMap<Key, number>();
            }
            async function make(): Promise<Cache> {
                const cache = new Cache();
                cache.table.set(cache.key, 12);
                return cache;
            }
            async function populate(table: WeakMap<Key, Key>): Promise<Key> {
                const key = new Key();
                table.set(key, new Key());
                return key;
            }
            async function main(): Promise<void> {
                const cache = await make();
                console.log(cache.table.get(cache.key));
                const table = new WeakMap<Key, Key>();
                const key = await populate(table);
                console.log(table.get(key)?.n);
            }
            await main();
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("12\n1\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("new WeakMap<string, number>();", "TS2344")]
    [InlineData("new WeakSet<number>();", "TS2344")]
    [InlineData("new WeakSet<object | null>();", "TS2344")]
    [InlineData("new WeakMap<object, number>().get(1);", "TS2345")]
    [InlineData("new WeakSet<object>().has(null);", "TS2345")]
    [InlineData("new WeakMap<object, number>().size;", "TS2339")]
    [InlineData("new WeakMap<object, number>().clear();", "TS2339")]
    [InlineData("new WeakSet<object>().forEach(() => {});", "TS2339")]
    [InlineData("new FinalizationRegistry(() => {});", "FinalizationRegistry")]
    public async Task InvalidKeysAndUnsupportedOperationsAreRefused(string source, string diagnosticText)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Matches(diagnosticText));
    }
}
