namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LinkedKeyTests
{
    // spec: CMP-HIL-006(15), TS-PATTERN-012(14). A spread occupies the
    // positions of its items. The selector still applies after a spread
    // and to the items of the spread itself, including across a HIL link.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FollowSelectedArgumentsAcrossSpreads(bool imported)
    {
        const string api = """
            export type Columns<T> = { [K in keyof T]: T[K][] };
            export function append<T, K extends keyof T>(m: Columns<T>, k: K, item: T[K]): void {
                m[k].push(...[], item);
            }
            export function prepend<T, K extends keyof T>(m: Columns<T>, k: K, item: T[K]): void {
                const row = m[k];
                const items = [item];
                row.unshift(...items);
            }
            export function combine<T, K extends keyof T>(m: Columns<T>, k: K, item: T[K], other: T[K]): void {
                const items = [item];
                items.push(other);
                m[k].push(...items);
            }
            export function insert<T, K extends keyof T>(m: Columns<T>, k: K, item: T[K]): void {
                const at: [number, number] = [0, 0];
                m[k].splice(...at, item);
            }
            export function extend<T, K extends keyof T>(m: Columns<T>, k: K, items: T[K][]): void {
                m[k].push(...items);
            }
            export function replace<T, K extends keyof T>(m: Columns<T>, k: K, args: [number, number, T[K]]): void {
                m[k].splice(...args);
            }
            export function forward<T, K extends keyof T>(m: Columns<T>, k: K, item: T[K]): void {
                const empty: [] = [];
                append<T, K>(m, k, ...empty, item);
            }
            """;
        TypeScriptLibrary[] libraries = imported
            ? [await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Columns", [], ("columns.ts", api))] : [];
        var source = (imported
            ? "import { append, prepend, combine, insert, extend, replace, forward, type Columns } from \"Columns/columns.ts\";" : api) + "\n" + """
            interface Row { n: number; text: string }
            const columns: Columns<Row> = { n: [1], text: ["x"] };
            append<Row, "n">(columns, "n", 2);
            prepend<Row, "n">(columns, "n", 0);
            insert<Row, "n">(columns, "n", 7);
            extend<Row, "n">(columns, "n", [3, 4]);
            replace<Row, "n">(columns, "n", [0, 1, 8]);
            const row: Row = { n: 5, text: "ok" };
            const key: keyof Row = row.n === 5 ? "n" : "text";
            forward<Row, keyof Row>(columns, key, row[key]);
            prepend<Row, keyof Row>(columns, key, row[key]);
            combine<Row, "n">(columns, "n", 6, 7);
            console.log(columns.n.join());
            """;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, libraries, [("app.ts", source)]);
        Assert.Equal("5,8,0,1,2,3,4,5,6,7\n", run.StandardOutput.ReplaceLineEndings("\n"));
        var refusal = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts",
            [.. libraries.Select(static library => library.Module)], ("app.ts", source + "\n" + """
            function write(key: keyof Row): void {
                append<Row, keyof Row>(columns, key, "x");
                prepend<Row, keyof Row>(columns, key, "x");
                insert<Row, keyof Row>(columns, key, "x");
                extend<Row, keyof Row>(columns, key, ["x"]);
                replace<Row, keyof Row>(columns, key, [0, 1, "x"]);
                forward<Row, keyof Row>(columns, key, "x");
                combine<Row, keyof Row>(columns, key, row[key], "x");
            }
            """));
        var diagnostics = TypeScriptProjects.Messages(refusal);
        Assert.Equal(7, diagnostics.Length);
        Assert.All(diagnostics, error => Assert.Contains("Writing through a key with different member types",
            error, StringComparison.Ordinal));
        Assert.Null(refusal.Image);
    }

    // spec: CMP-HIL-006(15). Adding an item to a column writes
    // through the same key as assigning to the column itself.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task CheckAnImportedWriteToASelectedList(int number)
    {
        var level = (TestLevel)number;
        var library = await TypeScriptProjects.LibraryAsync(level, "Columns", [], ("columns.ts", """
            export type Columns<T> = { [K in keyof T]: T[K][] };
            export function add<T, K extends keyof T>(columns: Columns<T>, key: K, item: T[K]): void {
                columns[key].push(item);
            }
            """));
        const string source = """
            import { add, type Columns } from "Columns/columns.ts";
            interface Row { n: number; text: string }
            const columns: Columns<Row> = { n: [1], text: ["x"] };
            add<Row, "n">(columns, "n", 2);
            console.log(columns.n.join());
            """;
        var run = await TypeScriptProjects.RunAsync(level, [library], [("app.ts", source)]);
        Assert.Equal("1,2\n", run.StandardOutput.ReplaceLineEndings("\n"));
        var refusal = await TypeScriptProjects.CompileAsync(level, "app", "app.ts", [library.Module],
            ("app.ts", source + "\nfunction write(key: keyof Row): void { add<Row, keyof Row>(columns, key, 'x'); }"));
        Assert.Null(refusal.Image);
        Assert.Contains("Writing through a key with different member types",
            Assert.Single(TypeScriptProjects.Messages(refusal)), StringComparison.Ordinal);

        // No direct call to add can supply the implementation here.
        var indirect = await TypeScriptProjects.CompileAsync(level, "app", "app.ts", [library.Module], ("app.ts", """
            import { add, type Columns } from "Columns/columns.ts";
            interface Row { n: number; text: string }
            const put: <E, K extends keyof E>(m: Columns<E>, k: K, item: E[K]) => void = add;
            function write(columns: Columns<Row>, key: keyof Row): void { put<Row, keyof Row>(columns, key, "x"); }
            """));
        Assert.Null(indirect.Image);
        Assert.Contains("Writing through a key with different member types",
            Assert.Single(TypeScriptProjects.Messages(indirect)), StringComparison.Ordinal);

        // No direct call can select matching array slots on behalf of
        // the alias or the generic function forwarding this record.
        var throughAlias = await TypeScriptProjects.RunAsync(level, [library], [("app.ts", """
            import { add, type Columns } from "Columns/columns.ts";
            interface Row { n: number; text: string }
            const columns: Columns<Row> = { n: [1], text: ["x"] };
            const put: <E, K extends keyof E>(m: Columns<E>, k: K, item: E[K]) => void = add;
            function write<T, K extends keyof T>(m: Columns<T>, key: K, item: T[K]): void {
                const saved = m;
                put<T, K>(saved, key, item);
            }
            write<Row, "n">(columns, "n", 2);
            console.log(columns.n.join());
            """)]);
        Assert.Equal("1,2\n", throughAlias.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A union of keys does not correlate an independent argument
    // with the callback. A read under the unchanged key does.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckTheSelectedCallbackBeforeRunningIt(bool imported)
    {
        const string api = """
            export type Rules<T> = { [K in keyof T]: (value: T[K]) => string };
            export function call<T, K extends keyof T>(rules: Rules<T>, key: K, value: T[K]): string {
                return rules[key](value);
            }
            """;
        TypeScriptLibrary[] libraries = imported
            ? [await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Rules", [], ("rules.ts", api))] : [];
        var source = (imported ? "import { call, type Rules } from \"Rules/rules.ts\";" : api) + "\n" + """
            interface Item { text: string; size: number }
            const item: Item = { text: "key", size: 3 };
            const rules: Rules<Item> = { text: v => v.toUpperCase(), size: v => String(v + 1) };
            const key: keyof Item = item.size === 3 ? "text" : "size";
            console.log(call<Item, keyof Item>(rules, key, item[key]));
            """;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, libraries, [("app.ts", source)]);
        Assert.Equal("KEY\n", run.StandardOutput.ReplaceLineEndings("\n"));
        var refusal = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts",
            [.. libraries.Select(static library => library.Module)],
            ("app.ts", source + "\ncall<Item, keyof Item>(rules, key, 5);"));
        Assert.Null(refusal.Image);
        Assert.Contains("Calling a member through a key with different argument types",
            Assert.Single(TypeScriptProjects.Messages(refusal)), StringComparison.Ordinal);
    }

    // spec: CMP-HIL-006(15). A computed write carries the key of
    // the selected value. Numeric updates carry the new number.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task CheckTheStoredValueThroughImportedGenericCalls(int number)
    {
        var level = (TestLevel)number;
        var library = await TypeScriptProjects.LibraryAsync(level, "Writer", [], ("write.ts", """
            function set<T, K extends keyof T>(to: T, key: K, value: T[K]): void { to[key] = value; }
            export function copy<T, K extends keyof T>(to: T, from: T, key: K): void { set(to, key, from[key]); }
            export function move<T, K extends keyof T>(to: T, from: T, key: K, other: K): void { to[key] = from[other]; }
            export function bump<T extends Record<string, number>, K extends keyof T>(to: T, key: K): void { ++to[key]; }
            """));
        var run = await TypeScriptProjects.RunAsync(level, [library], [("app.ts", """
            import { copy, bump } from "Writer/write.ts";
            const a = { text: "a", n: 1 }, b = { text: "b", n: 2 };
            const key: keyof typeof a = a.n === 1 ? "text" : "n";
            copy(a, b, key);
            const c = { n: 2 };
            bump(c, "n");
            console.log(a.text, a.n, c.n);
            """)]);
        Assert.Equal("b 1 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
        var refusal = await TypeScriptProjects.CompileAsync(level, "app", "app.ts", [library.Module], ("app.ts", """
            import { copy, move, bump } from "Writer/write.ts";
            const a = { text: "a", n: 1 }, b = { text: "b", n: 2 };
            const key: keyof typeof a = a.n === 1 ? "text" : "n";
            move(a, b, key, key === "n" ? "text" : "n");
            const fixed: { readonly n: number } = { n: 1 };
            copy(fixed, fixed, "n");
            const narrow: { n: 1 | 2 } = { n: 2 };
            bump(narrow, "n");
            """));
        Assert.Null(refusal.Image);
        var errors = TypeScriptProjects.Messages(refusal);
        Assert.Equal(3, errors.Length);
        Assert.All(errors, error => Assert.Contains("Select one writable key", error, StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("readonly member 'n'", StringComparison.Ordinal));
    }
}
