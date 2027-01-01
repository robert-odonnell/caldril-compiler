namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class UnionRegressionTests
{
    [Fact]
    public async Task DiscriminatedLiteralSelectsItsUniqueCheckedRecordArm()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Sketch { type: 'sketch'; id: string; }
            interface Extrude { type: 'extrude'; id: string; distance: number; }
            function read(value: Sketch | Extrude): number {
              if ('distance' in value) return value.distance;
              else return value.id.length;
            }
            function main(): number { return (read({type:'sketch',id:'abc'}) + read({type:'extrude',id:'e',distance:4})) as number; }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task BranchGuardRetainsReferenceIdentityAndNarrowingStaysScoped()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Sketch { count: number = 1; }
            interface Outlined { readonly sketch: Sketch; readonly outline: string; }
            function take(drawn: Sketch | Outlined): Sketch {
                if ('outline' in drawn) { drawn.sketch.count = 9; return drawn.sketch; }
                else { return drawn; }
            }
            function main(): number {
                const sketch = new Sketch();
                const outlined: Outlined = {sketch, outline: 'profile'};
                const returned = take(outlined);
                if (returned === sketch && take(sketch) === sketch) return sketch.count as number;
                return 0;
            }
            const result = main();
            if (result !== 9) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task TypeOfUnionChecksConcreteBoxesAndNarrowsEachCategory()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Expr { readonly value: number; }
            function value(input: number | string | boolean | Expr): number {
                const numeric = typeof input === 'number';
                if (numeric) return input + 1;
                else if (typeof input === 'string') return input.length;
                else if ('boolean' === typeof input) return input ? 3 : 0;
                else return input.value;
            }
            function main(): number {
                const expression: Expr = {value: 9};
                return (value(4) + value('abcd') + value(true) + value(expression)) as number;
            }
            const result = main();
            if (result !== 21) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task DiscriminatedLiteralRejectsMissingUnknownAndWrongVariantFields()
    {
        var result = await Toolchain.CompileAsync("""
            type Choice = { kind: "p"; x: number } | { kind: "q"; y: string }; const value: Choice = { kind: "p", y: "bad" };
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains('y', StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task InvalidAndUnnarrowedUnionUsesAreRejected()
    {
        var result = await Toolchain.CompileAsync("""
            type Both = string | { x: number }; function wrong(b: Both): number { return b.x; }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains('x', StringComparison.OrdinalIgnoreCase));
    }

    // The old test used i64, which is a bigint in TypeScript.
    [Fact]
    public async Task TypeOfNegationPreservesWideIdsAndNullUsesObjectCategory()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Box { readonly value: bigint; }
            function id(input: bigint | Box): bigint {
                const boxed = typeof input !== "bigint";
                return boxed ? input.value : input;
            }
            function category(input: number | Box | null): string { return typeof input; }
            const large = 9007199254740993n;
            const box: Box = { value: large };
            console.log(id(large) === large, id(box) === large, category(null), category(3), category(box));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true object number object\n", run.StandardOutput);
    }
}
