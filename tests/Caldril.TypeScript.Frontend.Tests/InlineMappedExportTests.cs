namespace Caldril.TypeScript.Frontend.Tests;

// spec: TS-LINK-003(21)
// A library's generic code goes through the members of a mapped type that has no name of its own. The program answers for its
// objects all the same.
public sealed class InlineMappedExportTests
{
    private static async Task Prints(string expected, string library, string program)
    {
        var built = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", library));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [built], [("app.ts", program)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }

    [Fact]
    public Task AnEventBusKeepsItsHandlersInAnInlineType() => Prints("2\n3\n1 1 0\n0\n10\n", """
        export type Handler<E> = (event: E) => void;
        export class EventBus<Events extends object> {
            private readonly handlers: { [K in keyof Events]?: Handler<Events[K]>[] } = {};
            on<K extends keyof Events>(name: K, handler: Handler<Events[K]>): () => void {
                const list = (this.handlers[name] ??= []);
                list.push(handler);
                return () => { const at = list.indexOf(handler); if (at >= 0) list.splice(at, 1); };
            }
            emit<K extends keyof Events>(name: K, event: Events[K]): number {
                const list = this.handlers[name] ?? [];
                for (const handler of list) handler(event);
                return list.length;
            }
        }
        """, """
        import { EventBus } from "Lib/lib.ts";
        const bus = new EventBus<{ a: number; b: string; c: boolean }>();
        const off = bus.on("a", n => console.log(n + 1));
        bus.on("b", s => console.log(s.length));
        console.log(bus.emit("a", 1), bus.emit("b", "xyz"), bus.emit("c", true));
        off();
        console.log(bus.emit("a", 1));
        interface Other { a: { size: number } }
        const other = new EventBus<Other>();
        other.on("a", e => console.log(e.size));
        other.emit("a", { size: 10 });
        """);

    [Fact]
    public Task TwoInlineTypesOfOneClassStayApart() => Prints("1 x\nb 2\n", """
        export class Pair<T extends object> {
            private readonly first: { [K in keyof T]?: T[K][] } = {};
            private readonly second: { [K in keyof T]?: { at: T[K] } } = {};
            put<K extends keyof T>(key: K, value: T[K]): void { (this.first[key] ??= []).push(value); this.second[key] = { at: value }; }
            count<K extends keyof T>(key: K): number { return this.first[key]?.length ?? 0; }
            last<K extends keyof T>(key: K): T[K] | undefined { return this.second[key]?.at; }
        }
        """, """
        import { Pair } from "Lib/lib.ts";
        const p = new Pair<{ s: string; n: number }>();
        p.put("s", "x");
        console.log(p.count("s"), p.last("s"));
        p.put("s", "b");
        console.log(p.last("s"), p.count("s"));
        """);

    [Fact]
    public Task AnInlineTypeInTheSignatureIsTheSameOne() => Prints("a,b\n3 y\n", """
        export function names<T extends object>(rules: { [K in keyof T]: (value: T[K]) => string }): string { return Object.keys(rules).join(","); }
        export function run<T extends object, K extends keyof T>(rules: { [P in keyof T]: (value: T[P]) => string }, key: K, value: T[K]): string { return rules[key](value); }
        """, """
        import { names, run } from "Lib/lib.ts";
        interface Row { a: number; b: string }
        const rules = { a: (n: number) => `${n + 1}`, b: (s: string) => s };
        console.log(names<Row>(rules));
        console.log(run<Row, "a">(rules, "a", 2), run<Row, "b">(rules, "b", "y"));
        """);

    [Fact]
    public Task AnInlineTypeOfTwoParametersKeepsBoth() => Prints("true false\n", """
        export class Grants<Subject, R extends object> {
            private readonly tests: { [K in keyof R]?: ((subject: Subject, item: R[K]) => boolean)[] } = {};
            allow<K extends keyof R>(kind: K, test: (subject: Subject, item: R[K]) => boolean): this { (this.tests[kind] ??= []).push(test); return this; }
            may<K extends keyof R>(kind: K, subject: Subject, item: R[K]): boolean { return (this.tests[kind] ?? []).some(test => test(subject, item)); }
        }
        """, """
        import { Grants } from "Lib/lib.ts";
        interface User { id: string }
        interface Post { owner: string }
        const g = new Grants<User, { post: Post }>().allow("post", (u, p) => u.id === p.owner);
        console.log(g.may("post", { id: "a" }, { owner: "a" }), g.may("post", { id: "b" }, { owner: "a" }));
        """);

    // The second class goes through the members of the first one's mapped type, with its own type parameters.
    [Fact]
    public Task AnotherClassReadsTheMembers() => Prints("may edit post\nmay not edit post\nmay read page\nmay not read post\nfalse\n", """
        type Rule<S, R, K extends keyof R> = { readonly actions: readonly string[]; readonly when?: (subject: S, item: R[K]) => boolean };
        export class Role<S, R extends object> {
            readonly rules: { [K in keyof R]?: Rule<S, R, K>[] } = {};
            can<K extends keyof R>(kind: K, actions: readonly string[], when?: (subject: S, item: R[K]) => boolean): this {
                (this.rules[kind] ??= []).push({ actions, ...(when && { when }) });
                return this;
            }
        }
        export class Policy<S extends { readonly roles: readonly string[] }, R extends object> {
            private readonly roles = new Map<string, Role<S, R>>();
            role(name: string): Role<S, R> { const role = new Role<S, R>(); this.roles.set(name, role); return role; }
            may<K extends keyof R>(subject: S, action: string, kind: K, item: R[K]): boolean {
                for (const name of subject.roles) {
                    const role = this.roles.get(name);
                    if (!role) continue;
                    for (const { actions, when } of role.rules[kind] ?? [])
                        if (actions.includes(action) && (!when || when(subject, item))) return true;
                }
                return false;
            }
        }
        """, """
        import { Policy, Role } from "Lib/lib.ts";
        interface User { id: string; roles: string[] }
        interface Kinds { post: { by: string }; page: { path: string } }
        const policy = new Policy<User, Kinds>();
        policy.role("author").can("post", ["edit"], (user, post) => user.id === post.by).can("page", ["read"]);
        const ann: User = { id: "ann", roles: ["author"] };
        function show<K extends keyof Kinds>(action: string, kind: K, item: Kinds[K]): void {
            console.log(`${policy.may(ann, action, kind, item) ? "may" : "may not"} ${action} ${kind}`);
        }
        show("edit", "post", { by: "ann" });
        show("edit", "post", { by: "bob" });
        show("read", "page", { path: "/" });
        show("read", "post", { by: "ann" });
        console.log(new Role<number, { a: string }>().rules.a !== undefined);
        """);
}
