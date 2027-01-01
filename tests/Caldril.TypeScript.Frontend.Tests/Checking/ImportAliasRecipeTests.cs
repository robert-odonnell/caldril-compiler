using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class ImportAliasRecipeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VisibleDirectAliasWinsRegardlessOfOrderAndShadowingRestoresTheQualifier(bool namespaceFirst)
    {
        const string direct = "import { Box as Local } from './api';";
        const string qualified = "import * as API from './api';";
        var imports = namespaceFirst ? qualified + direct : direct + qualified;
        var diagnostics = new DiagnosticBag();
        var options = new CompilerOptions { Strict = true };
        var sources = ParsedSources.Parse([
            new("api.ts", "export interface Box { value: number }"),
            new("use.ts", imports + "type Outer = number; type Inner<Local> = Local;"),
        ], diagnostics, options);
        Assert.False(diagnostics.HasErrors);
        sources.Bind();
        var checker = new Checker(sources.Files, options,
            moduleHost: new(specifier => specifier.Text == "./api" ? sources.Files[0] : null));
        var box = checker.GetDeclaredTypeOfSymbol(Assert.Single(sources.Files[0].Statements()).Symbol()!);
        var statements = sources.Files[1].Statements();
        Assert.Equal("Local", checker.TypeToString(box, statements[^2], TypeFormatFlags.NoTruncation));
        Assert.Equal("API.Box", checker.TypeToString(box, statements[^1], TypeFormatFlags.NoTruncation));
    }
}
