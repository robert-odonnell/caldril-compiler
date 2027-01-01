using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Generic code over a mapped type whose names are not simply those of one type parameter: the kinds of a union of actions, or
// the members of a T without some.
public sealed class ComputedMappedTypeTests
{
    private const string Slices = """
        export interface Action<T extends string = string> { readonly type: T }
        export type Reducer<S, A extends Action> = (state: S, action: A) => S;
        type Cases<S, A extends Action> = { [Type in A["type"]]?: (state: S, action: A & { type: Type }) => S };
        export function slice<S, A extends Action>(initial: S, cases: Cases<S, A>): Reducer<S, A> {
            return (state, action) => {
                const handle = cases[action.type as A["type"]];
                return handle ? handle(state, action) : state;
            };
        }
        """;

    private const string UsesSlices = """
        type Event = { type: "add"; n: number } | { type: "reset" } | { type: "other" };
        const r = slice<number, Event>(0, { add: (s, a) => s + a.n, reset: () => 0 });
        console.log(r(1, { type: "add", n: 2 }), r(5, { type: "reset" }), r(5, { type: "other" }));
        """;

    private const string Handlers = """
        export type Handlers<M> = { readonly [K in keyof M]: (payload: M[K]) => string };
        export function dispatch<M, K extends keyof M>(handlers: Handlers<M>, key: K, payload: M[K]): string {
            const handle = handlers[key];
            return handle(payload);
        }
        """;

    private const string UsesHandlers = """
        type Jobs = { print: string; count: number };
        const handlers = { print: (s: string) => s.toUpperCase(), count: (n: number) => String(n + 1) };
        console.log(dispatch<Jobs, "print">(handlers, "print", "sent"), dispatch<Jobs, "count">(handlers, "count", 2));
        """;

    [Theory]
    [InlineData("number", "'wrong'")]
    [InlineData("number | string", "false")]
    [InlineData("{ readonly type: 'one' } | { readonly type: 'two' }", "{ type: 'other' }")]
    public async Task ASelectedHandlerChecksItsOwnArgumentBeforeCalling(string accepted, string supplied)
    {
        var source = Handlers + "\n" + $$"""
            type Jobs = { print: string; count: {{accepted}} };
            dispatch<Jobs, "count">({
                print: (s: string) => s,
                count: (_: {{accepted}}) => { console.log("called"); return "ok"; },
            }, "count", {{supplied}});
            """;
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(accepted.StartsWith('{') ? "TS2322" : "TS2345", error.ExternalCode);
        Assert.Contains("not assignable", error.Message);
    }

    [Fact]
    public async Task ASelectedHandlerCannotNarrowItsFutureResult()
    {
        var compiled = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            type Handlers<M> = { readonly [K in keyof M]: (payload: M[K]) => string };
            function dispatch<M extends Record<string, unknown>>(handlers: Handlers<M>, key: string, payload: unknown): "yes" {
                const handle = handlers[key] as (payload: unknown) => "yes";
                return handle(payload);
            }
            """);
        Assert.Null(compiled.Image);
        var error = Assert.Single(compiled.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.", error.Message);
    }

    private const string Stores = """
        export interface HasId { readonly id: string }
        export class Store<T extends HasId> {
            constructor(private item: T) {}
            update(change: Partial<Omit<T, "id">> | ((current: T) => T)): T {
                return this.item = typeof change === "function" ? change(this.item) : { ...this.item, ...change };
            }
            merge(change: Partial<Omit<T, "id">>): T { return this.item = { ...this.item, ...change }; }
        }
        """;

    private const string UsesStores = """
        const s = new Store<{ readonly id: string; n: number; t: string }>({ id: "a", n: 1, t: "x" });
        console.log(JSON.stringify(s.update({ n: 2 })));
        console.log(JSON.stringify(s.update(c => ({ ...c, t: "y" }))));
        console.log(JSON.stringify(s.merge({ t: "z" })));
        """;

    private const string Reducers = """
        export interface Base { readonly type: string }
        export type Reducers<S, E extends Base> = { readonly [T in E["type"]]: (state: S, event: E & { type: T }) => S };
        export interface Decider<S, E extends Base> { readonly initial: S; readonly evolve: Reducers<S, E> }
        export class Repo<S, E extends Base> {
            constructor(private readonly decider: Decider<S, E>) {}
            fold(events: readonly E[]): S { return events.reduce((s, e) => this.apply(s, e), this.decider.initial); }
            private apply(state: S, event: E): S {
                const evolve = this.decider.evolve[event.type as E["type"]];
                return evolve(state, event);
            }
        }
        """;

    private const string UsesReducers = """
        type Event = { type: "add"; n: number } | { type: "reset" };
        const repo = new Repo<number, Event>({ initial: 1, evolve: { add: (s, e) => s + e.n, reset: () => 0 } });
        console.log(repo.fold([{ type: "add", n: 2 }]), repo.fold([{ type: "reset" }, { type: "add", n: 7 }]));
        """;

    [Theory]
    [InlineData(Handlers, UsesHandlers, "SENT 3\n")]
    [InlineData(Slices, UsesSlices, "3 0 5\n")]
    [InlineData(Stores, UsesStores, "{\"id\":\"a\",\"n\":2,\"t\":\"x\"}\n{\"id\":\"a\",\"n\":2,\"t\":\"y\"}\n{\"id\":\"a\",\"n\":2,\"t\":\"z\"}\n")]
    [InlineData(Reducers, UsesReducers, "3 7\n")]
    public async Task OneProgram(string generic, string use, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, generic + "\n" + use);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }

    [Theory]
    [InlineData(Handlers, "dispatch", UsesHandlers, "SENT 3\n")]
    [InlineData(Slices, "slice", UsesSlices, "3 0 5\n")]
    [InlineData(Stores, "Store", UsesStores, "{\"id\":\"a\",\"n\":2,\"t\":\"x\"}\n{\"id\":\"a\",\"n\":2,\"t\":\"y\"}\n{\"id\":\"a\",\"n\":2,\"t\":\"z\"}\n")]
    [InlineData(Reducers, "Repo", UsesReducers, "3 7\n")]
    public async Task ALibraryAndAProgram(string generic, string name, string use, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", generic));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", $"import {{ {name} }} from \"Lib/lib.ts\";\n{use}")]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }
}
