namespace Caldril.TypeScript.Frontend.Tests;

// Level 3 permits explicit promise discards and checked indexed reads.
public sealed class PromiseCombinatorTests
{
    [Fact]
    public async Task RaceRegistersInOrderAndJoinsTheLoser()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Reason { detail = 9; }
            const reason = new Reason();
            let late: (x: Reason) => void = x => {};
            const loser = new Promise<number>((yes, no) => { late = no; });
            const inputs = [loser, new Promise<number>(yes => yes(7))];
            const raced = globalThis.Promise.race(inputs);
            inputs.length = 0;
            void raced.then(n => console.log("won", n));
            late(reason);
            console.log(await raced);
            try { await Promise.race([Promise.reject<number>(reason), 3]); }
            catch (e) { console.log(e === reason); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("won 7\n7\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnyPreservesRejectionObjectsByInputPosition()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Reason { n = 4; }
            const first = new Reason();
            const second = new Error("second");
            let fail: (value: Reason) => void = v => {};
            const pending = new Promise<number>((yes, no) => { fail = no; });
            const result = Promise.any([pending, Promise.reject<number>(second), pending]);
            fail(first);
            try { await result; }
            catch (e) {
              if (e instanceof AggregateError)
                console.log(e instanceof Error, e.errors.length, e.errors[0] === first,
                            e.errors[1] === second, e.errors[2] === first);
            }
            console.log(await Promise.any([Promise.reject(second), 12]));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 3 true true true\n12\n", run.StandardOutput);
    }

    [Fact]
    public async Task AllSettledUsesExactDiscriminatedRecords()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const reason = new Error("bad");
            const tasks: Promise<number>[] = [Promise.resolve(4), Promise.reject<number>(reason)];
            const outcomes = await Promise.allSettled(tasks);
            for (const item of outcomes) {
              console.log("value" in item, "reason" in item);
              if (item.status === "fulfilled") console.log(item.status, item.value);
              else console.log(item.status, item.reason === reason);
            }
            const onlyRejected = [Promise.reject(reason), Promise.reject(reason)];
            const rejected = await Promise.allSettled(onlyRejected);
            console.log(rejected.length, rejected[0] !== rejected[1]);
            for (const item of rejected) if (item.status === "rejected") console.log(item.reason === reason);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true false\nfulfilled 4\nfalse true\nrejected true\n2 true\ntrue\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task EmptyInputsFollowTheirOwnSettlementRules()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            void Promise.race([]).finally(() => console.log("never"));
            async function later(): Promise<void> { console.log("later"); }
            void later();
            try { await Promise.any([]); }
            catch (e) { if (e instanceof AggregateError) console.log(e.name, e.errors.length); }
            console.log((await Promise.allSettled([])).length);
            const empty: never[] = [];
            console.log((await Promise.allSettled(empty)).length);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("later\nAggregateError 0\n0\n0\n", run.StandardOutput);
    }

