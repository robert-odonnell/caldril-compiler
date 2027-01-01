using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Run.Tests;

public sealed partial class Programs
{
    // The optional third column asks for a structural comparison, preserving
    // negative zero, undefined, nested values and the order of keys.
    private static readonly string[][] Rows = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Expressions.tsv"))
        .Where(line => !line.StartsWith('#')).Select(line => line.Split('\t')).ToArray();
    private static readonly Lazy<string[]> RunRows = new(Evaluate);
    public static TheoryData<int, string> Cases
    {
        get
        {
            TheoryData<int, string> data = [];
            foreach (var (i, row) in Rows.Index()) data.Add(i + 1, row[0]);
            return data;
        }
    }

    [Theory, MemberData(nameof(Cases))]
    public void Expression(int number, string expression)
    {
        Assert.Equal(expression, Rows[number - 1][0]);
        var output = RunRows.Value;
        Assert.Equal(number + " " + Rows[number - 1][1], output[number - 1]);
    }

    // spec: TS-LIBRARY-011(2)
    [Theory]
    [InlineData("en-US")]
    [InlineData("sv-SE")]
    public void CompareWithoutALocaleIgnoresTheHostCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var program = HilCompiler.Compile("order", [new("order.ts", """
                console.log("ä".localeCompare("z"), "a".localeCompare("A"), "e\u0301".localeCompare("é"));
                console.log("ä".localeCompare("z", "sv-SE"));
                """)], Library.Value);
            Assert.Empty(program.Refused);
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Null(Runner.Run(program, writer).Error);
            Assert.Equal("-1 -1 -1\n1\n", writer.ToString().ReplaceLineEndings("\n"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    private static string[] Evaluate()
    {
        var body = new StringBuilder("export {};\nasync function main(){\n");
        body.AppendLine("""
            function show(x: any): string {
                if (typeof x === "string") return JSON.stringify(x);
                if (typeof x === "bigint") return x + "n";
                if (Object.is(x, -0)) return "-0";
                if (x === null || typeof x !== "object") return String(x);
                if (Array.isArray(x)) return "[" + Array.from(x, show).join() + "]";
                return "{" + Object.keys(x).map(k => k + ":" + show(x[k])).join() + "}";
            }
            """);
        foreach (var (i, row) in Rows.Index())
        {
            int n = i + 1;
            var format = row.Length == 3 ? row[2] : "String";
            body.AppendLine(CultureInfo.InvariantCulture, $"try {{console.log({n}, {format}(await ({row[0]})))}} catch(e:any){{ console.log({n}, \"throws \"+e.name) }}");
        }
        body.AppendLine("}\nmain()");
        var program = HilCompiler.Compile("expressions", [new("expressions.ts", body.ToString())], Library.Value);
        Assert.Empty(program.Refused);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var result = Runner.Run(program, writer);
        Assert.Null(result.Error);
        var lines = writer.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        Assert.Equal(Rows.Length, lines.Length);
        return lines;
    }
}
