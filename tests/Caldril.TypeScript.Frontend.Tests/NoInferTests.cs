using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;
using Caldril.TypeScript.Frontend.Tests.Checking;

namespace Caldril.TypeScript.Frontend.Tests;

// `NoInfer<T>`: inference skips a NoInfer
// site, so T comes from the other arguments and the NoInfer argument is only checked against it; a
// value of `NoInfer<T>` is a value of T and is carried as T. TypeScript 5.9.3 reports the same
// TS2345 and accepts the program without NoInfer; it names the union '"red" | "green"'.
public sealed class NoInferTests
{
    private const string Choose = """
        function choose<T extends string>(options: T[], initial: NoInfer<T>): T {
          for (const option of options) if (option === initial) return option;
          return options[0] ?? initial;
        }
        """;

    // A NoInfer parameter of a function, of a generic class's method, and of a function a generic
    // caller forwards its own type parameter to, at number and string.
    [Fact]
    public async Task ANoInferParameterIsCarriedAsItsType()
    {
        var run = await Toolchain.CompileAndRunAsync(Choose + "\n" + """
            class Cell<T> {
              constructor(public value: T) {}
              set(value: NoInfer<T>): void { this.value = value; }
            }
            function fill<T>(xs: T[], d: NoInfer<T>, n: number): T[] {
              const out: T[] = [...xs];
              while (out.length < n) out.push(d);
              return out;
            }
            function pad<U>(xs: U[], d: U): U[] { return fill(xs, d, 3); }
            const colour = choose(["red", "green"], "green");
            const cell = new Cell(1);
            cell.set(2);
            console.log(`${colour} ${cell.value} ${pad([1], 0).join(",")} ${pad(["a"], "z").join(",")}`);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("green 2 1,0,0 a,z,z\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The barrier, and the nearest invalid case: T is inferred from the options alone, so "blue"
    // is refused; the same declaration without NoInfer infers T from both arguments and accepts it.
    [Fact]
    public async Task InferenceIgnoresTheNoInferSite()
    {
        const string call = """
            const picked = choose(["red", "green"], "blue");
            """;
        var refused = await Toolchain.CompileAsync(Choose + "\n" + call);
        Assert.False(refused.Succeeded);
        // The checker prints the union's members in its own type order, '"green" | "red"'.
        Assert.Equal(
            ["TS2345: Argument of type '\"blue\"' is not assignable to parameter of type '\"green\" | \"red\"'."],
            TypeScriptProjects.Messages(refused));
        var inferred = await Toolchain.CompileAsync(Choose.Replace("initial: NoInfer<T>", "initial: T", StringComparison.Ordinal) + "\n" + call);
        Assert.True(inferred.Succeeded, TypeScriptProjects.Describe(inferred));
    }

    // Awaiting a NoInfer<Promise<T>> gives T (upstream 9bfc2c1, #65836): the awaited type of a
    // NoInfer type is the awaited type of its base, wrapped again. Before, `hold(one())` was taken
    // as a value of 'NoInfer<Promise<number>>' and refused with TS2322 against 'number'.
    [Fact]
    public async Task AwaitingANoInferPromiseGivesItsResult()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function hold<T>(x: T): NoInfer<T> { return x; }
            async function one(): Promise<number> { return 1; }
            async function f(): Promise<number> { return hold(one()); }
            console.log(await f());
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Upstream's noInferAwaitedType1.ts (9bfc2c1, #65836), checked with the upstream lib for its
    // target, esnext, and its baseline's errors.
    [Fact]
    public void TheUpstreamNoInferAwaitedTypeCaseReportsTheBaselineErrors()
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        const string source = """
            // https://github.com/microsoft/TypeScript/issues/65742

            declare function getOr<T>(value: T, fallback: () => NoInfer<T>): T;
            declare const value: number | PromiseLike<number>;

            export const r1 = getOr(value, async () => Promise.reject(new Error("x")));
            export const r2 = getOr(value, async () => 1);

            declare function make<T>(): NoInfer<T>;

            function syncWrap<T>() {
              return make<T>();
            }

            async function asyncWrap<T>() {
              return make<T>();
            }

            const r3: string = syncWrap(); // error
            const r4: Promise<string> = asyncWrap(); // error

            interface BadPromise {
              then(cb: (value: BadPromise) => void): void;
            }

            interface BadNoInferPromise {
              then(cb: (value: NoInfer<BadNoInferPromise>) => void): void;
            }

            async function awaitInvalidPromises() {
              await make<{ then(): void }>(); // error
              await make<BadPromise>(); // error
              await make<BadNoInferPromise>(); // error
            }
            """;
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.False(diagnostics.HasErrors);
        var file = AstBuilder.Build("noInferAwaitedType1.ts", source, tree);
        Binder.BindSourceFile(file);
        var libs = UpstreamLibs.Load("esnext", null).Where(static lib => lib.File is not null).Select(static lib => lib.File!);
        var checker = new Checker([.. libs, file], new CompilerOptions { Strict = true });
        var errors = ProgramDiagnostics.GetSemanticDiagnostics(checker, file)
            .Select(static d =>
            {
                var (line, character) = ErrorRanges.GetLineAndCharacterOfPosition(d.File!, d.Pos);
                return $"({line + 1},{character + 1}): TS{d.Code}: {d.Message}";
            })
            .ToList();
        Assert.Equal(
            [
                "(19,7): TS2322: Type 'unknown' is not assignable to type 'string'.",
                "(20,7): TS2322: Type 'Promise<unknown>' is not assignable to type 'Promise<string>'.",
                "(31,3): TS1320: Type of 'await' operand must either be a valid promise or must not contain a callable 'then' member.",
                "(32,3): TS1062: Type is referenced directly or indirectly in the fulfillment callback of its own 'then' method.",
                "(33,3): TS1062: Type is referenced directly or indirectly in the fulfillment callback of its own 'then' method.",
            ],
            errors);
    }
}
