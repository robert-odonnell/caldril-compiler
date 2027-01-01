namespace Caldril.TypeScript.Frontend.Tests;

// Programs that TypeScript accepts and that ended in an internal error of lowering or of the profile check.
public sealed class CallbackAndSuperFormTests
{
    // A rest parameter takes an array of the values the library's method has left for it.
    [Theory]
    [InlineData("3\n3\n", "[1, 2].forEach((...a: (number | number[])[]) => { console.log(a.length); });")]
    [InlineData("1 0 2\n2 1 2\n", "[1, 2].forEach((...a: [number, number, number[]]) => { console.log(a[0], a[1], a[2].length); });")]
    [InlineData("1 2\n2 2\n", "[1, 2].forEach((x, ...a: (number | number[])[]) => { console.log(x, a.length); });")]
    [InlineData("1\n3\n", "[1, 2].map((x, ...a: [number, number[]]) => x + a[0]).forEach((x) => { console.log(x); });")]
    [InlineData("3 1\n3 2\n", "[1, 2].forEach((...a) => { console.log(a.length, a[0]); });")]
    [InlineData("12\n", "console.log([1, 2, 3].reduce((a, b, ...r: (number | number[])[]) => a + b + r.length, 0));")]
    [InlineData("2,2\n", "console.log(Array.from([1, 2], (...a: number[]) => a.length).join());")]
    [InlineData("3\n", "new Map([[\"a\", 1]]).forEach((...a: unknown[]) => { console.log(a.length); });")]
    [InlineData("1,2\n", "console.log([2, 1].sort((...a: number[]) => a[0]! - a[1]!).join());")]
    [InlineData("3\n", "const h = (...a: (number | number[])[]): void => { console.log(a.length); }; [1].forEach(h);")]
    [InlineData("3\n3\n", "[1, 2].forEach((...a: [number, number, number[]?]) => { console.log(a.length); });")]
    [InlineData("ax3a\n", "console.log(\"aba\".replace(\"b\", (...m: unknown[]) => \"x\" + m.length));")]
    [InlineData("3\n2\n3\n2\n", "function g<T>(xs: T[]): void { xs.forEach((...a: unknown[]) => { console.log(a.length); }); xs.forEach((x, ...a: (number | T[])[]) => { console.log(a.length); }); } g([\"p\"]); g([1]);")]
    [InlineData("3,3 4 true\n", "console.log([1, 2].map((...a: unknown[]) => a.length).join(), [3, 4].filter((...a: unknown[]) => a[1] === 1).join(), [1, 2].some((x, i, ...r: number[][]) => r[0]!.length === 2));")]
    [InlineData("7 0 1 2\n8 1 1 2\n", "function f(a: number, b: number, ...c: number[][]): void { console.log(a, b, c.length, c[0]!.length); } [7, 8].forEach(f);")]
    [InlineData("2 2,2\n", "console.log(Array.from(new Map([[\"a\", 1]]).keys(), (...a: unknown[]) => a.length).join(), Array.from(new Uint8Array(2), (...a: number[]) => a.length).join());")]
    [InlineData("3,3 true\n", "const count = (...a: unknown[]): number => a.length; const any = (...a: (number | string | number[])[]): boolean => a.length > 1; console.log([1, 2].map(count).join(), [1].some(any));")]
    public Task ACallbackCanTakeARestParameter(string output, string source) => Prints(output, source);

