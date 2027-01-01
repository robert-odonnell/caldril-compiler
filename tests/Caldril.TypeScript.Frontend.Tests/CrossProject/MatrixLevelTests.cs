namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

public sealed class MatrixLevelTests
{
    // spec: CMP-HIL-006(3,4). The ordinary parse signature returns any.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ParsedDataNeedsCheckingBeforeCrossingAJsonValueBoundary(int level)
    {
        var library = await TypeScriptProjects.LibraryAsync((TestLevel)level, "Values", [],
            ("show.ts", "export function show(v: JsonValue): string { return JSON.stringify(v); }"));
        var result = await TypeScriptProjects.CompileAsync((TestLevel)level, "App", "app.ts", [library.Module],
            ("app.ts", """import { show } from "Values/show.ts"; console.log(show(JSON.parse('{"z":[1,null],"a":"t"}')));"""));
        Assert.False(result.Succeeded);
        var error = Assert.Single(result.Diagnostics.Items, d => d.IsError);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith($"Accessing an object through `any` or `unknown` is not in Caldril at level {level}.", error.Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-006(3,4). The checked samples in MatrixAxes run at
    // level 4. Preserve the refusal of each former unchecked sample on
    // both sides of the object-file boundary.
    [Theory]
    [InlineData("class-array", "fn-param", "An indexed read that assumes the position exists")]
    [InlineData("json-value", "fn-param", "Accessing an object through `any` or `unknown`")]
    [InlineData("regex-match", "fn-param", "The non-null assertion operator `!`")]
    [InlineData("const-regex", "binding", "The non-null assertion operator `!`")]
    public async Task UncheckedSamplesAreRefusedAtLevelFour(string name, string position, string reason)
    {
        var axis = MatrixAxes.Constructs.Single(item => item.Id == name);
        var old = name switch
        {
            "class-array" => axis with { Show = "\"dims \" + v.length + \" \" + v[1].mm" },
            "json-value" => axis with { Sample = "JSON.parse(\"{\\\"z\\\":[1,null],\\\"a\\\":\\\"t\\\"}\")" },
            "regex-match" => axis with
            {
                Sample = "/(\\w)(\\d)?/.exec(\"-a\")!",
                Show = "\"match \" + v[0] + v.index + (v.at(2) ?? \"none\") + (v.at(9) ?? \"past\")",
            },
            "const-regex" => axis with
            {
                Templates = new Dictionary<string, (string, string, string[])>
                {
                    ["binding"] = ("", "const {P}m = \"- one\".match(word)!;\nconsole.log({P}m.index);", []),
                },
            },
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        var use = MatrixAxes.Positions.Single(item => item.Id == position);
        var outcomes = await MatrixRunner.RunAsync([new(old, use, "B0"), new(old, use, "B2")]);
        Assert.Equal(2, outcomes.Count);
        Assert.All(outcomes.Values, outcome =>
        {
            Assert.Equal("REFUSED", outcome.Kind);
            Assert.Contains(reason + " is not in Caldril at level 4.", outcome.Detail, StringComparison.Ordinal);
        });
    }
}
