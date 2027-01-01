namespace Caldril.TypeScript.Frontend.Tests;

// Class-wide state is shared across instantiations. A static method can have its own type parameters.
public sealed class GenericStaticsTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // A generic class's static fields (state, a private one, and a constant), a static method, a
    // static accessor and a static generic method that constructs an instance at its own type
    // argument: one count however many instantiations are made.
    [Fact]
    public async Task AGenericClassHasOneSetOfStaticMembers()
    {
        var output = await RunAsync("""
            class Box<T> {
              static made = 0;
              static readonly LABEL = "box";
              private static registry: string[] = [];
              constructor(readonly value: T) {
                Box.made++;
              }
              static of<U>(value: U): Box<U> {
                Box.registry.push(`of ${Box.made}`);
                return new this<U>(value);
              }
              static describe(): string {
                return `${Box.LABEL}: ${Box.made} made, ${Box.registry.length} registered`;
              }
              static get count(): number {
                return Box.made;
              }
              get(): T {
                return this.value;
              }
            }
            const a = Box.of(1);
            const b = Box.of("two");
            const c = new Box<boolean>(true);
            console.log(`${a.get() + 1} ${b.get().length} ${c.get()}`);
            console.log(Box.describe());
            console.log(`${Box.count} ${Box.made}`);
            """);
        Assert.Equal("2 3 true\nbox: 3 made, 2 registered\n3 3\n", output);
    }

    // The corpus's shapes: a generic class built from a static generic method with a private
    // constructor (async-pipeline's `Pipeline.start<T>()`), and a list built from an array by
    // `LinkedList.from(items)`, its type argument inferred.
    [Fact]
    public async Task StaticGenericMethodsBuildInstancesOfTheirOwnTypeArguments()
    {
        var output = await RunAsync("""
            class Pipeline<In, Out> {
              private constructor(
                private readonly run: (input: In) => Out,
                readonly names: string[],
              ) {}
              static start<T>(): Pipeline<T, T> {
                return new Pipeline<T, T>((input: T) => input, []);
              }
              then<Next>(name: string, stage: (input: Out) => Next): Pipeline<In, Next> {
                const previous = this.run;
                return new Pipeline<In, Next>((input: In) => stage(previous(input)), [...this.names, name]);
              }
              execute(input: In): Out {
                return this.run(input);
              }
            }
            class ListNode<T> {
              next: ListNode<T> | null = null;
              constructor(readonly value: T) {}
            }
            class LinkedList<T> {
              private head: ListNode<T> | null = null;
              private count = 0;
              static from<T>(items: T[]): LinkedList<T> {
                const list = new LinkedList<T>();
                for (let i = items.length - 1; i >= 0; i--) list.push(items[i]);
                return list;
              }
              push(value: T): void {
                const node = new ListNode(value);
                node.next = this.head;
                this.head = node;
                this.count++;
              }
              first(): T | null {
                return this.head === null ? null : this.head.value;
              }
              get size(): number {
                return this.count;
              }
            }
            const p = Pipeline.start<number>().then("double", (x) => x * 2).then("show", (x) => `#${x}`);
            console.log(`${p.execute(21)} ${p.names.join(">")}`);
            const list = LinkedList.from(["a", "b", "c"]);
            console.log(`${list.size} ${list.first() ?? "null"}`);
            const numbers = LinkedList.from<number>([7]);
            console.log(`${numbers.size} ${numbers.first() ?? "null"}`);
            """);
        Assert.Equal("#42 double>show\n3 a\n1 7\n", output);
    }

    // A closed class's static method with type parameters of its own, and a static block of a
    // generic class, which runs where the class is declared.
    [Fact]
    public async Task StaticMethodsWithTypeParametersAndStaticBlocks()
    {
        var output = await RunAsync("""
            class Util {
              static first<T>(xs: T[]): T {
                return xs[0];
              }
              static count<T>(xs: T[], keep: (x: T) => boolean): number {
                let n = 0;
                for (const x of xs) if (keep(x)) n++;
                return n;
              }
            }
            const log: string[] = [];
            class Registry<K> {
              static entries = 0;
              static {
                Registry.entries = 10;
                log.push("registry ready");
              }
              constructor(readonly key: K) {
                Registry.entries++;
              }
            }
            log.push(`before ${Registry.entries}`);
            new Registry<string>("a");
            new Registry<number>(1);
            console.log(`${Util.first(["x", "y"])} ${Util.first([3, 4])} ${Util.count([1, 2, 3, 4], (x) => x % 2 === 0)}`);
            console.log(`${log.join(", ")} ${Registry.entries}`);
            """, TestLevel.Level3);
        Assert.Equal("x 3 2\nregistry ready, before 10 12\n", output);
    }

    // An ordinary static method of a generic class uses class-wide state.
    [Fact]
    public async Task AnotherProjectsGenericClassStaticReadsItsLibraryState()
    {
        var boxes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Boxes", [], ("box.ts", """
            export class Box<T> {
              static made: number = 0;
              constructor(readonly value: T) {
                Box.made++;
              }
              static describe(): string {
                return `${Box.made} made`;
              }
              static of<U>(value: U): Box<U> {
                return new Box<U>(value);
              }
            }
            export function count(): string {
              return Box.of(1).value + " " + Box.describe();
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [boxes], [("app.ts", """
            import { Box, count } from "Boxes/box.ts";
            console.log(count() + " " + Box.of("next").value + " " + Box.describe());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 1 made next 2 made\n", run.StandardOutput);
    }

    // A static member that names the class's type parameters is TypeScript's own error.
    [Fact]
    public async Task AStaticMemberCannotNameTheClassesTypeParameters()
    {
        var compilation = await Toolchain.CompileAsync("class Box<T> { static empty: T[] = []; }");
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, static d => d.Matches("TS2302: Static members cannot reference class type parameters."));
    }
}