    // A rejection carries the value supplied by the caller, including undefined.
    [Theory]
    [InlineData("try { await Promise.reject(); } catch (e) { console.log(e === undefined); }")]
    [InlineData("try { await globalThis.Promise.reject(1); } catch (e) { console.log(e === 1); }")]
    [InlineData("const reason = Symbol(); try { await Promise.reject(reason); } catch (e) { console.log(e === reason); }")]
    [InlineData("const reason = { n: 1 }; try { await Promise.reject(reason); } catch (e) { console.log(e === reason); }")]
    [InlineData("const reason = {}; try { await Promise.reject(reason); } catch (e) { console.log(e === reason); }")]
    [InlineData("const reason = { n: 1 }; try { await Promise.reject(reason as object); } catch (e) { console.log(e === reason); }")]
    [InlineData("function refuse(e: Error | null) { return Promise.reject(e); } try { await refuse(null); } catch (e) { console.log(e === null); }")]
    [InlineData("function bad(value: unknown) { return Promise.reject(value); } try { await bad(7); } catch (e) { console.log(e === 7); }")]
    [InlineData("const reasons: [Error] = [new Error()]; try { await Promise.reject(...reasons); } catch (e) { console.log(e === reasons[0]); }")]
    public async Task RejectPreservesTheSuppliedReason(string source)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    // VM-FIBER-006(5), sections 5 and 6. The private code has no TypeScript
    // object. A reaction can deliver it without naming it in the caller.
    [Theory]
    [InlineData("race", "Promise.race([source, pending])")]
    [InlineData("any", "Promise.any([pending, source])")]
    [InlineData("allSettled", "Promise.allSettled([pending, source])")]
    [InlineData("adopt", "new Promise<number>(yes => yes(source))")]
    public async Task ForeignFaultReachesEntryWithOriginalRaiseSite(string method, string expression)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()],
            [("app.ts", $$"""
                import { fail } from "Faults/faults.ts";
                async function bad(): Promise<number> { return fail(); }
                const source = bad();
                const pending = new Promise<number>(() => {});
                await {{expression}};
                """)], test: "ForeignWinner_" + method);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains(FaultLibrary.Trap, run.StandardError);
        Assert.Contains("at fail", run.StandardError);
        Assert.Contains("at main", run.StandardError);
        Assert.DoesNotContain("was never joined", run.StandardError);
    }

    [Theory]
    [InlineData("race")]
    [InlineData("any")]
    public async Task ForeignFaultAfterAWinIsObserved(string method)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()],
            [("app.ts", $$"""
                import { fail } from "Faults/faults.ts";
                async function bad(): Promise<number> { return fail(); }
                function first(inputs: Promise<number>[]) { return Promise.{{method}}(inputs); }
                const ready = new Promise<number>(yes => yes(7));
                console.log(await first([ready, bad()]));
                """)], test: "ForeignLoser_" + method);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7\n", run.StandardOutput);
    }

    [Fact]
    public async Task TwoLaterAwaitsOfAnObservedForeignFaultKeepItsRaiseSite()
    {
        // VM-FIBER-006(5). Forwarding observes a fault and leaves it available to every join.
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()],
            [("app.ts", """
                import { fail } from "Faults/faults.ts";
                async function bad(): Promise<number> { return fail(); }
                const source = bad();
                const ready = new Promise<number>(yes => yes(7));
                console.log(await Promise.race([ready, source]));
                async function observe(label: string): Promise<number> {
                  console.log(label);
                  return await source;
                }
                void observe("first");
                void observe("second");
                """)]);
        Assert.Equal("7\nfirst\nsecond\n", run.StandardOutput);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains(FaultLibrary.Trap, run.StandardError);
        Assert.Contains("at fail", run.StandardError);
        // Exactly the two observers fault. The input and combinator workers were observed.
        Assert.Contains("was never joined", run.StandardError);
        Assert.Contains("(1 more unjoined fault)", run.StandardError);
    }

    [Fact]
    public async Task OnlyUnobservedAggregateIsReported()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()],
            [("app.ts", """
                import { fail } from "Faults/faults.ts";
                async function bad(): Promise<number> { return fail(); }
                const source = bad();
                void Promise.race([source]);
                """)]);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("fiber 2 faulted and was never joined", run.StandardError);
        Assert.DoesNotContain("more unjoined fault", run.StandardError);
        Assert.Contains("at fail", run.StandardError);
    }

    [Fact]
    public async Task EmptyRaceDeadlocksWhenAwaited()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, "await Promise.race([]);", expectedTrap: "InvalidIntrinsic");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("deadlock/no runnable fibers", run.StandardError);
    }

    [Fact]
    public async Task RejectRetainsOriginalClassAcrossJoins()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Specific extends Error {}
            const reason = new Specific("bad");
            const task = Promise.reject<number>(reason);
            try { await task; } catch (e) { console.log(e === reason); }
            try { await task; } catch (e) { console.log(e === reason); }
            try { await task; } catch (e) { console.log(e instanceof Specific); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task IgnoredRejectReportsOriginalMessage()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "void Promise.reject(new Error('unobserved reason'));");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("unobserved reason", run.StandardError);
        Assert.Contains("was never joined", run.StandardError);
    }

    [Fact]
    public async Task SettlementOrderAndSiblingReactions()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            let a: (x: number) => void = x => {};
            let b: (x: number) => void = x => {};
            const first = new Promise<number>(yes => { a = x => yes(x); });
            const second = new Promise<number>(yes => { b = x => yes(x); });
            void second.then(v => console.log("before", v));
            const result = Promise.race([first, second]);
            void second.then(v => console.log("after", v));
            void result.then(v => console.log("winner", v));
            b(2);
            a(1);
            console.log("joined", await result);
            console.log(await Promise.race([first, second]), await Promise.race([second, first]));

            let finish: (x: number) => void = x => {};
            const source = new Promise<number>(yes => { finish = x => yes(x); });
            async function watch(label: string) { console.log(label, await source); }
            void watch("early await");
            await Promise.resolve();
            void source.then(v => console.log("early reaction", v));
            const raced = Promise.race([source]);
            void source.then(v => console.log("late reaction", v));
            void watch("late await");
            await Promise.resolve();
            void raced.then(v => console.log("result reaction", v));
            finish(9);
            console.log("result await", await raced);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("before 2\nafter 2\nwinner 2\njoined 2\n1 2\n" +
            "early await 9\nearly reaction 9\nlate reaction 9\nlate await 9\nresult reaction 9\nresult await 9\n", run.StandardOutput);
    }

    // Sections 6 and 8.7. Both projects use the same nominal AggregateError.
    [Fact]
    public async Task LinkedReasonsAndAggregatesKeepIdentity()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Reasons", [], ("api.ts", """
            export class Ticket { number = 7; }
            const seed: unknown[] = [];
            export const fromLibrary = new AggregateError(seed, "library");
            export function aggregate(empty: boolean, ticket: Ticket): Promise<number> {
              return empty ? Promise.any<number>([]) : Promise.any([Promise.reject<number>(ticket)]);
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Ticket, aggregate, fromLibrary } from "Reasons/api.ts";
            console.log(fromLibrary instanceof AggregateError, fromLibrary.message);
            const ticket = new Ticket();
            try { await Promise.reject(ticket); } catch (e) { console.log(e === ticket, e instanceof Ticket); }
            try { await aggregate(false, ticket); }
            catch (e) { if (e instanceof AggregateError) console.log(e instanceof Error, e.errors[0] === ticket); }
            try { await aggregate(true, ticket); }
            catch (e) { if (e instanceof AggregateError) console.log(e.name, e.errors.length); }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true library\ntrue true\ntrue true\nAggregateError 0\n", run.StandardOutput);
    }

    [Fact]
    public async Task SettledVoidSlotsExistAndRepeatedTasksProduceDistinctRecords()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const ready = Promise.resolve();
            const result = await Promise.allSettled([ready, ready]);
            console.log(result.length, result[0] !== result[1]);
            for (const item of result) {
              const hasReason = "reason" in item;
              if (item.status === "fulfilled") console.log("value" in item, typeof item.value, hasReason);
            }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 true\ntrue undefined false\ntrue undefined false\n", run.StandardOutput);
    }

    [Fact]
    public async Task RejectionReasonRequiresNarrowing()
    {
        var result = await Toolchain.CompileAsync("""
            const outcomes = await Promise.allSettled([Promise.reject(new Error())]);
            for (const item of outcomes) if (item.status === "rejected") console.log(item.reason.message);
            """);
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.StartsWith("Using a value of type `any` without narrowing it is not in Caldril at level 4.", Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task AggregateConstructorCopiesErrorsAndPreservesCause()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const cause = new Error("cause");
            const items: unknown[] = [cause];
            const aggregate = new AggregateError(items, "failed", { cause });
            items.length = 0;
            const typed = [new Error("old")];
            function message() { typed[0] = cause; return "typed"; }
            const copied = new AggregateError(typed, message());
            typed.length = 0;
            console.log(copied.errors.length, copied.errors[0] === cause);
            console.log(aggregate.name, aggregate.message, aggregate.cause === cause, aggregate.errors[0] === cause);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 true\nAggregateError failed true true\n", run.StandardOutput);
    }

    [Fact]
    public async Task StoredMixedInputsAndSetsRegisterReadyValuesInIterationOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const mixed: (number | Promise<number>)[] = [new Promise<number>(() => {}), 3];
            console.log(await Promise.race<number>(mixed), await Promise.any(mixed));
            const values = new Set<number>([4, 2]);
            console.log(await Promise.race(values), await Promise.any("🌿x"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 3\n4 🌿\n", run.StandardOutput);
    }

    [Fact]
    public async Task SettledTupleHasCheckedPositionTypes()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const [numberItem, textItem] = await Promise.allSettled([Promise.resolve(2), "message"]);
            if (numberItem.status === "fulfilled") console.log(numberItem.value + 1);
            if (textItem.status === "fulfilled") console.log(textItem.value.length);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n7\n", run.StandardOutput);
    }

    [Fact]
    public async Task RejectEvaluatesReasonBeforeCreatingTask()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const cause = new Error("operand");
            let evaluations = 0;
            function reason(): Error { evaluations++; throw cause; }
            try { void Promise.reject(reason()); } catch (e) { console.log(e === cause, evaluations); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 1\n", run.StandardOutput);
    }

    // Promise.all keeps each position's own type.
    [Fact]
    public async Task AllJoinsTasksOfDifferentTypes()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface User { name: string; }
            class Animal { kind = "animal"; }
            class Dog extends Animal { bark(): string { return "woof"; } }
            async function getUser(): Promise<User> { console.log("user"); return { name: "ann" }; }
            async function getPosts(): Promise<string[]> { console.log("posts"); return ["p", "q"]; }
            async function save(): Promise<void> { console.log("saved"); }
            async function maybe(): Promise<User | null> { return null; }
            async function dog(): Promise<Dog> { return new Dog(); }
            async function animal(): Promise<Animal> { return new Animal(); }
            const [user, posts] = await Promise.all([getUser(), getPosts()]);
            console.log(user.name.toUpperCase(), posts.join());
            const [, count] = await Promise.all([save(), Promise.resolve(4)]);
            console.log(count + 1);
            const [one, none] = await Promise.all([getUser(), maybe()]);
            console.log(one.name, none === null);
            const [rex, any] = await Promise.all([dog(), animal()]);
            console.log(rex.bark(), any.kind);
            const [plain, text, flag] = await Promise.all([1, Promise.resolve("x"), true]);
            console.log(plain + 1, text.length, flag);
            function cached(hit: boolean): number | Promise<number> { return hit ? 3 : Promise.resolve(9); }
            const [hit, miss, last] = await Promise.all([cached(true), cached(false), "z"]);
            console.log(hit + miss, last);
            const [rows, link] = await Promise.all([Promise.resolve([[1, 2], [3]]), Promise.resolve(() => 5)]);
            console.log(rows[1].length, link());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("user\nposts\nANN p,q\nsaved\n5\nuser\nann true\nwoof animal\n2 1 true\n12 z\n1 5\n", run.StandardOutput);
    }

    // A tuple in a variable, a returned tuple, an array destination and an open type.
    [Fact]
    public async Task AllTakesTuplesAndGivesArraysWhereOneIsWanted()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Dog { d = 1; }
            class Cat { c = 2; }
            async function number(n: number): Promise<number> { return n; }
            async function id<T>(value: T): Promise<T> { return value; }
            const pair: [Promise<number>, Promise<string>] = [number(8), id("w")];
            const [a, b] = await Promise.all(pair);
            console.log(a + 1, b);
            const fixed = [number(8), id("v")] as const;
            const joined = await Promise.all(fixed);
            console.log(joined[0] + 1, joined[1], joined.length);
            async function both<A, B>(x: A, y: B): Promise<[A, B]> { return await Promise.all([id(x), id(y)]); }
            const [c, d] = await both(1, "two");
            console.log(c + 1, d.length);
            async function same<T>(x: T, y: T): Promise<T[]> { return Promise.all([id(x), id(y)]); }
            console.log((await same("p", "q")).join());
            const list: number[] = await Promise.all([number(1), number(2)]);
            list.push(3);
            console.log(list.join());
            const pets: (Dog | Cat)[] = await Promise.all([id(new Dog()), id(new Cat())]);
            for (const pet of pets) console.log(pet instanceof Dog ? "dog" : "cat");
            void Promise.all([number(1), id("c")]).then(([x, y]) => console.log(x, y));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("9 w\n9 v 2\n2 3\np,q\n1,2,3\ndog\ncat\n1 c\n", run.StandardOutput);
    }

    // The awaited array is new, so it is built at the element type its destination has.
    [Fact]
    public async Task AllIsBuiltAtTheElementTypeOfItsDestination()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            abstract class Shape { abstract area(): number; }
            class One extends Shape { area() { return 1; } }
            class Two extends Shape { area() { return 2; } }
            async function id<T>(value: T): Promise<T> { return value; }
            const shapes: Shape[] = await Promise.all([id(new One()), id(new One())]);
            shapes.push(new Two());
            console.log(shapes.map(s => s.area()).join());
            async function both(): Promise<Shape[]> { return await Promise.all([id(new One()), id(new Two())]); }
            const joined = await both();
            joined.push(new One());
            console.log(joined.length);
            const mixed: (number | string)[] = await Promise.all([id(1), id(2)]);
            mixed.push("x");
            console.log(mixed.join());
            const any: unknown[] = await Promise.all([id(1), id("x")]);
            console.log(any.length);
            const rows: { k: string }[] = await Promise.all([id({ k: "a" }), id({ k: "b" })]);
            rows.push({ k: "c" });
            console.log(rows.map(r => r.k).join());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1,1,2\n3\n1,2,x\n2\na,b,c\n", run.StandardOutput);
    }

    // A task that is kept can be awaited again, so its one array keeps its own element type.
    [Fact]
    public async Task AKeptTasksArrayIsNotBuiltAgain()
    {
        var compilation = await Toolchain.CompileAsync("""
            class Shape { }
            class One extends Shape { }
            async function id<T>(value: T): Promise<T> { return value; }
            const task = Promise.all([id(new One()), id(new Shape())]);
            const shapes: (Shape | string)[] = await task;
            shapes.push("changed");
            """);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message.StartsWith("Writing or deleting a field through an incompatible type is not in Caldril at level 4.", StringComparison.Ordinal));
    }

    // The first input to fail rejects the result, whatever the others do later and
    // whichever kind of argument holds them. None of their errors is left unobserved.
    [Theory]
    [InlineData("Promise.all([after(3, \"late\"), after(1, \"soon\")])", "soon")]
    [InlineData("Promise.all([after(1, \"first\"), after(3, \"late\")])", "first")]
    [InlineData("Promise.all([never, after(1, \"bad\")])", "bad")]
    [InlineData("Promise.all([after(1, \"bad\"), never])", "bad")]
    [InlineData("Promise.all([never, text(\"bad\")])", "bad")]
    [InlineData("Promise.all([after(3, \"late\"), text(\"bad\"), 5])", "bad")]
    [InlineData("Promise.all([never, nothing()])", "nothing")]
    [InlineData("Promise.all(new Set([never, after(1, \"bad\"), after(2, \"later\")]))", "bad")]
    [InlineData("Promise.all(each())", "bad")]
    [InlineData("generic(never, after(1, \"bad\"))", "bad")]
    [InlineData("genericPair(never, text(\"bad\"))", "bad")]
    [InlineData("Promise.all([Promise.all([never, after(2, \"inner\")]), never])", "inner")]
    public async Task AllRejectsAtTheFirstFailure(string joined, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            const never = new Promise<number>(() => {});
            async function after(turns: number, message: string): Promise<number> {
                for (let i = 0; i < turns; i++) await Promise.resolve();
                throw new Error(message);
            }
            async function text(message: string): Promise<string> { throw new Error(message); }
            async function nothing(): Promise<void> { throw new Error("nothing"); }
            function* each(): Generator<Promise<number>, void, void> { yield never; yield after(1, "bad"); }
            async function generic<T>(x: Promise<T>, y: Promise<T>): Promise<T[]> { return await Promise.all([x, y]); }
            async function genericPair<A, B>(x: Promise<A>, y: Promise<B>): Promise<[A, B]> { return await Promise.all([x, y]); }
            try { await {{joined}}; console.log("joined"); }
            catch (e) { console.log(e instanceof Error ? e.message : "?"); }
            for (let i = 0; i < 8; i++) await Promise.resolve();
            console.log("end");
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\nend\n", run.StandardOutput);
    }

    // The values stand in input order, whichever input is fulfilled first.
    [Theory]
    [InlineData("[after(3, 1), after(1, 2), after(2, 3)]", "1,2,3")]
    [InlineData("[after(3, 1), text(1), 9]", "1,t,9")]
    [InlineData("new Set([after(3, 1), after(1, 2)])", "1,2")]
    [InlineData("[] as Promise<number>[]", "")]
    public async Task AllGivesTheValuesInInputOrder(string inputs, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            async function after(turns: number, value: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); return value; }
            async function text(turns: number): Promise<string> { for (let i = 0; i < turns; i++) await Promise.resolve(); return "t"; }
            console.log((await Promise.all({{inputs}})).join());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // The source's own error rejects the result; the input it gave before that fails unreported.
    [Theory]
    [InlineData("0", "generic(part(0))")]
    [InlineData("4", "Promise.all(part(4))")]
    public async Task AllTakesTheErrorsOfInputsGivenBeforeItsSourceThrew(string turns, string joined)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            async function bad(turns: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); console.log("ran " + turns); throw new Error("input"); }
            function* part(turns: number): Generator<Promise<number>, void, void> { yield bad(turns); throw new Error("source"); }
            async function generic<T>(items: Iterable<Promise<T>>): Promise<T[]> { return await Promise.all(items); }
            try { await {{joined}}; } catch (e) { console.log((e as Error).message); }
            for (let i = 0; i < 9; i++) await Promise.resolve();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(turns == "0" ? "ran 0\nsource\n" : "source\nran 4\n", run.StandardOutput);
    }

    // Different types join as one type does, in the same turns.
    [Fact]
    public async Task AllOfDifferentTypesRejectsWithTheFirstErrorInTime()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const first = new Error("first"), second = new Error("second");
            let fail: (e: Error) => void = e => {};
            const pending = new Promise<number>((yes, no) => { fail = no; });
            async function bad(): Promise<string> { throw second; }
            async function late(): Promise<boolean> { await Promise.resolve(); console.log("late"); return true; }
            const joined = Promise.all([pending, bad(), late()]);
            fail(first);
            try { await joined; } catch (e) { console.log(e === second); }
            const one = Promise.resolve(1), text = Promise.resolve("t");
            const all = Promise.all([one, text]).then(() => console.log("all"));
            void one.then(() => console.log("one"));
            await all;
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("late\ntrue\none\nall\n", run.StandardOutput);
    }

    // A library publishes the inferred tuple, void positions included.
    [Fact]
    public async Task AllOfDifferentTypesCrossesProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Loads", [], ("load.ts", """
            async function save(): Promise<void> {}
            export async function load() { return Promise.all([save(), Promise.resolve(4), Promise.resolve("t")]); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { load } from "Loads/load.ts";
            const [, count, text] = await load();
            console.log(count + 1, text.length);
            """)]);
        Assert.Equal("5 1\n", run.StandardOutput);
    }

    // No thenables.
    [Fact]
    public async Task AllRefusesAThenable()
    {
        var result = await Toolchain.CompileAsync("class Later { then(f: () => void): void { f(); } } await Promise.all([Promise.resolve(1), new Later()]);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(
            "Passing a thenable without the PromiseLike signature to Promise.all is not in Caldril at level 4.", StringComparison.Ordinal));
    }

    // The index analyses programs the profile refuses: each dynamic import keeps its module's type.
    [Fact]
    public void AllOfDynamicImportsNamesEachModulesMembers()
    {
        const string source = "const [left, right] = await Promise.all([import('./left'), import('./right')]);\nleft.one(1); right.two('x');";
        var analysis = TypeScriptCompiler.Analyze([new("left.ts", "export function one(n: number): number { return n; }"),
            new("right.ts", "export function two(s: string): string { return s; }"), new("app.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("left.ts", analysis.SymbolAt("app.ts", source.IndexOf("one(", StringComparison.Ordinal))?.Key.Path);
        Assert.Equal("right.ts", analysis.SymbolAt("app.ts", source.IndexOf("two(", StringComparison.Ordinal))?.Key.Path);
    }

    // The call's type may store the result otherwise than the promise does:
    // the promise given back then settles as that one, a turn after it. Otherwise it is the promise itself.
    [Fact]
    public async Task ResolveOfAPromiseAtAWiderResultSettlesAsThatPromise()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Named { name: string }
            class Dog { constructor(public name: string, public age: number) {} }
            async function fails(): Promise<never> { throw new Error("boom"); }
            function optional<T>(p: Promise<T>): Promise<T | undefined> { return Promise.resolve<T | undefined>(p); }
            function base<T extends number>(p: Promise<T>): Promise<number> { return Promise.resolve<number>(p); }
            function either(x: number | Promise<number>): Promise<number | string> { return Promise.resolve<number | string>(x); }
            const p = Promise.resolve(3);
            const none: Promise<undefined> = Promise.resolve(undefined);
            console.log(Promise.resolve(p) === p);
            const wide = await Promise.resolve<number | string>(p);
            console.log(typeof wide, wide);
            await Promise.resolve<void>(none);
            console.log((await Promise.resolve<Named>(Promise.resolve(new Dog("Rex", 3)))).name);
            console.log(await optional(Promise.resolve("s")), await base(p), await either(1), await either(p));
            await Promise.resolve<number>(fails()).catch(e => { console.log(e instanceof Error ? e.message : "?"); return 0; });
            await Promise.resolve<void>(fails()).catch(e => { console.log(e instanceof Error ? e.message : "?"); });
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\nnumber 3\nRex\ns 3 1 3\nboom\nboom\n", run.StandardOutput);
    }

    [Fact]
    public async Task ResolveRefusesAResultItCannotStore()
    {
        var result = await Toolchain.CompileAsync("const p = Promise.resolve([1]); await Promise.resolve<(number | string)[]>(p);");
        Assert.Null(result.Image);
        Assert.Equal("Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Expose a readonly view or copy the fields.",
            Assert.Single(result.Diagnostics.Items).Message);
    }
}
