using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed class AuditTests
{
    private const string Start = """
        let n: number | null = null; [1].forEach(x => { n = x; });
        function id<T>(v: T): T { return v; }
        function emit(value: unknown): void { console.log(JSON.stringify(value)); }

        """;

    // The checks are left out here, as a fault in the lowering would.
    // spec: CMP-HIL-005(3,4)
    [Theory]
    [InlineData("const o = { n }; const k: null = o.n;", "store in k")]
    [InlineData("const o = { a: { n } }; const p = o; const k: null = p.a.n;", "store in k")]
    [InlineData("const a = [n]; const k: null = a[0];", "store in k")]
    [InlineData("const c = n; const k: null = id(c);", "store in k")]
    [InlineData("const k: string = n ?? \"none\";", "store in k")]
    [InlineData("function f<T>(v: T, g: (v: T) => void): void { g(v); } f(n, v => { const k: null = v; });", "pass it as v")]
    [InlineData("class Box<T> { constructor(public v: T) {} set(v: T): void { this.v = v; } } const b = new Box(null); b.set(n); const k: null = b.v;", "store in k")]
    [InlineData("emit({ n }); emit([n]); console.log(id(n), n === null);", null)]
    [InlineData("const o = { n, z: null }; const k: null = o.z;", null)]
    [InlineData("const r = id<number | null>(n); console.log(r === null ? 0 : r + 1);", null)]
    public void AValueWhoseCheckIsMissingIsFollowedToItsUse(string use, string? expected)
    {
        var findings = Findings(Start + use, _ => []);
        if (expected == null) Assert.Empty(findings);
        else Assert.StartsWith(expected, Assert.Single(findings).Use);
    }

    [Theory]
    [InlineData("file.ts:1:1: Unchanged for \"a\"", 0)]
    // This tests only that it is a text.
    [InlineData("file.ts:1:1: expected String", 1)]
    [InlineData("'m' is read before its declaration has run (FirstValue)", 1)]
    public void ACheckCountsOnlyForWhatItProves(string message, int expected)
    {
        var findings = Findings("""
            let m: "a" | "b" = "a"; [1].forEach(() => { m = "b"; });
            const o = { m }; const k: "a" = o.m;
            """, op => op.Kind == OpKind.Load ? [new("Checked", "TypeMismatch", message)] : []);
        Assert.Equal(expected, findings.Count);
    }

    // Every read of a variable that changed has its check here. True is a check that no use needs, null one that cannot be told.
    [Theory]
    [InlineData("const o = { n }; emit(o);", true)]
    [InlineData("const a = [n]; emit(a);", true)]
    [InlineData("const o = { a: { n } }; const p = o; emit(p);", true)]
    [InlineData("const o: { n: number | null } = { n }; console.log(o.n === null ? 0 : o.n + 1);", true)]
    [InlineData("const o = { n }; const k: null = o.n;", false)]
    [InlineData("const a = [n]; function f(z: null[]): void { const k: null = z[0]; } f(a);", false)]
    [InlineData("function only(v: { n: null }): void { console.log(v.n); } only({ n });", false)]
    [InlineData("function some(v: { n: number | null }): void { console.log(v.n); } const o = { n }; some(o);", true)]
    [InlineData("const o: { a: { n: null } } = { a: { n } }; emit(o);", false)]
    [InlineData("const o = { n }; const m = new Map<string, unknown>(); m.set(\"o\", o);", null)]
    [InlineData("const o = { n }; const q = await Promise.resolve(o); emit(q);", null)]
    public void ACheckThatNoUseNeedsIsFound(string use, bool? needless)
    {
        var code = Code(Start + use);
        var found = Audit.Unneeded(code, op => op.Relies.HasFlag(Relies.Unchanged) ? [new("Checked", "TypeMismatch", "main.ts:1:1: Unchanged for null")] : [])
            .Where(one => one.At.Line > 3).ToArray();
        if (needless == false) Assert.Empty(found);
        else Assert.Equal(needless == true, Assert.Single(found).Certain);
    }

    private static List<(Function Function, Op Op)> Code(string source)
    {
        var recording = new HilRecording();
        var (_, compare) = HilCompiler.Described("main.ts", [new TypeScriptSourceFile("main.ts", source)], HilTests.Library.Value, recording: recording);
        compare();
        return recording.Emitted;
    }

    private static IReadOnlyList<Audit.Finding> Findings(string source, Func<Op, IReadOnlyList<Visualization.RuntimeCheck>?> checks)
    =>
        Audit.Run(Code(source), checks);
}
