using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-015. Level 3 exercises copies of properties outside the static view.
// Every operand below, in every position of a literal, at every place that declares its type. The programs come from the
// tables, and the test computes what each prints: a later member replaces an earlier one, also with undefined, and a missing
// one does not. A program is right or refused when it is compiled. It never prints another value and is never an internal error.
public class ObjectSpreadSweepTests
{
    // spec: CMP-HIL-005(3). The non-null assertion has its own check, before copying.
    [Fact]
    public async Task AnAssertedOperandIsCheckedBeforeTheCopy()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function copy(x: boolean) { return { b: 4, ...(x ? { a: 1 } : undefined)! }; }
            console.log(copy(true).a);
            console.log(copy(false).b);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal((1, "1\n"), (run.ExitCode, run.StandardOutput));
        Assert.Matches(@"^trap TypeMismatch: main\.ts:1:\d+: expected a value of type \{ a: number; \}", run.StandardError);
    }

    // A member's kind: its type and seven values. A to C are what an operand writes, P to S what the literal around it writes.
    private static readonly (string Type, string[] Values)[] Kinds =
    [
        ("number", ["1", "2", "3", "4", "5", "6", "7"]),
        ("string", ["\"p\"", "\"q\"", "\"r\"", "\"s\"", "\"t\"", "\"u\"", "\"v\""]),
        ("boolean", ["true", "false", "true", "true", "false", "false", "true"]),
        ("{ n: number }", ["{ n: 1 }", "{ n: 2 }", "{ n: 3 }", "{ n: 4 }", "{ n: 5 }", "{ n: 6 }", "{ n: 7 }"]),
    ];

    // An operand: its declarations, its expression, and the members it copies where the flag x is true and where it is false.
    // `a=A` writes A, `a=-` writes undefined, and a member not named is missing.
    private sealed record Operand(string Setup, string Text, string True, string? False = null)
    {
        public string Copies(bool flag) => flag ? True : False ?? True;
    }

    private static readonly Operand[] Operands =
    [
        new("const y: { a: K } = { a: A };", "y", "a=A"),
        new("const y: { a: K; b: K } = { a: A, b: B };", "y", "a=A b=B"),
        new("const y: { readonly b: K; z: number } = { b: B, z: 0 };", "y", "b=B"),
        new("", "{ c: C }", "c=C"),
        new("", "({ b: B } as const)", "b=B"),
        new("const y: { a: K } = { a: A };", "{ ...y }", "a=A"),
        new("const y: { b: K } = { b: B };", "{ ...{ ...y }, c: C }", "b=B c=C"),
        new("const y: { a: K } = { a: A };", "{ ...(x ? y : null) }", "a=A", ""),
        new("let n = 0;", "(n++, { a: A })", "a=A"),
        new("let n = 0;", "(n++, x ? { b: B } : null)", "b=B", ""),
        new("", "{ c: C }!", "c=C"),
        new("", "(x ? { a: A } : undefined)", "a=A", ""),
        new("", "(() => ({ a: A }))()", "a=A"),
        new("", "(function () { if (x) return { c: C }; return { c: B }; })()", "c=C", "c=B"),
        new("", "{ ...{ a: undefined } }", "a=-"),
        new("", "(x ? { b: B } : {})", "b=B", ""),
        new("", "(x ? {} : { a: A })", "", "a=A"),
        new("", "(x ? { a: A } : undefined)", "a=A", ""),
        new("", "(x ? null : { b: B })", "", "b=B"),
        new("", "(x ? { a: undefined } : {})", "a=-", ""),
        new("", "(x ? { a: A, c: B } : { c: C, a: B })", "a=A c=B", "a=B c=C"),
        new("", "(x ? { a: A } : { c: C })", "a=A", "c=C"),
        new("const y: { b: K } = { b: B };", "(x ? y : {})", "b=B", ""),
        new("const y: { a: K } = { a: A };", "(x ? {} : y)", "", "a=A"),
        new("const y: { a: K; b: K } | undefined = x ? { a: A, b: B } : undefined;", "(y ?? {})", "a=A b=B", ""),
        new("const y: { b: K } | null = x ? { b: B } : null;", "(y || {})", "b=B", ""),
        new("function made(f: boolean): { b: K } | undefined { return f ? { b: B } : undefined; }", "(made(x) ?? {})", "b=B", ""),
        new("const p: boolean = false; const q: boolean = true;", "(p ? { b: A } : x ? { a: A } : {})", "a=A", ""),
        new("const y: { c: K } = { c: C }; const q: boolean = true;", "(x ? {} : q ? y : { b: B })", "", "c=C"),
        new("const y: { a: K } = { a: A }; const z2: { a: K; b: K } = { a: C, b: B };", "(x ? y : z2)", "a=A", "a=C b=B"),
        new("const y: { a: K } | undefined = x ? { a: A } : undefined; const z2: { a: K; b: K } = { a: C, b: B };", "(y ?? z2)", "a=A", "a=C b=B"),
        new("const m = new M();", "(x ? m : {})", "a=A c=C", ""),
        new("const y: { a: K } = { a: A };", "(x ? { a: C } : y)", "a=C", "a=A"),
        new("const y: { b: K } = { b: B };", "(x && y)", "b=B", ""),
        new("const y = x ? { a: A } : undefined;", "(y ?? { a: C })", "a=A", "a=C"),
        new("const y: { b: K } | null = x ? { b: B } : null;", "(y ?? { b: C })", "b=B", "b=C"),
        new("const y: { b: K } | undefined = x ? { b: B } : undefined;", "y", "b=B", ""),
        new("function made(): { a: K } { return { a: A }; }", "made()", "a=A"),
        new("function made(f: boolean): { a?: K } { return f ? { a: A } : {}; }", "made(x)", "a=A", ""),
        new("", "new M()", "a=A c=C"),
        new("const y: { a?: K; b: K } = { b: B };", "y", "b=B"),
        new("const y: { a?: K } = x ? {} : { a: undefined };", "y", "", "a=-"),
        new("const y: Record<string, K> = { a: A };", "y", "a=A"),
    ];

    // The literal around the operand (O), as text and as the members it writes, in order.
    private static readonly (string Text, string Writes)[] Positions =
    [
        ("{ b: P, ...O }", "b=P O"),
        ("{ ...O, b: P }", "O b=P"),
        ("{ a: Q, b: P, c: R, ...O }", "a=Q b=P c=R O"),
        ("{ a: Q, ...O, b: P }", "a=Q O b=P"),
        ("{ b: P, ...O, c: R }", "b=P O c=R"),
        ("{ b: P, ...O, ...z }", "b=P O Z"),
        ("{ b: P, ...z, ...O }", "b=P Z O"),
        ("{ b: P, ...O, ...{ a: R } }", "b=P O a=R"),
    ];

    // The place that declares the literal's type. L is the literal, and r the object made.
    private static readonly string[] Places =
    [
        "const r: T = L;",
        "function f(t: T) { return t; } const r = f(L);",
        "function f(): T { return L; } const r = f();",
        "const h: { t: T } = { t: L }; const r = h.t;",
        "const h: T[] = [L]; const r = h[0];",
        "function f<U>(u: U): U { return u; } const r = f<T>(L);",
        "const h = new Map<string, T>(); h.set(\"k\", L); const r = h.get(\"k\")!;",
        "const r = new G<T>(L).t;",
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ASpreadGivesTheLanguagesValueOrIsRefused(int kind)
    {
        var problems = new ConcurrentBag<string>();
        var right = new ConcurrentBag<(string Name, string Text, string Expected)>();
        var cases = from operand in Enumerable.Range(0, Operands.Length)
                    from position in Enumerable.Range(0, Positions.Length)
                    from place in Enumerable.Range(0, Places.Length)
                    where (operand + position * 3 + place + kind) % 4 == 0   // the four kinds together take every combination
                    select (operand, position, place);
        await Parallel.ForEachAsync(cases, async (at, _) =>
        {
            var (operand, literal, place) = (Operands[at.operand], Positions[at.position], Places[at.place]);
            var body = Body(operand, literal.Text, place, kind);
            var name = $"{operand.Setup} {literal.Text.Replace("O", operand.Text, StringComparison.Ordinal)} in {place}";
            var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, Program([body], kind));
            if (compilation.Image is not null)
                right.Add((name, body, Expected(operand, literal.Writes, kind, true) + "\n" + Expected(operand, literal.Writes, kind, false)));
            else if (compilation.Diagnostics.Items.Any(static item => item.Message.Contains("Internal error", StringComparison.Ordinal)))
                problems.Add($"{name}: {compilation.Diagnostics.Items[0].Message}");
            else if (!compilation.Diagnostics.Items.Any(static item => IsExpectedRefusal(item.Message)))
                problems.Add($"{name}: {compilation.Diagnostics.Items[0].Message}");
        });

        // The accepted ones run as a few programs, each printing one line for each flag.
        await Parallel.ForEachAsync(right.OrderBy(static item => item.Name, StringComparer.Ordinal).Chunk(60), async (chunk, _) =>
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Program(chunk.Select(static item => item.Text), kind), $"{nameof(ASpreadGivesTheLanguagesValueOrIsRefused)}{kind}");
            var lines = run.StandardOutput.TrimEnd().ReplaceLineEndings("\n").Split('\n');
            if (run.StandardError != "" || lines.Length != chunk.Length * 2)
                problems.Add($"a program printed {lines.Length} of {chunk.Length * 2} lines: {run.StandardError}");
            else
                foreach (var (item, printed) in chunk.Zip(lines.Chunk(2)))
                    if (string.Join('\n', printed) != item.Expected)
                        problems.Add($"{item.Name}: printed {string.Join(" / ", printed)}, not {item.Expected.Replace("\n", " / ", StringComparison.Ordinal)}");
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems:\n{string.Join('\n', problems.Order(StringComparer.Ordinal).Take(20))}");
        Assert.True(right.Count > 150, $"only {right.Count} programs were accepted");
    }

    // TypeScript refuses a written member that a later operand always replaces. A union of objects returned by a function is
    // not yet spread.
    private static bool IsExpectedRefusal(string message) =>
        message.Contains("is specified more than once", StringComparison.Ordinal) || message.Contains("cannot yet spread a value of the union type", StringComparison.Ordinal);

    private static string Program(IEnumerable<string> bodies, int kind)
    {
        // The generated run functions share module-scope classes. The constructor
        // argument gives the literal its contextual type without a local class.
        var (type, values) = Kinds[kind];
        var text = new StringBuilder();
        text.AppendLine("class G<T> { constructor(readonly t: T) {} }");
        text.AppendLine(CultureInfo.InvariantCulture, $"class M {{ a: {type} = {values[0]}; c: {type} = {values[2]}; }}");
        foreach (var (body, index) in bodies.Select(static (body, index) => (body, index)))
            text.Append(CultureInfo.InvariantCulture, $"function run{index}(x: boolean) {{ {body} }}\nrun{index}(true);\nrun{index}(false);\n");
        return text.ToString();
    }

    private static string Body(Operand operand, string literal, string place, int kind)
    {
        var second = literal.Contains("...z", StringComparison.Ordinal) ? "const z: { a: K } = { a: S };" : "";
        var show = $"const show = (v: K | undefined) => v === undefined ? \"-\" : {(kind == 3 ? "v.n" : "v")} + \"\";";
        var written = place.Replace("L", literal.Replace("O", operand.Text, StringComparison.Ordinal), StringComparison.Ordinal);
        var text = $"interface T {{ a?: K; b: K; c?: K }} {operand.Setup} {second} {show} {written} console.log(show(r.a), show(r.b), show(r.c));";
        return string.Concat(text.Select((c, i) => char.IsAsciiLetterUpper(c) && !Letter(text, i - 1) && !Letter(text, i + 1) ? Named(c, kind) : c.ToString()));

        static bool Letter(string text, int at) => at >= 0 && at < text.Length && char.IsLetterOrDigit(text[at]);
    }

    private static string Named(char name, int kind) => name switch
    {
        'K' => Kinds[kind].Type,
        >= 'A' and <= 'C' => Kinds[kind].Values[name - 'A'],
        >= 'P' and <= 'S' => Kinds[kind].Values[name - 'P' + 3],
        _ => name.ToString(),
    };

    private static string Expected(Operand operand, string writes, int kind, bool flag)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var write in $" {writes} ".Replace(" O ", $" {operand.Copies(flag)} ", StringComparison.Ordinal).Replace(" Z ", " a=S ", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries))
            members[write[..1]] = write[2] == '-' ? "-" : Named(write[2], kind).Trim('"').Replace("{ n: ", "", StringComparison.Ordinal).Replace(" }", "", StringComparison.Ordinal);
        return string.Join(' ', "abc".Select(name => members.GetValueOrDefault(name.ToString(), "-")));
    }

    // Each operand is evaluated once and in order, and is read before a later one can change it.
    [Theory]
    [InlineData("""{ b: say("b", 1), ...(say("o", 1), { a: 2 }), ...{ ...made("p", 3), c: say("c", 4) } }""", "b,o,p,c 3 1 4")]
    [InlineData("""{ ...made("m", 3), a: say("a", 5), b: 1 }""", "m,a 5 1 -")]
    [InlineData("""{ b: 1, ...(say("t", 1) > 1 ? made("no", 9) : null), c: say("c", 2) }""", "t,c - 1 2")]
    [InlineData("""{ b: 1, ...(say("t", 2) > 1 ? { a: say("a", 9) } : null) }""", "t,a 9 1 -")]
    [InlineData("""{ b: 1, ...(maybe ?? made("no", 9)) }""", "- 6 1 -")]
    [InlineData("""{ b: 1, ...(say("t", 1) > 1 ? { b: say("no", 9) } : say("u", 2) > 1 ? made("a", 5) : {}), c: say("c", 2) }""", "t,u,a,c 5 1 2")]
    [InlineData("""{ b: 1, ...(say("t", 2) > 1 ? { c: say("x", 8) } : say("no", 2) > 1 ? made("no", 5) : {}) }""", "t,x - 1 8")]
    [InlineData("""{ b: 1, ...(found(6) ?? made("no", 9)) }""", "found 6 1 -")]
    [InlineData("""{ b: 1, ...(found(7) ?? made("m", 9)) }""", "found,m 9 1 -")]
    [InlineData("""{ b: 1, ...(found(7) ?? {}) }""", "found - 1 -")]
    [InlineData("""{ ...y, b: change() }""", "change 6 1 -")]
    [InlineData("""{ ...{ ...y }, b: change() }""", "change 6 1 -")]
    public async Task AnOperandIsEvaluatedOnceAndInOrder(string literal, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            const log: string[] = [];
            function say(name: string, value: number) { log.push(name); return value; }
            function made(name: string, a: number) { log.push(name); return { a }; }
            const y = { a: 6 };
            const maybe: { a: number } | undefined = log.length === 0 ? y : undefined;
            function found(a: number) { log.push("found"); return y.a === a ? y : undefined; }
            function change() { log.push("change"); y.a = 8; return 1; }
            const r: { a?: number; b: number; c?: number } = {{literal}};
            console.log(log.length === 0 ? "-" : log.join(), r.a ?? "-", r.b, r.c ?? "-");
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }

    // `y ?? z` has the type of y where z has y's fields and more. The object that spreads it has a declared type here.
    [Fact]
    public async Task AFieldThatOnlyOneAlternativeHasIsNotLost()
    {
        const string declarations = "interface T { a?: number; b: number; c?: number } const y: { a: number } | undefined = [1].length === 1 ? undefined : { a: 1 }; const z: { a: number; b: number } = { a: 5, b: 6 };\n";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, declarations + "const r: T = { b: 4, ...(y ?? z) }; console.log(r.a ?? 0, r.b);");
        Assert.Equal("5 6", run.StandardOutput.Trim());
        var inner = await Toolchain.CompileAsync(declarations + "const r: T = { b: 4, ...{ ...(y ?? z), c: 1 } };");
        Assert.Null(inner.Image);
        Assert.Equal([193, 204], inner.Diagnostics.Items.Select(d => d.Span.Start));
        Assert.All(inner.Diagnostics.Items, d => Assert.Equal(
            "Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.", d.Message));
    }

    // An operand that can be absent, by each way to get one, and a required member that holds null, undefined or a value.
    // The operand's absence decides whether the member is replaced, not what the member holds.
    [Theory]
    [InlineData("(yes ? held : undefined)", "(yes ? undefined : held)")]
    [InlineData("(yes ? held : null)", "(yes ? null : held)")]
    [InlineData("(yes ? held : {})", "(yes ? {} : held)")]
    [InlineData("map.get(\"k\")", "map.get(\"no\")")]
    [InlineData("holder.inner?.value", "empty.inner?.value")]
    [InlineData("list.at(0)", "list.at(5)")]
    [InlineData("list.find(each => each === held)", "list.find(each => each !== held)")]
    [InlineData("found(true)", "found(false)")]
    [InlineData("(found(!yes) ?? found(yes))", "(found(!yes) ?? found(false))")]
    [InlineData("known", "unknown")]
    public async Task AnAbsentOperandIsToldFromAMemberThatHoldsNothing(string there, string absent)
    {
        foreach (var (type, value, shown) in new[] { ("number | null", "null", "-"), ("string | undefined", "undefined", "-"), ("{ n: number } | null", "null", "-"), ("{ n: number } | null", "{ n: 4 }", "object"), ("boolean | null", "false", "false"), ("number", "7", "7") })
        {
            var first = type.Split(' ')[0] switch { "string" => "\"f\"", "boolean" => "true", "{" => "{ n: 1 }", _ => "1" };
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
                interface N { b: {{type}} }
                const yes: boolean = [1].length === 1;
                const held: N = { b: {{value}} }, first: {{type}} = {{first}};
                const map = new Map<string, N>([["k", held]]), list: N[] = [held];
                const holder: { inner?: { value: N } } = { inner: { value: held } }, empty: { inner?: { value: N } } = {};
                function found(is: boolean): N | undefined { return is ? held : undefined; }
                const known = found(yes), unknown = found(!yes);
                const o: N = { b: first, ...{{there}} }, p: N = { b: first, ...{{absent}} };
                console.log({{(type[0] == '{' ? "o.b === null ? \"-\" : \"object\"" : type == "number" ? "o.b" : "o.b ?? \"-\"")}}, p.b === first);
                """);
            Assert.Equal("", run.StandardError);
            Assert.Equal($"{shown} true", run.StandardOutput.Trim());
        }
    }

    // null, undefined and a member that is not there stay three things, through a declared, an absent and a widened operand.
    [Theory]
    [InlineData("null", "null,true")]
    [InlineData("undefined", "undefined,true")]
    [InlineData("7", "7,true")]
    [InlineData(null, "1,true")]
    public async Task NullUndefinedAndNoMemberStayApart(string? value, string expected)
    {
        var held = value is null ? "{ a: 2 }" : $"{{ a: 2, b: {value} }}";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface A { a?: number }
            interface T { a?: number; b?: number | null | undefined }
            const yes: boolean = [1].length === 1;
            const held: T = {{held}}, seen: A = held, map = new Map<string, T>([["k", held]]), wide = new Map<string, A>([["k", held]]);
            const show = (o: T) => `${o.b === null ? "null" : o.b === undefined ? "undefined" : o.b},${"b" in o}`;
            const all: T[] = [{ b: 1, ...held }, { b: 1, ...seen }, { b: 1, ...(yes ? held : undefined) }, { b: 1, ...(yes ? seen : null) }, { b: 1, ...map.get("k") }, { b: 1, ...wide.get("k") }];
            console.log(all.map(show).join(" "));
            const none: T[] = [{ ...map.get("no") }, { ...wide.get("no") }, { ...(yes ? {} : seen) }];
            console.log(none.map(show).join(" "));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal(string.Join(" ", Enumerable.Repeat(expected, 6)) + "\n" + string.Join(" ", Enumerable.Repeat("undefined,false", 3)), run.StandardOutput.Trim().ReplaceLineEndings("\n"));
    }

    // Nested conditionals that end in each empty arm.
    [Theory]
    [InlineData("{}")]
    [InlineData("undefined")]
    [InlineData("null")]
    public async Task ANestedConditionalEndsInEachEmptyArm(string empty)
    {
        foreach (var (second, expected) in new[] { ("{ a: 3 }", "2 1,3 1,- 1"), ("{ b: 3 }", "2 1,- 3,- 1"), ("{ a: 4, b: 5 }", "2 1,4 5,- 1"), ("{ a: undefined }", "2 1,- 1,- 1") })
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
                function f(x: boolean, y: boolean) { const o: { a?: number; b: number } = { b: 1, ...(x ? { a: 2 } : y ? {{second}} : {{empty}}) }; return `${o.a ?? "-"} ${o.b}`; }
                console.log([f(true, false), f(false, true), f(false, false)].join());
                """);
            Assert.Equal("", run.StandardError);
            Assert.Equal(expected, run.StandardOutput.Trim());
        }
    }

    // `satisfies` checks a literal and is that literal: it is made where the whole expression goes, or as its own type.
    [Theory]
    [InlineData("const o: T = { a: 2, b: 1 } satisfies T; console.log(o.a, o.b);", "2 1")]
    [InlineData("const o: T = ({ b: 1 }) satisfies T; console.log(o.a ?? \"-\", o.b);", "- 1")]
    [InlineData("const o: T = { a: undefined, b: 1 } satisfies T; console.log(\"a\" in o, o.b);", "true 1")]
    [InlineData("const o: N = { n: null } satisfies N, p: N = { n: 3 } satisfies N; console.log(o.n === null, p.n);", "true 3")]
    [InlineData("const y = { b: 1, a: 2 } satisfies T; const o: T = { ...y }; console.log(o.a, y.a + y.b);", "2 3")]
    [InlineData("const y: { a: number } = { a: 4 }; const o: T = { b: 1, ...y } satisfies T; console.log(o.a, o.b);", "4 1")]
    [InlineData("const o: T = { b: 1, ...(yes ? { a: 2 } satisfies { a?: number } : {}) } satisfies T; console.log(o.a, o.b);", "2 1")]
    [InlineData("const o: T = yes ? { a: 2, b: 1 } satisfies T : { b: 3 } satisfies T; console.log(o.a, o.b);", "2 1")]
    [InlineData("const o: T = (yes ? { a: 2, b: 1 } : { b: 3 }) satisfies T; console.log(o.a, o.b);", "2 1")]
    [InlineData("const m = new Map<string, T>(); const o: T = m.get(\"k\") ?? ({ a: 2, b: 1 } satisfies T); console.log(o.a, o.b);", "2 1")]
    [InlineData("const w: { t: T } = { t: { a: 1, b: 2 } } satisfies { t: T }; const y = { t: { a: 1, b: 2 } } satisfies { t: T }; console.log(w.t.a, y.t.a + y.t.b);", "1 3")]
    [InlineData("const l: T[] = [{ b: 1 }, { b: 2, a: 1 }] satisfies T[]; const y = [{ a: 1, b: 2 }, { b: 3 }] satisfies T[]; console.log(l[1].a, y[1].b);", "1 3")]
    [InlineData("function f(t: T): T { return { a: t.b, b: 1 } satisfies T; } console.log(f({ b: 5, a: 3 } satisfies T).a);", "5")]
    [InlineData("async function f(): Promise<T> { return { a: 1, b: 2 } satisfies T; } async function g(): Promise<T> { return { a: 3, b: 4 }; } void f().then(async o => { console.log(o.a, (await g()).a); });", "1 3")]
    [InlineData("const y = { p: 1, q: 2 } satisfies Record<string, number>; const d: Record<string, number> = { p: 1 } satisfies Record<string, number>; console.log(y.p + y.q, d[\"p\"]);", "3 1")]
    [InlineData("const y = { f: n => n + 1 } satisfies { f: (n: number) => number }; console.log(y.f(2));", "3")]
    [InlineData("const y = { k: \"a\", n: 1 } satisfies U; const z: U = { k: \"b\", s: \"q\" } satisfies U; console.log(y.n, z.k === \"b\" ? z.s : \"\");", "1 q")]
    public async Task ALiteralUnderSatisfiesIsMadeWhereItGoes(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface T { a?: number; b: number }
            interface N { n: number | null }
            type U = { k: "a"; n: number } | { k: "b"; s: string };
            const yes: boolean = [1].length === 1;

            """ + source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }

    // A satisfies expression checks the shape and retains the literal's own type.
    [Fact]
    public async Task SatisfiesDoesNotConstructAClass()
    {
        var run = await Toolchain.CompileAndRunAsync("class A { x = 1; } const o = { x: 1 } satisfies A; console.log(o.x, o instanceof A);");
        Assert.Equal((0, "1 false\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-006(1)
    [Theory]
    [InlineData("const o = { a: { x: 1 } } satisfies { a: A };")]
    [InlineData("const o: A = { x: 1 };")]
    public async Task ALiteralCannotSupplyAClassInstance(string source)
    {
        var compilation = await Toolchain.CompileAsync("class A { x = 1; } " + source);
        Assert.Null(compilation.Image);
        Assert.StartsWith("Using a plain object as a class instance is not in Caldril at level 4.", Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // A member of a union type in an alternative, where the place declares it and where it does not.
    [Theory]
    [InlineData("number | string", "yes ? 2 : \"s\"", "number")]
    [InlineData("\"p\" | \"q\"", "yes ? \"p\" : \"q\"", "string")]
    [InlineData("{ n: number } | { s: string }", "yes ? { n: 1 } : { s: \"x\" }", "object")]
    [InlineData("{ n: number } | string", "yes ? \"z\" : { n: 1 }", "string")]
    [InlineData("boolean | number", "yes ? true : 2", "boolean")]
    [InlineData("number[] | number", "yes ? [1, 2] : 3", "object")]
    public async Task AMemberOfAUnionTypeIsCopiedFromAnAlternative(string type, string value, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            const yes: boolean = [1].length === 1;
            const m: {{type}} = {{value}};
            const o: { m?: {{type}} } = { ...(yes ? { m } : {}) }, p: { m?: {{type}} } = { ...(yes ? {} : { m }) }, q = { ...(yes ? { m } : {}) };
            console.log(typeof o.m, typeof p.m, typeof q.m);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal($"{expected} undefined {expected}", run.StandardOutput.Trim());
    }

    // A refusal says what to write instead.
    [Theory]
    [InlineData("const d: Record<string, number> = { a: 1 }; const o: { a?: number; b: number } = { b: 1, ...d };")]
    [InlineData("class C { a = 1; m() { return 1; } } const c = new C(); const o: { a: number; b: number } = { b: 1, ...c };")]
    [InlineData("function f(c: object) { const o: { b: number } = { b: 1, ...c }; return o; }")]
    public async Task ARefusedSpreadNamesTheRewrite(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal("Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // The object can be of a class that adds a member, and its own project does not say what the member holds.
    [Fact]
    public async Task AnInstanceOfAnotherProjectsClassWithMoreThanItsTypeNamesTraps()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", "export class P { a = 1; } class Q extends P { b = 8; } export function wide(): P { return new Q(); }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { P, wide } from "Lib/lib.ts";
            function f(p: P): { a: number; b: number } { return { b: 1, ...p }; }
            console.log(f(new P()).b);
            f(wide());
            """)], expectedTrap: "TypeMismatch");
        Assert.Equal("1", run.StandardOutput.Trim());
        Assert.Contains("the spread object also has a 'b', which its type 'P' does not name", run.StandardError, StringComparison.Ordinal);
    }

    // The operand's object has more than its type says. The members that the built type names are copied from it.
    private const string Widened = """
        interface A { readonly a?: number }
        interface T { readonly a?: number; b: number }
        const yes: boolean = [1].length === 1;
        function f(w: A): T { return { b: 1, ...w }; }
        class P { a = 1; }
        class Q extends P { b = 8; }
        class G<X> { a = 1; constructor(public b: X) {} }
        class Getter { a = 1; get b() { return 9; } }
        class Method { a = 1; b() { return 9; } }

        """;

    [Theory]
    [InlineData("const y = { a: 2, b: 5 }; console.log(f(y).b, f({ a: 2 }).b, f({}).b);", "5 1 1")]
    [InlineData("const y: { a?: number; b: number } = { b: 5 }; const z: { a?: number } = y; const o: { a?: number; b: number } = { b: 1, ...z }; console.log(o.b, \"a\" in o);", "5 false")]
    [InlineData("const y: A | undefined = yes ? undefined : { a: 1 }; const z = { a: 3, b: 6 }; const o: T = { b: 1, ...(y ?? z) }; console.log(o.a, o.b);", "3 6")]
    [InlineData("const z = { a: 3, b: 6 }; const m = new Map<string, A>([[\"k\", z]]); const o: T = { b: 1, ...m.get(\"k\") }, p: T = { b: 1, ...m.get(\"no\") }; console.log(o.b, p.b);", "6 1")]
    [InlineData("const y = { a: 2, b: 5 }; const z: A = y; y.b = 9; const o: T = { b: 1, ...z }; y.b = 10; console.log(o.b);", "9")]
    [InlineData("console.log(f(new Q()).b, f(new P()).b, f(new G(7)).b);", "8 1 7")]
    [InlineData("function g(p: P): { a: number; b: number } { return { b: 1, ...p }; } console.log(g(new P()).b, g(new Q()).b);", "1 8")]
    [InlineData("console.log(f(new Getter()).b, f(new Method()).b);", "1 1")]
    [InlineData("function g(w: A): { readonly a?: number; b?: number } { return { b: 1, ...w }; } const y: { readonly a?: number; b?: number } = { b: undefined }; const z: { readonly a?: number; b?: number } = { a: 1 }; console.log(g(y).b ?? \"-\", g(z).b, \"b\" in g(y));", "- 1 true")]
    [InlineData("function g(w: A): { readonly a?: number; b: number | null } { return { b: 1, ...w }; } const y: { a: number; b: number | null } = { a: 1, b: null }; console.log(g(y).b ?? \"-\");", "-")]
    [InlineData("function g(w: A): { readonly a?: number; b: number | string } { return { b: 1, ...w }; } const y = { a: 1, b: \"s\" }; const z = { a: 1, b: 4 }; console.log(g(y).b, g(z).b);", "s 4")]
    [InlineData("function g(w: A): { readonly a?: number; b: { n: number } } { return { b: { n: 1 }, ...w }; } const y = { a: 1, b: { n: 4 } }; console.log(g(y).b === y.b, g({}).b.n);", "true 1")]
    [InlineData("function g(w: A, v: A): { readonly a?: number; b: number; c: string } { return { b: 1, c: \"c\", ...w, ...v }; } const y = { a: 1, b: 7 }, z = { a: 3, c: \"z\" }; const r = g(y, z), s = g(z, y); console.log(r.a, r.b, r.c, s.a, s.b, s.c);", "3 7 z 1 7 z")]
    [InlineData("const y = { a: 2, b: \"x\" }; const z: A = y; const o: T = { ...z, b: 3 }; console.log(o.b);", "3")]
    [InlineData("const y: { a: number; b: number | string } = { a: 2, b: 6 }; console.log(f(y).b);", "6")]
    [InlineData("function g(w: A): { readonly a?: number; b(): number } { return { b() { return 1; }, ...w }; } const y = { a: 2, b() { return 5; } }; console.log(g({ a: 1 }).b(), g(y).b());", "1 5")]
    public async Task AWidenedOperandCopiesWhatItsObjectHas(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Widened + source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }

    [Theory]
    [InlineData("const y = { a: 2, b: \"x\" }; f(y);")]
    [InlineData("f(new G(\"x\"));")]
    [InlineData("class S extends P { b = \"s\"; } function g(p: P): { a: number; b: number } { return { b: 1, ...p }; } g(new S());")]
    public async Task AWidenedOperandThatDoesNotFitTraps(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Widened + "console.log(f({}).b); " + source, expectedTrap: "TypeMismatch");
        Assert.Equal("1", run.StandardOutput.Trim());
        Assert.Matches(@"^trap TypeMismatch: main\.ts:\d+:\d+: expected Number\r?\n", run.StandardError);
    }

    [Theory]
    [InlineData("plain()", "2 1")]
    [InlineData("without()", "2 1")]
    [InlineData("literal()", "2 5")]
    [InlineData("optional()", "2 5")]
    [InlineData("instance()", "1 6")]
    public async Task AWidenedObjectOfAnotherProjectCopiesItsOwnFields(string operand, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
            export interface A { readonly a?: number }
            interface Full { readonly a?: number; readonly b?: number }
            class C { a = 1; b = 6; }
            export function plain(): A { return { a: 2 }; }
            export function without(): A { const y: Full = { a: 2 }; return y; }
            export function literal(): A { const y = { a: 2, b: 5 }; return y; }
            export function optional(): A { const y: Full = { a: 2, b: 5 }; return y; }
            export function instance(): A { return new C(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", $$"""
            import { plain, without, literal, optional, instance } from "Lib/lib.ts";
            const o: { readonly a?: number; readonly b: number } = { b: 1, ...{{operand}} };
            console.log(o.a, o.b);
            """)]);
        Assert.Equal((expected, ""), (run.StandardOutput.Trim(), run.StandardError));
    }

    [Fact]
    public async Task AGenericFallbackCopiesTheSuppliedFields()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function f<U extends { a: number }>(y: U | undefined) { return { b: 1, ...(y ?? { a: 3 }) }; }
            console.log(f({ a: 2, b: 5 }).b, f(undefined).b);
            """);
        Assert.Equal((0, "5 1\n"), (run.ExitCode, run.StandardOutput));
    }

    // The fields of these values are not known from their types.
    [Theory]
    [InlineData("function f<U extends { a: number }>(y: U) { const r: { a?: number; b: number } = { b: 1, ...y }; return r; }", "Copying properties missing from the declared type")]
    [InlineData("const y = () => 1; const r: { b: number } = { b: 1, ...y };", "Spreading a function into an object")]
    [InlineData("const y = () => 1, is: boolean = [1].length === 1; const r: { b: number } = { b: 1, ...(is ? y : {}) };", "Spreading a function into an object")]
    public async Task AValueOfUnknownFieldsIsNotSpread(string source, string form)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.StartsWith($"{form} is not in Caldril at level 4.", Assert.Single(compilation.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    // `!` after a literal says nothing: the literal is built for the place that the whole expression goes to.
    [Theory]
    [InlineData("const o: T = ({ b: 1 } satisfies T)!, p: T = ({ b: 1, a: 2 })! satisfies T; console.log(o.b, o.a, p.a);", "1 undefined 2")]
    [InlineData("const f = (t: T) => t.a ?? '-'; console.log(f({ b: 1 }!), f(({ b: 1, a: 4 } satisfies T)!));", "- 4")]
    [InlineData("const l: (number | string)[] = [1, 2 as number | string]!, ts: T[] = [{ b: 1 }!, ({ b: 2 } satisfies T)!]; l.push('x'); console.log(l.length, ts[1].b);", "3 2")]
    [InlineData("const o: T = l1 ? { b: 1 }! : ({ b: 2, a: 1 } satisfies T)!, t: [number, string?] = [1]!; console.log(o.b, t.length);", "1 1")]
    [InlineData("const d: Record<string, number> = { a: 1 }!, x: number | undefined = l1 ? 4 : undefined; console.log(d.a, x! + 1);", "1 5")]
    public async Task ALiteralBeforeAnExclamationMarkIsBuiltForItsPlace(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "interface T { a?: number; b: number }\nconst l1: boolean = [1].length === 1;\n" + source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }
}
