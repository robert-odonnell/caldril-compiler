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

    // spec: CMP-HIL-006(12). A wrong value, a new field, a removed one and a name that is only known at run time.
    [Theory]
    [InlineData("b['y'] = 's';")]
    [InlineData("b['z'] = 2;")]
    [InlineData("delete b['y'];")]
    [InlineData("const k = String('y'); b[k] = 2;")]
    public void AnEntryThatIsNoFieldOfTheRecordBehindItIsRefused(string write)
    {
        foreach (var level in (int[])[2, 3])
            Assert.Contains(AtLevel(level, "const a = { x: 1, y: 0 }; const b: Record<string, number | string> = a; " + write).Diagnostics.Items,
                d => d.Message.Contains("through an incompatible type", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-005(4). The use takes only what an earlier test or write found, and other code wrote since.
    [Theory]
    [InlineData("const n: number = b.v; console.log(n + 1);")]
    [InlineData("function f(x: number): number { return x * 2; } console.log(f(b.v));")]
    [InlineData("console.log(b.v * 2);")]
    [InlineData("const c = b.v; console.log(c);")]
    [InlineData("function id<T>(x: T): T { return x; } console.log(id(b.v) + 1);")]
    [InlineData("console.log(b.v.toFixed(1));")]
    [InlineData("const r = (() => { b.v = 3; a.v = 's'; return b.v; })(); console.log(r * 2);")]
    [InlineData("console.log([b.v].map(x => x * 2));")]
    [InlineData("const o = { v: b.v }; console.log(o.v * 2);")]
    public void AUseThatNeedsAnEarlierTestIsRefused(string use) =>
        Assert.Contains(AtLevel(3, "type D = { v: number | string }; const a: D = { v: 'z' }; const b: D = a; b.v = 3; a.v = 'w'; " + use).Diagnostics.Items,
            d => d.Message.Contains("previous type check", StringComparison.Ordinal));

    // spec: VM-EXEC-017(4). The function takes its list after one argument, and the second overload gives it after two.
    [Fact]
    public void AMethodWhoseOverloadPlacesTheRestListElsewhereIsNoValue() =>
        Assert.Contains(AtLevel(3, "class Log { add(line: string): void; add(a: string, b: string, ...more: string[]): void; add(a: string, ...more: string[]): void { console.log(a, more.length); } } const add = new Log().add; add('a', 'b', 'c');").Diagnostics.Items,
            d => d.Message.Contains("different parameter or return type", StringComparison.Ordinal));

    // spec: CMP-HIL-005(3). The test itself works for every value. What TypeScript makes of it still counts the text from before the call.
    [Theory]
    [InlineData("let x: number | string = ''; ns.forEach(v => { x = v; }); if (typeof x === 'number') console.log(x + 1);")]
    [InlineData("type D = { v: number | string }; const a: D = { v: 'z' }; const b: D = a; b.v = ''; a.v = 5; if (typeof b.v === 'number') console.log(b.v + 1);")]
    [InlineData("let x: number | string | boolean = ''; ns.forEach(v => { x = v; }); if (typeof x !== 'boolean') { const s: string = x; console.log(s.length); }")]
    public void ATestKeepsWhatWasKnownBeforeTheChangeInDoubt(string source) =>
        Assert.Contains(AtLevel(3, "const ns = [1, 2]; " + source).Diagnostics.Items, d => d.Message.Contains("previous type check", StringComparison.Ordinal));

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