    // An adapter converts what the library passes and what the callback gives.
    [Theory]
    [InlineData("1,2 3\n", "function all<T extends number[]>(xs: T[]): string { const same = (x: T): T => x; const size = (x: number[]): number => x.length; return xs.flatMap(same).join() + \" \" + xs.concat(xs, xs).map(size).length; } console.log(all([[1, 2]]));")]
    [InlineData("4 4\n", "function first<T extends { a: number }>(xs: T[]): number { const read = (x: { readonly a: number }): number => x.a; return xs.map(read)[0]!; } class P { a = 4; } console.log(first([{ a: 4 }]), first([new P()]));")]
    [InlineData("1,2 a\n", "function texts<T extends string | number>(xs: T[]): string { const text = (x: string | number): string => String(x); return xs.map(text).join(); } console.log(texts([1, 2]), texts([\"a\"]));")]
    [InlineData("2\nz\n", "const o: { m(x: number): void } = { m(x: number | string): number { console.log(x); return 1; } }; o.m(2); const v: { t(): string | undefined } = { t: () => \"z\" }; console.log(v.t() ?? \"none\");")]
    [InlineData("caught\n", "function stop(): never { throw new Error(\"s\"); } try { [1].map(stop); } catch { console.log(\"caught\"); }")]
    [InlineData("1 2\n", "class A { a = 1; } class B extends A { b = 2; } const read = (x: A, i: number): number => x.a + i; const same = (x: B): A => x; const all: A[] = [new B()].map(same); console.log([new B()].map(read)[0], all.length + 1);")]
    public Task ACallbackTakesTheLibrarysValuesAtItsOwnTypes(string output, string source) => Prints(output, source);

    // An adapter makes the object that iterates what the library passes, for each call.
    [Theory]
    [InlineData("2 2\n", "const f = (x: Iterable<number>): number => [...x].length; console.log([[1, 2]].map(f).join(), [[1, 2]].map((x: Iterable<number>) => [...x].length).join());")]
    [InlineData("2,2\n", "console.log([1, 2].map((x, i, all: Iterable<number>) => [...all].length).join());")]
    [InlineData("1 2\n", "const f = (...x: Iterable<number>[]): string => x.length + \" \" + [...x[0]!].length; void Promise.resolve([1, 2]).then(f).then((s) => { console.log(s); });")]
    [InlineData("1+2 3\n", "console.log([[[1, 2]], [[3]]].map((x: Iterable<Iterable<number>>) => [...x].map((y) => [...y].join(\"+\")).join()).join(\" \"));")]
    [InlineData("number1number2\n", "console.log([[1, 2]].map((x: Iterable<number | string>) => { let s = \"\"; for (const v of x) s += typeof v + v; return s; }).join());")]
    [InlineData("1,2 a\n", "function g<T>(xs: T[][]): T[] { return xs.flatMap((x: Iterable<T>) => [...x]); } console.log(g([[1], [2]]).join(), g([[\"a\"]]).join());")]
    [InlineData("1,none\n", "const xs: (number[] | undefined)[] = [[1], undefined]; console.log(xs.map((x: Iterable<number> | undefined) => x === undefined ? \"none\" : [...x].join()).join());")]
    [InlineData("3\na\n1,2\n", "[new Set([3])].forEach((x: Iterable<number>) => { console.log([...x].join()); }); [\"a\"].forEach((x: Iterable<string>) => { console.log([...x].join()); }); function* it(): Generator<number> { yield 1; yield 2; } [it()].forEach((x: Iterable<number>) => { console.log([...x].join()); });")]
    public Task ACallbackTakesWhatItIsPassedAsAnIterable(string output, string source) => Prints(output, source);

    // Each member of the union gets the view that the callback reads it by.
    [Theory]
    [InlineData("a,b\n", "class A { t = \"a\"; v = 1; } class B { t = \"b\"; w = 2; } const us: (A | B)[] = [new A(), new B()]; console.log(us.map((u: { readonly t: string }) => u.t).join());")]
    [InlineData("1,0\n", "class A { v = 1; } class B { v = 2; w = 1; } const us: (A | B | undefined)[] = [new A(), undefined]; console.log(us.map((u: { readonly v: number } | undefined) => u?.v ?? 0).join());")]
    [InlineData("1,2\n", "class A { v = 1; } class B { v = 2; w = 1; } function g<T extends A | B>(us: T[]): string { return us.map((u: { readonly v: number }) => u.v).join(); } console.log(g([new A(), new B()]));")]
    public Task ACallbackReadsAUnionByAMemberAllHave(string output, string source) => Prints(output, source);

