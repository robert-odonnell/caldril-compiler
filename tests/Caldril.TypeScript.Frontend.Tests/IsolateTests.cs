namespace Caldril.TypeScript.Frontend.Tests;

// Isolates use runIsolated and request. The WebAssembly VM runs the same kept modules.
public sealed class IsolateTests
{
    private static async Task<ToolRun> RunAsync(string main, (string Path, string Text)[] files, string test, string? expectedTrap = null, bool grantClock = false)
    {
        var compiled = await Toolchain.CompileProjectAsync("main.ts", [("main.ts", main), .. files]);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        return await Toolchain.RunImageAsync(compiled.Image!, test, [], expectedTrap: expectedTrap, grantClock: grantClock, grantSpawn: true);
    }

    private static async Task PrintsAsync(string expected, string main, (string Path, string Text)[] files, string test)
    {
        var run = await RunAsync(main, files, test);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected.ReplaceLineEndings("\n") + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public Task CopiesTextNumbersAndBooleansAndStartsWithFreshModuleState() => PrintsAsync("""
        part 2 true 1
        part 3 true 1
        main 0
        """, """
        import { build, count } from "./part";
        const name = "part";
        let size = 2;
        function later(): number { return size; }
        function run(flag: boolean): string {
            return runIsolated(() => build(name, size, flag));
        }
        console.log(run(true));
        size = later() + 1;
        console.log(run(true));
        console.log("main " + count());
        """, [("part.ts", """
        let built = 0;
        export function count(): number { return built; }
        export function build(name: string, size: number, flag: boolean): string {
            built++;
            return `${name} ${size} ${flag} ${built}`;
        }
        """)], nameof(CopiesTextNumbersAndBooleansAndStartsWithFreshModuleState));

    [Fact]
    public Task ReturnsOnceAPromiseSettles() => PrintsAsync("""
        a-b
        late
        """, """
        async function piece(text: string): Promise<string> { await Promise.resolve(); return text; }
        const first = "a";
        console.log(runIsolated(async () => (await piece(first)) + "-" + (await piece("b"))));
        try {
            runIsolated(async () => { await piece(""); throw new Error("late"); });
        } catch (error) {
            console.log(error instanceof Error ? error.message : "?");
        }
        """, [], nameof(ReturnsOnceAPromiseSettles));

    // onRequest runs in the caller, with the caller's grants and state, and runs isolates of its own.
    [Fact]
    public Task RequestsNestTwoDeepAndEachReachesItsOwnCaller() => PrintsAsync("""
        root: middle
        root: leaf wants 7
        middle[leaf[seven]]
        """, """
        function leaf(n: number): string { return "leaf[" + request("leaf wants " + n) + "]"; }
        function middle(): string {
            const start = request("middle");
            return start + "[" + runIsolated(() => leaf(7), { onRequest: q => request(q) }) + "]";
        }
        function answer(text: string): string {
            console.log("root: " + text);
            return text === "middle" ? "middle" : "seven";
        }
        console.log(runIsolated(() => middle(), { grants: ["spawn"], onRequest: answer }));
        """, [], nameof(RequestsNestTwoDeepAndEachReachesItsOwnCaller));

    [Fact]
    public Task AFailureReachesTheRootWithItsMessageFromEachDepth() => PrintsAsync("""
        no such part
        no such part
        refused: q
        refused: q, seen by the child
        """, """
        function inner(): string { throw new Error("no such part"); }
        function message(run: () => string): string {
            try { return run(); } catch (error) { return error instanceof Error ? error.message : "?"; }
        }
        console.log(message(() => runIsolated(() => inner())));
        console.log(message(() => runIsolated(() => runIsolated(() => inner()), { grants: ["spawn"] })));
        const refuse = (q: string): string => { throw new Error("refused: " + q); };
        console.log(message(() => runIsolated(() => request("q"), { onRequest: refuse })));
        console.log(runIsolated(() => message(() => request("q")) + ", seen by the child", { onRequest: refuse }));
        """, [], nameof(AFailureReachesTheRootWithItsMessageFromEachDepth));

    [Fact]
    public Task CallsInFlightFromDifferentAsyncFunctionsGetTheirOwnAnswers() => PrintsAsync("""
        a:a1a2 b:b1b2
        x:1 x:2 x:3
        """, """
        async function call(name: string): Promise<string> {
            return name + ":" + runIsolated(() => request("1") + request("2"), { onRequest: q => name + q });
        }
        const both = await Promise.all([call("a"), call("b")]);
        console.log(both.join(" "));
        async function ask(n: number): Promise<string> { return request("" + n); }
        async function several(): Promise<string> { return (await Promise.all([ask(1), ask(2), ask(3)])).join(" "); }
        console.log(runIsolated(() => several(), { onRequest: q => "x:" + q }));
        """, [], nameof(CallsInFlightFromDifferentAsyncFunctionsGetTheirOwnAnswers));

    [Fact]
    public Task WhereNobodyAnswersARequestSaysSo() => PrintsAsync("""
        request: nobody is answering. Only a function run by runIsolated with onRequest can ask its caller.
        request: nobody is answering. Only a function run by runIsolated with onRequest can ask its caller.
        """, """
        function tried(): string {
            try { return request("anyone?"); } catch (error) { return error instanceof Error ? error.message : "?"; }
        }
        console.log(tried());
        console.log(runIsolated(() => tried()));
        """, [], nameof(WhereNobodyAnswersARequestSaysSo));

    // spec: VM-CAP-003. The child holds what is listed and none of the caller's other grants.
    [Fact]
    public Task TheChildHoldsExactlyTheGrantsListed() => PrintsAsync("""
        from the child
        printed
        GrantMissing
        GrantMissing
        """, """
        function print(): string { console.log("from the child"); return "printed"; }
        function outcome(run: () => string): string {
            try { return run(); } catch (error) { return error instanceof Error && error.message.includes("console") ? "GrantMissing" : "?"; }
        }
        console.log(outcome(() => runIsolated(() => print(), { grants: ["console"] })));
        console.log(outcome(() => runIsolated(() => print())));
        console.log(outcome(() => runIsolated(() => print(), { grants: ["spawn"] })));
        """, [], nameof(TheChildHoldsExactlyTheGrantsListed));

    // spec: VM-CAP-003. An empty list grants nothing, however it is written.
    [Fact]
    public Task AnEmptyListOfGrantsGrantsNothing() => PrintsAsync("""
        plain
        GrantMissing GrantMissing GrantMissing GrantMissing
        """, """
        function print(): string { console.log("from the child"); return "printed"; }
        function outcome(run: () => string): string {
            try { return run(); } catch (error) { return error instanceof Error && error.message.includes("console") ? "GrantMissing" : "?"; }
        }
        const none = [1].length > 0;
        console.log(runIsolated(() => "plain", { grants: [] }));
        console.log([
            outcome(() => runIsolated(() => print(), { grants: [] })),
            outcome(() => runIsolated(() => print(), { grants: ([]) })),
            outcome(() => runIsolated(() => print(), { grants: [...[]], units: 1000000 })),
            outcome(() => runIsolated(() => print(), { grants: none ? [] : ["console"] })),
        ].join(" "));
        """, [], nameof(AnEmptyListOfGrantsGrantsNothing));

    [Theory]
    [InlineData("fs", "the spawner holds no fs grant")]
    [InlineData("sample.kernel", "the spawner holds no grant for the native library 'sample.kernel'")]
    public async Task AGrantTheCallerDoesNotHoldTraps(string grant, string reason)
    {
        var run = await RunAsync($$"""
            console.log(runIsolated(() => "never", { grants: ["{{grant}}"] }));
            """, [], nameof(AGrantTheCallerDoesNotHoldTraps), expectedTrap: "GrantMissing");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(reason, run.StandardError);
        Assert.Equal("", run.StandardOutput);
    }

    // An isolate with no allowance of its own spends its spawner's.
    // spec: VM-CAP-009(1), VM-CAP-009(2)
    [Fact]
    public Task LimitsEndTheChildAndNotTheCaller() => PrintsAsync("""
        stopped
        stopped
        stopped
        runIsolated: units must be an integer from 1 to 2147483647.
        """, """
        function spin(): string { let n = 0; while (n >= 0) n++; return ""; }
        function grow(): string { const all: string[] = []; while (all.length >= 0) all.push("x".repeat(1000) + all.length); return ""; }
        function stopped(run: () => string): string { try { return run(); } catch { return "stopped"; } }
        console.log(stopped(() => runIsolated(() => spin(), { units: 100000 })));
        console.log(stopped(() => runIsolated(() => runIsolated(() => spin()), { units: 100000, grants: ["spawn"] })));
        console.log(stopped(() => runIsolated(() => grow(), { heapBytes: 1000000 })));
        try { runIsolated(() => "", { units: 0.5 }); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
        """, [], nameof(LimitsEndTheChildAndNotTheCaller));

    // A limit that no VM limit can be is never taken for one that was not given.
    [Fact]
    public Task AnInvalidLimitIsRefusedByName() => PrintsAsync("""
        runIsolated: heapBytes must be an integer from 1 to 2147483647.
        runIsolated: units must be an integer from 1 to 2147483647.
        runIsolated: units must be an integer from 1 to 2147483647.
        ran
        """, """
        const none = -1;
        function refusal(run: () => string): string { try { return run(); } catch (error) { return error instanceof RangeError ? error.message : "?"; } }
        console.log(refusal(() => runIsolated(() => "ran", { heapBytes: none })));
        console.log(refusal(() => runIsolated(() => "ran", { units: none })));
        console.log(refusal(() => runIsolated(() => "ran", { units: NaN })));
        console.log(refusal(() => runIsolated(() => "ran", {})));
        """, [], nameof(AnInvalidLimitIsRefusedByName));

    [Theory]
    [InlineData("const xs = [1]; runIsolated(() => \"\" + xs.length);", "captures 'xs', of type 'number[]'")]
    [InlineData("function f(p: { a: string }): string { return runIsolated(() => p.a); } f({ a: \"\" });", "captures 'p', of type")]
    [InlineData("function f(s: string | null): string { return runIsolated(() => s ?? \"\"); } f(null);", "captures 's', of type")]
    [InlineData("function f(): string { function g(): string { return \"\"; } return runIsolated(() => g()); } f();", "captures 'g', which is declared inside another function")]
    [InlineData("class C { a = \"\"; m(): string { return runIsolated(() => this.a); } } new C().m();", "captures 'this'")]
    [InlineData("let n = 0; runIsolated(() => { n = 1; return \"\"; }); console.log(n);", "assigns the captured 'n'")]
    [InlineData("function f(): string { return \"\"; } const g = f; runIsolated(g);", "Write the function directly in runIsolated", "isolated-function")]
    [InlineData("const options = { units: 5 }; runIsolated(() => \"\", options);", "Write the options as an object literal directly in runIsolated", "isolated-options")]
    public async Task WhatCannotCrossIsRefusedWhereItIsWritten(string source, string message, string? rule = null)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        Assert.Contains(message, Assert.Single(diagnostics.Items).Message);
        var compiled = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", source));
        Assert.False(compiled.Succeeded);
        var error = Assert.Single(compiled.Diagnostics.Items);
        Assert.Equal(rule == null ? Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet :
            Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        if (rule != null) Assert.Equal(rule, error.Rule);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    // Only the program file's own code names its variables for the child, and a library file's
    // top-level code runs before anything could answer it.
    [Fact]
    public Task TheProgramFilesTopLevelCodeDoesNotRunInTheChild() => PrintsAsync("""
        once
        5 undefined-in-child
        nobody
        """, """
        import { early } from "./early";
        console.log("once");
        const size = 5;
        function size2(): number { return size; }
        function read(run: () => string): string {
            try { return run(); } catch (error) { return error instanceof Error && error.message.includes("'size'") ? "undefined-in-child" : "?"; }
        }
        console.log(runIsolated(() => "" + size) + " " + read(() => runIsolated(() => "" + size2())));
        console.log(runIsolated(() => early, { onRequest: q => q }));
        """, [("early.ts", """
        function ask(): string { try { return request("?"); } catch { return "nobody"; } }
        export const early = ask();
        """)], nameof(TheProgramFilesTopLevelCodeDoesNotRunInTheChild));

    // Even a constant declared before any code runs: `main` never runs in the child.
    [Fact]
    public Task AChildStillChecksAConstantAtTheTopOfTheProgramFile() => PrintsAsync("""
        3 undefined-in-child
        """, """
        const limit = 3;
        function read(): string { return "" + limit; }
        function outcome(run: () => string): string {
            try { return run(); } catch (error) { return error instanceof Error && error.message.includes("'limit'") ? "undefined-in-child" : "?"; }
        }
        console.log(outcome(read) + " " + outcome(() => runIsolated(() => read())));
        """, [], nameof(AChildStillChecksAConstantAtTheTopOfTheProgramFile));

    // The trap records of a program that must end in a trap, and what the command-line host printed.
    private static async Task<(System.Text.Json.JsonElement[] Records, string Error)> RecordsAsync(string main)
    {
        var compiled = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", main));
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var directory = Directory.CreateTempSubdirectory("caldril-isolates-").FullName;
        try
        {
            var module = Path.Combine(directory, "main.rmod");
            var traps = Path.Combine(directory, "traps.jsonl");
            await File.WriteAllBytesAsync(module, Caldril.Modules.ModuleContentDigest.Serialize(compiled.Image!), TestContext.Current.CancellationToken);
            var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), module, "--module-path", Path.GetDirectoryName((await Toolchain.RuntimeLibraryBuild.Value).Path)!, "--allow", "spawn", "--traps-out", traps);
            Assert.True(run.ExitCode == 1, run.StandardError);
            return ((await File.ReadAllLinesAsync(traps, TestContext.Current.CancellationToken))
                .Select(static line => System.Text.Json.JsonDocument.Parse(line).RootElement).ToArray(), run.StandardError);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static int? Joined(System.Text.Json.JsonElement record) =>
        record.GetProperty("joined") is { ValueKind: not System.Text.Json.JsonValueKind.Null } joined ? joined.GetInt32() : null;

    // The child's record comes first and names its parent; the caller's uncaught error has the child's
    // message, and its record names the child.
    // spec: CONTRACT-HOST-015(2), CONTRACT-HOST-015(4), VM-ISO-006(4)
    [Fact]
    public async Task AnUncaughtFailureHasTheChildsMessageAndTheChildsOwnRecord()
    {
        var (records, error) = await RecordsAsync("""
            function build(): string { throw new RangeError("part is too long"); }
            runIsolated(() => build());
            """);
        Assert.Contains("trap Caldril.TypeScript.Runtime.Error: part is too long", error);
        Assert.Equal(2, records.Length);
        Assert.All(records, static record => Assert.Equal("part is too long", record.GetProperty("message").GetString()));
        Assert.Equal(records[1].GetProperty("isolate").GetInt32(), records[0].GetProperty("parent").GetInt32());
        Assert.Contains(records[0].GetProperty("frames").EnumerateArray(), static frame => frame.GetProperty("function").GetString() == "build");
        Assert.Null(Joined(records[0]));
        Assert.Equal(records[0].GetProperty("isolate").GetInt32(), Joined(records[1]));
        Assert.Contains($"caused by isolate {Joined(records[1])}:", error);
    }

    // The link stays with the error through a finally, `throw error`, an await and onRequest's fibers.
    // spec: CONTRACT-HOST-015(4)
    [Theory]
    [InlineData("""try { runIsolated(() => build()); } finally { closed++; }""")]
    [InlineData("""try { runIsolated(() => build()); } catch (error) { closed++; throw error; }""")]
    [InlineData("""try { runIsolated(() => build()); } catch (outer) { try { throw new Error("inner"); } catch { throw outer; } }""")]
    [InlineData("""async function run(): Promise<string> { return runIsolated(() => build()); } await run();""")]
    [InlineData("""runIsolated(() => { request("a"); return build(); }, { onRequest: text => text });""")]
    public async Task TheLinkStaysWithTheErrorUntilItIsCaught(string call)
    {
        var (records, _) = await RecordsAsync("""function build(): string { throw new Error("too long"); } let closed = 0;""" + "\n" + call);
        Assert.All(records, static record => Assert.Equal("too long", record.GetProperty("message").GetString()));
        Assert.Equal(2, records.Length);
        Assert.Equal(records[0].GetProperty("isolate").GetInt32(), Joined(records[1]));
    }

    // spec: CONTRACT-HOST-015(4)
    [Fact]
    public async Task NestedRunsLinkAtEachLevel()
    {
        var (records, _) = await RecordsAsync("""
            function build(): string { throw new Error("too long"); }
            runIsolated(() => runIsolated(() => build()), { grants: ["spawn"] });
            """);
        Assert.Equal(3, records.Length);
        Assert.Null(Joined(records[0]));
        Assert.Equal(records[0].GetProperty("isolate").GetInt32(), Joined(records[1]));
        Assert.Equal(records[1].GetProperty("isolate").GetInt32(), Joined(records[2]));
    }

    // A caught failure is over: a later error of the program's own names no child.
    // spec: CONTRACT-HOST-015(4)
    [Theory]
    [InlineData("""catch { } throw new Error("something else");""")]
    [InlineData("""catch (e) { e = new Error("something else"); throw e; }""")]
    [InlineData("""catch (e) { try { throw new Error("something else"); } catch (inner) { throw inner; } }""")]
    public async Task ACaughtFailureLinksNothing(string handler)
    {
        var (records, error) = await RecordsAsync("""
            function build(): string { throw new Error("too long"); }
            try { runIsolated(() => build()); }
            """ + " " + handler);
        Assert.Equal(["too long", "something else"], records.Select(static record => record.GetProperty("message").GetString()));
        Assert.All(records, static record => Assert.Null(Joined(record)));
        Assert.DoesNotContain("caused by", error);
    }

    // A program's own function of either name is the program's, in a project and in a single file.
    [Fact]
    public async Task AProgramsOwnRequestIsItsOwn()
    {
        const string source = """
            function request(n: number): string { return "mine " + n; }
            console.log(request(1));
            """;
        await PrintsAsync("mine 1", source, [], nameof(AProgramsOwnRequestIsItsOwn));
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("mine 1\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
