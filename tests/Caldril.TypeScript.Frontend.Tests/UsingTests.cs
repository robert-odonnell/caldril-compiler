using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class UsingTests
{
    private const string Resource = """
        class Resource {
            constructor(public name: string) {}
            [Symbol.dispose](): void { console.log("dispose", this.name); }
        }
        """;

    // Each acquisition has its own lifetime, including a
    // partially initialized declaration list and an already evaluated return.
    [Fact]
    public async Task BlocksAndFunctionsDisposeInReverseOrder()
    {
        await Output(Resource + """

            function fail(): Resource { throw new Error("init"); }
            function work(): string {
                using a = new Resource("outer");
                { using b = new Resource("left"), c = new Resource("right"); }
                try { using d = new Resource("first"), e = fail(); }
                catch (e) { if (e instanceof Error) console.log(e.message); }
                return a.name;
            }
            console.log(work());
            """, "dispose right\ndispose left\ndispose first\ninit\ndispose outer\nouter\n");
    }

    // The initializer of an ordinary for lives across continue.
    // A for…of head instead registers a new resource on each iteration.
    [Fact]
    public async Task LoopHeadsCleanUpOnContinueAndBreak()
    {
        await Output(Resource + """

            let i = 0;
            for (using outer = new Resource("loop"); i < 2; i++) {
                for (using item of [new Resource("a"), new Resource("b")]) {
                    if (item.name === "a") continue;
                    break;
                }
                if (i === 0) continue;
                break;
            }
            """, "dispose a\ndispose b\ndispose a\ndispose b\ndispose loop\n");
    }

    // A fixed symbol hook keeps its receiver and
    // its identity when a string method with the same spelling also exists.
    [Fact]
    public async Task NullAndUndefinedAreSkippedAndMethodsKeepTheirReceiver()
    {
        await Output("""
            class Both {
                name = "original";
                dispose() { console.log("string"); }
                [Symbol.dispose]() { console.log(this.name); }
            }
            function use(x: Disposable | null): void { using r = x; }
            const both = new Both();
            { using r = both; both.name = "updated"; both.dispose(); }
            use(null);
            { using x = null, y = undefined; }
            use(both);
            """, "string\nupdated\nupdated\n");
    }

    // The preferred hook is selected at acquisition even through
    // a view that only mentions the synchronous method.
    [Fact]
    public async Task AsyncDisposalPrefersActualAsyncHookAndAwaitsIt()
    {
        await Output(Resource + """

            async function later(): Promise<void> { console.log("awaited"); }
            class Both extends Resource {
                async [Symbol.asyncDispose](): Promise<void> { await later(); console.log("async", this.name); }
            }
            async function work(x: Disposable): Promise<void> {
                await using a = new Resource("fallback"), b = x;
                console.log("body");
            }
            await work(new Both("preferred"));
            """, "body\nawaited\nasync preferred\ndispose fallback\n");
    }

    // An optional class method can be absent on the base and
    // present on a subclass. Both decisions happen before the block runs.
    [Fact]
    public async Task OptionalAsyncMethodUsesActualPresence()
    {
        await Output(Resource + """

            class Maybe extends Resource { [Symbol.asyncDispose]?(): Promise<void>; }
            class Present extends Maybe {
                override async [Symbol.asyncDispose](): Promise<void> { console.log("async"); }
            }
            async function work(x: Maybe): Promise<void> { await using a = x; }
            await work(new Maybe("fallback"));
            await work(new Present("preferred"));
            """, "dispose fallback\nasync\n");
    }

    // Suppression preserves each original object, including
    // program classes unwrapped from the runtime's exception payload.
    [Fact]
    public async Task DisposalErrorsNestWithTheirOriginalObjects()
    {
        await Output("""
            class Reason { constructor(public n: number) {} }
            class Bad {
                constructor(public why: Reason) {}
                [Symbol.dispose](): void { throw this.why; }
            }
            const first = new Reason(1), second = new Reason(2), body = new Error("body");
            try {
                using a = new Bad(first), b = new Bad(second);
                throw body;
            } catch (e) {
                if (e instanceof SuppressedError) {
                    console.log(e.name, e.error === first);
                    const inner = e.suppressed;
                    if (inner instanceof SuppressedError) console.log(inner.error === second, inner.suppressed === body);
                }
            }
            """, "SuppressedError true\ntrue true\n");
    }

    // A suppressed error is a normal instance of the shared
    // runtime class. Its constructor preserves the error and suppressed values.
    [Fact]
    public async Task SuppressedErrorIsTheSharedErrorSubclass()
    {
        await Output("""
            const cause = new Error("first");
            const e = new SuppressedError(7, cause, "combined");
            console.log(e instanceof Error, e instanceof SuppressedError, e.name, e.message,
                e.error === 7, e.suppressed === cause);
            """, "true true SuppressedError combined true true\n");
    }

    // Yield returns to the caller with the hook still
    // registered. Generator return and throw resume the protected region.
    [Fact]
    public async Task GeneratorsDisposeOnReturnAndInjectedThrow()
    {
        await Output(Resource + """

            function* g() {
                using x = new Resource("generator");
                yield 1;
                yield 2;
            }
            const a = g();
            console.log(a.next().value);
            a.return(undefined);
            const b = g();
            console.log(b.next().value);
            const error = new Error("injected");
            try { b.throw(error); } catch (e) { console.log(e === error); }
            """, "1\ndispose generator\n1\ndispose generator\ntrue\n");
    }

    // A lone fault retains its producer's site. A
    // SuppressedError first exists at the using declaration that combined it.
    [Theory]
    [InlineData(false, true, "cleanup", "fail", 1, "throw new Error('cleanup');")]
    [InlineData(true, false, "body", "work", 5, "throw new Error('body');")]
    [InlineData(true, true, "An error was suppressed during disposal.", "work", 4, "x = new Bad()")]
    public async Task UnhandledResultReportsItsRaiseSite(bool bodyThrows, bool hookThrows, string message,
        string firstFrame, int line, string operation)
    {
        const string path = "sites.ts";
        var source = "function fail(): void { throw new Error('cleanup'); }\n" +
            "class Bad { [Symbol.dispose](): void {" + (hookThrows ? " fail();" : "") + "} }\n" +
            "function work(): void {\n    using x = new Bad();\n" +
            (bodyThrows ? "    throw new Error('body');\n" : "") + "}\nwork();";
        var compilation = await Toolchain.CompileProjectAsync(path, (path, source));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!);
        Assert.Equal(1, run.ExitCode);
        var lines = run.StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(message, lines[0]);
        var frame = lines.First(l => l.StartsWith("  at ", StringComparison.Ordinal));
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(compilation.Image!));
        var function = Assert.Single(image.Functions, f => frame.StartsWith($"  at {f.Identity.Name} pc=", StringComparison.Ordinal));
        Assert.EndsWith(firstFrame, function.Identity.Name, StringComparison.Ordinal);
        SourceLocationTests.AssertLocation(image, function.Body, SourceLocationTests.TrapPc(run, function.Identity.Name),
            path, source, line, operation);
    }

    // Returning a task adopts it after cleanup. Returning an
    // explicitly awaited result keeps the task join inside the resource scope.
    [Fact]
    public async Task ReturnAdoptsAfterDisposalAndReturnAwaitJoinsInside()
    {
        await Output(Resource + """

            async function child(): Promise<number> { console.log("child"); await Promise.resolve(); console.log("child ends"); return 7; }
            async function run(join: boolean): Promise<number> {
                using a = new Resource("scope");
                if (join) return await child();
                return child();
            }
            console.log(await run(false), await run(true));
            """, "child\ndispose scope\nchild ends\nchild\nchild ends\ndispose scope\n7 7\n");
    }

    // The initializer disposes before its importer starts.
    // The main file may await its own cleanup.
    [Fact]
    public async Task FilesDisposeAtTheEndOfTheirOwnConstruction()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("main.ts",
            [("lib.ts", Resource + "\nusing file = new Resource('lib'); export { Resource };"),
             ("main.ts", """
                import { Resource } from "./lib.ts";
                await using main = new Resource("main");
                console.log("ready");
                """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("dispose lib\nready\ndispose main\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // CMP-HIL-024. Each dependency completes its own disposal before its importer runs.
    [Fact]
    public async Task ModuleConstructionAwaitsDisposalAndOrdersSiblingAcquisitions()
    {
        var asynchronous = await Toolchain.CompileProjectAndRunAsync("main.ts",
            [("lib.ts", "await using x = { async [Symbol.asyncDispose]() { await Promise.resolve(); console.log('done'); } }; export const n = 1;"),
             ("main.ts", "import { n } from './lib.ts'; console.log(n);")]);
        Assert.Equal((0, "done\n1\n"), (asynchronous.ExitCode, asynchronous.StandardOutput));

        const string a = Resource + "\nusing a = new Resource('a'); export const x = 1;";
        const string b = Resource + "\nusing b = new Resource('b'); export const y = 2;";
        const string main = "import { x } from './a.ts'; import { y } from './b.ts'; console.log(x, y);";
        var unordered = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "main.ts", [],
            ("a.ts", a), ("b.ts", b), ("main.ts", main));
        Assert.False(unordered.Succeeded);
        Assert.Contains("both do something when they are loaded, and neither imports the other",
            TypeScriptProjects.Describe(unordered), StringComparison.Ordinal);

        var siblings = await Toolchain.CompileProjectAndRunAsync("main.ts",
            [("a.ts", a), ("b.ts", "import './a.ts';\n" + b), ("main.ts", main)]);
        Assert.Equal((0, "dispose a\ndispose b\n1 2\n"), (siblings.ExitCode, siblings.StandardOutput));
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016(1). The same descriptor can carry
    // both ids beside string keys. A linked consumer selects the verified slot.
    [Fact]
    public async Task ImportedMethodsPreserveBothKeyIds()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Resources", [], ("api.ts", """
            export class Sync {
                [Symbol.dispose](): void { console.log("fallback"); }
            }
            class Preferred extends Sync {
                async [Symbol.asyncDispose](): Promise<void> { console.log("hidden"); }
            }
            export function make(): Sync { return new Preferred(); }
            export class Both {
                dispose() { console.log("string"); }
                [Symbol.dispose](): void { console.log("sync"); }
                async [Symbol.asyncDispose](): Promise<void> { console.log("async"); }
            }
            """));
        var scope = Assert.Single(library.Module.Declarations);
        Assert.Contains("[Symbol.dispose]", scope.Text, StringComparison.Ordinal);
        Assert.Contains("[Symbol.asyncDispose]", scope.Text, StringComparison.Ordinal);
        Assert.Contains("dispose()", scope.Text, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Both, Sync, make } from "Resources/api.ts";
            { await using x = new Sync(), y = make(); }
            { using a = new Both(); a.dispose(); a[Symbol.dispose](); }
            { await using b = new Both(); }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("hidden\nfallback\nstring\nsync\nsync\nasync\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The body can fault before an asynchronous disposer
    // suspends. A rejected cleanup still suppresses the original object.
    [Fact]
    public async Task RejectedCleanupSuppressesThePendingFault()
    {
        await Output("""
            const body = new Error("body"), cleanup = new Error("cleanup");
            async function reject(): Promise<void> { throw cleanup; }
            class Bad { async [Symbol.asyncDispose](): Promise<void> { await reject(); } }
            async function run(): Promise<void> { await using x = new Bad(); throw body; }
            try { await run(); } catch (e) {
                if (e instanceof SuppressedError) console.log(e.error === cleanup, e.suppressed === body);
            }
            """, "true true\n");
    }

    // A false type predicate cannot register a missing disposal
    // method and continue running the block.
    [Fact]
    public async Task MismatchedResourceTrapsAtAcquisition()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Resource + """

            class Other { n = 1; }
            function claims(x: unknown): x is Resource { return true; }
            function work(x: unknown): void {
                if (claims(x)) { using a = x; console.log("entered"); }
            }
            work(new Other());
            """, expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Empty(run.StandardOutput);
    }

    // A labelled continue unwinds both nested blocks, then the
    // awaited for…of head. Each object literal carries a fixed symbol method.
    [Fact]
    public async Task LabelledContinueAwaitsEachIteration()
    {
        await Output("""
            async function work(): Promise<void> {
                outer: for (await using x of [
                    { async [Symbol.asyncDispose]() { console.log("first"); } },
                    { async [Symbol.asyncDispose]() { console.log("second"); } }
                ]) {
                    for (const n of [1]) {
                        using y = { [Symbol.dispose]() { console.log("inner"); } };
                        continue outer;
                    }
                }
            }
            await work();
            """, "inner\nfirst\ninner\nsecond\n");
    }

    // The initializer can suspend before the resource is registered.
    // Closing at that suspension disposes only earlier acquisitions.
    [Fact]
    public async Task GeneratorRegistersOnlyAfterItsInitializerResumes()
    {
        await Output(Resource + """

            function* g(): Generator<number, void, Resource> {
                using a = new Resource("first"), b = yield 1;
                yield 2;
            }
            const early = g();
            early.next();
            early.return(undefined);
            const later = g();
            later.next();
            later.next(new Resource("second"));
            later.return(undefined);
            """, "dispose first\ndispose second\ndispose first\n");
    }

    [Fact]
    public async Task AResourceIsAcquiredFromAConditionalYield()
    {
        await Output(Resource + """

            function* g(flag: boolean): Generator<number, void, Resource> {
                using a = new Resource("first"), b = flag ? yield 1 : null;
                console.log(b === null);
            }
            console.log(g(false).next().done);
            const taken = g(true);
            taken.next();
            taken.next(new Resource("second"));
            """, "true\ndispose first\ntrue\nfalse\ndispose second\ndispose first\n");
    }

    // No dynamic or string lookup substitutes for the registered
    // symbol. The grammar and the enclosing scope decide where using is valid.
    [Theory]
    [InlineData("{ using x = { dispose() {} }; }")]
    [InlineData("{ using x = { async [Symbol.asyncDispose]() {} }; }")]
    [InlineData("class Bad { [Symbol.asyncDispose]() { return 4; } } { await using x = new Bad(); }")]
    [InlineData("switch (1) { case 1: using x = null; }")]
    [InlineData("export using x = null;")]
    [InlineData("function f() { await using x = null; }")]
    [InlineData("{ using x = { [Symbol.dispose](n: number) {} }; }")]
    public async Task RefusesUnrepresentedAcquisition(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d =>
            d.Message.Contains("using", StringComparison.OrdinalIgnoreCase) ||
             d.Message.Contains("dispose", StringComparison.OrdinalIgnoreCase) || d.Message.Contains("yield", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AcquisitionReadsTheGetterAndGeneratorsResumeInsideCleanup()
    {
        await Output("""
            class C { get [Symbol.dispose]() { console.log("get"); return () => console.log("dispose"); } }
            { using x = new C(); console.log("body"); }
            function* finish() { try { yield 1; } finally { using x = null; yield 2; } }
            for (const n of finish()) console.log(n);
            function* recover() { try { throw new Error("again"); } catch (e) { using x = null; yield 3; throw e; } }
            try { for (const n of recover()) console.log(n); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "get\nbody\ndispose\n1\n2\n3\nagain\n");
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
