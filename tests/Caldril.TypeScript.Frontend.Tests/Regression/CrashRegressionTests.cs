using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Regression;

// Programs whose compilation ended in an internal error. Ordinary code works; the rest is refused.
public sealed class CrashRegressionTests
{
    // Reduced from recursiveTypeReferences1.ts and mappedTypeAsClauseRecursiveNoCrash1.ts.
    [Theory]
    [InlineData("""
        interface Box<T> { value: T }
        type One = Box<One>;
        type Two = Box<Box<Two>>;
        function copy(x: One, y: Two) { x = y; y = x; }
        """)]
    [InlineData("""
        type Paths<T extends object> = {
            [K in keyof T as K extends string ? T[K] extends object ? `${K}.${keyof Paths<T[K]> & string}` : K : never]: number;
        };
        type Keys = keyof Paths<{ child: { name: string } }>;
        """)]
    public async Task RecursiveArgumentsAndMappedKeysCompile(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
    }

    // The entries are iterable. Their strings remain strings when stored as unknown.
    [Fact]
    public async Task WideningAnEntryDoesNotWrapItsValueAsAnIterable()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function make(pairs: [string, string][]): Record<string, unknown> { return Object.fromEntries(pairs); }
            const words = make([["k", "before"], ["k", "value"]]);
            console.log(words["k"], typeof words["k"]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("value string", run.StandardOutput.Trim());
    }

