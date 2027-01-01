namespace Caldril.TypeScript.Frontend.Tests;

// Promise.withResolvers. VM-FIBER-006(4)
public sealed class PromiseWithResolversTests
{
    private static async Task Prints(string expected, string source, TestLevel level = TestLevel.Level4)
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)
            : await Toolchain.RunLevel4Async(source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }

    [Fact]
    public Task TheFirstSettlementWins() => Prints("waiting\n7\ntrue\n", """
        const { promise, resolve, reject } = Promise.withResolvers<number>();
        async function wait(): Promise<void> { console.log("waiting"); console.log(await promise); }
        const waited = wait();
        resolve(7);
        reject(new Error("late"));
        resolve(8);
        await waited;
        const failed = Promise.withResolvers<string>();
        const reason = new RangeError("no");
        failed.reject(reason);
        try { await failed.promise; } catch (e) { console.log(e === reason); }
        """);

    [Fact]
    public Task AResultOfVoidIsWokenWithoutAnArgument() => Prints("woken\n", """
        const sleepers: { at: number; wake: () => void }[] = [];
        function sleep(at: number): Promise<void> {
            const { promise, resolve } = Promise.withResolvers<void>();
            sleepers.push({ at, wake: resolve });
            return promise;
        }
        const slept = sleep(3);
        sleepers[0]!.wake();
        await slept;
        console.log("woken");
        """, TestLevel.Level3);

    [Fact]
    public Task ResolvingWithAPromiseTakesItsResult() => Prints("6\nfalse\n", """
        const d = Promise.withResolvers<number>();
        d.resolve(Promise.resolve(6));
        d.resolve(9);
        console.log(await d.promise);
        const own = Promise.withResolvers<number>();
        own.resolve(own.promise);
        try { await own.promise; } catch (e) { console.log(!(e instanceof TypeError)); }
        """);

    [Fact]
    public Task EachCallInALoopHasItsOwnPromise() => Prints("0,1,2\n", """
        const all = [];
        for (let i = 0; i < 3; i++) all.push(Promise.withResolvers<number>());
        for (const [i, d] of all.entries()) d.resolve(i);
        console.log((await Promise.all(all.map(d => d.promise))).join(","));
        """);

    [Fact]
    public Task GenericCodeKeepsTheResult() => Prints("a\n4\ntrue\nstop\n", """
        class Deferred<T> {
            private readonly held = Promise.withResolvers<T>();
            get value(): Promise<T> { return this.held.promise; }
            give(value: T | Promise<T>): void { this.held.resolve(value); }
            fail(reason: Error): void { this.held.reject(reason); }
        }
        const s = new Deferred<string>();
        s.give("a");
        console.log(await s.value);
        const n = new Deferred<number>();
        n.give(Promise.resolve(4));
        console.log(await n.value);
        class Box { n = 1; }
        function make<T>(): PromiseWithResolvers<T> { return Promise.withResolvers<T>(); }
        const b = make<Box>();
        const box = new Box();
        b.resolve(box);
        console.log(await b.promise === box);
        const f = new Deferred<number>();
        f.fail(new Error("stop"));
        try { await f.value; } catch (e) { if (e instanceof Error) console.log(e.message); }
        """);

    [Fact]
    public Task AbsentAndUnionResultsKeepTheirValues() => Prints("undefined\nnull\n5\nx\n1 2\n", """
        const u = Promise.withResolvers<number | undefined>(); u.resolve(undefined); console.log(await u.promise);
        const n = Promise.withResolvers<string | null>(); n.resolve(null); console.log(await n.promise);
        const a = Promise.withResolvers<number | string>(); a.resolve(5); console.log(await a.promise);
        const o = Promise.withResolvers<{ id: string }>(); o.resolve({ id: "x" }); console.log((await o.promise).id);
        const l = Promise.withResolvers<number[]>(); l.resolve([1, 2]); console.log((await l.promise).join(" "));
        """);

    // The object and its functions keep their types in another project.
    [Fact]
    public async Task ALibraryGivesItsResolvers()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Later", [], ("later.ts", """
            export function later<T>(): PromiseWithResolvers<T> { return Promise.withResolvers<T>(); }
            export const ready: PromiseWithResolvers<number> = Promise.withResolvers<number>();
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { later, ready } from "Later/later.ts";
            const text = later<string>();
            text.resolve("t");
            console.log(await text.promise);
            const { promise, resolve } = ready;
            resolve(3);
            console.log(await promise);
            const failed = later<number>();
            failed.reject(new Error("no"));
            try { await failed.promise; } catch (e) { if (e instanceof Error) console.log(e.message); }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("t\n3\nno\n", run.StandardOutput);
    }

    [Fact]
    public Task RejectPreservesPrimitiveReasons() => Prints("text\n", """
        const d = Promise.withResolvers<number>();
        d.reject("text");
        try { await d.promise; } catch (e) { console.log(e); }
        """);

    [Theory]
    [InlineData("const d = Promise.withResolvers<Promise<number>>();")]
    [InlineData("class Then { then(): void {} } const d = Promise.withResolvers<Then>();")]
    [InlineData("const d = Promise.withResolvers<number>(); d.resolve(\"text\");")]
    public async Task RefusesWhatNewPromiseRefuses(string source) =>
        Assert.NotEmpty((await Toolchain.CompileAsync(source)).Diagnostics.Items.Where(static diagnostic => diagnostic.IsError));
}
