using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-EMIT-013(1). A metadata request in an editor must not affect
// the object a subsequent build publishes or the image it links.
public sealed class InspectionNeutralityTests
{
    // Between them: unions, shapes, generics and their hidden parameters, closures, narrowing,
    // tasks, generators, dictionaries, tuples and enums.
    public static TheoryData<string> Sources() =>
    [
        """
        type Shape = { kind: "circle"; radius: number } | { kind: "square"; side: number };
        const area = (shape: Shape): number => shape.kind === "circle" ? shape.radius * 3 : shape.side ** 2;
        const all: Shape[] = [{ kind: "circle", radius: 1 }, { kind: "square", side: 2 }];
        let last: number | string | null = null;
        for (const shape of all) last = area(shape);
        if (typeof last === "number") console.log(last + 1);
        """,
        """
        interface Named { readonly name: string; readonly note?: string; }
        class Animal implements Named { declare readonly note?: string; constructor(readonly name: string) {} speak(): string { return "..."; } }
        class Dog extends Animal { override speak(): string { return "woof"; } }
        const named: Named = new Dog("rex");
        const animals: Animal[] = [new Dog("a"), new Animal("b")];
        const found: Animal | undefined = animals.find(animal => animal instanceof Dog);
        console.log(named.name, named.note ?? "none", found?.speak() ?? "silent");
        """,
        """
        class Box<T> { constructor(public value: T) {} map<U>(change: (value: T) => U): Box<U> { return new Box(change(this.value)); } or(other: T | null): T { return other ?? this.value; } }
        function pair<A, B>(first: A, second: B): [A, B] { return [first, second]; }
        function pick<K extends "a" | "c">(from: { a: number; c: number }, key: K): number { return from[key]; }
        function firstOf<T extends string | number>(items: readonly T[], or: T | null): T | null { return items.length > 0 ? items[0] : or; }
        const box = new Box(2).map(value => `n${value}`);
        const [left, right] = pair(box.value, new Box<number | null>(null).or(3));
        console.log(left, right, pick({ a: 1, c: 2 }, "c"), firstOf([1, 2], null), firstOf(["s"], null));
        """,
        """
        enum Level { Low = 1, High = 2 }
        const counts: Record<string, number> = { a: 1 };
        const levels = new Map<Level, string[]>([[Level.Low, ["x"]]]);
        function* numbers(limit: number): Generator<number, void, unknown> { for (let i = 0; i < limit; i++) yield i; }
        async function load(id: number): Promise<string | undefined> { await Promise.resolve(); return id > 0 ? `#${id}` : undefined; }
        async function main(): Promise<void> {
            const results = await Promise.all([load(0), load(1)]);
            for (const result of results) console.log(result ?? "none");
            for (const value of numbers(2)) counts[`k${value}`] = value;
            console.log(Object.keys(counts).join(","), levels.get(Level.Low)?.length ?? 0);
        }
        void main();
        """,
    ];

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task AProgramIsTheSameAfterInspection(string source) => await CheckNeutralAsync(
        new TypeScriptProject("neutral", [new("main.ts", source)], "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });

    // A library publishes the types its declarations name, in an order of their own.
    [Fact]
    public async Task ALibraryIsTheSameAfterInspection() => await CheckNeutralAsync(
        new TypeScriptProject("Neutral",
        [
            new("list.ts", """
                export interface Listed<T> { readonly items: readonly T[]; first(): T; }
                export class List<T> implements Listed<T> { constructor(readonly items: T[]) {} first(): T { return this.items[0]; } }
                export const list = <T>(items: T[]): Listed<T> => new List(items);
                """),
            new("index.ts", """
                import { list, type Listed } from './list.ts';
                export { list, List } from './list.ts';
                export type Entry = { key: string; value: number | string };
                export function entries(from: Record<string, number>): Listed<Entry> { return list(Object.keys(from).map((key): Entry => ({ key, value: from[key] }))); }
                """),
        ], null, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });

    // The programs of the corpus that the everyday tier runs (ProgramCorpusTests).
    [Theory]
    [InlineData("async-pipeline")]
    [InlineData("mini-interpreter")]
    [InlineData("report-plugins")]
    [InlineData("state-machine")]
    [InlineData("std-statistics")]
    [InlineData("text-table")]
    public async Task ACorpusProgramIsTheSameAfterInspection(string program) => await CheckNeutralAsync(await TypeScriptCorpus.LoadProjectAsync(
        new TypeScriptCorpus("Programs", "RILL_TS_PROGRAMS", "Program", "").ProgramDirectory(program)));

    private static Task CheckNeutralAsync(TypeScriptProject project)
    {
        var first = Bytes();
        var check = TypeScriptCompiler.CompileProject(project, metadataOnly: true);
        Assert.False(check.Diagnostics.HasErrors, TypeScriptProjects.Describe(check));
        Assert.Equal(first, Bytes());
        return Task.CompletedTask;

        byte[] Bytes()
        {
            var result = Toolchain.CompileAtLevel(Toolchain.Level3.Value, project);
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            return result.Library?.Bytes.ToArray() ?? ModuleContentDigest.Serialize(result.Image!);
        }
    }
}
