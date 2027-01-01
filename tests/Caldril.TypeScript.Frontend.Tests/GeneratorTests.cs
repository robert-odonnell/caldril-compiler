namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GeneratorTests
{
    [Fact]
    public async Task LinkedGeneratorCatch()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level2, "Parts", [], ("lib.ts", """
            export function* steps(): Generator<number, void, unknown> {
                try { yield 1; } catch (e) { console.log((e as Error).message); }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level2, [library], [("app.ts", """
            import { steps } from "Parts/lib.ts";
            const it = steps();
            it.next();
            it.throw(new Error("done"));
            """)]);
        Assert.Equal("done\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The caller drives the generator synchronously.
    [Fact]
    public async Task EachNextRunsOnlyToTheNextYield()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function* steps(n: number): Generator<number, number, number> {
                console.log("enter");
                let v = n + 1;
                yield v;
                v = v + 1;
                yield v;
                return 99;
            }
            const abandoned = steps(50);
            const g = steps(6);
            console.log("start");
            console.log(g.next(100).value);
            console.log(g.next().value);
            console.log(g.next().value);
            console.log(g.next().done);
            """, nameof(EachNextRunsOnlyToTheNextYield));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("start\nenter\n7\n8\n99\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Resumption happens on the caller's stack.
    [Fact]
    public async Task QueuedTasksAndAbandonedGeneratorsDoNotRunDuringResume()
    {
        await Output("""
            async function queued(): Promise<void> { await Promise.resolve(); console.log("queued"); }
            function* values(): Generator<number, number, number> {
                try {
                    const n = yield 1;
                    yield n;
                    return 3;
                } finally { console.log("cleanup"); }
            }
            void queued();
            const abandoned = values();
            abandoned.next();
            const unopened = values();
            console.log(unopened.return(9).value);
            const it = values();
            console.log(it.next(8).value, it.next(6).value, it.return(2).value, it.next().done);
            console.log(it.return(7).value);
            """, "9\ncleanup\n1 6 2 true\n7\nqueued\n", TestLevel.Level3);
    }

    // A catch may yield, retaining the injected object's identity.
    [Fact]
    public async Task InjectedThrowEntersTheCatchAtTheSuspensionPoint()
    {
        await Output("""
            function* values(original: Error): Generator<number, number, number> {
                try { yield 1; }
                catch (e) {
                    if (e !== original) throw e;
                    yield 2;
                    if (e === original) return 3;
                } finally { console.log("closed"); }
                return 4;
            }
            const e = new Error("original");
            const it = values(e);
            console.log(it.next().value);
            console.log(it.throw(e).value);
            console.log(it.next().value);
            try { it.throw(e); } catch (again) { console.log(e === again); }
            """, "1\n2\nclosed\n3\ntrue\n");
    }

    // All three completions forward through yield*.
    [Fact]
    public async Task DelegationForwardsCompletionsAndReturnsTheFinalValue()
    {
        await Output("""
            function* inner(): Generator<number, number, number> {
                try {
                    const v = yield 3;
                    return v;
                } catch (e) { yield 4; return 5; }
                finally { console.log("inner"); }
            }
            function* outer(): Generator<number, number, number> {
                try { const v = yield* inner(); return v + 10; }
                finally { console.log("outer"); }
            }
            const a = outer();
            console.log(a.next().value, a.next(2).value);
            const b = outer();
            b.next();
            console.log(b.throw(new Error("x")).value, b.next().value);
            const c = outer();
            c.next();
            console.log(c.return(9).value);
            """, "inner\nouter\n3 12\ninner\nouter\n4 15\ninner\nouter\n9\n");
    }

    // Live array length, code points, spread and IteratorClose.
    [Fact]
    public async Task DirectConsumersStepAndCloseTheIterator()
    {
        await Output("""
            class Values {
                *numbers(xs: number[]): Generator<number, void, unknown> {
                    try { yield* xs; } finally { console.log("closed"); }
                }
                static *text(): Generator<string, void, unknown> { yield* "A😀B"; }
            }
            const xs = [1];
            const v = new Values();
            const it = v.numbers(xs);
            console.log(it.next().value);
            xs.push(2);
            console.log(it.next().value);
            for (const x of v.numbers(xs)) { console.log(x); break; }
            const [a] = v.numbers(xs);
            console.log(a);
            console.log([...Values.text()].join("-"));
            """, "1\n2\n1\nclosed\nclosed\n1\nA-😀-B\n", TestLevel.Level3);
    }

    // The executing marker also covers evaluating the yield operand.
    [Fact]
    public async Task ReentryIsACatchableTypeError()
    {
        await Output("""
            function* run(reenter: () => void): Generator<number, number, number> {
                try { reenter(); } catch (e) { console.log(e instanceof TypeError); }
                yield 4;
                return 5;
            }
            function again(): void { iterator.next(); }
            const iterator = run(again);
            console.log(iterator.next().value, iterator.next().value);
            """, "true\n4 5\n");
    }

    [Theory]
    [InlineData("try { yield 1; } finally { yield 2; }")]
    [InlineData("try { yield 1; } finally { yield* [2]; }")]
    [InlineData("try { yield 1; } catch (e) { yield 2; throw e; }")]
    [InlineData("try { yield 1; } catch (e) { yield* [2]; throw (e); }")]
    public async Task AThrowSurvivesSuspensionInTheHandler(string body)
    {
        await Output($$"""
            function* g() { {{body}} }
            const it = g();
            const error = new Error("lost");
            console.log(it.next().value, it.throw(error).value);
            try { it.next(); } catch (e) { console.log(e === error); }
            """, "1 2\ntrue\n");
    }

    // Previously refused declarations also work with inferred iteration types.
    [Fact]
    public async Task FunctionsAndMethodsInferTheirGeneratorType()
    {
        await Output("""
            class Gen { *items() { yield 1; } static *more() { yield 2; } }
            const f = function* () { };
            console.log(new Gen().items().next().value, Gen.more().next().value, f().next().done);
            """, "1 2 true\n");
    }

    // Spill the evaluated left operand and retain the loop binding.
    [Fact]
    public async Task ResumedOperandsAndLoopBindingsKeepTheirValues()
    {
        await Output("""
            function* sums(): Generator<number, number, number> {
                let total = 0;
                for (let i = 0; i < 2; i++) {
                    total = total + (yield i);
                }
                for (const x of [2, 3]) { yield total + x; }
                return total;
            }
            const it = sums();
            console.log(it.next().value, it.next(5).value, it.next(7).value, it.next().value, it.next().value);
            console.log(it.next().value === undefined);
            """, "0 1 14 15 12\ntrue\n");
    }

    // The delegated iterator's error replaces the requested return.
    [Fact]
    public async Task DelegatedCleanupCanThrowAndOuterCleanupRuns()
    {
        await Output("""
            function* inner(e: Error): Generator<number, number, unknown> {
                try { yield 1; } finally { if (1 < 2) throw e; }
                return 0;
            }
            function* outer(e: Error): Generator<number, number, unknown> {
                try { return yield* inner(e); } finally { console.log("cleanup"); }
            }
            const e = new Error("original");
            const it = outer(e);
            it.next();
            try { it.return(9); } catch (caught) { console.log(caught === e); }
            console.log(it.next().done);
            """, "cleanup\ntrue\ntrue\n");
    }

    // The library IterableIterator view keeps the same generator identity.
    [Fact]
    public async Task IterableIteratorAliasesAreDirectConsumers()
    {
        await Output("""
            function* numbers(): Generator<number, number, number> { yield 3; return 4; }
            const i: IterableIterator<number, number, number> = numbers();
            const alias = i;
            console.log(i.next().value, alias.next().value, i.next().done);
            """, "3 4 true\n");
    }

    // Every request owns a task, including completed next().
    [Fact]
    public async Task AsyncGeneratorQueuesRequestsInCallOrder()
    {
        await Output("""
            async function* g() { yield 1; yield 2; }
            const it = g();
            const a = it.next();
            const b = it.next();
            console.log((await b).value, (await a).value, (await it.next()).done);
            """, "2 1 true\n");
    }

    // Suspending the outer loop keeps the inner generator open.
    [Fact]
    public async Task SuspendedForOfClosesItsSourceOnReturn()
    {
        await Output("""
            function* inner() { try { yield 1; yield 2; } finally { console.log("inner"); } }
            function* outer(): Generator<number, number, unknown> {
                for (const n of inner()) { yield n + 10; }
                return 0;
            }
            const it = outer();
            console.log(it.next().value, it.next().value);
            console.log(it.return(99).value);
            """, "11 12\ninner\n99\n");
    }

    // VM-TRAP-008. A yield on a returning branch cannot separate the other
    // branch's rethrow from its catch. A reassigned catch binding is an ordinary throw.
    [Fact]
    public async Task KeepsRethrowAndFreshThrowDistinct()
    {
        await Output("""
            function* g(flag: boolean, err: Error): Generator<number, number, unknown> {
                try { throw err; }
                catch (e) {
                    if (flag) { yield 1; return 3; }
                    throw e;
                }
            }
            function* h(err: Error) {
                try { throw new Error("first"); }
                catch (e) { yield 2; e = err; throw e; }
            }
            const err = new Error("second");
            const i = g(true, err);
            console.log(i.next().value, i.next().value);
            try { g(false, err).next(); } catch (e) { console.log(e === err); }
            const j = h(err);
            console.log(j.next().value);
            try { j.next(); } catch (e) { console.log(e === err); }
            """, "1 3\ntrue\n2\ntrue\n");
    }

    [Theory]
    [InlineData("function* g() { yield 1; } console.log(g()[\"next\"]().value);", "1\n")]
    [InlineData("function* g(): Generator<Record<string, number> | Record<string, boolean> | number, void, unknown> {} console.log(g().next().done);", "true\n")]
    [InlineData("function* g() { yield 1; } try { g().throw(3); } catch (e) { console.log(e); }", "3\n")]
    public async Task GeneratorOperationsKeepTheirValues(string source, string expected) =>
        await Output(source, expected);

    [Fact]
    public async Task AGeneratorViewCanCallAYieldedCallback()
    {
        await Output("""
            function* g(): Generator<(x: number) => void> { yield x => console.log(x); }
            const h: Generator<(x: 1) => number | void> = g();
            const step = h.next();
            if (!step.done) { const callback = step.value; callback(1); }
            """, "1\n");
    }

    // The represented yield, resume and return slots establish the
    // same structural conformance as ordinary arguments and results.
    [Fact]
    public async Task StructuralValuesAndVoidEffectsSurviveIteration()
    {
        await Output("""
            interface Named { name: string; }
            class Foo { name = "ok"; }
            function* shapes(): Generator<Named, Named, Named> {
                const v = yield new Foo();
                return v;
            }
            function* foos() { yield new Foo(); }
            const xs: Named[] = [...foos()];
            console.log(xs[0].name);
            const g = shapes();
            const a = g.next();
            if (!a.done) console.log(a.value.name);
            const b = g.next(new Foo());
            if (b.value !== undefined) console.log(b.value.name);
            function effect(): void { console.log("side"); }
            function* effects(): Generator<void, void, unknown> { yield effect(); return effect(); }
            const i = effects();
            console.log(i.next().done, i.next().done);
            """, "ok\nok\nok\nside\nside\nfalse true\n", TestLevel.Level3);
    }

    // An earlier argument is evaluated before suspension and kept once.
    [Fact]
    public async Task DirectCallsRetainEarlierOperands()
    {
        await Output("""
            function first(): number { console.log("first"); return 7; }
            function sum(a: number, b: number): number { return a + b; }
            function* g(): Generator<number, number, number> { return sum(first(), yield 3); }
            const i = g();
            console.log(i.next().value);
            console.log(i.next(8).value);
            """, "first\n3\n15\n");
    }

    // A missing element runs its default. A present element keeps
    // its own type, including when it differs from the type of the default.
    [Fact]
    public async Task GeneratorPatternsSelectDefaultsAndDrainRestLazily()
    {
        await Output("""
            function* mixed(): Generator<string | number, void, unknown> { yield "a"; yield 2; }
            const [s = 0, ...tail] = mixed();
            console.log(s, tail.length);
            let a: string | number = 0, b: string | number = 0, c: string | number = 0;
            [a = 0, b = 0, c = 9] = mixed();
            console.log(a, b, c);
            """, "a 1\na 2 9\n");
    }

    private static async Task Output(string source, string expected, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