    [Theory]
    [InlineData("2 true\n", "void Promise.resolve([1, 2]).then((x: Iterable<number>, y?: number) => { console.log([...x].length, y === undefined); });")]
    [InlineData("2\n", "const h: ((x: Iterable<number>) => void) | undefined = (x) => { console.log([...x].length); }; void Promise.resolve([1, 2]).then(h);")]
    [InlineData("1\n", "class P { a = 1; } const show = (n: { readonly a: number }): void => { console.log(n.a); }; void Promise.resolve(new P()).then(show);")]
    public Task AReactionHandlerTakesTheResultAtItsOwnType(string output, string source) => Prints(output, source);

    // A reaction passes its handler one value. Any other parameter is optional, and absent.
    [Theory]
    [InlineData("1 true\n", "void Promise.resolve(1).then((x, y?: number) => { console.log(x, y === undefined); });")]
    [InlineData("1 5\n", "void Promise.resolve(1).then((x, y = 5) => { console.log(x, y); });")]
    [InlineData("1 0\n", "void Promise.resolve(1).then((x, ...y: number[]) => { console.log(x, y.length); });")]
    [InlineData("1\n", "void Promise.resolve(1).then((...y: number[]) => { console.log(y.length); });")]
    [InlineData("true\n", "void Promise.reject(new Error(\"e\")).catch((e: unknown, y?: number) => { console.log(y === undefined); });")]
    [InlineData("s1\n", "void Promise.resolve(\"s\").then((x, y?: number) => x + (y ?? 1)).then((s) => { console.log(s); });")]
    [InlineData("1 1\n", "void Promise.resolve(1).then((...a) => { console.log(a.length, a[0]); });")]
    [InlineData("1 3\n", "const h = (...y: number[]): void => { console.log(y.length, y[0]); }; void Promise.resolve(3).then(h);")]
    public Task AReactionHandlerCanHaveParametersOfItsOwn(string output, string source) => Prints(output, source);

    // `super.m?.()` asks the base class, not the object.
    [Theory]
    [InlineData("2\n", "class A { f?(): number { return 1; } } class B extends A { override f(): number { return (super.f?.() ?? 5) + 1; } } console.log(new B().f());")]
    [InlineData("6\n", "class A { f?(): number; } class B extends A { override f(): number { return (super.f?.() ?? 5) + 1; } } console.log(new B().f());")]
    [InlineData("6\n", "function z(): number { console.log(\"z\"); return 1; } class A { f?(x: number): number; } class B extends A { override f(x: number): number { return (super.f?.(z()) ?? 5) + x; } } console.log(new B().f(1));")]
    [InlineData("4\n", "class A { f?(): number; } class M extends A { override f(): number { return 3; } } class B extends M { override f(): number { return super.f?.() + 1; } } console.log(new B().f());")]
    [InlineData("2\n", "class A { f(): number { return 1; } } class B extends A { override f(): number { return super.f?.() + 1; } } console.log(new B().f());")]
    [InlineData("b\n", "class A { f?(): void; } class B extends A { override f(): void { super.f?.(); console.log(\"b\"); } } new B().f();")]
    [InlineData("8\n", "class A { f?(): number; } class M extends A { } class B extends M { override f(): number { return super.f?.() ?? 8; } } class C extends B { override f(): number { return super.f?.() ?? 9; } } console.log(new C().f());")]
    [InlineData("9\n", "class A<T> { f?(x: T): T; } class B extends A<number> { override f(x: number): number { return super.f?.(x) ?? 9; } } console.log(new B().f(1));")]
    [InlineData("true 4\n", "class P { x = 4; } class A { f?(): P; g?(): P { return new P(); } } class B extends A { override f(): P { return new P(); } h(): void { const k = () => super.f?.().x; const l = () => super.g?.().x; console.log(k() === undefined, l()); } } new B().h();")]
    [InlineData("2\n", "class A { g?(): number { return 2; } } class B extends A { h(): number { return (super.g)?.() ?? 1; } } console.log(new B().h());")]
    [InlineData("Error: x\n", "class E extends Error { g(): string { return super.toString?.(); } } console.log(new E(\"x\").g());")]
    [InlineData("1 z\n", "class A<T> { v: T; constructor(v: T) { this.v = v; } f?(): T { return this.v; } g?(x: T): T; } class B<U> extends A<U> { override f(): U { return super.f?.() ?? this.v; } override g(x: U): U { return super.g?.(x) ?? x; } } console.log(new B(1).f(), new B(\"q\").g(\"z\"));")]
    [InlineData("3\n", "class A { g?(): number { return 2; } } class B extends A { h(): number { return super.g?.()! + 1; } } console.log(new B().h());")]
    public Task AnOptionalMethodIsCalledThroughSuper(string output, string source) => Prints(output, source);

