using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

[Trait("Area", "FrontendRecipes")]
public sealed class SymbolCompatibilityTests
{
    // Exercise new exclusion masks automatically. Only parameters share an
    // existing kind while requiring a different mask for that kind.
    private const string Suffix = "Excludes";

    public static TheoryData<string> Masks() =>
        [.. Enum.GetNames<SymbolFlags>().Where(static name =>
            name.EndsWith(Suffix, StringComparison.Ordinal) && name != nameof(SymbolFlags.ParameterExcludes))];

    [Theory, MemberData(nameof(Masks))]
    public void DeclarationKindsKeepTheirExclusionMask(string mask)
    {
        var flags = Enum.Parse<SymbolFlags>(mask[..^Suffix.Length]);
        var excludes = Enum.Parse<SymbolFlags>(mask);
        Assert.Equal(excludes, flags.Exclusions());
        Assert.Equal(excludes, (flags | SymbolFlags.Optional | SymbolFlags.Transient | SymbolFlags.Assignment).Exclusions());
    }

    [Fact]
    public void SignaturesConstructorsAndStarExportsDoNotExcludeDeclarations() =>
        Assert.Equal(SymbolFlags.None, (SymbolFlags.Constructor | SymbolFlags.Signature | SymbolFlags.ExportStar).Exclusions());

    [Fact]
    public void MergedSymbolsIncludeBothKindsBeforeAllowingReplacement()
    {
        const SymbolFlags flags = SymbolFlags.Property | SymbolFlags.Alias;
        const SymbolFlags exclusions = SymbolFlags.PropertyExcludes | SymbolFlags.AliasExcludes;
        Assert.Equal(exclusions, flags.Exclusions());
        Assert.Equal(exclusions & ~SymbolFlags.Method, (flags | SymbolFlags.ReplaceableByMethod).Exclusions());
    }

    [Fact]
    public void ParametersAndVariablesDifferOnRedeclaration()
    {
        Assert.Equal(SymbolFlags.None, SymbolFlags.FunctionScopedVariable.Exclusions() & SymbolFlags.FunctionScopedVariable);
        Assert.NotEqual(SymbolFlags.None, SymbolFlags.ParameterExcludes & SymbolFlags.FunctionScopedVariable);
    }
}