    [Theory]
    // The tuple does not depend on the method's type argument.
    [InlineData("""
        class Builder<A extends readonly unknown[]> {
            add<T>(p: T, ...args: A): [...A, string] { return [...args, "end"]; }
        }
        console.log(new Builder<[number]>().add(1, 3));
        """, "[3, \"end\"]\n")]
    // A pattern names what the literal it takes apart does not have: the default is always taken.
    [InlineData("const { first, second = first } = { first: \"hi\" }; console.log(first, second);", "hi hi\n")]
    [InlineData("const { a, b = a + 1 } = { a: 1, b: undefined }; console.log(a, b);", "1 2\n")]
    [InlineData("const { a, b = a } = { a: 1, b: null }; console.log(a, b);", "1 null\n")]
    [InlineData("const { a, b: { c = a } = {} } = { a: 1 }; console.log(c);", "1\n")]
    [InlineData("for (const { a, b = () => a } of [{ a: 1 }, { a: 2 }]) console.log(b());", "1\n2\n")]
    [InlineData("let n = 0; const { a, b = ++n, c = ++n } = { a: 1 }; console.log(a, b, c, n);", "1 1 2 2\n")]
    [InlineData("let a: number = 0, b: number = 0, c: number = 5; ({ a, b = a, z: c = 9 } = { a: 1 }); console.log(a, b, c);", "1 1 9\n")]
    // `e satisfies T` checks e against T, and stores e as its own type.
    [InlineData("const o = { a: 1 } satisfies { a: number | string }; o.a = 2; console.log(o.a + 1);", "3\n")]
    [InlineData("const o = { a: 1, b: \"x\" } satisfies Record<string, number | string>; console.log(o.a + 1, o.b.length);", "2 1\n")]
    [InlineData("const o = { a: [1, 2], b: [] } satisfies Record<string, number[]>; console.log(o.a.length, o.b.length);", "2 0\n")]
    [InlineData("interface F { f(): number } const o = { f: () => 1 } satisfies F; o.f = () => 2; console.log(o.f());", "2\n")]
    [InlineData("interface F { f(): number } const g: F = { f: () => 1 } satisfies F; console.log(g.f());", "1\n")]
    [InlineData("interface F { f(): number } const o = [{ f: () => 1 }] satisfies F[]; console.log(o[0]!.f());", "1\n")]
    [InlineData("const o = { f() { return 1; } } satisfies { f: () => number }; console.log(o.f());", "1\n")]
    [InlineData("const o = { f: (x) => x + 1 } satisfies { f(x: number): number | string }; console.log(o.f(1) * 2);", "4\n")]
    [InlineData("const o = { a: { b: 1 } } satisfies { a: { b: number | null } }; o.a = { b: 3 }; console.log(o.a.b + 1);", "4\n")]
    [InlineData("function make() { return { f: () => 1 } satisfies { f(): number }; } console.log(make().f());", "1\n")]
    [InlineData("class C { x = 1; } const o = { c: new C() } satisfies { c: { x: number } }; console.log(o.c instanceof C);", "true\n")]
    // It stores nothing at T, so no rule about storage applies.
    [InlineData("const f = (): number => 1; const t = [f, f] satisfies [() => number | string, () => number]; console.log(t[0]() + t[1]());", "2\n")]
    [InlineData("const xs: number[] = [1]; const ys = xs satisfies (number | string)[]; ys.push(2); console.log(xs.length);", "2\n")]
    // A module's own `this` is undefined, in its arrow functions too.
    [InlineData("export {}; const inner = () => () => this; console.log(this === undefined, typeof this, inner()());", "true undefined undefined\n")]
    // A tuple, or an asserted literal, of functions that need no conversion.
    [InlineData("const f = (): number => 1; const t: [() => number | string, () => number] = [() => \"a\", f]; console.log(t[0](), t[1]());", "a 1\n")]
    [InlineData("const f = (x: number): number => x; const xs = [...[f], () => 5] as ((x: number, y: number) => number)[]; console.log(xs[0]!(1, 2), xs[1]!(1, 2));", "1 5\n")]
    // A literal is made at the type it is stored as, each function in it behind one that gives its result as that type does.
    [InlineData("const f = (): number => 1; const xs = [f] as (() => number | string)[]; xs.push(() => \"s\"); console.log(xs[0]!(), xs[1]!());", "1 s\n")]
    [InlineData("const f = (): number => 1; const xs = [[f]] as readonly (() => number | string)[][]; console.log(xs[0]![0]!());", "1\n")]
    [InlineData("const f = (): number => 1; const xs: [() => number | string, () => number] = [f, f]; console.log(xs[0](), xs[1]());", "1 1\n")]
    [InlineData("const f = (): number => 1; const xs = [f, f] as [() => number | string, () => number]; console.log(xs[0](), xs[1]());", "1 1\n")]
    [InlineData("const f: (x: number) => number | string = (x: number): number => x; const g = f; console.log(f(2), g === f);", "2 true\n")]
    // Each add call supplies its own tuple element type alongside T.
    [InlineData("""
        class Builder<A extends readonly unknown[]> {
            add<T>(p: T): Builder<[...A, T]> { return new Builder<[...A, T]>(); }
            use(f: (...a: A) => void) { return this; }
        }
        new Builder<[]>().add(1).use(i => console.log(i));
        """, "")]
    public async Task OrdinaryCodeWorks(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Theory]
    // A class expression in a heritage clause has no type arguments (recursiveClassBaseType.ts).
    [InlineData("class Base {} class Derived extends class extends Base {} {}", "Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.")]
    // A failed overload can leave a Promise combinator with no iterable type arguments.
    [InlineData("async function fail(): Promise<never> { throw new Error(); } Promise.all(new Set([fail, Promise.resolve(1)]));", "No overload matches this call")]
    // A missing type import collides with a local native declaration.
    [InlineData("""
        /** @library a */
        interface A { f(): void; }
        /** @library a */
        export interface B { g(): void; }
        export function f(v: A | B): void {}
        import type { A } from "./one.ts";
        """, "Cannot find module './one.ts'")]
    // A class is nominal under `satisfies` too.
    [InlineData("class C { x = 1; } const o = { c: { x: 1 } } satisfies { c: C | null };", "Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'C | null'. Construct an instance with new.")]
    // The arguments of an import type, which TypeScript itself does not check.
    [InlineData("type W = import(\"./missing\").Box<Missing>;", "Cannot find module './missing'")]
    [InlineData("type W = import(\"./missing\").Box<Missing>;", "Cannot find name 'Missing'")]
    [InlineData("export interface Box<T> { item: T } type W = import(\"./main\").Box<{ a: Missing }>; let x: W | undefined;", "Cannot find name 'Missing'")]
    [InlineData("class C extends B { static n = super.read(); }", "Cannot find name 'B'")]
    [InlineData("class Gauge { @((read, context) => { const reading = read(); return read; }) get size() { return 42; } }", "Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.")]
    public async Task ItIsRefused(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
        Assert.DoesNotContain(compilation.Diagnostics.Items, static item => item.Code == DiagnosticCode.InternalCompilerError);
    }

    // CMP-HIL-007. The former crash sites compile.
    [Theory]
    // A class-owned tuple grows with each call.
    [InlineData("""
        class Builder<A extends readonly unknown[]> {
            add(): Builder<[...A, string]> { return new Builder<[...A, string]>(); }
            size(): number { return 4; }
        }
        console.log(new Builder<[]>().add().add().size());
        """, "4\n")]
    [InlineData("const f = (): number => 1; const xs = [...[f]] as (() => number | string)[]; console.log(xs[0](), xs.length);", "1 1\n")]
    public async Task ItRuns(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(("", expected), (run.StandardError, run.StandardOutput));
    }

    // A parameter may have the type. The constructor itself is not a value yet.
    [Theory]
    [InlineData("Array")]
    [InlineData("Promise")]
    public async Task ABuiltInConstructorIsNotYetAValue(string name)
    {
        var source = $"function f(p: {name}Constructor): void {{ }}";
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var given = await Toolchain.CompileAsync(source + $" f({name});");
        Assert.Null(given.Image);
        Assert.StartsWith($"Caldril cannot yet compile `{name}`.", Assert.Single(given.Diagnostics.Items).Message, StringComparison.Ordinal);
    }
}
