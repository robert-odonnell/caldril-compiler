namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReadonlyPayloadConversionTests
{
    [Fact]
    public async Task ReadonlyResultPayloadWidensThroughItsOwnUnionMember()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Result<T> = { readonly ok: true; readonly value: T } | { readonly ok: false };
            type Detail = { readonly kind: "range"; readonly limit: number } | { readonly kind: "missing" };
            type RangeDetail = { kind: "range"; limit: number };
            function widen(result: Result<RangeDetail>): Result<Detail> { return result; }
            function check(result: Result<RangeDetail>, item: RangeDetail): void {
              const view = widen(result);
              if (view.ok && view.value.kind === "range") {
                item.limit++;
                console.log(view.value.limit);
                console.log(view.value === item);
              } else {
                console.log("absent");
              }
            }
            const item: RangeDetail = { kind: "range", limit: 3 };
            check({ ok: true, value: item }, item);
            check({ ok: false }, item);
            """, nameof(ReadonlyResultPayloadWidensThroughItsOwnUnionMember));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4\ntrue\nabsent\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ReadonlyOuterFieldCannotGiveAWriteToAnInnerReadonlyField()
    {
        var compilation = await Toolchain.CompileAsync("""
            type Outer<T> = { readonly payload: T };
            type Source = { readonly kind: "a"; readonly value: string };
            type Target = { kind: "a"; value: string } | { kind: "b" };
            function expose(source: Outer<Source>): Outer<Target> { return source; }
            """);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message ==
            "Treating a readonly member as writable is not in Caldril at level 4. The source type is 'Outer<Source>' and the destination is 'Outer<Target>' at 'payload.kind'. Make a writable copy first.");
    }
}
