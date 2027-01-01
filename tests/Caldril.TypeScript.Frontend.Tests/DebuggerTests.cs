using System.Text.RegularExpressions;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// What `caldril-debug` shows of a TypeScript program compiled with --debug, and where its steps stop.
public sealed class DebuggerTests
{
    // spec: VM-DIAG-013(8), CMP-DRIVER-005(12)
    [Fact]
    public async Task ATypeScriptValueReadsAsTheProgramWritesIt()
    {
        var shown = await PromptAsync("""
            class Base<T> { constructor(public first: T) {} }
            class Point extends Base<number> { #hidden = "h"; y = 0.1 + 0.2; next?: Point; }
            class Bad extends Error { code = 4; }
            interface Options { size?: number; name: string | null }
            const key = { id: 1 };
            function show(union: string | number, bad: unknown, none: string | undefined, zero: string | null): number {
              const point = new Point(7);
              const list: (number | string)[] = [1, "two"];
              const pair: [number, boolean] = [1, true];
              const options: Options = { name: null };
              const ages = new Map<string, number>([["ann", 40]]);
              const byKey = new Map([[key, new Set([3])]]);
              const removed = new Set([1, 2, 3]);
              removed.delete(2);
              const counts: Record<string, number> = { a: 1 };
              const big = 12345678901234567890n;
              const double = (n: number) => n * 2;
              const when = new Date(0);
              const settled = Promise.resolve("ok");
              const waiting = new Promise<number>(() => {});
              return double(list.length);
            }
            show(5, new Bad("no"), undefined, null);
            """, """
            break app.ts:21
            run
            info locals
            print point
            print ages
            print byKey[0].value
            print options
            print counts.a
            print waiting
            """);
        void Has(string line) => Assert.Contains(line + "\n", shown, StringComparison.Ordinal);
        Has("arg union: string | number 5");
        Has("arg bad: unknown Bad: no");
        Has("arg none: string | undefined undefined");
        Has("arg zero: string | null null");
        Has("let point: Point Point { first: 7, #hidden: \"h\", y: 0.30000000000000004, next: undefined }");
        Has("let list: (string | number)[] [1, \"two\"]");
        Has("let pair: [number, boolean] [1, true]");
        Has("let options: Options { name: null }");          // `size` is not there
        Has("let ages: Map<string, number> Map(1) { \"ann\" => 40 }");
        Has("let removed: Set<number> Set(2) { 1, 3 }");
        Has("let counts: Record<string, number> { a: 1 }");
        Has("let big: bigint 12345678901234567890n");
        Has("let when: Date 1970-01-01T00:00:00.000Z");
        Has("let settled: Promise<string> Promise { \"ok\" }");
        Has("let waiting: Promise<number> Promise { <pending> }");
        Has("    y: number 0.30000000000000004");            // print point expands it
        Has("    \"ann\": number 40");
        Has("    [0]: number 3");
        Has("    name: string | null null");
        Has("counts.a: number 1");
        Has("    state: string \"pending\"");
    }

    // VM-FIBER-006(7), VM-FIBER-011(8), VM-DIAG-013(8). Each async worker
    // exits before its caller gets the promise. Inspection leaves both faults unjoined.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PromisesKeepTheirOutcomesAfterTheirWorkersExit(bool levelFour)
    {
        var shown = await PromptAsync("""
            async function done(): Promise<number> { return 12.5; }
            async function empty(): Promise<void> {}
            async function fail(): Promise<string> { throw new Error("broken"); }
            function show(): number {
              const waiting = new Promise<number>(() => {});
              const settled = Promise.resolve("ok");
              const value = done();
              const nothing = empty();
              const failed = fail();
              const rejected = Promise.reject(new Error("bad"));
              const ages = new Map<string, number>([["ann", 40]]);
              const when = new Date(0);
              const options: { name: string | null; size?: number } = { name: null };
              return 1;
            }
            show();
            """, """
            break app.ts:14
            run
            info locals
            print waiting
            print value
            print nothing
            print failed
            print rejected
            continue
            """, levelFour ? TestLevel.Level4 : TestLevel.Level3);
        void Has(string line) => Assert.Contains(line + "\n", shown, StringComparison.Ordinal);
        Has("let waiting: Promise<number> Promise { <pending> }");
        Has("    state: string \"pending\"");
        Has("let settled: Promise<string> Promise { \"ok\" }");
        Has("let value: Promise<number> Promise { 12.5 }");
        Has("    state: string \"fulfilled\"");
        Has("    value: number 12.5");
        Has("let nothing: Promise<void> Promise { undefined }");
        Has("    value: undefined undefined");
        Has("let failed: Promise<string> Promise { <rejected> Error: broken }");
        Has("    state: string \"rejected\"");
        Has("    reason: Error Error: broken");
        Has("    reason: Error Error: bad");
        Has("let ages: Map<string, number> Map(1) { \"ann\" => 40 }");
        Has("let when: Date 1970-01-01T00:00:00.000Z");
        Has("{ name: null }");
        Has("trap Caldril.TypeScript.Runtime.Error: broken");
        Has("(1 more unjoined fault)");
    }

