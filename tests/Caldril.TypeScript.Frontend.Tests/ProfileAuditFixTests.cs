namespace Caldril.TypeScript.Frontend.Tests;

public class ProfileAuditFixTests
{
    // Each row declares the source value and the destination member type. The
    // successful ones are read or called through the member.
    private static readonly (string Form, string Setup, string Type, string Value, string? Rule, string Read, string Output)[] Forms =
    [
        ("wider parameter", "const f = (x: number | string): boolean => typeof x === 'number';", "(x: number) => boolean", "f", null, "o.p(1)", "true"),
        ("narrower result", "const f = (): number => 1;", "() => number | undefined", "f", null, "o.p()", "1"),
        ("bound method", "class C { f(x: number | string): boolean { return typeof x === 'number'; } }", "(x: number) => boolean", "new C().f", null, "o.p(1)", "true"),
        ("async result", "async function f(): Promise<number> { return 1; }", "() => Promise<number | undefined>", "f", null, "await o.p()", "1"),
        ("generic function", "function id<T>(x: T): T { return x; }", "(x: number) => number", "id", null, "o.p(1)", "1"),
        ("union tuple", "const pair: [number, number] = [2, 3];", "readonly [number, number | string]", "pair", null, "o.p[1]", "3"),
        ("nullable tuple", "const pair: [number, number] = [2, 3];", "readonly [number, number | undefined]", "pair", null, "o.p[1]", "3"),
        ("base tuple", "class A { x = 1; } class B extends A { y = 2; } const pair: [B, B] = [new B(), new B()];", "readonly [A, A]", "pair", null, "o.p[1].x", "1"),
        ("writable array", NamedArray, "Named[]", "ps", "Giving one object two incompatible writable types is not in Caldril at level 4.", "", ""),
        ("readonly array", NamedArray, "readonly Named[]", "ps", null, "o.p[0].name", "a"),
        ("generic instance", "interface Getter<T> { get(): T; } class Box<T> { value: T; constructor(v: T) { this.value = v; } get(): T { return this.value; } }",
            "Getter<number>", "new Box(5)", null, "o.p.get()", "5"),
    ];

    private const string NamedArray = "interface Named { name: string; } class P { name = 'a'; } const ps: P[] = [new P()];";

    // O is the context in which the literal must be constructed. Every
    // position yields the same 'o' for a successful row to exercise.
    private static readonly (string Position, string Body)[] Positions =
    [
        ("declaration", "const o: O = LITERAL;"),
        ("return", "function make(): O { return LITERAL; } const o = make();"),
        ("argument", "function use(v: O): O { return v; } const o = use(LITERAL);"),
        ("push", "const rows: O[] = []; rows.push(LITERAL); const o = rows[0];"),
        ("default parameter", "function use(v: O = LITERAL): O { return v; } const o = use();"),
        ("array literal", "const rows: O[] = [LITERAL]; const o = rows[0];"),
        ("union member", "function make(): O | number { return LITERAL; } const result = make(); if (typeof result === 'number') throw new Error('wrong arm'); const o = result;"),
        ("nested literal", "const outer: { inner: O } = { inner: LITERAL }; const o = outer.inner;"),
        ("class field", "class Ctx { field: O = LITERAL; } const o = new Ctx().field;"),
        ("generic interface", "interface Holder<T> { p: T; } const o: Holder<Member> = LITERAL;"),
    ];

    public static IEnumerable<object[]> LiteralCases() =>
        from form in Forms from position in Positions select new object[] { form.Form, position.Position };

    [Theory]
    [MemberData(nameof(LiteralCases))]
    public async Task LiteralMember(string formName, string positionName)
    {
        var form = Forms.Single(row => row.Form == formName);
        var position = Positions.Single(row => row.Position == positionName);
        var source = form.Setup + "\ntype Member = " + form.Type + "; type O = { p: Member };\n" +
            position.Body.Replace("LITERAL", "{ p: " + form.Value + " }", StringComparison.Ordinal);
        if (form.Rule is { } rule)
            await Refused(source, positionName == "push"
                ? "Writing or deleting a field through an incompatible type is not in Caldril at level 4."
                : rule);
        else
            await Prints(source + $"\nconsole.log({form.Read});", form.Output + "\n");
    }

    [Theory]
    [InlineData("{ p }")]
    [InlineData("{ ['p']: p }")]
    [InlineData("{ ...extra, p }")]
    public Task ShorthandAndComputedPropertiesShareTheFunctionRule(string literal) =>
        Prints("const p = (v: number | string): boolean => typeof v === 'number'; const extra = { n: 1 }; " +
            $"const o: {{ p: (v: number) => boolean; n?: number }} = {literal}; console.log(o.p(1), o.p === p);", "true true\n");

