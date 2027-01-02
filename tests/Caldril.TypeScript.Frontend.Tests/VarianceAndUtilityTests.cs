namespace Caldril.TypeScript.Frontend.Tests;

public sealed class VarianceAndUtilityTests
{
    private static async Task Check(string valid, string expected, string invalid, string? diagnostic)
    {
        var run = await Toolchain.CompileAndRunAsync(valid);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
        if (diagnostic is null)
        {
            var layout = await CompileDiagnostics.CheckAsync(invalid);
            Assert.True(layout.HasErrors);
            Assert.Contains(layout.Items, d => d.IsError && d.ExternalCode is null);
            return;
        }
        var refused = await Toolchain.CompileAsync(invalid);
        Assert.False(refused.Succeeded);
        Assert.Contains(refused.Diagnostics.Items, d => d.ExternalCode == diagnostic);
    }

    // Profile §3: in reverses the marker comparison, out preserves it, and in out permits both uses.
    [Fact]
    public Task AnnotationsCheckTheDeclaredDirection() => Check("""
        interface Box<in out T> { value: T }
        type Transform<in T, out U> = (input: T) => U;
        const box: Box<number> = {value: 3};
        const twice: Transform<number, number> = n => n * 2;
        console.log(twice(box.value));
        """, "6", "type Transform<out T> = (input: T) => number;", "TS2636");

    // Profile §3: readonly permits a read view, while writing a nested field needs the reverse comparison too.
    [Fact]
    public Task AnnotationProofChecksWritableFields() => Check("""
        interface Field<T> { readonly value: T }
        interface View<out T> { readonly field: Field<T> }
        const x: View<number> = {field: {value: 4}};
        console.log(x.field.value);
        """, "4", """
        interface Field<T> { value: T }
        interface View<out T> { readonly field: Field<T> }
        const n: View<number> = { field: { value: 1 } };
        const w: View<number | string> = n;
        w.field.value = "s";
        """, null);

    // Profile §6 and P-9: Unicode default case conversion, where TypeScript's own agrees (ProfileRewriteTests). Capitalize and Uncapitalize touch the initial letter only.
    [Fact]
    public Task StringMappingUsesPinnedCasing() => Check("""
        type Label<S extends string> = Capitalize<Lowercase<S>> | Uncapitalize<Uppercase<S>>;
        const a: Label<"mÉnu"> = "Ménu";
        const b: Label<"mÉnu"> = "mÉNU";
        const c: Capitalize<"ßé"> = "SSé";
        const d: Uncapitalize<"𐐀A"> = "𐐨A";
        const e: Lowercase<"AΣ ΑΣΒ İ"> = "aς ασβ i̇";
        const f: Uppercase<"ŉﬀ"> = "ʼNFF";
        console.log(a, b, c, d, e, f);
        """, "Ménu mÉNU SSé 𐐨A aς ασβ i̇ ʼNFF", """const wrong: Lowercase<"mÉnu"> = "mÉnu";""", "TS2322");

    // Profile §6: Awaited distributes over unions and recursively unwraps the branded Promise.
    [Fact]
    public Task AwaitedExtractsTheKnownTaskResult() => Check("""
        type Result = Awaited<Promise<Promise<number>> | string>;
        const n: Result = 8;
        console.log(n);
        """, "8", """const n: Awaited<Promise<number>> = "eight";""", "TS2322");

    // Profile §6: the closed construct signature supplies its parameter tuple and instance type.
    [Fact]
    public Task ConstructorUtilitiesInferTheClosedSignature() => Check("""
        class Item { n: number; constructor(n: number) { this.n = n; } }
        type Factory = new (n: number) => Item;
        const args: ConstructorParameters<Factory> = [7];
        const item: InstanceType<Factory> = new Item(args[0]);
        console.log(item.n);
        """, "7", "type Params = ConstructorParameters<(n: number) => number>;", "TS2344");
}
