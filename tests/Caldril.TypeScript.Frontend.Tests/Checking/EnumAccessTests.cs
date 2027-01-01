namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class EnumAccessTests
{
    [Theory]
    [InlineData("const e = E;", "TS2475", "E")]
    [InlineData("const e = (E).A;", "TS2475", "E")]
    [InlineData("const e = E[E.A];", "TS2476", "E.A")]
    [InlineData("const k = 'A'; const e = E[k];", "TS2476", "k")]
    public void ConstEnumObjectAndDynamicKeysAreRejectedAtTheUse(string expression, string code, string expected)
    {
        var text = "const enum E { A } " + expression;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items, item => item.ExternalCode == code);
        Assert.Equal(text.LastIndexOf(expected, StringComparison.Ordinal), error.Span.Start);
        Assert.Equal(expected.Length, error.Span.Length);
    }

    [Fact]
    public void LiteralMemberReadsTypeQueriesAndReexportsRemainValid()
    {
        const string text = """
            const enum E { A = 1 }
            const a = E.A, b = E['A'], c = E[`A`];
            type K = keyof typeof E;
            export { E };
            """;
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ScriptEnumsNeedQualifiedCrossFileReferencesUnderIsolation(bool isolatedModules, bool verbatimModuleSyntax)
    {
        const string text = "enum E { B = A, C = E.A, D = C }";
        var result = NativeProgramTests.Check(new { noLib = true, isolatedModules, verbatimModuleSyntax },
            ("/a.ts", "enum E { A = 1 }"), ("/b.ts", text));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 1281);
        if (isolatedModules || verbatimModuleSyntax)
        {
            var error = Assert.Single(errors);
            Assert.Equal("/b.ts", error[0].GetString());
            Assert.Equal(text.IndexOf('A'), error[2].GetInt32());
            Assert.Equal("A", text[error[2].GetInt32()..error[3].GetInt32()]);
        }
        else
            Assert.Empty(errors);
    }

    [Fact]
    public void IsolationOnlyRejectsInstantiatedGlobalNamespaces()
    {
        const string text = """
            namespace Values { export const x = 1; }
            namespace Types { export type T = number; }
            declare namespace Ambient { const y: number; }
            """;
        var result = NativeProgramTests.Check(new { noLib = true, isolatedModules = true },
            ("/script.ts", text), ("/module.ts", "export namespace M { export const x = 1; }"));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 1280);
        Assert.Equal("/script.ts", error[0].GetString());
        Assert.Equal("Values", text[error[2].GetInt32()..error[3].GetInt32()]);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AmbientConstEnumCheckDistinguishesTheImportAndItsUse(bool isolatedModules, bool verbatimModuleSyntax)
    {
        const string text = """
            import { E } from './lib';
            import type { E as Alias } from './lib';
            type T = typeof Alias;
            const n = E.A;
            """;
        var result = NativeProgramTests.Check(new { noLib = true, isolatedModules, verbatimModuleSyntax },
            ("/lib.d.ts", "export declare const enum E { A }"), ("/main.ts", text),
            ("/exports.ts", "export { E } from './lib'; export type { E as Alias } from './lib';"));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 2748).ToArray();
        Assert.Equal(verbatimModuleSyntax ? 2 : 1, errors.Length);
        var error = Assert.Single(errors, row => row[0].GetString() == "/main.ts");
        Assert.Equal(verbatimModuleSyntax ? text.IndexOf('E') : text.LastIndexOf('E'), error[2].GetInt32());
        Assert.Equal("E", text[error[2].GetInt32()..error[3].GetInt32()]);
        if (verbatimModuleSyntax)
            Assert.Contains(errors, row => row[0].GetString() == "/exports.ts" && row[2].GetInt32() == 9);
    }
}
