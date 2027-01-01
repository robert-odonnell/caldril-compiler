namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class SharedBindingRegressionTests
{
    [Fact]
    public async Task TypeScriptLetSharesOneLocationWithItsClosures()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
                let n = 1;
                let label = "a";
                const bump = (): number => { n += 10; label += "b"; return n; };
                n += 1;
                const read = (): number => n;
                if (read() !== 2) return 1;
                if (bump() !== 12) return 2;
                if (bump() !== 22 || n !== 22 || read() !== 22) return 3;
                if (label !== "abb") return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task LoopHeadAndOuterBindingsHaveDistinctLifetimes()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Thunk { run: () => number }
            function main(): number {
                const lets: Thunk[] = [];
                const vars: Thunk[] = [];
                for (let i: number = 0; i < 4; i++) { lets.push({ run: () => i }); i++; }
                let j = 0;
                for (; j < 3; j++) vars.push({ run: () => j });
                if (lets.length !== 2 || lets[0].run() !== 1 || lets[1].run() !== 3) return 1;
                if (vars[0].run() !== 3 || vars[2].run() !== 3) return 2;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ATypeParameterBindingSharesOneGenericCell()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Point { x: number = 0; }
            interface Box<T> { set: (v: T) => void; get: () => T; }
            function holder<T>(init: T): Box<T> {
                let current = init;
                return { set: (v: T): void => { current = v; }, get: (): T => current };
            }
            function main(): number {
                const n = holder<number>(1);
                const s = holder<string>("a");
                const first = new Point();
                const p = holder<Point>(first);
                n.set(8000000000.5);
                s.set("z");
                const second = new Point();
                second.x = 7;
                p.set(second);
                if (n.get() !== 8000000000.5) return 1;
                if (s.get() !== "z") return 2;
                if (p.get() !== second || p.get().x !== 7) return 3;
                if (holder<number>(3).get() !== 3) return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task EachExecutionOfADeclarationIsANewLocation()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Reader { get: () => number; constructor(get: () => number) { this.get = get; } }
            function make(depth: number, out: Reader[]): void {
                let level = depth;
                out.push(new Reader(() => level));
                if (depth < 2) make(depth + 1, out);
                level = level * 10;
            }
            function main(): number {
                const turns: Reader[] = [];
                for (const k of [1, 2, 3]) {
                    let v: number = k;
                    turns.push(new Reader(() => v));
                    v = v * 2;
                }
                if (turns[0].get() !== 2 || turns[2].get() !== 6) return 1;
                const levels: Reader[] = [];
                make(0, levels);
                if (levels[0].get() !== 0 || levels[1].get() !== 10 || levels[2].get() !== 20) return 2;
                let late: number = 0;
                const readLate = () => late;
                const before = readLate();
                late = 5;
                if (before !== 0 || readLate() !== 5) return 3;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // A callback running inside an async callee assigns objects and a string
    // it built to the caller's bindings. They keep their identity: a later
    // mutation by the callee is seen, and two bindings given one object alias.
    // spec: CMP-SHARE-007(1), CMP-SHARE-007(2)
    [Fact]
    public async Task ACalleesWriteIntoACallersBindingKeepsTheValuesIdentity()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box { value: number = 0; }
            async function child(a: (b: Box) => void, c: (b: Box) => void, s: (t: string) => void): Promise<number> {
                const box = new Box();
                a(box); c(box);
                s(`built ${box.value}`);
                box.value = 7;
                return 0;
            }
            async function run(): Promise<string> {
                let left: Box | null = null;
                let right: Box | null = null;
                let text = "";
                await child(b => { left = b; }, b => { right = b; }, t => { text = t; });
                left!.value += 1;
                return `${left === right} ${right!.value} ${text}`;
            }
            console.log(await run());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 8 built 0", run.StandardOutput.Trim());
    }

    // An object the caller owns, passed to an async callee and returned, is
    // the caller's object: publishing a task result never copies it.
    [Fact]
    public async Task ATaskResultIsTheObjectTheTaskReturned()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box { value: number = 0; }
            async function same(b: Box): Promise<Box> { return b; }
            async function run(): Promise<string> {
                const x = new Box();
                const y = await same(x);
                y.value = 3;
                return `${x === y} ${x.value}`;
            }
            console.log(await run());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 3", run.StandardOutput.Trim());
    }

    // A binding declared in an async function stays usable after the function
    // has finished: through a closure it returned, through one it published,
    // and while a task it started is still writing it.
    // spec: CMP-SHARE-007(3)
    [Fact]
    public async Task ABindingOutlivesTheTaskThatDeclaredIt()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Reader { call: () => number; constructor(call: () => number) { this.call = call; } }
            async function tick(): Promise<number> { return 1; }
            async function makeCounter(): Promise<Reader> {
                let n = 0;
                return new Reader(() => { n = n + 1; return n; });
            }
            async function publisher(publish: (f: Reader) => void): Promise<number> {
                let n = 10;
                publish(new Reader(() => { n += 1; return n; }));
                return 0;
            }
            async function work(add: (n: number) => void): Promise<number> { await tick(); add(5); return 0; }
            async function start(): Promise<Reader> {
                let total = 1;
                const t = work(n => { total += n; });
                return new Reader(() => total);
            }
            async function run(): Promise<string> {
                const c = await makeCounter();
                const a = c.call();
                const b = c.call();
                let bumper: Reader | null = null;
                await publisher(f => { bumper = f; });
                const d = bumper!.call();
                const e = bumper!.call();
                const r = await start();
                await tick(); await tick(); await tick(); await tick();
                return `${a} ${b} ${d} ${e} ${r.call()}`;
            }
            console.log(await run());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 11 12 6", run.StandardOutput.Trim());
    }

    // An object a callee builds and appends to the caller's array keeps its identity.
    [Fact]
    public async Task AnArrayAppendFromACalleeKeepsTheElementsIdentity()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box { value: number = 0; }
            async function child(add: (b: Box) => void): Promise<number> {
                const b = new Box();
                add(b);
                b.value = 9;
                return 0;
            }
            async function run(): Promise<string> {
                const list: Box[] = [];
                await child(b => { list.push(b); });
                return `${list.length} ${list[0].value}`;
            }
            console.log(await run());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 9", run.StandardOutput.Trim());
    }
}