    [Theory]
    [InlineData("Caldril cannot yet compile a callback supplying extra arguments to a fixed tuple. Write a function with the exact parameter and return types required here and call the original inside it.", "[1, 2].forEach((...a: [number]) => { console.log(a.length); });")]
    [InlineData("Caldril cannot yet compile a different argument count at a fixed tuple call. Call a named function directly with separate arguments of the declared types.", "await Promise.resolve(1).then((...a: []) => { console.log(a.length); });")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.", "class B extends Map<string, number> { override get(k: string): number | undefined { return (super.get(k) ?? 0) + 1; } } const b = new B(); b.set(\"a\", 1); console.log(b.get(\"a\"));")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.", "class B extends Map<string, number> { } const b = new B(); b.set(\"a\", 1); console.log(b.get(\"a\"));")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.", "class B extends globalThis.Map<string, number> { } new B();")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Set. Hold an instance of Set in a field instead.", "class B extends Set<string> { g(): boolean { return super.has(\"a\"); } } console.log(new B().g());")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Array. Hold an instance of Array in a field instead.", "class B extends Array<number> { constructor() { super(); } } new B();")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Promise. Hold an instance of Promise in a field instead.", "class B extends Promise<number> { g(): Promise<number> { return super.then((x) => x); } }")]
    [InlineData("Caldril cannot yet compile a class that extends the library's Date. Hold an instance of Date in a field instead.", "class B extends Date { g(): number { return super.getTime(); } } console.log(new B(1).g());")]
    public async Task WhatIsNotBuiltIsRefusedOnce(string message, string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, diagnostic.Refusal);
        Assert.Equal(message, diagnostic.Message);
    }

    // The library's build of the base class says whether it has the method.
    [Fact]
    public async Task AnOptionalMethodOfAnImportedBaseIsCalledThroughSuper()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "lib", [], ("index.ts", """
            export class A { f?(x: number): number; g?(): number { return 2; } n?(): void; }
            export class G<T> { v: T; constructor(v: T) { this.v = v; } f?(): T; g?(): T { return this.v; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { A, G } from "lib/index.ts";
            function arg(): number { console.log("evaluated"); return 1; }
            class B extends A {
              override f(x: number): number { return (super.f?.(arg()) ?? 5) + x; }
              override g(): number { return (super.g?.() ?? 7) + 1; }
              override n(): void { super.n?.(); console.log("n"); }
            }
            class C extends B { override f(x: number): number { return (super.f?.(x) ?? 0) + 100; } }
            class M extends A { }
            class D extends M { override f(x: number): number { return super.f?.(arg()) ?? 9; } override g(): number { return super.g?.() ?? 9; } }
            class H extends G<number> { override f(): number { return super.f?.() ?? 3; } override g(): number { return super.g?.() ?? 3; } }
            const b = new B();
            b.n();
            console.log(b.f(1), b.g(), new C().f(1), new D().f(1), new D().g(), new H(4).f(), new H(4).g());
            """)]);
        Assert.Equal("n\n6 3 106 9 2 3 4\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private static async Task Prints(string output, string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(output, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
