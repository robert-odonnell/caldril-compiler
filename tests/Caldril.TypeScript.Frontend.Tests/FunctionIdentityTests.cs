namespace Caldril.TypeScript.Frontend.Tests;

// A declared function used as a value keeps its identity (profile section 2.1;
// phase-3/38-classes-and-function-values.md, section 4; found by wave 8's variance stream): a
// function declared at a file's top level is one closure per isolate, held in its file's module
// object, so every mention is the same value; a function declared in a block is one closure per
// evaluation of that block, as an arrow function there is. Expected output follows Caldril's
// TypeScript profile.
public sealed class FunctionIdentityTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // An event bus keyed by declared handlers: `off(handler)` removes the `handler` that
    // `on(handler)` added, and `handler === handler` holds, also through a function type it is
    // callable through.
    // spec: VM-EXEC-017(4)
    [Fact]
    public async Task ADeclaredHandlerIsTheSameValueAtEveryMention()
    {
        var output = await RunAsync("""
            type Handler = (topic: string) => void;
            class Bus {
              private handlers: Handler[] = [];
              on(h: Handler): void {
                this.handlers.push(h);
              }
              off(h: Handler): boolean {
                const before = this.handlers.length;
                this.handlers = this.handlers.filter((x) => x !== h);
                return this.handlers.length !== before;
              }
              emit(topic: string): void {
                for (const h of this.handlers) h(topic);
              }
            }
            const log: string[] = [];
            function handler(topic: string): void {
              log.push(`handled ${topic}`);
            }
            function other(): void {
              log.push("other");
            }
            const bus = new Bus();
            bus.on(handler);
            bus.on(other);
            bus.emit("a");
            console.log(handler === handler);
            const asHandler: Handler = handler;
            console.log(asHandler === handler);
            console.log(bus.off(handler));
            console.log(bus.off(handler));
            bus.emit("b");
            console.log(log.join(", "));
            """);
        Assert.Equal("true\ntrue\ntrue\nfalse\nhandled a, other, other\n", output);
    }

    [Fact]
    public async Task AShorthandPropertyCanBeTheOnlyValueUse()
    {
        var output = await RunAsync("""
            function handler(): number { return 42; }
            function registry(): { handler: () => number } { return { handler }; }
            console.log(registry().handler === registry().handler);
            console.log(registry().handler());
            """);
        Assert.Equal("true\n42\n", output);
    }

    // A Map keyed by declared functions and a Set of them find each function again.
    [Fact]
    public async Task DeclaredFunctionsAreMapKeysAndSetMembers()
    {
        var output = await RunAsync("""
            type Op = (a: number, b: number) => number;
            function add(a: number, b: number): number {
              return a + b;
            }
            function mul(a: number, b: number): number {
              return a * b;
            }
            const names = new Map<Op, string>();
            names.set(add, "add");
            names.set(mul, "mul");
            names.set(add, "plus");
            const used = new Set<Op>();
            for (const op of [add, mul, add, add]) used.add(op);
            console.log(`${names.size} ${names.get(add)} ${names.get(mul)} ${names.has(add)}`);
            console.log(`${used.size} ${used.has(mul)}`);
            used.delete(add);
            console.log(`${used.size} ${used.has(add)}`);
            """);
        Assert.Equal("2 plus mul true\n2 true\n1 false\n", output);
    }

    // A function declared in a block is one closure per evaluation of the block: two mentions in
    // one evaluation are the same value, two evaluations make two values, each over its own scope.
    [Fact]
    public async Task ANestedFunctionIsOneValuePerEvaluationOfItsScope()
    {
        var output = await RunAsync("""
            function make(n: number): () => number {
              function inner(): number {
                return n;
              }
              const a = inner;
              const b = inner;
              console.log(a === b);
              return inner;
            }
            const first = make(1);
            const second = make(2);
            console.log(`${first === second} ${first()} ${second()}`);
            """);
        Assert.Equal("true\ntrue\nfalse 1 2\n", output);
    }

    // Across a project's files: a function imported by name, and read through a module object,
    // is the one closure its file holds.
    // spec: VM-EXEC-016(1)
    [Fact]
    public async Task AnImportedFunctionIsTheSameValueInEveryFile()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts",
        [
            ("app.ts", """
                import { handler, registered } from "./registry.ts";
                import * as reg from "./registry.ts";
                console.log(registered() === handler);
                console.log(reg.handler === handler);
                console.log(registered()(2));
                """),
            ("registry.ts", """
                export function handler(x: number): number {
                  return x * 10;
                }
                export function registered(): (x: number) => number {
                  return handler;
                }
                """),
        ]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true\ntrue\n20\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