    // VM-FIBER-005(7), VM-DIAG-013(7). Only the program's await converts the view.
    [Fact]
    public async Task InspectingAViewLeavesItsResultForTheFirstAwait()
    {
        var shown = await PromptAsync("""
            async function show(): Promise<number> {
              const stored = Promise.resolve(32);
              const view: Promise<unknown> = stored;
              const before = 7;
              const observed = await view;
              return before;
            }
            void show();
            """, "break app.ts:4\nbreak app.ts:6\nrun\nprint view\nprint view\ncontinue\nprint view\n", TestLevel.Level3);
        Assert.Equal(2, Regex.Count(shown, @"Promise \{ <fulfilled> \}"));
        Assert.Contains("let view: Promise<unknown> Promise { 32 }", shown, StringComparison.Ordinal);
    }

    // VM-DIAG-013(8). HIL can reject with a value wrapped by the runtime.
    [Fact]
    public async Task ARejectionShowsTheThrownValue()
    {
        var shown = await PromptAsync("""
            function show(): number {
              const rejected = Promise.reject("reason");
              return 0;
            }
            show();
            """, "break app.ts:3\nrun\nprint rejected\n", TestLevel.Level4);
        Assert.Contains("Promise { <rejected> \"reason\" }", shown, StringComparison.Ordinal);
        Assert.Contains("    reason: string \"reason\"", shown, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-013(8)
    [Fact]
    public async Task AByteViewShowsItsElements()
    {
        var shown = await PromptAsync("""
            function show(bytes: Uint8Array): number {
              const part = bytes.subarray(1, 3);
              const none = new Uint8Array(0);
              const floats = new Float32Array([1.5, -2]);
              const wide = new BigUint64Array([18446744073709551615n]);
              const signed = new BigInt64Array(wide.buffer);
              const all = bytes.buffer;
              const view = new DataView(bytes.buffer, 2);
              return part.length + none.length + floats.length + signed.length + all.byteLength + view.byteLength;
            }
            show(new Uint8Array([1, 2, 255, 4]));
            """, "break app.ts:9\nrun\ninfo locals\nprint bytes\nprint part[1]\n");
        void Has(string line) => Assert.Contains(line + "\n", shown, StringComparison.Ordinal);
        Has("arg bytes: Uint8Array<ArrayBufferLike> Uint8Array(4) [1, 2, 255, 4]");
        Has("let part: Uint8Array<ArrayBufferLike> Uint8Array(2) [2, 255]");
        Has("let none: Uint8Array<ArrayBuffer> Uint8Array(0) []");
        Has("let floats: Float32Array<ArrayBuffer> Float32Array(2) [1.5, -2]");
        Has("let wide: BigUint64Array<ArrayBuffer> BigUint64Array(1) [18446744073709551615n]");
        Has("let signed: BigInt64Array<ArrayBuffer> BigInt64Array(1) [-1n]");
        Has("let all: ArrayBufferLike ArrayBuffer(4) [1, 2, 255, 4]");
        Has("let view: DataView<ArrayBufferLike> DataView(2) [255, 4]");
        Has("    [2]: number 255");
        Has("part[1]: number 255");
    }

    // spec: VM-DIAG-012(13)
    [Fact]
    public async Task AStepThroughAGeneratorStopsOnItsLinesAndItsCallers()
    {
        const string source = """
            function* count(limit: number): Generator<number> {
              let at = 0;
              while (at < limit) {
                yield at;
                at++;
              }
            }
            function sum(): number {
              let total = 0;
              for (const each of count(2)) {
                total += each;
              }
              return total;
            }
            sum();
            """;
        // The binding of each on the loop line is itself a source position.
        var over = await PromptAsync(source, "break app.ts:10\nrun\nnext\nnext\nnext\nnext\n");
        Assert.Equal(["sum 11", "sum 10", "sum 11", "sum 13"], Stops(over));
        // Making the generator runs none of its lines; a yield goes back to the loop, and the
        // next step into it goes on from there.
        var into = await PromptAsync(source, "break app.ts:10\nrun\nstep\nstep\nstep\nbt\nstep\nstep\nstep\nstep\nstep\nstep\n");
        Assert.Equal(["count 2", "count 3", "count 4", "sum 10", "sum 11", "count 4", "count 5", "count 3", "count 4"], Stops(into));
        Assert.Matches(@"#0 count  app\.ts:4:\d+ .*\n  #1 sum  app\.ts:10:", into);
    }

    // The stops a session reports after its first, as `function line`.
    private static string[] Stops(string output) =>
        [.. Regex.Matches(output, @"^(?:\(caldril-debug\) )?(?:breakpoint \d+, )?(\S+) at app\.ts:(\d+):\d+$",
            RegexOptions.Multiline).Skip(1).Select(static stop => $"{stop.Groups[1].Value} {stop.Groups[2].Value}")];

    private const string AsyncProgram = """
        async function add(n: number): Promise<number> {
          const one = await Promise.resolve(1);
          return n + one;
        }
        async function fail(): Promise<void> {
          await Promise.resolve();
          throw new Error("no");
        }
        async function outer(): Promise<number> {
          const a = await add(1);
          const b = await add(a);
          try {
            await fail();
          } catch {
            console.log("caught");
          }
          return a + b;
        }
        void outer();
        """;

    // spec: VM-DIAG-012(13)
    [Fact]
    public async Task AStepOverAnAwaitStaysInItsFunction()
    {
        var next = await PromptAsync(AsyncProgram, "break app.ts:10\nrun\nnext\nnext\nnext\nnext\n", TestLevel.Level3);
        Assert.Equal(["outer 11", "outer 13", "outer 15", "outer 17"], Stops(next));
        var step = await PromptAsync(AsyncProgram, "break app.ts:10\nrun\nstep\nstep\nstep\nstep\n", TestLevel.Level3);
        Assert.Equal(["add 2", "add 3", "outer 10", "outer 11"], Stops(step));
        var finish = await PromptAsync(AsyncProgram, "break app.ts:3\nrun\nfinish\n", TestLevel.Level3);
        Assert.Equal(["outer 10"], Stops(finish));
    }

    // spec: VM-DIAG-011(8)
    [Fact]
    public async Task ACallStackGoesOnThroughTheFunctionsThatAwait()
    {
        var shown = await PromptAsync(AsyncProgram, "break app.ts:3\nbreak app.ts:7\nrun\nbt\nframe 1\ninfo locals\ncontinue\ncontinue\nprint b\nbt\nframe 1\nprint b\n", TestLevel.Level3);
        Assert.Matches(@"#0 add  app\.ts:3:\d+ .*\n  #1 outer  app\.ts:10:", shown);
        Assert.Matches(@"#0 fail  app\.ts:7:\d+ .*\n  #1 outer  app\.ts:13:", shown);
        Assert.Contains("let b: number 3", shown, StringComparison.Ordinal);   // the caller's variable, in its frame
        Assert.DoesNotContain("<>", shown, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-012(13)
    [Fact]
    public async Task AStepIntoAMethodStopsInTheCallbackItRuns()
    {
        const string source = """
            function run(list: number[]): number {
              const more = list.map(each => {
                return each + 1;
              });
              return more.length;
            }
            run([1, 2]);
            """;
        var shown = await PromptAsync(source, "break app.ts:2\nrun\nstep\nbt\nstep\nstep\nstep\n");
        Assert.Equal(["(anonymous) 3", "(anonymous) 3", "run 2", "run 5"], Stops(shown));
        Assert.Matches(@"#0 \(anonymous\) .*\n  #1 Array\.map .*\n  #2 run  app\.ts:2:", shown);
        Assert.Equal(["run 5"], Stops(await PromptAsync(source, "break app.ts:2\nrun\nnext\n")));
    }

    // spec: RMOD-ORIGINS-001(3), CONTRACT-HOST-006(5)
    [Fact]
    public async Task TheLinkedFileAndItsLibraryStayVisibleWhileStepping()
    {
        const string source = """
            export function plus(value: number): number {
              const more = value + 1;
              return more;
            }
            """;
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Parts", [], ("parts.ts", source));
        var shown = await PromptAsync("""
            import { plus } from "Parts/parts.ts";
            console.log(plus(41));
            """, "break Parts/parts.ts:2\nrun\ninfo modules\nstepi\ncontinue\n", library: (parts, "parts.ts", source));
        Assert.Contains("plus at parts.ts:2", shown, StringComparison.Ordinal);
        Assert.Contains("0: app", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("1: Parts", shown, StringComparison.Ordinal);
        Assert.Contains("Parts!plus", shown, StringComparison.Ordinal);
        Assert.Contains("42", shown, StringComparison.Ordinal);
    }

    // spec: RMOD-ORIGINS-001, VM-DIAG-013(8)
    [Fact]
    public async Task AnIsolateHelperHasItsCallersOriginOnlyWhenItIsNotShared()
    {
        const string source = """
            export function query(): string {
              return runIsolated(() => request("word"), { onRequest: text => text });
            }
            """;
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Parts", [], ("parts.ts", source));
        foreach (var shared in new[] { false, true })
        {
            var client = """
                import { query } from "Parts/parts.ts";
                console.log(query());
                """ + (shared ? "\nconsole.log(runIsolated(() => request(\"more\"), { onRequest: text => text }));" : "");
            var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts",
                [parts.Module], ("app.ts", client));
            Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
            var helper = Assert.Single(compiled.Image!.Functions, f => f.Identity.Name == "runIsolated.answer");
            var owner = Assert.IsType<SymbolOwnerIdentity.Namespace>(helper.Identity.Owner);
            if (shared) Assert.Empty(owner.Path.Segments);
            else Assert.Equal("Parts/parts.ts", Assert.Single(owner.Path.Segments));
        }
    }

    private static async Task<string> PromptAsync(string source, string commands, TestLevel level = TestLevel.Level4,
        (TypeScriptLibrary Object, string File, string Text)? library = null)
    {
        using var directory = TestDirectories.Create("debugger");
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "app.ts"), source);
        if (library is { } linked)
        {
            var path = Directory.CreateDirectory(Path.Combine(directory.FullName, linked.Object.Name));
            await File.WriteAllTextAsync(Path.Combine(path.FullName, linked.File), linked.Text);
        }
        var file = new TypeScriptSourceFile("app.ts", source);
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var project = new TypeScriptProject("app", [file], file.Path,
            library is { } input ? [input.Object.Module] : []) { RuntimeLibrary = runtime, Debug = true };
        var compilation = TypeScriptProjects.Compile(level, project);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var bytes = ModuleContentDigest.Serialize(compilation.Image!);
        var modulePath = Path.Combine(directory.FullName, "app.rmod");
        await File.WriteAllBytesAsync(modulePath, bytes);
        await File.WriteAllTextAsync(Path.ChangeExtension(modulePath, ".rdbg"), compilation.DebugNames!.Render(bytes));
        return (await Toolchain.RunDebugToolAsync(modulePath, commands)).StandardOutput.ReplaceLineEndings("\n");
    }
}
