using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private static TypeScriptCompilation Rewritten(int level, string source, HilRecording? recording = null,
        bool library = false, bool inspect = false, bool debug = false) =>
        TypeScriptCompiler.CompileHil(new TypeScriptProject(library ? "Parts" : "App", [new("file.ts", source)],
            library ? null : "file.ts", []) { RuntimeLibrary = Runtime, RewriteHil = true, Recording = recording, Debug = debug },
            level, HilTests.Library.Value, TestContext.Current.CancellationToken, metadata: inspect);

    // spec: CMP-HIL-006(21)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesUseTheSelectedLevel(int level)
    {
        const string source = """
            function same(a: number, b: number) { return a == b; }
            var n = 0;
            if (same(++n, 1)) console.log(n, same(NaN, NaN), "a" != "a");
            console.log(1n == 1n);
            console.log("  ab".trimLeft(), "cd  ".trimRight(), "abcd".substr(1, 2), "abcd".substr(-1));
            """;
        Assert.Null(AtLevel(level, source).Image);
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(level, source, recording));
        var ops = recording.Program!.Modules[^1].Functions.SelectMany(f => Program.Walk(f.Body)).ToArray();
        Assert.Empty(ops.SelectMany(op => Bans.Refusals(op, level)));
        Assert.Contains(ops, op => op.Kind == OpKind.Same && op.Name == "===" && op.At.Start == source.IndexOf("a == b", StringComparison.Ordinal));
        Assert.Contains(ops, op => op.Kind == OpKind.Same && op.Name == "!==");
        Assert.Contains(ops, op => op.Target is Target.Library { Name: "String.slice" });
        var binding = Assert.Single(ops, op => op.Kind == OpKind.Declare && op.Variable?.Name == "n");
        Assert.Equal(level == 2 ? VariableKind.Var : VariableKind.Let, binding.Variable!.Kind);
        await CheckLinkedOutput(app, "1 false false\ntrue\nab cd bc d\n");
    }

    public static TheoryData<string, int> ExcludedLevels => Cases(rewrite: true);
    public static TheoryData<string, int> RetainedLevels => Cases(rewrite: false);

    private static TheoryData<string, int> Cases(bool rewrite)
    {
        TheoryData<string, int> cases = [];
        foreach (var name in ExcludedPrograms.Names)
        {
            var rule = ExcludedPrograms.Rule(name);
            // Annex B covers both the legacy regexp and catch redeclaration.
            var retain = Path.GetExtension(name) is ".cjs" or ".tsx" || name == "legacy-syntax.ts" ||
                rule.Name is "unsupported regular expression" or "changing a prototype" or
                    "members made by code" or "changing a global" or "`import()`" or "a decorator";
            if (retain == rewrite) continue;
            for (int level = rule.Level!.Value; level <= 4; level++) cases.Add(name, level);
        }
        return cases;
    }

    private static TypeScriptCompilation CompileExcluded(string name, int level, bool rewrite = true)
    {
        var sources = ExcludedPrograms.Sources(name);
        var project = new TypeScriptProject("App", sources.Files, Path.GetFileName(name), [])
        {
            RuntimeLibrary = Runtime, RewriteHil = rewrite,
        };
        return TypeScriptCompiler.CompileHil(project, level, HilTests.Library.Value, TestContext.Current.CancellationToken);
    }

    // spec: CMP-HIL-001(2,8), CMP-HIL-006(21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,38,39,40). An unsupported use,
    // trap or different output fails its program-and-level row.
    [Theory, MemberData(nameof(ExcludedLevels))]
    public async Task HilAlternativesMatchExcludedPrograms(string name, int level)
    {
        var original = CompileExcluded(name, level, rewrite: false);
        Assert.Null(original.Image);
        Assert.True(original.Diagnostics.HasErrors);
        var result = CompileExcluded(name, level);
        var expected = string.Concat(ExcludedPrograms.Expected(name).Select(line => line + "\n"));
        // The coroutine examples observe their trace on a zero-delay timer.
        await CheckLinkedOutput(ImageOf(result), expected, clock: true);
    }

    // spec: CMP-HIL-006(21,37). These remain actual refusal tests, even
    // with rewriting enabled. The interpreter checks their behavior too.
    [Theory, MemberData(nameof(RetainedLevels))]
    public void HilAlternativesKeepExcludedRefusals(string name, int level)
    {
        var result = CompileExcluded(name, level);
        Assert.Null(result.Image);
        Assert.Null(result.Library);
        if (Path.GetExtension(name) is ".cjs" or ".tsx")
            Assert.Contains(result.Diagnostics.Items, d => d.Code == DiagnosticCode.InputReadFailed);
        else
        {
            var rule = ExcludedPrograms.Rule(name);
            var reason = name == "legacy-syntax.ts" || rule.Name == "unsupported regular expression"
                ? "regular expression" : rule.Description;
            Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.Contains(reason, StringComparison.OrdinalIgnoreCase));
        }
    }

    // spec: CMP-HIL-006(22)
    [Fact]
    public async Task HilAlternativesMapAliasesKeepOneObjectAndEvaluateFieldsOnce()
    {
        const string source = """
            function run(n: number) {
                const base = { x: 1 };
                const ref = base;
                const obj = Object.assign(ref, { title: "hi", y: ++n });
                obj.x++;
                const names = Object.keys(base);
                Object.assign(base, { z: ++n });
                console.log(obj.y, obj.title, base.x, n, names.join(), Object.keys(ref).join());
            }
            run(4);
            """;
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        var steps = Program.Walk(recording.Program!.Modules[^1].Functions.Single(f => f.Name == "run").Body).ToArray();
        Assert.Single(steps, op => op is { Kind: OpKind.New, Target: Target.Library { Name: "Map" } });
        Assert.DoesNotContain(steps, op => op.Target is Target.Library { Name: "Object.assign" });
        Assert.Empty(steps.Except(recording.Emitted.Select(pair => pair.Op)));
        await CheckLinkedOutput(app, "5 hi 2 6 x,title,y x,title,y,z\n");
    }

    // spec: CMP-HIL-006(22)
    [Fact]
    public async Task HilAlternativesMapDynamicKeysKeepTheDeleteResult()
    {
        const string source = """
            function change(key: string, amount: number) {
                const bag: Record<string, number> = { fixed: 1 };
                const ref = bag;
                ref[key] = amount;
                const before = Object.hasOwn(bag, key) ? bag[key] : -1;
                console.log(before, delete bag[key], delete ref[key], Object.hasOwn(ref, key) ? ref[key] : -1);
            }
            change("other", 7);
            change("fixed", 4);
            change("__proto__", 8);
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "7 true true -1\n4 true true -1\n-1 true true -1\n");
    }

    // spec: CMP-HIL-006(22)
    [Fact]
    public async Task HilAlternativesMapRuntimeReadsAndEnumeration()
    {
        const string source = """
            export function change(key: "x" | "y") {
                const o: {x?: number, y?: number} = { x:1, y:2 };
                const alias = o;
                delete o[key];
                console.log(key in o, o[key], Object.keys(alias).join());
                alias[key] = 3;
                console.log(key in alias, o[key], Object.keys(o).join());
            }
            """;
        var lib = LibraryOf(Rewritten(4, source, library: true));
        var app = ImageOf(AtLevel(4, "import { change } from 'Parts/file'; change('x'); change('y');", false, lib));
        await CheckLinkedOutput(app, "false undefined y\ntrue 3 y,x\nfalse undefined x\ntrue 3 x,y\n");
    }

    // spec: CMP-HIL-006(21,22)
    [Fact]
    public async Task HilAlternativesMapCombinesWithOtherReplacementsInOneBlock()
    {
        const string source = """
            function run(i: number) {
                var count = 0;
                const bag: Record<string, number> = { x: 1 };
                const bytes = new Uint8Array(2);
                const start = { text: "abc" };
                const extra = Object.assign(start, { left: 1 });
                delete bag.x;
                bytes[i] = ++count;
                console.log(bag["x"] ?? 5, extra.text.substr(1, 2), count == 1, bytes.join());
            }
            run(-1);
            run(1);
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "5 bc true 0,0\n5 bc true 0,1\n");
    }

    // spec: CMP-HIL-006(22)
    [Theory]
    [InlineData("export const obj = { x: 1 }; Object.assign(obj, { y: 2 });")]
    [InlineData("const obj = { x: 1 }; const f = () => obj.x; Object.assign(obj, { y: 2 });")]
    [InlineData("const obj = { x: 1 }; const a = Object.assign(obj, { y: 2 }); console.log(a);")]
    [InlineData("const obj = { x: 1 }; Object.assign(obj, { get y() { return 2; } });")]
    [InlineData("const obj = { x: 1 }; Object.assign(obj, { '2': 2 }); console.log(Object.keys(obj));")]
    [InlineData("const obj = { x: 1 }; Object.assign(obj, { y: 3 }); console.log('toString' in obj);")]
    [InlineData("const obj = { x: 1 }; Object.assign(obj, { y: 3, x: 'other' });")]
    [InlineData("function f(k: string) { const obj = { x: 1 }; Object.assign(obj, { y: 3, [k]: 'other' }); }")]
    [InlineData("const obj = { x: 1 }; Object.assign(obj, { y: 3 }); const alias = obj; export {alias};")]
    public void HilAlternativesMapDeclinesObservableDifferences(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("target type", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(22). Object.hasOwn must guard this exact access.
    [Theory]
    [InlineData("Object.hasOwn(obj, k) ? obj[other] : 0")]
    [InlineData("Object.hasOwn(obj, k) ? (delete obj[k], obj[k]) : 0")]
    [InlineData("obj[k] ?? 0")]
    public void HilAlternativesMapRejectsAnUnguardedPrototypeLookup(string expression)
    {
        var result = Rewritten(4, $$"""
            function f(k: string, other: string) {
                const obj: Record<string, number> = { x: 1 };
                delete obj[k];
                return {{expression}};
            }
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("Deleting a property", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(21), CMP-HIL-005(6)
    [Fact]
    public async Task HilAlternativesGuardOnlyTheStore()
    {
        const string source = """
            const bytes = new Uint8Array(2);
            function view() { console.log("view"); return bytes; }
            function key(i: number) { console.log("index"); return i; }
            function value() { console.log("value"); return 7; }
            function put(i: number) { return view()[key(i)] = value(); }
            for (const i of [-1, 0.5, NaN, Infinity, 2, -0, 1]) console.log(put(i), bytes.join());
            """;
        OutOfProfile(4, source, "view length");
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        var steps = Program.Walk(recording.Program!.Modules[^1].Functions.Single(f => f.Name == "put").Body).ToArray();
        Assert.Contains(steps, op => op.Target is Target.Library { Name: "Number.isInteger" });
        Assert.Contains(steps, op => op.Kind == OpKind.If && op.Regions[0].Body is [{ Kind: OpKind.WriteAt }]);
        Assert.Empty(steps.Except(recording.Emitted.Select(pair => pair.Op)));
        const string trace = "view\nindex\nvalue\n7 ";
        var expected = string.Concat(Enumerable.Repeat(trace + "0,0\n", 5)) + trace + "7,0\n" + trace + "7,7\n";
        await CheckLinkedOutput(app, expected);
        await CheckLinkedOutput(ImageOf(AtLevel(3, source)), expected);
    }

    // spec: CMP-HIL-006(21), CMP-HIL-005(6)
    [Fact]
    public async Task HilAlternativesUseTheViewAndIndexFromBeforeTheRightSide()
    {
        const string source = """
            const first = new Uint8Array(2);
            const last = new Uint8Array(3);
            let index = 0;
            let view = first;
            function value() { view = last; index = 1; return 6; }
            const assigned = view[index] = value();
            console.log(assigned, first.join(), last.join());
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "6 6,0 0,0,0\n");
    }

    // spec: CMP-HIL-006(21), CMP-HIL-005(6)
    [Fact]
    public async Task HilAlternativesKeepLoopBindingsAndIndependentGuards()
    {
        const string source = """
            function next() { console.log("rhs"); return 3; }
            const bytes = new Uint8Array(2);
            const big = new BigInt64Array(1);
            for (var i = 0; i < 3; i++) {
                bytes[i] = next();
                big[i] = BigInt(i + 5);
            }
            for (var item of [0, 1]) console.log(item);
            console.log(bytes.join(), big.join());
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "rhs\nrhs\nrhs\n0\n1\n3,3 5\n");
    }

    // spec: CMP-HIL-006(21). A lower level's run-time check stays in the
    // lowerer. Only a level that actually refuses the store needs new HIL.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void HilAlternativesLeaveAllowedStoresAlone(int level)
    {
        var recording = new HilRecording();
        ImageOf(Rewritten(level, "const a = new Uint8Array(1); a[2] = 4;", recording));
        var store = Assert.Single(recording.Emitted, pair => pair.Op.Kind == OpKind.WriteAt).Op;
        Assert.True(store.Relies.HasFlag(Relies.InRange));
        Assert.DoesNotContain(recording.Emitted, pair => pair.Op.Target is Target.Library { Name: "Number.isInteger" });
    }

    // spec: CMP-HIL-006(21), CMP-HIL-007(2)
    [Fact]
    public async Task HilAlternativesSurviveLibraryPublication()
    {
        const string source = """
            export function put(i: number) {
                var a = new Uint8Array(2);
                a[i] = i == 1 ? 6 : 2;
                return a.join().substr(0, 3);
            }
            """;
        var inspected = Rewritten(4, source, library: true, inspect: true);
        Assert.True(inspected.Succeeded);
        Assert.Null(inspected.Library);
        var library = LibraryOf(Rewritten(4, source, library: true));
        Assert.Equal(4, library.Header.Level);
        var client = ImageOf(AtLevel(4, "import { put } from 'Parts/file'; console.log(put(-1), put(0), put(1));", false, library));
        await CheckLinkedOutput(client, "0,0 2,0 0,6\n");
    }

    // spec: CMP-HIL-006(21)
    [Theory]
    [InlineData(2, "function f(a: number | string) { return a == 1; }", "Loose equality")]
    [InlineData(2, "function f(s: string, n: number) { return s.substr(n, 2); }", "substr")]
    [InlineData(2, "console.log('abc'.substr(-1, 1));", "substr")]
    [InlineData(2, "console.log('abc'.substr(1.5, 1));", "substr")]
    [InlineData(2, "const method = 'a'.trimLeft;", "trimStart")]
    [InlineData(2, "console.log(Atomics.load(new Int32Array(1), 1));", "ArrayBuffer")]
    [InlineData(2, "function f(a: Int32Array) { return Atomics.load(a, 0); }", "ArrayBuffer")]
    [InlineData(2, "export const a = new SharedArrayBuffer(4);", "ArrayBuffer")]
    [InlineData(3, "export var x = 1;", "var declaration")]
    [InlineData(3, "var x = 1; export { x as exposed };", "var declaration")]
    [InlineData(3, "var x: number | undefined = x; console.log(x);", "var declaration")]
    [InlineData(3, "{ var x = 1; } console.log(x);", "var declaration")]
    [InlineData(3, "for (var i=0; i<2; i++) { const f = () => i; console.log(f()); }", "var declaration")]
    [InlineData(3, "var x = 1; var x = 2;", "var declaration")]
    [InlineData(4, "function f(xs: number[], i: number) { return xs[i].toFixed(); }", "indexed read")]
    [InlineData(4, "function f(x?: string) { return x!; }", "non-null assertion")]
    public void HilAlternativesKeepUnprovedUsesRefused(int level, string source, string reason)
    {
        var result = Rewritten(level, source);
        Assert.Null(result.Image);
        Assert.Null(result.Library);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains(reason, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-001(1), CMP-HIL-006(4,21)
    [Fact]
    public void HilAlternativesKeepTheFirstErrorAndTheOriginalSpan()
    {
        const string source = "var x = 1; console.log(x == 2); debugger;";
        var result = Rewritten(4, source, debug: true);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(source.IndexOf("debugger", StringComparison.Ordinal), error.Span.Start);
        var invalid = Rewritten(4, "const bad: number = 'abc'; " + source);
        Assert.Equal("TS2322", Assert.Single(invalid.Diagnostics.Items).ExternalCode);
    }
}
