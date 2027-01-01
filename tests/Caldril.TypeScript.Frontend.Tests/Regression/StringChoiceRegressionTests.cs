namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class StringChoiceRegressionTests
{
    [Fact]
    public async Task ChoicesUseStringRuntimeAndCheckedSubsetAssignments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Unit = 'mm' | 'deg' | 'none';
            function label(unit: Unit = 'mm'): string { return unit; }
            function main(): number {
                const inferred = 'mm';
                const fromInferred: Unit = inferred;
                const narrow: 'mm' = 'mm';
                const unit: Unit = narrow;
                if (fromInferred.length === 2 && unit === 'mm' && label() === label(narrow)) return 7;
                return 2;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task NullableChoiceFieldsAndGenericArraysPreserveTheirValues()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Unit = 'mm' | 'deg';
            interface Setting { readonly unit: Unit | null; }
            function identity<T>(value: T): T { return value; }
            function main(): number {
                const absent: Setting = {unit: null};
                const present: Setting = {unit: 'deg'};
                const values: Unit[] = ['mm', identity<Unit>('deg')];
                if (absent.unit === null && present.unit! === values[1]) return present.unit!.length;
                return 0;
            }
            const result = main();
            if (result !== 3) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task InvalidChoiceValuesAreRejected()
    {
        var result = await Toolchain.CompileAsync("""
            type Choice = "a" | "b"; function take(c: Choice): string { return c; } console.log(take("other"));
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Choice", StringComparison.OrdinalIgnoreCase));
    }
}
