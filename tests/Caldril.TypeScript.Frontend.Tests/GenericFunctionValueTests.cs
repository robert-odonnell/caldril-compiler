namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericFunctionValueTests
{
    [Fact]
    public async Task ATableKeepsItsGenericSortsAndTheirIdentity()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Compare<T> = (a: T, b: T) => number;
            interface Algorithm { sort: <T>(xs: readonly T[], cmp: Compare<T>) => T[]; }
            function sorted<T>(xs: readonly T[], cmp: Compare<T>): T[] { return xs.slice().sort(cmp); }
            const table: Algorithm[] = [{sort: sorted}, {sort: sorted}];
            console.log(table[0].sort === table[1].sort);
            console.log(table[0].sort([3, 1, 2], (a,b) => a-b).join(","));
            console.log(table[1].sort(["z","a"], (a,b) => a < b ? -1 : 1).join(","));
            """, nameof(ATableKeepsItsGenericSortsAndTheirIdentity));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n1,2,3\na,z\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AGenericMapIsPassedAsACallback()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Mapper = <A,B>(xs: A[], f: (x:A) => B) => B[];
            function apply(f: Mapper): string { return f([1,2], x => "#" + x).join(","); }
            const map = <T,U>(xs:T[], f:(x:T) => U): U[] => xs.map(f);
            console.log(apply(map));
            """, nameof(AGenericMapIsPassedAsACallback));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("#1,#2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnArrowKeepsItsCellsThroughVariance()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function make() {
              let n = 0;
              return <T>(x:T):T => { n++; console.log(n); return x; };
            }
            const f = make();
            const wide: <U>(x:U, extra:number) => void = f;
            console.log(f === wide);
            wide("hi", 42);
            console.log(f(7));
            console.log(make() === f);
            """, nameof(AnArrowKeepsItsCellsThroughVariance));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n1\n2\n7\nfalse\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnArrowKeepsOuterTypeArgumentsAndLexicalThis()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Label {
              name: string = "label";
              make<T>(value: T) {
                return <U>(f: (x:T) => U): U => { console.log(this.name); return f(value); };
              }
            }
            const render = new Label().make(7);
            console.log(render(x => x + 5));
            console.log(render(x => "#" + x));
            """, nameof(AnArrowKeepsOuterTypeArgumentsAndLexicalThis));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("label\n12\nlabel\n#7\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task BoundGenericMethodsDispatchAndKeepTheReceiverArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box<T> {
              item:T;
              constructor(item:T) { this.item = item; }
              apply<U>(f:(v:T)=>U):U { return f(this.item); }
            }
            class First { pick<T>(a:T,b:T):T { return a; } }
            class Last extends First { override pick<T>(a:T,b:T):T { return b; } }
            function picked(obj: First): string { const pick = obj.pick; return pick("left","right"); }
            const box = new Box(7);
            const f = <U>(fn:(v:number)=>U) => box.apply(fn);
            console.log(f(x => x + 2));
            console.log(picked(new Last()));
            """, nameof(BoundGenericMethodsDispatchAndKeepTheReceiverArguments));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("9\nright\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnInstantiatedPropertyAndAStaticMethodKeepTheSignature()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Cell<F> { run:F; }
            class Helpers { static first<T>(x:T):T { return x; } }
            const cell:Cell<<A>(x:A)=>A> = {run: Helpers.first};
            const f = cell.run;
            console.log(typeof f);
            console.log(cell.run === f && f === Helpers.first);
            console.log(cell.run(33));
            console.log(f("node"));
            """, nameof(AnInstantiatedPropertyAndAStaticMethodKeepTheSignature));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("function\ntrue\n33\nnode\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task TypeParametersInsideObjectPropertiesAreComparedByPosition()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Box<T> { value:T; }
            function get<T>(b:Box<T>):T { return b.value; }
            const f:<U>(b:Box<U>)=>U = get;
            const b:Box<number> = {value:41};
            console.log(f === get);
            console.log(f(b));
            """, nameof(TypeParametersInsideObjectPropertiesAreComparedByPosition));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n41\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ABlockDeclarationKeepsOneIdentityAndItsEnclosingInstantiation()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function make<T>(prefix:T) {
              const cell = prefix;
              return recur;
              function recur<U>(value:U, n:number):U {
                if (n > 0) return recur(value, n-1);
                console.log(cell === prefix);
                return value;
              }
            }
            const f = make(1);
            const alias = f;
            console.log(alias === f);
            console.log(f === make(1));
            console.log(f("end", 3));
            """, nameof(ABlockDeclarationKeepsOneIdentityAndItsEnclosingInstantiation));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\nfalse\ntrue\nend\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnOptionalCallChecksThePresentSignatureAndKeepsANullableResult()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type F = <T>(x:T)=>T;
            function id<U>(x:U):U { return x; }
            function opt(f:F|null):number { return f?.<number>(5) ?? 0; }
            interface Cell { f?:F; }
            function read(c:Cell|null):number { return c?.f?.(9) ?? 0; }
            class Methods { id<T>(v:T):T { return v; } }
            function method(m:Methods|null):number { return m?.id?.(47) ?? 0; }
            function maybe<U>(v:U):U|null {return null;}
            function test(f:(<T>(v:T)=>T|null)|null):number { return f?.(8) ?? 3; }
            console.log(opt(id), opt(null));
            console.log(read({f:id}), read({}), read(null));
            console.log(method(new Methods()), method(null));
            console.log(test(maybe), test(null));
            """, nameof(AnOptionalCallChecksThePresentSignatureAndKeepsANullableResult));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("5 0\n9 0 0\n47 0\n3 3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task StoredFunctionsCheckAndUseTheirDeclaredBounds()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { name:string; }
            class Item { name:string = "caldril"; }
            function text<T extends Named>(item:T):string { return item.name; }
            const table: {read:<U extends Named>(x:U)=>string} = {read:text};
            function outer() {
              function local<T extends string>(x:T):T { return x; }
              return local;
            }
            const id = outer();
            const f = <T extends string>(x:T):string => "#" + x;
            function choose<T,U extends T>(x:T, y:U):U { return y; }
            const pick:<A,B extends A>(x:A, y:B)=>B = choose;
            console.log(pick<number, 5>(3, 5));
            console.log(table.read(new Item())); console.log(id("label")); console.log(f<"ok">("ok"));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5\ncaldril\nlabel\n#ok\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function g<T>(x:T[]):string { return x.join(','); } const f = g; console.log(f([2]));", "2")]
    [InlineData("function grow<T>(cb:<U>(x:U)=>void,x:T):void {if (typeof x === \"number\") cb([x]); else console.log(Array.isArray(x));} const cb = <K>(v:K):void=>grow(cb,v); cb(1);", "true")]
    [InlineData("const f = <A,B,C,D,E,F,G,H,I,J,K,L,M,N,O,P,Q>(x:A):A => x; console.log(f(\"ok\"));", "ok")]
    [InlineData("const f = <T>(x:T):T => x; const g:<U>(x:U)=>unknown = f; console.log(g(7));", "7")]
    [InlineData("const f = <T>(x:T):T => x; const g = f as <U>(x:U)=>unknown; console.log(g(true));", "true")]
    [InlineData("const f = <T>(x:T):T => x; const g = [f] as (<U>(x:U)=>unknown)[]; console.log(g.at(0)?.(\"stored\"));", "stored")]
    public async Task StoredGenericSignaturesPreserveTheCall(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const f = <T extends string>(x:T):T => x; f<number>(1);", "TS2344")]
    [InlineData("function f<T extends string>():number {return 1;} const g = f; g<number>();", "TS2344")]
    [InlineData("const f = <T extends string>(x:T):T => x; f(4);", "TS2345")]
    public async Task GenericCallsRespectTheDeclaredConstraint(string source, string code)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Equal(code, Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task AGenericPredicateCanBeCalledAtLevelThree()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            "function unsafe(f:<T>(x:T)=>unknown): f is <T>(x:T)=>T { return true; } console.log(unsafe(<T>(x:T) => x));");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnAssertionCannotWidenTheCallableBound()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "const f = <T extends 'a'>(x:T):T => x; const g = f as <U extends string>(x:U)=>U;");
        Assert.Null(result.Image);
        Assert.Equal("Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task NamespaceCallsAndStoredImportsKeepTheirOwnCallingSequences()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Names", [], ("names.ts", """
            export function echo<T extends string>(x:T):T { return x; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [
            ("local.ts", """
                export class Failure extends Error {}
                export function tag<T extends string>(x:T, suffix:string = "!"):string { return x + suffix; }
                """),
            ("app.ts", """
                import * as names from "Names/names.ts";
                import * as local from "./local.ts";
                const stored:<U extends string>(x:U)=>U = names.echo;
                console.log(stored === names.echo);
                console.log(local.tag(stored("unit")));
                console.log(new local.Failure("bad") instanceof local.Failure);
                """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\nunit!\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnImporterAndItsProviderUseTheSameDeclaration()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Funcs", [], ("funcs.ts", """
            export function identity<T>(x:T):T { return x; }
            export function isIdentity(f:<U>(x:U)=>U):boolean { return f === identity; }
            export function call(f:<U>(x:U)=>U):number { return f(19); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { identity, isIdentity, call } from "Funcs/funcs.ts";
            import * as api from "Funcs/funcs.ts";
            class PrivateItem { n:number = 7; }
            const stored = identity;
            console.log(isIdentity(stored) && stored === api.identity);
            const item = new PrivateItem();
            console.log(stored(item) === item);
            console.log(stored("hello"));
            console.log(call(<T>(x:T):T => x));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\nhello\n19\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A call through one stored generic function stamps every other of its arity at the call's arguments, which the
    // other's constraint may exclude. The module still loads.
    [Theory]
    [InlineData("an unconstrained function beside a class", """
        class P { p = 1 }
        const id = <A>(a: A): A => a;
        const read = <A extends P>(a: A): number => a.p;
        console.log(id(1), id("x"), read(new P()));
        """, "1 x 1")]
    [InlineData("two collections", """
        const add = <A extends Set<number>>(s: A): A => { s.add(5); return s; };
        const put = <A extends Map<string, number>>(m: A): A => { m.set("", 5); return m; };
        console.log(add(new Set<number>()).size, put(new Map<string, number>()).size);
        """, "1 1")]
    [InlineData("primitives and arrays", """
        const next = <A extends number>(n: A): number => n + 1;
        const length = <A extends string>(s: A): number => s.length;
        const first = <A extends string[]>(s: A): string => s[0];
        console.log(next(1), length("abc"), first(["a"]));
        """, "2 3 a")]
    [InlineData("through another generic function, a class and a closure", """
        class P { p = 1 }
        class Q { q = 2 }
        class Held<A extends P> { constructor(readonly a: A) {} get(): number { return this.a.p; } }
        function inner<A extends P>(a: A): number { return new Held(a).get(); }
        const p = <A extends P>(a: A): number => inner(a);
        const q = <A extends Q>(a: A): number => [1, 2].map(x => x + a.q)[1];
        console.log(p(new P()), q(new Q()));
        """, "1 4")]
    [InlineData("methods read as values", """
        class P { p = 1 }
        class Q { q = 2 }
        class K { p<A extends P>(a: A): number { return a.p; } q<A extends Q>(a: A): number { return a.q; } }
        const k = new K();
        const f = k.p, g = k.q;
        console.log(f(new P()), g(new Q()));
        """, "1 2")]
    public async Task StoredFunctionsKeepTheirOwnConstraints(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, nameof(StoredFunctionsKeepTheirOwnConstraints));
        Assert.True(run.StandardError == "", $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AStoredFunctionCallsAnotherProjectsConstrainedOne()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Store", [], ("store.ts", """
            export class P { p = 1; }
            export class Q { q = 2; }
            export function readP<A extends P>(a: A): number { return a.p; }
            export function readQ<A extends Q>(a: A): number { return a.q; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { P, Q, readP, readQ } from "Store/store.ts";
            const p = <A extends P>(a: A): number => readP(a);
            const q = <A extends Q>(a: A): number => readQ(a);
            const r = readP;
            console.log(p(new P()), q(new Q()), r(new P()));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 2 1\n", run.StandardOutput);
    }
}
