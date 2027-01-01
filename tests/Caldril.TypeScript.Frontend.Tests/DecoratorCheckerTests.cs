using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DecoratorCheckerTests
{
    // Only the analysis project sees these protocol declarations.
    private const string Protocol = """
        interface ClassDecoratorContext<T> { kind: "class"; }
        interface Member { name: string | symbol; static: boolean; private: boolean; }
        interface ClassFieldDecoratorContext<T, V> extends Member { kind: "field"; }
        interface ClassMethodDecoratorContext<T, V> extends Member { kind: "method"; }
        interface ClassGetterDecoratorContext<T, V> extends Member { kind: "getter"; }
        interface ClassSetterDecoratorContext<T, V> extends Member { kind: "setter"; }
        interface ClassAccessorDecoratorContext<T, V> extends Member { kind: "accessor"; }
        interface ClassAccessorDecoratorTarget<T, V> { get(this: T): V; set(this: T, value: V): void; }
        interface ClassAccessorDecoratorResult<T, V> { init?(this: T, value: V): V; }
        """;

    private static TypeScriptAnalysis Analyze(string source) =>
        TypeScriptCompiler.Analyze([new("protocol.d.ts", Protocol), new("test.ts", source)]);

    private static void CheckTypes(string source, params (string Name, string Display)[] types)
    {
        var analysis = Analyze(source);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        foreach (var (name, display) in types)
            Assert.Equal(display, analysis.TypeAt("test.ts", source.IndexOf(name, StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public async Task InlineDecoratorsInferTheTargetAndFieldInitializer()
    {
        const string source = """
            @((target, context) => {
                const kind = context.kind;
                const made = new target().increment(1);
            })
            class Counter {
                @((_, context) => {
                    const field = context.name;
                    return function (initial) { return this.increment(initial); };
                })
                count = 1;
                @((fn, context) => {
                    const method = context.name;
                    const previous = fn(42);
                    return fn;
                })
                increment(n: number) { return n + 1; }
            }
            """;
        CheckTypes(source, ("target", "typeof Counter"), ("kind", "\"class\""), ("made", "number"),
            ("field", "\"count\""), ("initial", "number"), ("method", "\"increment\""), ("previous", "number"));
        var compiled = await Toolchain.CompileWithRuntimeAsync(new("app", [new("test.ts", source)], "test.ts", []));
        Assert.Null(compiled.Image);
        // spec: CMP-HIL-006(8)
        Assert.Equal(3, compiled.Diagnostics.Items.Length);
        Assert.All(compiled.Diagnostics.Items, d =>
        {
            Assert.Equal(DiagnosticRefusal.OutOfProfile, d.Refusal);
            Assert.Equal("Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.", d.Message);
            Assert.Equal('@', source[d.Span.Start]);
        });
    }

    [Fact]
    public void GetterSetterAndPrivateAutoAccessorHaveDifferentTargets()
    {
        const string source = """
            class Gauge {
                @((read, ctx) => { const reading = read(); return read; })
                get size() { return 42; }
                @((write, ctx) => { write(1); return write; })
                set size(value: number) {}
                @((pair, ctx) => {
                    const accessorName = ctx.name;
                    const hidden = ctx.private;
                    const shared = ctx.static;
                    return { init(seed) { return seed + 1; } };
                })
                static accessor #start = 1;
            }
            """;
        CheckTypes(source, ("reading", "number"), ("write", "(value: number) => void"),
            ("accessorName", "\"#start\""), ("hidden", "true"), ("shared", "true"), ("seed", "number"));
    }

    [Fact]
    public void DecoratorFactoryUsesTheContextOfItsMethodAndPreservesThis()
    {
        const string source = """
            declare const logger: {
                decorate<T>(this: { id: number }, value: T): T;
                id: number;
            };
            declare function capture<T>(name: string): (fn: T) => T;
            class Example {
                @(logger.decorate)
                @capture("name")
                read(s: string) { return s.length; }
            }
            const size = new Example().read("x");
            """;
        CheckTypes(source, ("size", "number"));
        var analysis = Analyze(source);
        Assert.Equal("(fn: (s: string) => number) => (s: string) => number",
            analysis.TypeAt("test.ts", source.IndexOf("capture(\"", StringComparison.Ordinal) + "capture".Length)?.Display);
    }

    [Fact]
    public void NestedClassDecoratorSeesTheOuterPrivateNameEvenWhenShadowed()
    {
        const string source = """
            declare function use(f: (x: Outer) => number): (target: unknown) => void;
            class Outer {
                #key = 1;
                make() {
                    @use(o => o.#key)
                    class Inner { #key = "inside"; }
                    return Inner;
                }
            }
            """;
        CheckTypes(source, ("o.#key", "Outer"));
        var analysis = Analyze(source);
        Assert.Same(analysis.SymbolAt("test.ts", source.IndexOf("#key", StringComparison.Ordinal)),
            Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("test.ts", source.IndexOf("#key)", StringComparison.Ordinal))));
    }

    [Theory]
    [InlineData("@((target, ctx, extra: string) => {}) class Bad {}", "TS1238")]
    [InlineData("declare function wrong(x: number): void; class Bad { @wrong f() {} }", "TS1241")]
    [InlineData("declare function wrong(x: number): void; class Bad { @wrong x = 1; }", "TS1240")]
    [InlineData("@((target, ctx) => 1) class Bad {}", "TS1270")]
    [InlineData("declare function factory(): (t: unknown) => void; @factory class Bad {}", "TS1329")]
    public void DecoratorUsesNormalOverloadAndResultChecks(string source, string code)
    {
        var diagnostics = Analyze(source).Diagnostics.Items;
        Assert.Contains(diagnostics, d => d.ExternalCode == code);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }
}
