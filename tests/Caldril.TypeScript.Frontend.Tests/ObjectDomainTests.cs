namespace Caldril.TypeScript.Frontend.Tests;

// object excludes primitives, {} excludes only absence.
public sealed class ObjectDomainTests
{
    [Fact]
    public async Task ReferencesKeepIdentityAndPrimitivesKeepTheirValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Present = {};
            function keep(x: object): object { return x; }
            function present(x: Present): Present { return x; }
            function score(x: {}): number {
                if (typeof x === "number") return x + 1;
                if (typeof x === "string") return x.length;
                return 0;
            }
            const a = [1];
            const f = () => 42;
            const o = { x: 1 };
            console.log(keep(a) === a, keep(f) === f, keep(o) === o);
            console.log(typeof keep(f), present(false) === false, present("") === "", score(0), score("abc"));
            console.log(keep({}) === keep({}));
            class Box { constructor(public value: {}) {} }
            const b = new Box(0);
            const values: {}[] = [b.value, o, f];
            b.value = false;
            console.log(values[0] === 0, values[1] === o, values[2] === f, b.value === false);
            function same(x: object | null): boolean { return x !== null && x === o; }
            console.log(same(null), same(o));
            let inferred = {};
            inferred = 7;
            console.log(score(inferred));
            """, nameof(ReferencesKeepIdentityAndPrimitivesKeepTheirValues));
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true true true\nfunction true true 1 3\nfalse\ntrue true true true\nfalse true\n8\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ObjectAssertionChecksTheValueInTheSharedCarrier()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function checked(x: {}): object { return x as object; }
            const f = () => 42;
            console.log(checked(f) === f, typeof checked([2]));
            checked(0);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("true object\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Contains("TypeMismatch", run.StandardError);
    }

    [Theory]
    [InlineData("function read(x: {}): object { return x; }", "Asserting a narrower object type")]
    [InlineData("class Box<T> { constructor(public value:T) {} } function read(x: Box<{}>): Box<object> { return x as Box<object>; }", "Keeping a narrowed object type while another reference can change it")]
    [InlineData("function read(x: object): {n: number} { return x as {n: number}; }", "Asserting an object type without a distinguishing tag")]
    [InlineData("function read(x: object): {} { let r: {} = 0; ({...r} = x); return r; }", "Copying properties missing from the declared type")]
    [InlineData("function read(x: object): {} { const {...r} = x; return r; }", "Copying properties missing from the declared type")]
    [InlineData("function read(x: object): {} { return {...x}; }", "Copying properties missing from the declared type")]
    [InlineData("function two(x: unknown): x is 2 { return true; } function f(a: {}[]): number | undefined { return a.filter(two).at(0); }", "Narrowing filtered elements without testing them")]
    [InlineData("function two(x: {}): x is 2 { return true; } function read(x: {}): number { return two(x) ? x : 0; }", "Relying on a user-defined type predicate")]
    public async Task ErasureCannotProveMembersOrLiteralValues(string source, string operation)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile &&
            d.Message.StartsWith(operation + " is not in Caldril at level 4.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnObjectOrLiteralAssertionNeedsARuntimeTest()
    {
        var result = await Toolchain.CompileAsync(
            "function read(x: object | number): object | 1 { return x as object | 1; } console.log(read(2));");
        Assert.Null(result.Image);
        Assert.Contains("cannot yet compile checking all members of this object type at run time", Assert.Single(result.Diagnostics.Items).Message);
    }

    // spec: CMP-OWNERSHIP-002(3)
    [Theory]
    [InlineData("object", "[1]", "true")]
    [InlineData("{}", "2", "2")]
    public async Task AnObjectOfEitherDomainCrossesProjects(string type, string value, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Domains", [],
            ("lib.ts", $"export function keep(x: {type}): {type} {{ return x; }}"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts",
            $"import {{ keep }} from 'Domains/lib.ts'; const x = {value}; const y = keep(x); console.log({(type == "object" ? "y === x" : "typeof y === 'number' ? y : 0")});")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("object", "1")]
    [InlineData("object", "false")]
    [InlineData("object", "null")]
    [InlineData("{}", "undefined")]
    [InlineData("{}", "null")]
    public async Task RejectsValuesOutsideTheDomain(string type, string value)
    {
        var compilation = await Toolchain.CompileAsync($"function f(x: {type}): void {{ }} f({value});");
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message.Contains("assignable"));
    }
}
