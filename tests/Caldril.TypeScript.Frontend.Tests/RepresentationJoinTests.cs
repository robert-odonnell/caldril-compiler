namespace Caldril.TypeScript.Frontend.Tests;

public sealed class RepresentationJoinTests
{
    [Fact]
    public async Task NullishSelectionPreservesTheStampedElementType()
    {
        const string source = """
            interface Copy { branch: string }
            interface Book extends Copy { title: string }
            class Shelf<T extends Copy> {
              pick(items: T[], branch: string): T {
                return items.find(c => c.branch === branch) ?? items[0];
              }
            }
            const books: Book[] = [{ branch: "a", title: "first" }, { branch: "b", title: "second" }];
            function choose<T>(x: T, y: T): T { return x ?? y; }
            console.log(choose<string | undefined>(undefined, "found"));
            const shelf = new Shelf<Book>();
            console.log(shelf.pick(books, "b").title + " " + (shelf.pick(books, "other") === books[0]));
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("found\nsecond true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ConditionalBuildsTheFreshBranchAsItsUnionMember()
    {
        const string source = """
            type Json = { kind: "null" } | { kind: "text", value: string };
            function label(json: Json): string {
              return json.kind === "text" ? json.value : json.kind;
            }
            function run(json: Json, flag: boolean): void {
              const left = flag ? ({ kind: "null" } as const) : json;
              const right = flag ? json : ({ kind: "null" } as const);
              console.log(label(left) + " " + label(right) + " " + ((flag ? right : left) === json));
            }
            run({ kind: "text", value: "hello" }, true);
            run({ kind: "text", value: "hello" }, false);
            """;
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("null hello true\nhello null true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task SpreadKeepsElementAndClosureIdentityAcrossViews()
    {
        const string source = """
            interface Column { title: string; readonly value: (n: number, i: number) => string; width?: number }
            const columns = [{ title: "x", value: (n: number) => String(n) }];
            const same: { title: string; value: (n: number) => string }[] = columns;
            const copy: Column[] = [...columns];
            copy[0].width = 6;
            console.log(same === columns, copy[0] === columns[0], columns[0].value === copy[0].value);
            console.log(copy[0].value(42, 1) + " " + copy[0].width);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true true true\n42 6\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task EmptyNestedLiteralsUseTheirResolvedContainingSlots()
    {
        const string source = """
            const rows = [[], ["west"], []];
            rows[0].push("east");
            const cube = [[[]], [["north"]]];
            cube[0][0].push("south");
            const boxes = [{ items: [] }, { items: [7] }];
            boxes[0].items.push(8);
            console.log(cube[0][0][0] + " " + boxes[0].items[0]);
            const box: { items: number[] } = { items: [] };
            box.items.push(7);
            console.log(rows[0][0] + " " + rows[1][0] + " " + rows[2].length + " " + box.items[0]);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("south 8\neast west 0 7\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("const rows = [[]]; console.log(rows.length);", "1\n")]
    [InlineData("const box = { items: [] }; console.log(box.items.length);", "0\n")]
    public async Task NestedArraysWithoutElementsAreBuilt(string source, string output)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(output, run.StandardOutput);
    }

    // spec: TS-VALUE-011(21)
    [Fact]
    public async Task ACallbackWrittenThroughACopiedArrayStopsUnderTheFirstType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Column { value: (n: number, i: number) => string }
            const rows = [{ value: (n: number) => String(n) }];
            const columns: Column[] = [...rows];
            for (const c of columns) c.value = (n, i) => `${n}-${i}`;
            console.log(columns[0].value(1, 2)); console.log(rows[0].value(3));
            """, expectedTrap: "TypeMismatch");
        Assert.Equal("1-2\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Contains("expected Function", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenericUnionParameterAcceptsTheOriginalArrayAndAFreshSpread()
    {
        const string setup = """
            function count<T>(xs: (T | number)[]): number { return xs.length; }
            const xs: (number | string)[] = [1, "two"];
            """;
        var run = await Toolchain.CompileAndRunAsync(setup + "\n" + """
            console.log(count<string>(xs));
            console.log(count<string>([...xs]));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\n2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task FreshUnionBranchesCheckTheirAliasedProperties()
    {
        var result = await Toolchain.CompileAsync("""
            type Json = { kind: "value"; child: { x: number } } | { kind: "none" };
            function pick(flag: boolean, json: Json, child: { readonly x: number }): void {
              const result = flag ? ({ kind: "value", child } as const) : json;
              if (result.kind === "value") result.child.x = 1;
            }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, static d => d.ExternalCode == "TS2540" && d.Message == "Cannot assign to 'x' because it is a read-only property.");
    }

    // Literals of different members, combined without a declared type, are each
    // built as their member of the union TypeScript infers, where a name one of them omits reads as absent.
    [Fact]
    public async Task LiteralsOfDifferentMembersShareTheirInferredUnion()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const rows = [{ foo: 0 }, { bar: 1 }];
            console.log(rows[0].foo, rows[1].bar, rows[0].bar);
            for (const row of rows) console.log(row.foo ?? "none", row.bar ?? "none");
            rows.push({ foo: 5 });
            console.log(rows.length, rows[2].foo);
            const partial = [{ id: 1 }, { id: 2, note: "n" }];
            console.log(partial[1].note, partial[0].note === undefined);
            function pick(first: boolean) { if (first) return { a: 1 }; return { b: "x" }; }
            console.log(pick(true).a, pick(false).b, pick(true).b);
            const choose = (first: boolean) => first ? { a: 1 } : { b: 2 };
            console.log(choose(false).b);
            const table = { rows: [{ id: 1, tags: [{ k: "t" }, { v: 2 }] }, { id: 2, sub: { y: "s" } }], size: 2 };
            console.log(table.rows[0].tags?.[1].v, table.rows[1].sub?.y);
            const three = [{ a: 1 }, { b: "x" }, {}];
            console.log(three[1].b, three[2].a);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0 1 undefined\n0 none\nnone 1\n3 5\nn true\n1 x undefined\n2\n2 s\nx undefined\n", run.StandardOutput);
    }

    // The left of `??` offers its type, and the literal on the right may have another.
    [Fact]
    public async Task ACoalescedLiteralCanBeAnotherMember()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { name: string; size: number; }
            function pick(value: Named | null) { return value ?? { code: 2 }; }
            const missing = pick(null), present = pick({ name: "n", size: 1 });
            if ("code" in missing) console.log(missing.code);
            if ("name" in present) console.log(present.name);
            function named(value: Named | null) { const held = value ?? { name: "d", size: 5 }; return held.name; }
            console.log(named(null));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\nn\nd\n", run.StandardOutput);
    }
}
