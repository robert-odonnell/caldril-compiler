using System.Text.Json;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // Share the compiler's profile options and declaration file. Project only
    // TypeScript options here: Caldril's dictionary and assignability rules have
    // no equivalent switch, and the pin no longer supports disabling alwaysStrict.
    internal static object ReferenceSettings()
    {
        var profile = CompilerOptions.Profile;
        var file = ProfileLibrary.Instance.File;
        return new
        {
            options = new
            {
                profile.Module,
                profile.ModuleDetection,
                profile.Target,
                profile.UseDefineForClassFields,
                profile.Strict,
                strictNullChecks = profile.GetStrictOptionValue(profile.StrictNullChecks),
                strictFunctionTypes = profile.GetStrictOptionValue(profile.StrictFunctionTypes),
                strictBindCallApply = profile.GetStrictOptionValue(profile.StrictBindCallApply),
                strictPropertyInitialization = profile.GetStrictOptionValue(profile.StrictPropertyInitialization),
                strictBuiltinIteratorReturn = profile.GetStrictOptionValue(profile.StrictBuiltinIteratorReturn),
                noImplicitAny = profile.GetStrictOptionValue(profile.NoImplicitAny),
                noImplicitThis = profile.GetStrictOptionValue(profile.NoImplicitThis),
                useUnknownInCatchVariables = profile.GetStrictOptionValue(profile.UseUnknownInCatchVariables),
                profile.NoImplicitOverride,
                profile.NoImplicitReturns,
                profile.NoFallthroughCasesInSwitch,
                profile.AllowUnreachableCode,
                profile.AllowUnusedLabels,
                profile.ExactOptionalPropertyTypes,
                profile.NoUncheckedIndexedAccess,
                profile.NoPropertyAccessFromIndexSignature,
                // Projects/ModuleResolution.cs requires exact paths including .ts.
                // The native host checks only and supplies the bound library below.
                profile.AllowImportingTsExtensions,
                noEmit = true,
                noLib = true,
            },
            library = new { path = "/.lib/" + file.FileName, text = file.SourceText },
        };
    }

    [Fact]
    public void ReferenceUsesTheProjectCheckerSettingsAndLibrary()
    {
        var settings = JsonSerializer.SerializeToElement(ReferenceSettings(), JsonSerializerOptions.Web);
        var options = settings.GetProperty("options");
        Assert.Equal("ESNext", options.GetProperty("module").GetString());
        Assert.Equal("force", options.GetProperty("moduleDetection").GetString());
        var target = options.GetProperty("target").GetString();
        Assert.Equal("ES2026", target);
        Assert.Equal(CompilerOptions.Profile.GetEmitScriptTarget(), new CompilerOptions { Target = target }.GetEmitScriptTarget());
        foreach (var name in new[] { "strict", "strictNullChecks", "strictFunctionTypes", "strictBindCallApply",
            "strictPropertyInitialization", "strictBuiltinIteratorReturn", "noImplicitAny", "noImplicitThis",
            "useUnknownInCatchVariables", "noImplicitOverride", "noImplicitReturns", "noFallthroughCasesInSwitch", "useDefineForClassFields",
            "allowImportingTsExtensions", "noEmit", "noLib" })
            Assert.True(options.GetProperty(name).GetBoolean(), name);
        Assert.False(options.GetProperty("noUncheckedIndexedAccess").GetBoolean());
        Assert.False(options.TryGetProperty("checkDictionaryReads", out _));
        Assert.False(options.TryGetProperty("profileAssignability", out _));
        var library = settings.GetProperty("library");
        Assert.Equal("/.lib/" + ProfileLibrary.FileName, library.GetProperty("path").GetString());
        Assert.Equal(ProfileLibrary.Instance.File.SourceText, library.GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("const n: number = null;", "TS2322")]
    [InlineData("function f(x) { return x + 1; }", "TS7006")]
    [InlineData("function first(b: boolean) { if (b) return 1; }", "TS7030")]
    public async Task FixtureOptionsCannotRelaxProjectChecks(string text, string code)
    {
        var report = await CompileAsync(JsonSerializer.Serialize(new
        {
            files = new[] { new { path = "/main.ts", text } },
            options = new { strict = false, noImplicitReturns = false },
        }));
        Assert.False(report.EnteredLowering);
        Assert.Contains(report.Diagnostics, diagnostic => diagnostic.TsCode == code);
    }
}
