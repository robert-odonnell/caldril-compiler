namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // Each program here is one the pinned TypeScript rejects at
    // a construct that a rule of the profile's view types, or once typed, differently.
    // No rule takes the error with it: no module is produced.
    [Theory]
    // absence: `!== null` leaves string and undefined.
    [InlineData(2322, "function f(x: string | null | undefined): number { if (x !== null) { const n: number = x; return n; } return 0; } console.log(f('a'));")]
    // replacement function: it still returns text.
    [InlineData(2769, "console.log('a-b'.replace(/(a)/, (m, c) => c === undefined ? 0 : 1));")]
    [InlineData(2322, "const r: number = 'abc'.replace('b', m => m); console.log(r);")]
    // globalThis: a declared binding keeps its type, and nothing else is a member.
    [InlineData(2322, "const e: string = new globalThis.RangeError('x'); console.log(e);")]
    [InlineData(7017, "console.log(globalThis.nonexistent);")]
    // Number as a value: a unary function to number.
    [InlineData(2322, "const f: (x: string) => string = Number; console.log(f('1'));")]
    // match and split results.
    [InlineData(2322, "const m: number[] | null = 'abc'.match(/b/); console.log(m === null);")]
    [InlineData(2322, "const parts: number[] = 'a,b'.split(/,/); console.log(parts.length);")]
    // Uppercase<S>.
    [InlineData(2322, "const b: Uppercase<'straße'> = 'STRAßE'; console.log(b);")]
    // dictionary reads: the value type, which is not a string.
    [InlineData(2322, "const d: Record<string, number> = { a: 1 }; const s: string = d['a']; console.log(s);")]
    public async Task LibraryRulesKeepUnrelatedTypeScriptErrors(int code, string text)
    {
        Assert.Contains(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items, d => d.IsError);
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.ExternalCode == "TS" + code);
    }

    // The same for the rules that settle how a value is stored.
    [Theory]
    // A parenthesized callee gives `symbol` (the storage view's ordinary-symbol result).
    [InlineData(2322, "export const s: unique symbol = (Symbol)(); console.log(typeof s);")]
    // A dictionary literal's context keeps the union's array arm. Only its storage leaves it out (StorageContextOf).
    [InlineData(7006, "type U = Record<string, (a: string) => void> | string[]; const u: U = { map: a => { console.log(a); } }; console.log(u === u);")]
    public async Task StorageRulesDischargeNoTypeScriptError(int code, string text)
    {
        Assert.Contains(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items, d => d.IsError && d.ExternalCode == "TS" + code);
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.ExternalCode == "TS" + code);
    }
}
