namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class InterfaceReadSlotRegressionTests
{
    [Fact]
    public async Task MixedReadonlyReadSlotsIncludeAnAbsentImplementation()
    {
        var result = await Toolchain.CompileAsync("""
            export interface Mixed { readonly value?: number; read(): number; }
            export class Present implements Mixed { readonly value: number = 3; read(): number { return this.value; } }
            export class Absent implements Mixed { read(): number { return 0; } }
            export function use(x: Mixed): number { return x.value ?? x.read(); }
            """);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
    }

    [Fact]
    public async Task GenericMixedReadSlotsAndAbsentReadsExecute()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Mixed<T> { readonly value: T; read(): number; }
            interface Optional { readonly value?: number; read(): number; }
            class Present implements Mixed<number> { readonly value: number = 3; read(): number { return this.value; } }
            class Absent implements Optional { declare readonly value?: number; read(): number { return 0; } }
            function use(x: Mixed<number>): number { return x.value; }
            function useAbsent(x: Optional): number { return x.value ?? x.read(); }
            console.log(use(new Present())); console.log(useAbsent(new Absent()));
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("3\n0", run.StandardOutput.Trim().Replace("\r", ""));
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task ReadonlyPropertyRetainsTheAliasSuppliedAtConstruction()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Cell { value = 1; }
            interface View { readonly cell: Cell; read(): number; }
            class Holder implements View {
                readonly cell: Cell;
                constructor(cell: Cell) { this.cell = cell; }
                read(): number { return this.cell.value; }
            }
            function update(view: View): void { view.cell.value = 7; }
            const cell = new Cell();
            update(new Holder(cell));
            console.log(cell.value);
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("7", run.StandardOutput.Trim());
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task InterfaceReadSlotCannotBeAssigned()
    {
        var result = await Toolchain.CompileAsync("""
            interface View { readonly value: number; read(): number; }
            export function overwrite(view: View): void { view.value = 8; }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, diagnostic =>
            diagnostic.Message.Contains("read-only", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("interface Mixed { readonly value: number; read(): number; } class Missing implements Mixed { read(): number { return 0; } }")]
    public async Task MixedReadSlotsRejectMissingRequiredProperties(string source)
    {
        var result = await Toolchain.CompileAsync( source);
        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Diagnostics.Items);
    }
}
