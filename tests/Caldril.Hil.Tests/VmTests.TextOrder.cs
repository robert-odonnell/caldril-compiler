namespace Caldril.Hil.Tests;

// What levels 2 and 3 take since 2026-12-31: a fixed order of text, `||` on text and numbers, and a new object as a readonly view.
public sealed partial class VmTests
{
    // spec: TS-LIBRARY-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task TextWithoutALocaleHasOneOrder(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const words = ["b", "a", "C", "é", "e", "E", "É", "Zoë", "zoe", "Zoe", "résumé", "resume", "straße", "strasse", "Æsir", "aesir", "a b", "ab", "a-b", "10", "9", "",
              "ñ", "n", "o", "ø", "Ł", "l", "Ж", "а", "я", "“q”", "$", "_x", "e\u0301", "😀", "日本"];
            console.log(words.toSorted((a, b) => a.localeCompare(b)).join("|"));
            let bad = 0;
            for (const a of words) for (const b of words) {
              const x = a.localeCompare(b);
              if (x + b.localeCompare(a) !== 0 || (x === 0) !== (a === b)) bad++;
              for (const c of words) if (x <= 0 && b.localeCompare(c) <= 0 && a.localeCompare(c) > 0) bad++;
            }
            console.log(bad);
            """));
        await CheckLinkedOutput(app, "|_x|$|“q”|10|9|a|a b|a-b|ab|aesir|Æsir|b|C|e|E|e\u0301|é|É|l|Ł|n|ñ|o|ø|resume|résumé|strasse|straße|zoe|Zoe|Zoë|а|Ж|я|日本|😀\n0\n");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task OrTakesTextAndNumbers(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function or(s: string, n: number, b: bigint): string { return `${s || "none"} ${n || 5} ${b || 3n}`; }
            const pairs = [{ n: 2, s: "a" }, { n: 1, s: "c" }, { n: 1, s: "b" }];
            pairs.sort((a, b) => a.n - b.n || a.s.localeCompare(b.s));
            console.log(pairs.map(p => p.s).join(), or("", 0, 0n), or("s", NaN, 1n));
            """));
        await CheckLinkedOutput(app, "b,c,a none 5 3 s 5 1\n");
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ANewObjectLacksWhatItsClassDoesNotDeclare(int level)
    {
        const string types = "class B { constructor(readonly id: string) {} } interface V { readonly id: string; readonly note?: string }\n";
        var app = ImageOf(AtLevel(level, types + """
            function show(v: V): void { console.log(v.id, v.note ?? "-", "note" in v); }
            show(new B("x")); const all: V[] = [new B("y"), { id: "z", note: "n" }]; all.forEach(show);
            """));
        await CheckLinkedOutput(app, "x - false\ny - false\nz n true\n");
        OutOfProfile(level, types + "const b = new B('x'); const v: V = b;", "undeclared optional member");
        OutOfProfile(4, types + "const v: V = new B('x');", "undeclared optional member");
    }
}
