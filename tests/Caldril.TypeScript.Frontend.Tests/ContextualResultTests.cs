using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ContextualResultTests
{
    [Fact]
    public async Task FreshResultsUseTheDeclaredMemberAndPreserveExistingReferences()
    {
        const string source = """
            interface Row { readonly tag: "row"; readonly next: string | undefined; readonly values: readonly number[] }
            interface End { readonly tag: "end"; readonly count: number }
            type Step = Row | End;
            const values = [2];
            async function result(flag: boolean): Promise<Step> {
              return flag ? { tag: "row", next: undefined, values } : { tag: "end", count: 7 };
            }
            function make<T>(value: T): () => { readonly value: T } | End {
              const end: End = { tag: "end", count: 5 };
              return () => values.length > 0 ? { value } : end;
            }
            function maybe(flag: boolean): Row | undefined {
              return flag ? { tag: "row", next: undefined, values } : undefined;
            }
            async function absent(flag: boolean): Promise<Row | undefined> {
              return flag ? { tag: "row", next: undefined, values } : undefined;
            }
            const text: (n: number) => number | string = () => 7;
            const choose: ((b: boolean) => Step) | undefined =
              b => b ? { tag: "row", next: undefined, values } : { tag: "end", count: 7 };
            const page: Row = await Promise.resolve<Row>({ tag: "row", next: undefined, values });
            const row = await result(true);
            const end = await result(false);
            values.push(4);
            if (row.tag === "row" && end.tag === "end") console.log(`${row.next} ${row.values[1]} ${end.count}`);
            console.log(page.values === values, maybe(false) === undefined, (await absent(false)) === undefined, text(0), choose(true).tag);
            const step = make(8)();
            if ("value" in step) console.log(step.value);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("undefined 4 7\ntrue true true 7 row\n8\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AMethodBuildsItsClosureAtTheFunctionPropertysResultType()
    {
        const string source = """
            interface Cell { n: number; read: () => number | string }
            const cell: Cell = { n: 7, read() { return this.n; } };
            const read = cell.read;
            cell.n = 8;
            console.log(cell.read(), read === cell.read);
            try { read(); } catch (e) { console.log(e instanceof TypeError); }
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("8 true\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The stored closures
    // have the same explicit parameter and result slots as their indirect calls.
    [Fact]
    public async Task FreshMethodsMatchTheFunctionPropertyCallSlots()
    {
        const string source = """
            interface Cell { read: (x: number) => number; write: (x: number) => void }
            let written = 0;
            const cell: Cell = {
              read() { return 7; },
              write(x) { written = x; return x; }
            };
            cell.write(3);
            console.log(cell.read(9), written);
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, string.Join(Environment.NewLine, compilation.Diagnostics.Items));
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(compilation.Image!));
        var calls = image.Functions.SelectMany(function => function.Body.IndirectCalls)
            .Where(call => call.Kind == IndirectCallDispatchKind.Closure).ToArray();
        Assert.Equal(2, calls.Length);
        Assert.Equal(2, image.Closures.Length);
        foreach (var closure in image.Closures)
        {
            var body = image.Functions[(int)closure.Body.Value].Signature;
            // Both calls take a number. A body that returns nothing useful returns what the other does.
            Assert.Contains(calls, call => call.Signature.ReturnType == body.ReturnType &&
                call.Signature.Parameters.Select(static parameter => parameter.Type)
                    .SequenceEqual(body.Parameters.Skip(1).Select(static parameter => parameter.Type)));
        }
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(FreshMethodsMatchTheFunctionPropertyCallSlots), []);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("7 3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("async function get(): Promise<W> { return r; }")]
    [InlineData("const get: () => W = () => r;")]
    [InlineData("function get(ok: boolean): W | undefined { return ok ? r : undefined; }")]
    public async Task AnExistingReadonlyValueCannotBecomeWritable(string body)
    {
        var compilation = await Toolchain.CompileAsync("interface R { readonly amount: number } interface W { amount: number } " +
            "const r: R = { amount: 2 }; " + body);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Matches("readonly") && d.Matches("writable"));
    }

    [Fact]
    public async Task ReduceBuildsTheInitialPairAtTheElementTupleType()
    {
        const string source = """
            const pairs: readonly [string, number][] = [["elm", 3], ["ash", 5]];
            const largest = pairs.reduce((best, next) => next[1] > best[1] ? next : best, ["none", 0]);
            console.log(`${largest[0]} ${largest[1]}`);
            """;
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("ash 5\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
