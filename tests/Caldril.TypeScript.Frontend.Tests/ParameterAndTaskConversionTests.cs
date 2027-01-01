namespace Caldril.TypeScript.Frontend.Tests;

// A type parameter's value where its constraint says how it is stored, and what a task holds where
// it is awaited or returned (03-profile.md, sections 5 and 11), each into the place that takes it.
public sealed class ParameterAndTaskConversionTests
{
    private const string Types = """
        class A { constructor(readonly name: string) {} }
        class B { constructor(readonly name: string, readonly size = 2) {} }
        interface Named { readonly name: string }
        async function either(first: boolean): Promise<A | B> { return first ? new A("a") : new B("b"); }

        """;

    [Theory]
    [InlineData("a returned task of a union", """
        async function outer(first: boolean): Promise<Named> { return either(first); }
        console.log((await outer(true)).name, (await outer(false)).name);
        """, "a b")]
    [InlineData("a returned task of a union, from an arrow function that may give nothing", """
        const outer = async (first: boolean): Promise<Named | undefined> => either(first);
        console.log((await outer(true))?.name, (await outer(false))?.name);
        """, "a b")]
    [InlineData("a returned task of a type parameter with a union as its constraint", """
        async function outer<T extends A | B>(given: Promise<T>): Promise<Named> { return given; }
        console.log((await outer(Promise.resolve(new A("c")))).name, (await outer(either(false))).name);
        """, "c b")]
    [InlineData("a generic function's object that may be absent", """
        async function get<T>(value: T) { if (value === undefined) return undefined; return { value }; }
        console.log((await get(4))?.value, (await get("s"))?.value);
        """, "4 s")]
    [InlineData("a generic function's object inside another", """
        async function get<T>(value: T) { return { inner: { value } }; }
        console.log((await get(4)).inner.value + 1, (await get("s")).inner.value.length);
        """, "5 1")]
    [InlineData("a constraint that admits undefined, read through ?.", """
        function name<T extends Named | undefined>(value: T): string { return value?.name ?? "none"; }
        console.log(name(new A("d")), name({ name: "e", more: 1 }), name(undefined));
        """, "d e none")]
    [InlineData("a constraint that admits undefined, after a test", """
        class Holder<T extends Named | undefined> { constructor(readonly value: T) {} name(): string { return this.value === undefined ? "none" : this.value.name; } }
        console.log(new Holder(new B("f")).name(), new Holder(undefined).name());
        """, "f none")]
    [InlineData("a parameter as each place its constraint can enter", """
        interface Aged extends Named { readonly age: number }
        class Person implements Aged { constructor(readonly name: string, readonly age: number) {} }
        function views<T extends Aged>(value: T): (Named | undefined)[] { const one: Named = value; const other: Named | undefined = value; return [one, other]; }
        function twice<T extends number>(value: T): (number | undefined)[] { const one: number = value; const some: number | undefined = value; return [one, some]; }
        function call<T extends (n: number) => number>(f: T): number { const same: (n: number) => number = f; return same(1); }
        function get<E extends { a: number; b: number }, K extends keyof E>(row: E, key: K): E[K] { return row[key]; }
        console.log(views(new Person("g", 3)).map((view) => view?.name).join(), twice(4).join(), call((n) => n + 1), get({ a: 1, b: 2 }, "b"));
        """, "g,g 4,4 2 2")]
    [InlineData("an array literal for a parameter whose elements are never absent", """
        function join<T>(values: NonNullable<T>[]): string { return values.map((value) => typeof value).join(); }
        const more = [2, "b"];
        console.log(join<string | number | undefined>([1, "a"]), join<string | number | undefined>([1, ...more]));
        """, "number,string number,number,string")]
    [InlineData("a generic async function's parameter called task", """
        async function run<T>(task: () => Promise<T>): Promise<T> { return await task(); }
        class Queue<T> { async add(task: () => Promise<T>): Promise<T> { return task(); } }
        const once = async <T,>(task: T): Promise<T> => task;
        console.log(await run(async () => 3), await new Queue<string>().add(async () => "q"), await once(4));
        """, "3 q 4")]
    [InlineData("a function that gives undefined, as one that gives nothing", """
        const quiet = () => undefined;
        const held: { stop: () => void } = { stop: quiet };
        function each(n: number, visit: (index: number) => void): void { for (let i = 0; i < n; i++) visit(i); }
        function pick(on: boolean): (index: number) => void { return on ? (i) => { console.log(i); } : () => undefined; }
        held.stop(); each(2, quiet); each(2, () => undefined); pick(false)(1); pick(true)(3);
        """, "3")]
    public async Task Runs(string what, string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(Types + source + "\nexport {};\n");
        Assert.True(run.ExitCode == 0, $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
