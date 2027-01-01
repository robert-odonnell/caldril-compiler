namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ExercismGapTests
{
    // spec: CMP-HIL-005(7). A missing key must reach the test before a string conversion.
    [Fact]
    public async Task RequiredDictionaryLocalCannotDiscardUndefined()
    {
        const string source = """
            const d: Record<string, string> = { a: "b" };
            const value = d["x"];
            console.log(value === undefined);
            """;
        var missing = await Toolchain.RunLevel4Async(source);
        Assert.True(missing.ExitCode == 0, missing.StandardError);
        Assert.Equal("true\n", missing.StandardOutput);

        var run = await Toolchain.RunLevel4Async("""
            const d: Record<string, string | undefined> = { a: "b" };
            const value = d["x"];
            console.log(value === undefined);
            const other: Record<string, string> = { a: "b" };
            console.log(other["x"] === undefined);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\n", run.StandardOutput);
    }

    // spec: 03-profile.html §§5–6. Global match is greedy. padEnd pads each
    // element independently, even on the two short columns of a rectangle.
    [Fact]
    public async Task ColumnBoundariesSurviveSeparatePadding()
    {
        var run = await Toolchain.RunLevel4Async("""
            const columns = ["ab", "cd", "e", "f"];
            console.log(columns.map(x => x.padEnd(2, " ")).join("|"));
            const width = 4;
            const chunks = columns.join("").match(new RegExp(`.{1,${width}}`, "g")) ?? [];
            console.log(chunks.map(x => x.padEnd(width, ".")).join("|"));
            """);
        Assert.Equal("ab|cd|e |f \nabcd|ef..\n", run.StandardOutput);
    }

    // spec: 03-profile.html §3, §7 Q3. The narrowed view is checked on use.
    [Fact]
    public async Task GuardAndInstanceOfReadOnlyTheirOwnBranch()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Base { n: number }
            interface Child extends Base { label: string }
            class C { n = 1; label = "class"; }
            function child(v: Base): v is Child { return v.n > 0; }
            function read(v: Base): string {
              if (child(v)) return v.label;
              else return String(v.n);
            }
            function byClass(v: Base): string { return v instanceof C ? v.label : String(v.n); }
            const item: Child = { n: 1, label: "literal" };
            console.log(read(item), read({n: 0}), read(new C()), byClass(new C()), byClass(item));
            """);
        Assert.Equal("literal 0 class class 1\n", run.StandardOutput);
    }

    // spec: 03-profile.html §3, §7 Q3. A boolean alone establishes no fields.
    [Fact]
    public async Task FalsePromiseTrapsBeforeReadingAMissingField()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            interface Base { n: number }
            interface Child extends Base { extra: number }
            function lie(x: Base): x is Child { return true; }
            function consume(x: Base): number {
              console.log(lie(x));
              if (lie(x)) return x.extra;
              return x.n;
            }
            console.log(consume({ n: 2 }));
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PredicateHolds", run.StandardError);
        // spec: CMP-HIL-001(1). Level 3 checks the first call before console can print it.
        Assert.Empty(run.StandardOutput);
        Assert.Contains("TypeMismatch", run.StandardError);
    }

    // spec: 03-profile.html §3, §7 Q3. Equal storage cannot prove a literal tag.
    [Theory]
    [InlineData("p")]
    [InlineData("box.p")]
    [InlineData("items[0]")]
    public async Task CheckTagBeforePassingTheNarrowedView(string reference)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface Parent { id: number }
            interface A extends Parent { tag: "a" }
            interface B extends Parent { tag: "b" }
            function lie(p: Parent): p is A { return true; }
            function use(a: A): number { return a.id; }
            function narrow(p: Parent, box: {p: Parent}, items: Parent[]): number {
              return lie({{reference}}) ? use({{reference}}) : -1;
            }
            const b: B = { tag: "b", id: 0 };
            console.log(narrow(b, {p: b}, [b]));
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PredicateHolds", run.StandardError);
        Assert.Contains("TypeMismatch", run.StandardError);
    }

    // spec: 03-profile.html §§3,6. The array arm carries its exact element
    // witness through recursion and the scalar overload appends one item.
    [Fact]
    public async Task RecursiveReductionReadsTheStampedArray()
    {
        var run = await Toolchain.RunLevel4Async("""
            function visit<A, T extends (A | A[])[]>(xs: T): A[] {
              return xs.reduce((out: A[], x) => Array.isArray(x)
                ? out.concat(visit(x)) : out.concat(x), []);
            }
            const xs: (number | number[])[] = [1, [2,3], 4];
            console.log(visit<number, (number | number[])[]>(xs).join(","));
            """);
        Assert.Equal("1,2,3,4\n", run.StandardOutput);
    }

    // spec: 03-profile.html §6. A nested array is tested at the declared layer.
    [Fact]
    public async Task GenericInnerArrayKeepsItsElement()
    {
        var run = await Toolchain.RunLevel4Async("""
            function first<T>(item: T | T[][], fallback: T): T {
              return Array.isArray(item) ? item.at(0)?.at(0) ?? fallback : item;
            }
            console.log(first<number>([[7]], 1), first<string>("ok", ""));
            """);
        Assert.Equal("7 ok\n", run.StandardOutput);
    }

    // spec: CMP-HIL-004(5), CMP-HIL-009(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task WritableArrayConstraintCannotBroadenAnAlias(int level)
    {
        const string source = """
            function append<T extends (number | string)[]>(xs: T): void { xs.push("bad"); }
            const xs: number[] = [1];
            append(xs);
            """;
        var result = await Toolchain.CompileAtLevelAsync(new(level, Path.Combine(AppContext.BaseDirectory, "typescript")), source);
        Assert.False(result.Succeeded);
        var refused = Assert.Single(result.Diagnostics.Items, d => d.Rule == "profile-assignability");
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, refused.Refusal);
        Assert.Equal(source.IndexOf("append(xs)", StringComparison.Ordinal), refused.Span.Start);
        Assert.Contains("both would be one array", refused.Message, StringComparison.Ordinal);
        Assert.Contains("what is written through the second type could be wrong for the first", refused.Message, StringComparison.Ordinal);
        Assert.Contains("readonly", refused.Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-009(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task FreshArrayUsesThePresentPropertyType(int level)
    {
        var run = await Toolchain.RunAtLevelAsync(new(level, Path.Combine(AppContext.BaseDirectory, "typescript")), """
            interface S { items?: (string | number)[] }
            const s: S = { items: [1] };
            if (s.items) {
              const ys: (number | string)[] = s.items;
              ys.push("a");
              console.log(ys.length, s.items[0] ?? 0, s.items[1] ?? "missing");
            }
            """);
        Assert.Equal("2 1 a\n", run.StandardOutput);
    }

    // spec: CMP-HIL-004(5), CMP-HIL-009(1)
    [Theory]
    [InlineData("{ items: Wide }", "v.items", "{ items: xs }")]
    [InlineData("[Wide]", "v[0]", "[xs]")]
    [InlineData("Map<string, Wide>", "v.get('x')?", "new Map<string, number[]>([['x', xs]])")]
    [InlineData("() => Wide", "v()", "() => xs")]
    public async Task WritableArrayConstraintFollowsTheItem(string bound, string access, string argument)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, $$"""
            type Wide = (number | string)[];
            function append<T extends {{bound}}>(v: T) { {{access}}.push("bad"); }
            const xs: number[] = [1];
            append({{argument}});
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Rule == "profile-assignability");
    }

    // spec: CMP-HIL-004(5), CMP-HIL-009(1)
    [Fact]
    public async Task ReadOnlyUseAndMatchingStorageKeepTheArray()
    {
        var run = await Toolchain.RunLevel4Async("""
            function size<T extends (number | string)[]>(xs: T) { return xs.length; }
            function first<T extends readonly (number | string)[]>(xs: T) { return xs[0] ?? 0; }
            function append<T extends (number | string)[]>(xs: T) { xs.push("ok"); }
            const narrow: number[] = [1];
            const wide: (number | string)[] = [1];
            append(wide);
            console.log(size(narrow), first(narrow), wide.join());
            """);
        Assert.Equal("1 1 1,ok\n", run.StandardOutput);
    }
}
