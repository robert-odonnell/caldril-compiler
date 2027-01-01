namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-005(7), TS-ARRAY-012(7)
    [Theory]
    [InlineData("const a: number[] = []; const n = a[0] ?? null; console.log(n);", "null\n")]
    [InlineData("async function withLock<T>(f: () => T): Promise<T> { return f(); } console.log(await withLock(async () => 3)); export {};", "3\n")]
    [InlineData("function f(a?: (number | string)[]) { return a?.toSorted().join(); } console.log(f([2,'10']), f());", "10,2 undefined\n")]
    [InlineData("const a: number[] = []; const n = a[0] ?? null; console.log(n === null, n ?? 7, typeof n);", "true 7 object\n")]
    [InlineData("const a: number[] = []; const n = a[0] ?? null; console.log(JSON.stringify({ n }));", "{\"n\":null}\n")]
    [InlineData("class Source { [i: number]: unknown; reads = 0; get length() { this.reads++; return 3; } } const s = new Source(); console.log(Array.from(s, (_, i) => i).join(), s.reads);", "0,1,2 1\n")]
    [InlineData("interface Sized { [i: number]: unknown; readonly length: number; name: string } function count(s: Sized): string { return Array.from(s, (_, i) => i * 2).join(); } console.log(count({ length: 2, name: 'x' }));", "0,2\n")]
    public Task CheckedArrayReads(string source, string expected) =>
        CheckLinkedOutput(ImageOf(AtLevel(3, source)), expected);

    // spec: CMP-HIL-005(3,4)
    [Theory]
    [InlineData("const d: Record<string, number> = { a: 1 }; let evolving; evolving = { ...d }; evolving['z'] = 3; console.log(evolving['z'], d['a']);", "3 1\n")]
    [InlineData("let cur: string | null = 'a'; const reset = () => { cur = null; }; reset(); let y = cur; console.log(y); y = 'b'; console.log(y.length); const again = () => { console.log(y); }; again();", "null\n1\nb\n")]
    [InlineData("let cur: string | null = 'a'; const reset = () => { cur = null; }; reset(); const y = cur; const z = y; const show = () => { console.log(z ?? 'none'); }; show();", "none\n")]
    [InlineData("const by: Record<string, (x: number) => number> = { abs: Math.abs }; const more: Record<string, (x: number) => number> = { ...by, neg: x => -x }; console.log(Object.keys(more).map(k => more[k]!(-2)).join(), more['abs'] === by['abs']);", "2,2 true\n")]
    [InlineData("const made: Record<string, Promise<number>> = { a: Promise.resolve(1) }; const wide: Record<string, Promise<number | string>> = { ...made, b: Promise.resolve('x') }; console.log(await wide['a'], await wide['b']); export {};", "1 x\n")]
    [InlineData("const lists: Record<string, number[]> = { a: [1] }; const views: Record<string, readonly (number | string)[]> = { ...lists }; console.log(views['a']!.length);", "1\n")]
    [InlineData("let cur: string | null = 'a'; const reset = (): void => { cur = null; }; reset(); const y = cur; console.log(y, y === null, y ?? 'none');", "null true none\n")]
    public Task CheckedCopies(string source, string expected) =>
        CheckLinkedOutput(ImageOf(AtLevel(3, source)), expected);

    // spec: TS-PATTERN-002(16)
    [Fact]
    public Task CheckedCopiesKeepIndependentPatternDefaults() =>
        CheckLinkedOutput(ImageOf(AtLevel(4, """
            interface Size { width?: number; unit?: string }
            const rows: { size?: Size }[] = [{}, { size: { width: 4 } }];
            for (const { size = {} } of rows) { size.unit = "mm"; console.log(size.unit, size.width); }
            const d: { t?: Record<string, number> }[] = [{}, { t: { a: 1 } }];
            for (const { t = {} } of d) console.log(Object.keys(t).length);
            """)), "mm undefined\nmm 4\n0\n1\n");

    [Fact]
    public Task DeclaredCauseIsChecked() =>
        CheckLinkedOutput(ImageOf(AtLevel(3, "class Disk extends Error { declare readonly cause: string; } const d = new Disk('x', {cause: 5}); console.log('stored'); console.log(d.cause);")), "stored\n", "TypeMismatch");
}
