using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

public sealed class PlanBranchTests
{
    public static TheoryData<string, string, string, string> Ordinary { get; } = new()
    {
        { "LB-664", "", """
            abstract class A { abstract m(x: number): number; abstract m(x: string): string; } class B extends A { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } } const a: A = new B(); console.log(a.m(1) + 1, a.m("s"));
            """, "2 s\n" },
        { "LB-526", "", """
            class A<T> { m(x: T): T | undefined { return x; } } class B<T> extends A<T> { override m(x: T): T { return x; } } console.log(new B<number>().m(1));
            """, "1\n" },
        { "LB-526", "", """
            class A { m(): number | string { return 1; } } class B<T> extends A { override m(): number { return 2; } } console.log(new B<number>().m()); const a: A = new B<number>(); console.log(a.m());
            """, "2\n2\n" },
        { "LB-549", "", """
            class A { m<T>(x: T): T { return x; } } class B extends A { override m<T, U>(x: T): T { return x; } } console.log(new B().m(1));
            """, "1\n" },
        { "LB-549", "", """
            class A { m<T, U>(x: T, y: U): T { return x; } } class B extends A { override m<T>(x: T, y: unknown): T { return x; } } console.log(new B().m(1, 2));
            """, "1\n" },
        { "LB-549", "", """
            class A { m<T>(x: T): number { return 1; } } class B extends A { override m(x: unknown): number { return 2; } } console.log(new B().m(1));
            """, "2\n" },
        { "LB-550", "", """
            class A { m(x: number): number { return 1; } } class B extends A { override m<T>(x: T): number { return 2; } } console.log(new B().m(1));
            """, "2\n" },
        { "LB-571", "", """
            class Base<T> { m<U>(x: T, u: U): T | undefined { return x; } } class D extends Base<number> { override m<U>(x: number, u: U): number { return x; } } console.log(new D().m(1, "a"));
            """, "1\n" },
        { "LB-073", "", """
            function f(a: number): number; function f(a: number, b: void): number; function f(a: number): number { return a; }
            console.log(f(1, undefined));
            """, "1\n" },
        { "LB-073", "", """
            class A { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } } class B extends A { k(): number { return super.m(1) + this.m(2); } } console.log(new B().k());
            """, "3\n" },
        { "LB-073", "", """
            class A { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } } console.log(new A().m(1));
            """, "1\n" },
        { "LB-073", "", """
            class A { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } } const y = new A().m(1) + 1; console.log(y, new A().m("b").length);
            """, "2 1\n" },
        { "LB-073", "", """
            class A { m(x: number): number; m(x: string, y: number): string; m(x: number | string): number | string { return x; } } const a: A | undefined = new Map<string, A>([["a", new A()]]).get("a"); console.log((a?.m(1) ?? 0) + 1, a?.m("a", 2));
            """, "2 a\n" },
        { "LB-075", "", """
            class X { a = 1; } class Y extends X { b = 2; } function f(x: number): X; function f(x: string): Y; function f(x: number | string): X { return new Y(); } console.log(f("a").b);
            """, "2\n" },
        { "LB-075", "", """
            class X<T> { constructor(readonly v: T) { } m(): T; m(d: T): T; m(d?: T): T { return d ?? this.v; } } console.log(new X(1).m(), new X(1).m(4));
            """, "1 4\n" },
        { "LB-075", "", """
            class A<T> { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } } class B extends A<boolean> { t(): number { return super.m(1) + 1; } } class C<T> extends A<T> { t(): string { return super.m("a").toUpperCase(); } u(): number { return this.m(4) + 1; } } console.log(new B().t(), new C<number>().t(), new C<number>().u());
            """, "2 A 5\n" },
        { "LB-075", "", """
            class A<T> { constructor(readonly v: T) { } m(): T; m(n: number): T[]; m(n?: number): T | T[] { return n === undefined ? this.v : [this.v]; } } class C<T> extends A<T> { t(): T { return super.m(); } u(): number { return super.m(1).length; } } console.log(new C(3).t(), new C("a").u());
            """, "3 1\n" },
        { "LB-079", "", """
            function f<T extends string>(x: T): string { return x.toUpperCase(); } console.log(f("a"));
            """, "A\n" },
        { "LB-079", "", """
            function f<T extends number>(x: T): string { return x.toFixed(1); } console.log(f(1));
            """, "1.0\n" },
        { "LB-079", "", """
            function f<T extends string>(x: T): string { return x.toString() + x.trim() + x.charAt(0); } console.log(f("ab"));
            """, "ababa\n" },
        { "LB-079", "", """
            class K<T extends string> { constructor(readonly t: T) { } u(): string { return this.t.toUpperCase(); } } console.log(new K("a").u());
            """, "A\n" },
        { "LB-228", "", """
            const a = [[1], [2]]; const f: (number | string)[] = a.flat(); console.log(f.join());
            """, "1,2\n" },
        { "LB-228", "", """
            const a = [[1], [2]]; const g: unknown[] = a.flat(); console.log(g.length);
            """, "2\n" },
        { "LB-228", "", """
            const a = [[[1]], [[2]]]; const f: (number | string)[] = a.flat(2); console.log(f.join()); const h: (number | string)[] = a.flat(9); console.log(h.join());
            """, "1,2\n1,2\n" },
        { "LB-228", "", """
            const a: string[][] = [["a"]]; const f: (string | null)[] = a.flat(); console.log(f.length); const g = a.flat(); g.push("b"); console.log(a[0]!.length);
            """, "1\n1\n" },
        { "LB-228", "", """
            interface I { readonly x: number } class C { x = 1; } const a = [[new C()]]; const f: I[] = a.flat(); console.log(f[0]!.x);
            """, "1\n" },
        { "LB-401", "", """
            console.log([1, 2].flatMap(x => x > 1 ? "a" : x).join());
            """, "1,a\n" },
        { "LB-228", "", """
            const a: (number | number[])[] = [1, [2]]; console.log(a.flat().join());
            """, "1,2\n" },
        { "LB-401", "", """
            console.log([1, 2].flatMap(x => x > 1 ? [x] : x).length, [1, 2].flatMap(x => x > 1 ? [x] : undefined).length);
            """, "2 2\n" },
        { "LB-401", "", """
            console.log([1].flatMap(x => { }).length);
            """, "1\n" },
        { "LB-401", "", """
            [1].flatMap(x => { console.log(x); });
            """, "1\n" },
        { "LB-401", "", """
            const f: void[] = [1].flatMap(x => { }); console.log(f.length);
            """, "1\n" },
        { "LB-664", "", """
            class A { m(x: number): number { return 1; } } class B extends A { override m(x: number, y?: string, ...z: number[]): number { return z.length; } } const a: A = new B(); console.log(a.m(1));
            """, "0\n" },
        { "LB-526", "", """
            class A<T> { m(x: T): T | undefined { return x; } } class B<T> extends A<T> { override m(x: T): T { return x; } } console.log(new B<number>().m(1)); const a: A<number> = new B<number>(); console.log((a.m(2) ?? 0) + 1);
            """, "1\n3\n" },
        { "LB-526", "", """
            class Box<T> { constructor(readonly v: T) { } } class N extends Box<number> { constructor() { super(4); } } class A { m(): Box<number> { return new Box(1); } } class B extends A { override m(): N { return new N(); } } const a: A = new B(); console.log(a.m().v);
            """, "4\n" },
        { "LB-526", "", """
            class Box<T> { constructor(readonly v: T) { } } class Bx<T> extends Box<T> { } class A { m(): Box<number> { return new Box(1); } } class B extends A { override m(): Bx<number> { return new Bx(5); } } const a: A = new B(); console.log(a.m().v);
            """, "5\n" },
        { "LB-665", "", """
            interface I { readonly a: number } class C implements I { a = 7; } class A { m(): I | null { return null; } } class B extends A { override m(): C | null { return new C(); } } const a: A = new B(); console.log(a.m()?.a);
            """, "7\n" },
        { "LB-665", "", """
            class A { m(): unknown { return 1; } } class B extends A { override m(): void { } } const a: A = new B(); console.log(typeof a.m());
            """, "undefined\n" },
        { "LB-665", "", """
            class A { m(): unknown { return 1; } } class B extends A { override m(): never { throw new Error("x"); } } const a: A = new B(); try { a.m(); } catch { console.log("c"); } class C { m(): number { return 1; } } class D extends C { override m(): never { throw new Error("x"); } } const c: C = new D(); try { c.m(); } catch { console.log("d"); }
            """, "c\nd\n" },
        { "LB-727", """
            export function f(x: void): number { return 1; } export function id<T>(x: T): T { return x; } export class A { m(x: void): number { return 1; } } export class G<T> { m(x: T): number { return 1; } } export function h(x: never): number { return 1; }
            """, """
            import { f, id, A, G, h } from "lib/lib.ts";
            console.log(f(undefined), f()); id<void>(undefined); console.log(new A().m(undefined), new A().m(), new G<void>().m(undefined)); try { h(((): never => { throw new Error("a"); })()); } catch { console.log("c"); }
            """, "1 1\n1 1 1\nc\n" },
        { "LB-725", """
            export function p(x: number): () => void; export function p(x: string): () => number; export function p(x: number | string): () => number { return () => 1; } export class K { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return x; } static s(x: number): number; static s(x: string): string; static s(x: number | string): number | string { return x; } }
            """, """
            import { p, K } from "lib/lib.ts";
            p(1)(); console.log(p("a")(), new K().m(1) + 1, K.s("b"));
            """, "1 2 b\n" },
        { "LB-551", "", """
            interface R { a: number; b: string } class A { m<K extends keyof R>(r: R, k: K): R[K] { return r[k]; } } class B extends A { override m<K extends keyof R>(r: R, k: K): R[K] { const x: R[K][] = [r[k]]; return x[0]!; } } const a: A = new B(); console.log(a.m({ a: 1, b: "x" }, "b"));
            """, "x\n" },
        { "LB-551", "", """
            class A { m<T>(x: T): number { return 1; } } class B extends A { override m<T>(x: T): number { const m = new Map<string, T[]>(); m.set("a", [x]); return m.size; } } const a: A = new B(); console.log(a.m("a"));
            """, "1\n" },
        { "LB-167", "", """
            class A { v = 1; } class B { v = 2; k = 1; } class E extends Error { q = 1; } class F extends Error { r = 1; }
            function f(u: A | B) { u.v = 5; return u.v; } function g<T extends A | B>(u: T) { u.v = 6; return u.v; } function h(u: E | F) { u.message = "x"; return u.message; }
            console.log(f(new A()), g(new B()), h(new F("f")));
            """, "5 6 x\n" },
        { "LB-167", "", """
            class A { v = 1; message = "a"; } class G<T> { constructor(public v: T) { } g = 1; } function f(u: A | G<number>) { u.v = 5; return u.v; } function g(u: A | Error) { u.message = "x"; return u.message; }
            console.log(f(new A()), f(new G(1)), g(new A()), g(new Error("e")));
            """, "5 5 x x\n" },
        { "LB-118", "", """
            abstract class S { abstract j<T>(xs: T[]): string; } class A extends S { j<T>(xs: T[]) { return xs.join("-"); } } const s: S = new A(); const e: never[] = [];
            class P<T> { constructor(readonly v: T) { } toString<U>(u?: U) { return "p"; } }
            console.log(s.j([1, 2]), s.j(["a"]), `[${e.join()}]`, [new P(1)].join(), `${new P("a")}`, String(new P(2)), [new P(1), new P(2)].join("+"));
            """, "1-2 a [] p p p p+p\n" },
        { "LB-118", "", """
            class P { toString() { return "p"; } } function f(x?: (string | number)[], y?: P[]) { return `${x?.join("-")} ${y?.join("+")}`; }
            function g<T extends readonly P[]>(x: T) { return x.join("/"); } function h<T>(x?: T[]) { return x?.join("-"); }
            console.log(f(), f([1, "a"], [new P(), new P()]), g([new P(), new P()]), h([1, 2]), h<number>());
            """, "undefined undefined 1-a p+p p/p 1-2 undefined\n" },
        { "LB-406", "", """
            const isN = (x: unknown): x is number => typeof x === "number"; function f(x?: unknown[]) { return x?.filter(isN); } function g(x?: number[]) { return x?.filter(v => v > 1); }
            console.log(f([1, "a"])?.length, f()?.length, g([1, 2, 3])?.join(), g()?.length);
            """, "1 undefined 2,3 undefined\n" },
        { "LB-030", "", """
            class K { a = 1; } function f<T extends unknown>(x: T): never { throw x; }
            try { f(new K()); } catch (e) { console.log(e instanceof K); }
            """, "true\n" },
        { "LB-331", "", """
            class K { a = 1; } function* g(): Generator<number, void, unknown> { try { yield 1; } catch (e) { console.log(e instanceof K); } }
            function f(x: object, y: K | null) { const a = g(); a.next(); a.throw(x); const b = g(); b.next(); b.throw(y); } f(new K(), new K());
            """, "true\ntrue\n" },
    };

    [Theory]
    [MemberData(nameof(Ordinary))]
    public async Task OrdinaryCodeWorks(string branch, string library, string source, string expected)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, await LibrariesAsync(library), [("app.ts", source)], branch);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private static async Task<TypeScriptLibrary[]> LibrariesAsync(string source) =>
        source.Length == 0 ? [] : [await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "lib", [], ("lib.ts", source))];
}
