using Caldril.TypeScript.Frontend.Syntax;
using System.Globalization;
using System.Text;
using Caldril.Backend.Links;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class RegexTests
{
    [Fact]
    // spec: INTRINSIC-012(2)
    public void LiteralParserAgreesWithTheVmCorpus()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "regex-vectors.inc");
        foreach (var line in File.ReadLines(path).Where(line => line.StartsWith("V\t", StringComparison.Ordinal)))
        {
            var fields = line.Split('\t');
            var pattern = Encoding.UTF8.GetString(Convert.FromHexString(fields[1]));
            var flags = Encoding.UTF8.GetString(Convert.FromHexString(fields[2]));
            var actual = RegexSyntax.Validate(pattern, flags);
            Assert.Equal((int.Parse(fields[3], CultureInfo.InvariantCulture), int.Parse(fields[4], CultureInfo.InvariantCulture)),
                ((int)actual.Code, actual.Position));
        }
    }

    [Fact]
    public async Task PatternIdentityAndPropertiesSurviveCommonCarriers()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function fresh(): RegExp { return /a+/im; }
            function identity<T>(value: T): T { return value; }
            const item = { expression: fresh() };
            const optional: { expression?: RegExp } = { expression: item.expression };
            function choose(value: RegExp | string): RegExp {
                if (typeof value === "string") return new RegExp(value);
                return value;
            }
            const expression = identity(choose(optional.expression ?? fresh()));
            console.log(expression === item.expression, expression === fresh());
            console.log(expression.source, expression.flags, expression.ignoreCase, expression.multiline);
            const other = new RegExp("[/]", "ysug");
            console.log(other.source, other.flags, other.global, other.dotAll, other.unicode, other.sticky);
            console.log(new RegExp("").source, new RegExp("\n").source);
            """);
        Assert.Equal("true false\na+ im true true\n[/] gsuy true true true true\n(?:) \\n\n", run.StandardOutput);
    }

    // spec: INTRINSIC-012(2). P-9 full conversion and regex simple folding differ for ß.
    [Fact]
    public async Task UnicodeSimpleFoldingWithAndWithoutU()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            console.log(/[A-Z]/i.test("K"), /[Σ-Τ]/iu.test("ς"), /𐐀/i.test("𐐨"));
            console.log(/ß/i.test("SS"), /ẞ/iu.test("ß"), /[^É]/i.test("é"));
            """);
        // The same as Node prints.
        Assert.Equal("false true false\nfalse true false\n", run.StandardOutput);
    }

    [Fact]
    public async Task SingleMatchesUseUtf16Positions()
    {
        // spec: CMP-HIL-005(1)
        var run = await Toolchain.RunLevel4Async("""
            const pattern = new RegExp("(?<letter>a)?(b)");
            const found = pattern.exec("😀b");
            if (found !== null) {
                console.log(found[0], found.at(1) ?? "-", found.at(2) ?? "-", found.index, found.input, found.length);
                console.log(found.groups?.letter ?? "-", found.at(99) ?? "-");
            }
            console.log(pattern.test("b"), pattern.test("x"), "😀b".search(/b/y), "😀b".search(/b/g));
            """);
        Assert.Equal("b - b 2 😀b 3\n- -\ntrue false -1 2\n", run.StandardOutput);
    }

    // The old profile checks these exceptions dynamically.
    [Fact]
    public async Task StatefulTestAndInvalidDynamicPattern()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function tested(stateful: RegExp): boolean { return stateful.test("a"); }
            console.log(tested(new RegExp("a", "g")));
            function make(pattern: string) { return new RegExp(pattern); }
            try { make("["); }
            catch (error) { console.log(error instanceof SyntaxError); }
            """);
        Assert.Equal("true\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task AMatchIsAnArrayOfItsCaptures()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const DATE = /(?<y>\d+)-(?<m>\d+)/;
            const m = DATE.exec("on 2026-12!")!;
            const [whole, year, ...rest] = m;
            console.log(whole, year, rest.join("/"), m.slice(1).join("|"), [...m].length, m.length);
            for (const capture of m) console.log(capture);
            console.log(m.map(c => c.length).join(), m.includes("12"), m[0].length, m.at(9) ?? "none");
            const view: readonly string[] = m;
            console.log(Array.isArray(m), view === m, view.length);
            const { index, groups, input } = m;
            const { y, m: month, day = "?" } = m.groups!;
            console.log(index, groups?.y, input, y, month, day);
            function hold<T>(value: T): T { return value; }
            const held = new Map<string, RegExpMatchArray>([["a", hold(m)]]);
            console.log(held.get("a")?.index, held.get("a")?.[0].length);
            for (const [, key, value] of "a=1;b=2".matchAll(/(\w)=(\w)/g)) console.log(key, value);
            function kind(v: RegExpMatchArray | string): string { return typeof v === "string" ? v : v[0]; }
            console.log(kind(m), kind("s"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2026-12 2026 12 2026|12 3 3\n2026-12\n2026\n12\n7,4,2 true 7 none\ntrue true 3\n" +
            "3 2026 on 2026-12! 2026 12 ?\n3 7\na 1\nb 2\n2026-12 s\n", run.StandardOutput);
    }

    [Fact]
    public async Task ARegExpIsWrittenAsItsLiteral()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const path = new RegExp("a/b", "ig");
            console.log(String(path), path.toString(), `${/x/.toString()}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("/a\\/b/gi /a\\/b/gi /x/\n", run.StandardOutput);
    }

    [Fact]
    public async Task ThePatternsOwnFlagsAndGroupsDecideTheResult()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const WORD = /[a-z]+/g;
            const FIRST = new RegExp("(a)(b)?");
            const words: string[] | null = "ab cd".match(WORD);
            const inline: string[] | null = "ab cd".match(new RegExp("[a-z]", "g"));
            const first: RegExpMatchArray | null = "xab".match(FIRST);
            const pieces: string[] = "a, b,c".split(/,\s*/);
            const limited: string[] = "a,b,c".split(/,/, 2);
            console.log(words?.length, inline?.length, first?.index, pieces.join("|"), limited.length);
            console.log("".split(/,/).length, "".split(/(?:)/).length, "a1b".split(/(\d)/).join("|"));
            console.log("fooBar".replace(WORD, w => `<${w}>`), "ab".replace(/(a)(b)?/, (_, a: string, b: string | undefined) => (b ?? "") + a));
            function read(pattern: RegExp): string {
                const found = "ab ab".match(pattern);
                return found ? found.length + found[0] + (found.at(2) ?? "-") : "none";
            }
            console.log(read(/(a)(c)?/), read(/a./g), read(/z/));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 4 1 a|b|c 2\n1 0 a|1|b\n<foo>B<ar> ba\n3a- 2ab- none\n", run.StandardOutput);
    }

    // Design I-9 and N4: a string[] has no place for a group that took no part.
    [Fact]
    public async Task AGroupThatTookNoPartIsReadWithAtOrADefault()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const m = "a".match(/(a)(b)?(c)?/)!;
            const [, first, second = "default"] = m;
            console.log(m.length, m.at(2) ?? "none", m.at(-3), first, second, m.slice(0, 2).join());
            console.log(m === m, Array.isArray(m), "a".match(/(?<x>b)?a/)!.groups?.x ?? "unnamed");
            m[2] = "B";
            m[3] = "C";
            m[3] += "!";
            const all: string[] = m;
            all.push("new");
            console.log(m.join(), m.length, all === m);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4 none a a default a,a\ntrue true unnamed\na,a,B,C!,new 5 true\n", run.StandardOutput);
    }

    // A read whose own expression tests for absence gives undefined for a group that took no part.
    [Fact]
    public async Task AReadThatTestsForAbsenceDoesNotTrap()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const m = "a".match(/(a)(b)?/)!;
            let i = 2;
            console.log(m[2] ?? "none", (m[i]) ?? "dynamic", m[1] ?? "no", m[2] ?? m[1] ?? "x", m[2] ?? null);
            console.log(m[2] === undefined, undefined !== m[2], m[1] === undefined, (m[2] ?? null) === null);
            console.log(m[2]?.length ?? -1, m[1]?.length ?? -1, m[2]?.length === 1, m[2]?.toUpperCase().length, `${m[1]?.length}`);
            const take = (text?: string | null, size?: number) => (text ?? "T") + (size ?? "S");
            console.log(take(m[2] ?? null, m[2]?.length), take(m[1] ?? null, m[1]?.length));
            const maybe = "a".match(/(a)(b)?/);
            console.log(maybe?.[2] ?? "chain", maybe?.[2]?.length ?? 0);
            if (maybe) console.log(maybe?.[2] ?? "present");
            for (const either of "ab".matchAll(/(a)|(b)/g)) console.log(either[1] ?? either[2], either[1] === undefined ? "B" : "A");
            m[2] ??= "set";
            m[1] ??= "kept";
            console.log(m.join());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("none dynamic a a null\ntrue false false true\n-1 1 false undefined 1\nTS a1\nchain 0\npresent\na A\nb B\na,a,set\n", run.StandardOutput);
    }

    [Fact]
    public async Task APatternOverAMatchOrAnArrayReadsOnlyTheGroupsItNames()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const [, a] = "a".match(/(a)(b)?/) ?? [];
            const [, b = "B", c = "C"] = "a".match(/(a)(b)?/) ?? [];
            const [d, e] = "x".match(/(a)/) ?? ["D", "E"];
            const [f = "F"] = "x".match(/(a)/) ?? [];
            const [g, ...rest] = "ab".match(/(a)(b)/) ?? [];
            let h = "";
            [, h] = "a".match(/(a)(b)?/) ?? [];
            console.log(a, b, c, d, e, f, g, rest.join("+"), h);
            const all = [, h] = "xy".match(/(x)(y)/) ?? [];
            const nothing = [, h = "H"] = "z".match(/(x)/) ?? [];
            console.log(all.join(), nothing.length, h);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("a a C D E F ab a+b a\nxy,x,y 0 H\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("""const m = "a".match(/(a)(b)?/)!; console.log(m[1], m[2]);""", "TypeMismatch: main.ts:1:52: LibraryHolds for string")]
    [InlineData("""const m = "a".match(/(a)|(b)/)!; let i = 2; try { console.log(m[i]); } catch { console.log("caught"); }""", "TypeMismatch: main.ts:1:63: LibraryHolds for string")]
    [InlineData("""const [, a, b] = /(a)(b)?/.exec("a")!; console.log(a, b);""", "TypeMismatch: main.ts:1:13: expected String")]
    [InlineData("""const m = "a".match(/(a)(b)?/)!; const all: string[] = m; console.log(all.length);""", "TypeMismatch: main.ts:1:56: LibraryHolds, a group of the pattern took no part")]
    [InlineData("""for (const m of "ab".matchAll(/(a)|b/g)) console.log(m.slice(1).length);""", "TypeMismatch: main.ts:1:54: LibraryHolds, a group of the pattern took no part")]
    [InlineData("""console.log("a,b;c".split(/(,)|(;)/).length);""", "TypeMismatch: main.ts:1:13: LibraryHolds, a group of the pattern took no part")]
    [InlineData("""const parts: (string | number)[] = "a,b".split(/(,)|(;)/); console.log(parts.length);""", "TypeMismatch: main.ts:1:36: LibraryHolds, a group of the pattern took no part")]
    [InlineData("""const parts: (string | null)[] = "a,b".split(/(,)|(;)/); console.log(parts.length);""", "TypeMismatch: main.ts:1:34: LibraryHolds, a group of the pattern took no part")]
    [InlineData("""console.log("a".replace(/(a)|(b)/, (m, a: string, b: string) => a + b));""", "TypeMismatch: main.ts:1:13: expected String")]
    [InlineData("""const m = "a".match(/(a)(b)?/)!; const size: number = m[2]?.length; console.log(size);""", "TypeMismatch: main.ts:1:55: LibraryHolds for string")]
    [InlineData("""const [, , c] = "a".match(/(a)(b)?/) ?? []; console.log(c);""", "TypeMismatch: main.ts:1:12: expected String")]
    [InlineData("""const m = "a".match(/a/)!; console.log(m[1]);""", "TypeMismatch: main.ts:1:40: LibraryHolds for string")]
    public async Task ReadingATextThatDoesNotExistTraps(string source, string message)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compilation.Succeeded, string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(ReadingATextThatDoesNotExistTraps), [], expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("trap " + message, run.StandardError.Split('\n')[0].TrimEnd());
        Assert.DoesNotContain("caught", run.StandardOutput, StringComparison.Ordinal);
    }

    // CMP-HIL-005(1,4). A consumer may handle a capture that did not participate.
    [Theory]
    [InlineData("""console.log("a".replace(/(a)|(b)/, (m, a: string, b: string | null) => a + (b ?? "")));""", "a")]
    [InlineData("""const m = "a".match(/(a)|(b)/)!; console.log(m[2] === "b");""", "false")]
    [InlineData("""const m = "a".match(/(a)(b)?/)!; const text = m[2] ?? null; console.log(text);""", "null")]
    [InlineData("""const m = "a".match(/(a)(b)?/)!; console.log(m[9] ?? "none");""", "none")]
    [InlineData("""let c = ""; const all = [, c] = "a".match(/(a)(b)?/) ?? []; console.log(all.length);""", "3")]
    [InlineData("""const m = "aa".match(/a/g)!; console.log(m.index);""", "undefined")]
    public async Task AConsumerCanHandleAMissingCapture(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AMatchIsAStringArrayWhereverOneIsExpected()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function words(text: string, pattern: RegExp): string[] { return text.match(pattern) ?? []; }
            console.log(words("ab cd", /\w+/g).join("|"), words("ab", /(a)(b)/).join("|"), words("ab", /z/g).length);
            console.log(("aXbX".match(/X/g) ?? []).length, ("ab cd".match(/\w+/g) ?? []).map(w => w.toUpperCase()).join());
            console.log(("x1".match(/\d/) ?? [""])[0], "abcdefg".match(/.{1,5}/g)?.join(" ") ?? "");
            const [, key, value] = "k=v".match(/(\w)=(\w)/) ?? [];
            console.log(key, value);
            let length = 0;
            for (const word of "a bb ccc".match(/\w+/g) ?? []) length += word.length;
            const chosen = length > 0 ? "q r".match(/\w/g) : [];
            console.log(length, chosen?.length ?? -1);
            const executed: RegExpExecArray | null = /b/.exec("ab");
            console.log(executed?.index ?? -1);
            console.log("a1b2".split(/(\d)/, 3).join("|"), "a,b".split(/(,)|(;)/, 2).join("|"));
            const parts: (string | undefined)[] = "a,b;c".split(/(,)|(;)/);
            console.log(parts.map(p => p ?? "-").join("|"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("ab|cd ab|a|b 0\n2 AB,CD\n1 abcde fg\nk v\n6 2\n1\na|1|b a|,\na|,|-|b|-|;|c\n", run.StandardOutput);
    }

    [Fact]
    public async Task GlobalOperationsAndSubstitution()
    {
        // CMP-HIL-005(1). Level 3 admits captures that may be absent.
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const all = "aba".matchAll(/(?<x>a)?b|a/g);
            for (const match of all) console.log(match[0], match.groups?.x ?? "-", match.index);
            for (const match of "😀".matchAll(/()/g)) console.log(match.index);
            const whole = "abba".match(/b/g);
            if (Array.isArray(whole)) console.log(whole.join(","));
            const split: (string | undefined)[] = "a,;b".split(/(,)|(;)/, 5);
            for (const part of split) console.log(part ?? "-");
            console.log("xabz".replace(/(?<first>a)(b)/, "$$:$&:$\x60:$':$2:$01:$<first>:$3"));
            console.log("aa".replaceAll(/a/g, match => match + "!"));
            try { "a".matchAll(/a/); } catch (error) { console.log(error instanceof TypeError); }
            try { "a".replaceAll(/a/, "b"); } catch (error) { console.log(error instanceof TypeError); }
            """);
        Assert.Equal("ab a 0\na - 2\n0\n1\n2\nb,b\na\n,\n-\n\n-\nx$:ab:x:z:b:a:a:$3z\na!a!\ntrue\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task ReplacersReceiveCapturesAndUtf16PositionsInOrder()
    {
        // CMP-HIL-005(1). Level 3 admits captures that may be absent.
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const result = "😀b ab".replace(/(?<α>a)?b/g, (match, capture: string | undefined, index: number, text: string, groups: { [name: string]: string | undefined }) => {
                console.log(match, capture ?? "-", index, text, groups.α ?? "-");
                return capture ?? "x";
            });
            console.log(result);
            const literal = "ab".match(/(a)b/);
            console.log(literal?.[1] ?? "-");
            const global = "ab".match(/./g);
            console.log(global?.join(",") ?? "-");
            const iterator = "abc".matchAll(/./g);
            for (const item of iterator) { console.log(item[0]); break; }
            console.log(iterator.next().value?.[0] ?? "-");
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("b - 2 😀b ab -\nab a 4 😀b ab a\n😀x a\na\na,b\na\nb\n", run.StandardOutput);
    }

    [Fact]
    public async Task AFunctionReplacerCanCollectItsTrailingArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const replace = (match: string, ...args: unknown[]): string => {
                const maybe = args[0];
                const at = args[1];
                return match + (typeof maybe === "string" ? maybe : "-") + (typeof at === "number" ? at : -1);
            };
            console.log("bab".replace(/(a)?b/g, replace));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("b-0aba1\n", run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-012(1)
    public async Task MatchingNeedsNoCapability()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, """
            if (!/a+/.test("baa") || "😀b".search(/b/) !== 2)
                throw new Error("failed regex assertions");
            """);
        Assert.True(compilation.Succeeded, string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(MatchingNeedsNoCapability), [], grantConsole: false);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ARegExpIsCopiedIntoAnotherIsolate()
    {
        // The child reaches the same linked RegExp constructor and pattern.
        var patterns = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Patterns", [], ("patterns.ts", """
            export class Holder { readonly pattern: RegExp; constructor(source: string) { this.pattern = new RegExp(source); } }
            export function make(): Holder { return new Holder("a"); }
            export function matches(holder: Holder): boolean { return holder.pattern.test("a"); }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [patterns.Module],
            ("app.ts", """
                import { make, matches } from "Patterns/patterns.ts";
                const holder = make();
                if (runIsolated(() => matches(holder) ? "yes" : "no") !== "yes") throw new Error("no match");
                """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(ARegExpIsCopiedIntoAnotherIsolate),
            [], grantSpawn: true, grantConsole: false);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task PatternsAndMatchesCrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Scan", [], ("scan.ts", """
            export const WORD = /([a-z])\w*/;
            export const rules: { name: string; pattern: RegExp }[] = [{ name: "digits", pattern: /\d+/ }];
            export const byName = new Map<string, RegExp>([["word", WORD]]);
            export function find(pattern: RegExp, text: string): RegExpMatchArray | null { return pattern.exec(text); }
            export class Scanner {
                readonly pattern: RegExp;
                last: RegExpMatchArray | null = null;
                constructor(pattern: RegExp) { this.pattern = pattern; }
                scan(text: string): boolean { this.last = this.pattern.exec(text); return this.last !== null; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { WORD, byName, find, rules, Scanner } from "Scan/scan.ts";
            const found = find(/(\d)(\d)/, "a42");
            if (found) { const [whole, , units] = found; console.log(whole, units, found.index); }
            const scanner = new Scanner(WORD);
            console.log(scanner.scan("- one"), scanner.last?.[1] ?? "-", scanner.pattern === WORD, "two".match(WORD)?.length ?? 0);
            console.log(rules[0].pattern.exec("a77")?.[0] ?? "-", byName.get("word") === WORD, byName.get("word")?.source ?? "-");
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("42 2 1\ntrue o true 2\n77 true ([a-z])\\w*\n", run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-012(4)
    public async Task GlobalReplacementWorkScalesWithInputAndOutput()
    {
        async Task<int> Work(int size)
        {
            var input = new string('a', size);
            var compilation = await Toolchain.CompileAsync($$"""
                const replaced = "{{input}}d".replace(/[ac]*b|a/g, "x");
                console.log(replaced.length);
                """);
            Assert.True(compilation.Succeeded, string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(d => d.Message)));
            var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(GlobalReplacementWorkScalesWithInputAndOutput), [],
                instructionLimit: ProgramCorpusTests.InstructionBudget);
            Assert.True(run.ExitCode == 0, run.StandardError);
            Assert.Equal($"{size + 1}\n", run.StandardOutput);
            return run.Instructions;
        }

        var small = await Work(4096);
        var large = await Work(8192);
        Assert.True(small > 4096 && large * 10L <= small * 22L, $"{small} units at n, {large} at 2n");
    }

    // spec: INTRINSIC-012(2)
    [Theory]
    [InlineData("const p = /(a)\\1/;", "This regular expression is not in Caldril at level 4. Compare the captures after the match instead of using a backreference.")]
    [InlineData("'a'.replace(/(a)/, (m: string, ...rest: string[]) => m + rest.length);", "Caldril cannot yet compile a replacement function with a narrower rest type.")]
    public async Task RefusalsNameTheConstruct(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.StartsWith(message, Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task TheIndicesFlagReportsWhereEachGroupMatched()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const p = /a(b)?/d;
            const m = p.exec("xab");
            console.log(p.hasIndices, p.flags, m?.indices?.[0]?.join(), m?.indices?.[1]?.join());
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true d 1,3 2,3\n", run.StandardOutput);
    }

    [Fact]
    public async Task TypeScriptChecksTheUnicodeProperty()
    {
        var result = await Toolchain.CompileAsync("const p = /\\p{Greek}/u;");
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(("TS1529", 14, 5), (error.ExternalCode, error.Span.Start, error.Span.Length));
        Assert.Null(result.Image);
    }

    [Theory]
    [InlineData("const p = /a/; console.log(p.lastIndex);", "0")]
    [InlineData("console.log(/a/y.exec('a')?.[0]);", "a")]
    [InlineData("const p = /a/g; console.log(p.test('a'), p.lastIndex);", "true 1")]
    [InlineData("const p = new RegExp('a', 'g'); console.log(p?.test('a'), p.lastIndex);", "true 1")]
    public async Task AStatefulPatternTracksItsPosition(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }
}
