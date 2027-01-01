using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using Caldril.Backend.Links;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests;

// A program that TypeScript's own rules reject never compiles,
// whichever of its files has the error and whether or not anything uses the declaration.
public sealed class LanguageGateTests
{
    private static CheckedProgram Program(string text, Action<Checker>? last = null)
    {
        var parsed = ParsedSources.Parse([new("main.ts", text)], new DiagnosticBag());
        parsed.Bind();
        return new(new Checker([ProfileLibrary.Instance.File, .. parsed.Files], CompilerOptions.Profile) { StopOnTypeLimit = true }, parsed.Files, last);
    }

    private static async Task<TypeScriptCompilation> CompileAsync(params TypeScriptSourceFile[] files) =>
        await Toolchain.CompileWithRuntimeAsync(new("p", [.. files], "main.ts", []));

    // Reads whose own expression tests for absence, and void, hold no more than TypeScript infers.
    [Fact]
    public async Task TestedReadsAndVoidPassTheGate()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const r: Record<string, number> = {}, k = "a";
            const count = r[k] ?? 0, gone = r[k] === undefined;
            const m = "ab".match(/(a)(c)?/)!;
            const group = m[2] ?? "";
            function f(): number { console.log("f"); return 1; }
            void f();
            const nothing = void f();
            console.log(count, gone, group === "", nothing);
            function first(xs: number[]) { return xs[0] ?? 7; }
            console.log(first([]) + 1);
            """);
        Assert.Equal(("", "f\nf\n0 true true undefined\n8\n"), (run.StandardError, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    // A body too large for flow analysis is the only error: the cutoff ends with its file, so Caldril's
    // library, checked after it here because the program adds to one of its globals, has none.
    [Theory]
    [InlineData("")]
    [InlineData("export {}; declare global { interface Error { extra?: number } }\n")]
    public async Task AFlowCutoffEndsWithItsFile(string first)
    {
        var body = "const b = 1 < 2;\nlet w: string | number = 0;\nwhile (b) {\n" + string.Concat(Enumerable.Repeat("if (b) {}\n", 2100)) +
            "if (typeof w === \"string\") { w = 1; } else { w = \"a\"; }\n}\n";
        var result = await CompileAsync(new TypeScriptSourceFile("main.ts", first + body));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, static d => d.ExternalCode == "TS2563");
        Assert.DoesNotContain(result.Diagnostics.Items, static d => d.Code == DiagnosticCode.InternalCompilerError);
    }

    // spec: CMP-OWNERSHIP-002(4)
    [Theory]
    [InlineData("size: Missing;", "TS2304: Cannot find name 'Missing'")]
    [InlineData("static private size: number;", "TS1029")]
    [InlineData("size: Missing; other: Absent;", "TS2304")]
    [InlineData("size: = number;", "do not parse")]
    public async Task ALibraryWhoseDeclarationsFailMustBeRebuilt(string member, string detail)
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [],
            ("pets.ts", "export class Pet { speak(): string { return \"mew\"; } }\nexport class Spare { size = 1; }"));
        (string, string)[] app = [("app.ts", "import { Pet } from \"Parts/pets.ts\";\nconsole.log(new Pet().speak());")];
        Assert.True((await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [parts.Module], app)).Succeeded);

        var broken = await LibraryObjects.ChangeDeclarationAsync(parts.Module, "pets.ts",
            text => text.Replace("size: number;", member, StringComparison.Ordinal));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [broken], app);
        Assert.Null(result.Image);
        var refusal = result.Diagnostics.Items[0];
        Assert.Single(result.Diagnostics.Items, static d => d.Message.Contains("rebuild", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics.Items, static d => d.ExternalCode == "TS2307");
        Assert.StartsWith("The TypeScript project 'Parts' cannot be imported: rebuild 'Parts'", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(detail, refusal.Message + string.Concat(refusal.Notes.Select(static note => note.Message)), StringComparison.Ordinal);
        Assert.Equal(1, refusal.Span.Source.Value);
    }

    // The program's own additions to a global are the cause: rebuilding the library would not help.
    [Fact]
    public async Task ALibraryTheProgramsGlobalsBreakIsNotBlamed()
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [],
            ("bag.ts", "export interface Bag extends Error { size: string }"));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [parts.Module], ("app.ts", """
            import type { Bag } from "Parts/bag.ts";
            declare global { interface Error { size?: number } }
            export function size(bag: Bag) { return bag.message; }
            """));
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, static d => d.Code == DiagnosticCode.InternalCompilerError);
        Assert.Equal("Adding declarations with 'declare global' is not in Caldril at level 3. Export the type or value from a file and import it where needed.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("import { missing } from \"./other.ts\";")]
    [InlineData("import type { missing } from \"./other.ts\";")]
    public async Task AnUnusedBadImportIsRefused(string import)
    {
        var result = await CompileAsync(new("other.ts", "export const present = 1;"), new("main.ts", import + "\nconsole.log(1);"));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, static d => d.ExternalCode is "TS2305" or "TS2614" or "TS2724");
    }

    [Theory]
    [InlineData("// @ts-ignore")]
    [InlineData("// @ts-expect-error")]
    public async Task AConsumedErrorIsStillAnError(string directive)
    {
        var result = await CompileAsync(new TypeScriptSourceFile("main.ts", directive + "\nconst n: number = 'x';"));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, static d => d.ExternalCode == "TS2322");
    }

    [Fact]
    public void ACircularTypeFoundAfterTheCheckStopsEmission()
    {
        var program = Program("const x = 1;").Complete();
        Assert.True(program.IsAccepted);
        program.RequireStable();
        (Node? Site, string Construct)? cycle = (program.Sources[0], "type alias 'Late'");
        typeof(Checker).GetField("unresolvedCircularType", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(program.Checker, cycle);
        Assert.Throws<UnresolvedCircularTypeException>(program.RequireStable);
    }

    [Fact]
    public async Task ATypeLimitIsNotACompletedCheck()
    {
        const string deep = """
            type Grow<N extends number, A extends unknown[] = []> = A["length"] extends N ? A : Grow<N, [...A, 0]>;
            const big: Grow<5000> = [];
            """;
        var program = Program(deep);
        Assert.Throws<CheckerTypeLimitException>(program.Complete);
        Assert.Equal(ProgramCheckState.TypeLimit, program.State);
        Assert.Throws<InvalidOperationException>(() => program.Errors);
        var result = await CompileAsync(new TypeScriptSourceFile("main.ts", deep));
        Assert.Null(result.Image);
        Assert.True(result.LimitExceeded);
    }

    [Fact]
    public void ACanceledCheckIsNotACompletedCheck()
    {
        var program = Program("const x = 1;", static _ => throw new OperationCanceledException());
        Assert.Throws<OperationCanceledException>(program.Complete);
        Assert.Equal(ProgramCheckState.Canceled, program.State);
        Assert.Throws<InvalidOperationException>(() => program.IsAccepted);
    }

    // Awaiting a promise of an open type gives a value of that type, as TypeScript's own Awaited does.
    [Fact]
    public async Task AGenericFunctionStoresAndReturnsWhatItAwaits()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function retry<T>(work: () => Promise<T>, limit: number): Promise<T> {
              for (let i = 0; ; i++) {
                try { const result: T = await work(); return result; } catch (e) { if (i >= limit) throw e; }
              }
            }
            async function all<T>(items: Promise<T>[]): Promise<T[]> {
              const out: T[] = [];
              for (const item of items) out.push(await item);
              return out;
            }
            let calls = 0;
            console.log(await retry(async () => { calls++; if (calls < 3) throw new Error("no"); return calls; }, 5));
            console.log((await all([Promise.resolve("a"), Promise.resolve("b")])).join(","));
            """, nameof(AGenericFunctionStoresAndReturnsWhatItAwaits));
        Assert.Equal("", run.StandardError);
        Assert.Equal("3\na,b\n", run.StandardOutput);
    }

    // The gate checks the library again only when a program adds to one of its globals.
    [Fact]
    public void RillsLibraryHasNoErrorOfItsOwn()
    {
        var library = ProfileLibrary.Instance.File;
        Assert.True(new CheckedProgram(new Checker([library], CompilerOptions.Profile) { StopOnTypeLimit = true }, [library]).Complete().IsAccepted);
    }

    [Theory]
    [InlineData("interface Mine { size: number }", false)]
    [InlineData("export {}; declare global { interface Mine { size: number } }", false)]
    [InlineData("export {}; interface Error { size: number }", false)]
    // Every source is a module, so this declares the file's own Array.
    [InlineData("interface Array<T> { size: number }", false)]
    [InlineData("export {}; declare global { interface Array<T> { size: number } }", true)]
    [InlineData("export {}; declare global { interface PromiseConstructor { size: number } }", true)]
    public void AnAdditionToALibraryGlobalIsSeen(string text, bool merged) =>
        Assert.Equal(merged, Program(text).Complete().Checker.IsMergedInto(new HashSet<SourceFile> { ProfileLibrary.Instance.File }));

    // A completely checked program takes no further rule, so the language checker's answers stay
    // TypeScript's.
    [Fact]
    public void ACheckedProgramIsFrozenAndCheckedOnce()
    {
        var program = Program("const x = 1;");
        Assert.Throws<InvalidOperationException>(() => program.Errors);
        program.Complete();
        Assert.Throws<InvalidOperationException>(program.Complete);
        Assert.Throws<InvalidOperationException>(() => program.Checker.MergeModuleAugmentations());
    }
}