    [Theory]
    [InlineData("const [p = 1, q = 2] = [undefined as number | undefined, 5 as number | undefined]; console.log(p, q);", "1 5\n")]
    [InlineData("const [p = 'x'] = [undefined as string | undefined]; console.log(p);", "x\n")]
    [InlineData("const [p = { x: 9 }] = [undefined as { x: number } | undefined]; console.log(p.x);", "9\n")]
    [InlineData("const u = undefined as number | undefined; const [[a = 1, b = 2], c = 3] = [[u, 9], u]; console.log(a, b, c);", "1 9 3\n")]
    [InlineData("const [a = 1, ...rest] = [undefined as number | undefined, 3, 4]; console.log(a, rest.join(','));", "1 3,4\n")]
    [InlineData("let log = ''; function get(n: number): number | undefined { log += n; return n > 1 ? n : undefined; } const [a = get(3), b = get(4)] = [get(1), get(2)]; console.log(log); console.log(a, b);", "123\n3 2\n")]
    [InlineData("let a: number | undefined; [a = 7] = [undefined as number | undefined]; console.log(a);", "7\n")]
    public Task ArrayLiteralDefaults(string source, string expected) => Prints(source, expected);

    [Theory]
    [InlineData("const o: { a: number | undefined } = { a: undefined }; const { a = 7 } = o; console.log(a);", "7\n")]
    [InlineData("const o: { a?: number | undefined } = {}; const { a = 7 } = o; console.log(a);", "7\n")]
    [InlineData("const o: { a: number | undefined } = { a: undefined }; const { a: x = 7 } = o; console.log(x);", "7\n")]
    [InlineData("const rows: { a: number | undefined }[] = [{ a: undefined }, { a: 3 }]; for (const { a = 7 } of rows) console.log(a);", "7\n3\n")]
    public Task NullableObjectDefaults(string source, string expected) => Prints(source, expected);

    [Theory]
    [InlineData("number[]", "(number | undefined)[]")]
    [InlineData("number[]", "readonly (number | undefined)[]")]
    public Task FilterBuildsNarrowedArray(string result, string input) =>
        Prints($"const xs: {input} = [undefined, 3, 5]; const ys: {result} = xs.filter((x): x is number => x !== undefined); ys[0]++; console.log(ys.join(',')); console.log(xs[1]);", "4,5\n3\n");

    [Fact]
    public Task FilterPrimitiveUnion() =>
        Prints("const xs: (string | number)[] = [1, 'a', 3]; const ys = xs.filter((x, i): x is string => i > 0 && typeof x === 'string'); console.log(ys[0].length);", "1\n");

    [Fact]
    public Task FilterUsesCheckedClassAndRetainsIdentity() =>
        Prints("class A { a = 1; } class B extends A { b = 2; } const b = new B(); const xs: readonly A[] = [new A(), b]; " +
            "const bs = xs.filter((x): x is B => x instanceof B); console.log(bs[0].b, bs[0] === b);", "2 true\n");

    [Fact]
    public Task FilterInGenericFunction() =>
        Prints("function present<T>(xs: (T | undefined)[]): T[] { return xs.filter((x): x is T => x !== undefined); } " +
            "console.log(present<number>([undefined, 4])[0] + 1); console.log(present<string>(['abc'])[0].length);", "5\n3\n");

    [Fact]
    public Task FilterOnUnknownChecksItsPredicateTarget() =>
        Refused("const xs: unknown[] = [1, 2]; const ones = xs.filter((x): x is 1 => true);", "Narrowing filtered elements without testing them is not in Caldril at level 4.");

    [Fact]
    public Task TypeofObjectWhenOnlyUndefinedIsPossible() =>
        Prints("function f(x: { a: number } | undefined): boolean { return typeof x === 'object'; } console.log(f(undefined));", "false\n");

    [Theory]
    [InlineData("typeof x === 'object'", "true\nfalse\n")]
    [InlineData("'object' !== (typeof x)", "false\ntrue\n")]
    public Task NullableTypeofObject(string comparison, string expected) =>
        Prints($"function f(x: string | null): boolean {{ return {comparison}; }} console.log(f(null)); console.log(f('a'));", expected);

    [Theory]
    [InlineData("typeof x === 'object'", "true\nfalse\nfalse\n")]
    [InlineData("'object' !== (typeof x)", "false\ntrue\ntrue\n")]
    public Task TypeofObjectWhenEitherAbsentValueIsPossible(string comparison, string expected) =>
        Prints($"function f(x: string | null | undefined): boolean {{ return {comparison}; }} console.log(f(null)); console.log(f(undefined)); console.log(f('a'));", expected);

    [Fact]
    public Task NullableTypeofTakesTheAuditedBranch() =>
        Prints("function f(x: string | null): number { if (typeof x === 'object') return -1; return x.length; } console.log(f(null)); console.log(f('ab'));", "-1\n2\n");

    [Fact]
    public Task TypeofObjectAfterNullCheck() =>
        Prints("function f(x: { a: number } | null): boolean { return x !== null && typeof x === 'object'; } console.log(f(null)); console.log(f({ a: 1 }));", "false\ntrue\n");

    private static async Task Refused(string source, string rule)
    {
        var compilation = await Toolchain.CompileAsync(source);
        var diagnostics = string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message));
        Assert.False(compilation.Succeeded, source);
        Assert.Contains(rule, diagnostics, StringComparison.Ordinal);
    }

    private static async Task Prints(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
