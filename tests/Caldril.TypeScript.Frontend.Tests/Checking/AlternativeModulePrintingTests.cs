namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class AlternativeModulePrintingTests
{
    // declarationEmitUsingAlternativeContainingModules{1,2}.ts. The local
    // declarations have no symbol parent. The exports select their public
    // names independently in the implementation file and package entry point.
    [Theory]
    [InlineData("Result", "get")]
    [InlineData("b", "f")]
    public void PrivateArgumentsExpandAndReturnTypesUseThePackageExport(string type, string value)
    {
        var implementation = $$"""
            type Config<T> = { value: T };
            type Result<T> = { data: T };
            declare function get<T>(options: Config<T>): Result<T>;
            export { type Result as {{type}}, get as {{value}} };
            """;
        var entry = $"export {{ {type} as Result, {value} as get }} from './internal/details';";
        const string source = "import { get } from 'api'; const item = get({ value: 1 });";
        var result = NativeProgramTests.Check(new { strict = true },
            ("/node_modules/api/internal/details.d.ts", implementation),
            ("/node_modules/api/index.d.ts", entry), ("/use.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var files = result.GetProperty("files");
        var types = files[2].GetProperty("facts").GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("import(\"api\").Result<number>", types);
        Assert.Contains("<T>(options: { value: T; }) => import(\"api\").Result<T>", types);
        var exports = files[1].GetProperty("facts").GetProperty("types").EnumerateArray();
        Assert.Contains(exports, row => row[3].GetString() == $"<T>(options: {{ value: T; }}) => import(\"./internal/details\").{type}<T>");
    }

    [Fact]
    public void AVisibleNamespaceUsesTheExportNameOfTheLocalAlias()
    {
        var result = NativeProgramTests.Check(new { strict = true },
            ("/detail.d.ts", "type Item = { id: number }; export { type Item as Entry }; export function get(): Item;"),
            ("/use.ts", "import * as Detail from './detail'; const item = Detail.get();"));
        var types = result.GetProperty("files")[1].GetProperty("facts").GetProperty("types");
        Assert.Contains(types.EnumerateArray(), row => row[3].GetString() == "Detail.Entry");
    }

    [Fact]
    public void AnotherModulesSameNamedExportCannotMakeAPrivateAliasVisible()
    {
        var result = NativeProgramTests.Check(new { strict = true },
            ("/detail.d.ts", "type Item = { id: number }; declare function get(): Item; export { get };"),
            ("/api.d.ts", "export { get } from './detail'; export type Item = { id: string };"),
            ("/use.ts", "import { get } from './api'; const item = get();"));
        var types = result.GetProperty("files")[2].GetProperty("facts").GetProperty("types");
        Assert.Contains(types.EnumerateArray(), row => row[3].GetString() == "{ id: number; }");
    }

    [Fact]
    public void PrivateMappedOptionsReuseOnlyUnchangedPropertyAnnotations()
    {
        const string implementation = """
            interface Options<T> { enabled?: boolean; refetch?: number; data?: T }
            type Config<T> = { [P in keyof Options<T>]: Options<T>[P] };
            declare function get(options: Config<string>): void;
            export { get };
            """;
        var result = NativeProgramTests.Check(new { strict = true },
            ("/api.d.ts", implementation), ("/use.ts", "import { get } from './api'; get({});"));
        var types = result.GetProperty("files")[1].GetProperty("facts").GetProperty("types");
        Assert.Contains(types.EnumerateArray(), row =>
            row[3].GetString() == "(options: { enabled?: boolean; refetch?: number; data?: string | undefined; }) => void");
    }

    [Fact]
    public void AConstTuplePropertyCanReuseLiteralSpellingButASpreadNeedsTheInferredType()
    {
        const string source = """
            interface Array<T> {}
            interface ReadonlyArray<T> {}
            const keys = { all: ['entries'] as const };
            const next = { list: [...keys.all, 'more'] as const };
            """;
        var result = NativeProgramTests.Check(new { strict = true }, ("/app.ts", source));
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("{ all: readonly ['entries']; }", types);
        // The original object expression still requires widening, so it
        // prints the inferred tuple rather than reusing the initializer.
        Assert.Contains("{ all: readonly [\"entries\"]; }", types);
        Assert.Contains("{ list: readonly [\"entries\", \"more\"]; }", types);
    }
}
