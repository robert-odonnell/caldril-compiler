namespace Caldril.Hil.Tests;

// What a view, a default and a copy may carry when other code of the program writes something else.
public sealed partial class VmTests
{
    private const string Emitter = "class R { emit(value: JsonValue): void { console.log(JSON.stringify(value)); } } const result = new R();\n";

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AWriteThroughItsOwnLiteralIsNoWriteThroughAnotherType(int level)
    {
        var app = ImageOf(AtLevel(level, Emitter + """
            const s: string[] = []; s.push("x"); s[0] = "y";
            const o: Record<string, JsonValue> = {}; o["x"] = "t";
            const a = []; a.push(1);
            const r: Record<string, number> = { n: 2 };
            result.emit({ a, r, o }); result.emit(s);
            """));
        await CheckLinkedOutput(app, "{\"a\":[1],\"r\":{\"n\":2},\"o\":{\"x\":\"t\"}}\n[\"y\"]\n");
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData("const a: number[] = [1]; function bad(v: (string | number)[]): void { v.push('x'); } bad(a);")]
    [InlineData("const a: number[] = [1]; const w: (string | number)[] = a; w.push('x');")]
    [InlineData("let w: JsonValue[] = []; const a: number[] = [1]; w = a; w.push('x');")]
    [InlineData("const a: number[] = [1]; const w: (string | number)[] = true ? a : []; w[0] = 'x';")]
    public void AWriteThroughASecondNameIsRefused(string source)
    {
        foreach (var level in (int[])[2, 3])
            Assert.Contains(AtLevel(level, source).Diagnostics.Items, d => d.Message.Contains("through an incompatible type", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(12), CMP-HIL-009(3)
    [Fact]
    public async Task AListThatALibraryBuildsForItselfIsNoSecondName()
    {
        const string library = """
            export function words(n: number): string[] { const out: string[] = []; for (let i = 0; i < n; i++) out.push("w"); return out; }
            export function spoil(v: (string | number)[]): void { v.push("x"); }
            """;
        var parts = LibraryOf(AtLevel(3, library, library: true));
        var app = ImageOf(AtLevel(3, "import { words } from 'Parts/file';\n" + Emitter +
            "const a = []; a.push(1); result.emit({ a }); console.log(words(2).join());", false, parts));
        await CheckLinkedOutput(app, "{\"a\":[1]}\nw,w\n");
        Assert.False(AtLevel(3, "import { spoil } from 'Parts/file'; const a: number[] = [1]; spoil(a);", false, parts).Succeeded);
    }

    // spec: CMP-HIL-005(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ADefaultReachesAMemberThatTakesIt(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class N { constructor(readonly ref: string) {} }
            interface P { s: string | undefined; n?: number | null }
            function emit(v: JsonValue | N): void { if (v instanceof N) console.log(v.ref); else console.log(JSON.stringify(v)); }
            function show(v: { i: number | null } | N): void { console.log(v instanceof N ? v.ref : v.i); }
            const a: number[] = []; const d: Record<string, string> = {};
            emit({ i: a[1] ?? null }); emit(new N("n")); show({ i: a[1] ?? null }); show({ i: [4, 5][1] ?? null });
            const p: P = { s: d["x"] ?? undefined, n: a[0] ?? null }; console.log(p.s, p.n);
            """));
        await CheckLinkedOutput(app, "{\"i\":null}\nn\nnull\n5\nundefined null\n");
    }

    // spec: CMP-HIL-004(5)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ACopyMadeInOneArmIsReturnedWithItsInferredType(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function f(u: { x: number } | undefined) { const v = u && { ...u }; if (v) v.x++; return v; }
            const g = (u: { x: number; s?: string } | undefined) => u ? { ...u } : u;
            function h(u?: { a: number[] }) { return u && { ...u, b: 2 }; }
            const o = { x: 1 };
            console.log(f(o)?.x, o.x, f(undefined) === undefined, g(o)?.x, g(undefined), JSON.stringify(h({ a: [1] })));
            """));
        await CheckLinkedOutput(app, "2 1 true 1 undefined {\"a\":[1],\"b\":2}\n");
    }
}
