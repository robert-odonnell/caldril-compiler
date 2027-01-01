namespace Caldril.TypeScript.Frontend.Tests;

public sealed class UtcDateTests
{
    [Fact]
    public async Task InstantsUseUtcAndRetainReferenceIdentity()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function next(d: Readonly<Date>): Date { return new Date(d.getTime() + 1); }
            const a = new Date("2000-02-29T23:15:16.127-02:00");
            const b = new Date(Date.UTC(2000, 2, 1, 1, 15, 16, 128));
            console.log(a.toISOString(), a.getTime(), a.valueOf());
            console.log(a.getUTCFullYear(), a.getUTCMonth(), a.getUTCDate(), a.getUTCDay());
            console.log(a.getUTCHours(), a.getUTCMinutes(), a.getUTCSeconds(), a.getUTCMilliseconds());
            console.log(b.valueOf() - a.getTime(), a.getTime() < b.getTime(), a.getTime() <= b.getTime(), b.getTime() > a.getTime(), b.getTime() >= a.getTime(), next(a).getTime() === b.getTime(), a === a, a !== new Date(a.getTime()));
            """);
        Assert.Equal("2000-03-01T01:15:16.127Z 951873316127 951873316127\n2000 2 1 3\n1 15 16 127\n1 true true true true true true true\n", run.StandardOutput);
    }

    private const string ImplicitConversion =
        "Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.";

    [Theory]
    [InlineData("d + 1")]
    [InlineData("1 + d")]
    [InlineData("d - d")]
    [InlineData("1 * d")]
    [InlineData("d / 1")]
    [InlineData("d % 2")]
    [InlineData("d ** 2")]
    [InlineData("d += 1")]
    [InlineData("d -= 1")]
    [InlineData("d *= 1")]
    [InlineData("d /= 1")]
    [InlineData("d %= 2")]
    [InlineData("d **= 2")]
    [InlineData("+d")]
    [InlineData("-d")]
    public async Task DateArithmeticNeedsExplicitMilliseconds(string expression)
    {
        var result = await Toolchain.CompileAsync($"let d: Readonly<Date> = new Date(0); {expression};");
        Assert.False(result.Succeeded);
        var codes = expression switch
        {
            "+d" or "-d" => Array.Empty<string>(),
            "d + 1" or "1 + d" or "d += 1" => ["TS2365"],
            "d - d" => ["TS2362", "TS2363"],
            "1 * d" => ["TS2363"],
            _ => ["TS2362"],
        };
        if (codes.Length == 0)
            Assert.Equal(ImplicitConversion, Assert.Single(result.Diagnostics.Items).Message);
        else
            Assert.Equal(codes, result.Diagnostics.Items.Select(d => d.ExternalCode));
    }

    // A sum with a string asks for the date's text.
    [Fact]
    public async Task ADateJoinedToAStringNeedsItsText()
    {
        var result = await Toolchain.CompileAsync("let d: Readonly<Date> = new Date(0); console.log(d + 'x');");
        Assert.False(result.Succeeded);
        Assert.Equal(ImplicitConversion, Assert.Single(result.Diagnostics.Items).Message);
    }

    // No clock or local offset.
    [Fact]
    public async Task CivilCalendarRoundTripsNegativeAndExtendedYears()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function roundtrip(ms: number): void {
              const iso = new Date(ms).toISOString();
              console.log(iso, Date.parse(iso) === ms);
            }
            roundtrip(-8640000000000000);
            roundtrip(-1);
            roundtrip(8640000000000000);
            console.log(new Date("0000-02-29").toISOString(), new Date("-000001-01-01").toISOString());
            console.log(Date.parse("1970"), Date.parse("1970-01"), Date.parse("1969-12-31T24:00Z"));
            console.log(new Date(Date.UTC(1999)).toISOString(), Date.parse("1970-01-01T05:30+05:30"));
            """);
        Assert.Equal("-271821-04-20T00:00:00.000Z true\n1969-12-31T23:59:59.999Z true\n+275760-09-13T00:00:00.000Z true\n" +
            "0000-02-29T00:00:00.000Z -000001-01-01T00:00:00.000Z\n0 0 0\n1999-01-01T00:00:00.000Z 0\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("new Date().getTime()")]
    [InlineData("Date.now()")]
    public async Task TheGrantedClockSuppliesWallTime(string expression)
    {
        var compilation = await Toolchain.CompileAsync($"console.log(Number.isSafeInteger({expression}));");
        Assert.Empty(compilation.Diagnostics.Items);
        Assert.NotNull(compilation.Image);
        var run = await Toolchain.RunImageAsync(compilation.Image, nameof(TheGrantedClockSuppliesWallTime), [], grantClock: true);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("new Date(0).getHours()", "0")]
    [InlineData("new Date(0).getTimezoneOffset()", "0")]
    [InlineData("new Date(0).setUTCDate(2)", "86400000")]
    [InlineData("new Date(0).toString()", "Thu Jan 01 1970 00:00:00 GMT+0000 (Coordinated Universal Time)")]
    public async Task CalendarOperationsUseUtc(string expression, string expected)
    {
        var run = await Toolchain.RunLevel4Async($"console.log({expression});");
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("new Date(0).toLocaleString()", "Use toISOString() for UTC text")]
    [InlineData("Intl.DateTimeFormat()", "use a declared formatting service")]
    public async Task LocaleFormattingHasGuidance(string expression, string advice)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(expression + ";");
        var refusal = Assert.Single(diagnostics.Items, static d => d.IsError);
        Assert.Contains(advice, refusal.Message, StringComparison.Ordinal);
    }

    // spec: CMP-OWNERSHIP-001(4), CMP-OWNERSHIP-002(3). A linked Date
    // argument and result have the same pinned Caldril.TypeScript.Runtime owner.
    [Fact]
    public async Task DatePassesThroughALinkedLibrary()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Calendar", [], ("dates.ts", """
            export function next(value: Date): Date { return new Date(value.getTime() + 1); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { next } from "Calendar/dates.ts";
            console.log(next(new Date(-1)).toISOString());
            """)]);
        Assert.Equal("1970-01-01T00:00:00.000Z\n", run.StandardOutput);
    }

    // UTC results for inputs near calendar boundaries. Parse and construction can
    // produce an invalid instant. Formatting it as ISO text throws.
    public static TheoryData<string, string, string?> CalendarInputs() => new()
    {
        { "function read(x: string) { return new Date(x); } const ms = read('2024-01-01T00:00').getTime();", "1704067200000", "2024-01-01T00:00:00.000Z" },
        { "function read(x: string) { return Date.parse(x); } const ms = read('1900-02-29');", "-2203891200000", "1900-03-01T00:00:00.000Z" },
        { "function read(x: string) { return Date.parse(x); } const ms = read('bad');", "NaN", null },
        { "function read(x: string) { return Date.parse(x); } const ms = read('2024-05-06T07:08:09.1Z');", "1714979289100", "2024-05-06T07:08:09.100Z" },
        { "function read(x: number) { return Date.UTC(x, 1, 29); } const ms = read(2021);", "1614556800000", "2021-03-01T00:00:00.000Z" },
        { "function read(x: number) { return new Date(x); } const ms = read(8640000000000001).getTime();", "NaN", null },
        { "function read(x: number) { return new Date(x); } const ms = read(NaN).getTime();", "NaN", null },
        { "function read(x: number) { return new Date(x); } const ms = read(0.5).getTime();", "0", "1970-01-01T00:00:00.000Z" },
        { "const ms = new Date('2026-02-30').getTime();", "1772409600000", "2026-03-02T00:00:00.000Z" },
        { "const ms = Date.parse('2024-01-01T00:00');", "1704067200000", "2024-01-01T00:00:00.000Z" },
        { "const ms = Date.UTC(2026, 13, 1);", "1801440000000", "2027-02-01T00:00:00.000Z" },
        { "const ms = Date.UTC(2026, 1, 30);", "1772409600000", "2026-03-02T00:00:00.000Z" },
        { "const ms = new Date(0.5).getTime();", "0", "1970-01-01T00:00:00.000Z" },
        { "const ms = new Date(8640000000000001).getTime();", "NaN", null },
        { "const ms = new Date('1900-02-29').getTime();", "-2203891200000", "1900-03-01T00:00:00.000Z" },
        { "const ms = Date.parse('-000000');", "NaN", null },
        { "const ms = Date.parse('2001-01-01T24:01Z');", "NaN", null },
        { "const ms = Date.parse('2001-01-01T00:00+24:00');", "NaN", null },
        { "const ms = Date.parse('+275760-09-13T00:00:00.001Z');", "NaN", null },
        { "const ms = Date.UTC(2100, 1, 29);", "4107542400000", "2100-03-01T00:00:00.000Z" },
        { "const ms = Date.UTC(2020, 12);", "1609459200000", "2021-01-01T00:00:00.000Z" },
    };

    [Theory]
    [MemberData(nameof(CalendarInputs))]
    public async Task CalendarNormalizesOrReturnsNaN(string source, string milliseconds, string? iso)
    {
        var run = await Toolchain.CompileAndRunAsync($$"""
            {{source}}
            console.log(ms);
            try { console.log(new Date(ms).toISOString()); }
            catch (e) {
                if (e instanceof RangeError) console.log(e.name, e.message);
            }
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal($"{milliseconds}\n{iso ?? "RangeError Invalid time value"}\n", run.StandardOutput);
    }

    [Theory]
    [MemberData(nameof(CalendarInputs))]
    public async Task UncaughtIsoConversionReportsInvalidTime(string source, string milliseconds, string? iso)
    {
        var run = await Toolchain.CompileAndRunAsync(source + " console.log(ms); console.log(new Date(ms).toISOString());",
            expectedTrap: iso is null ? "Caldril.TypeScript.Runtime.Error" : null);
        if (iso is null)
        {
            Assert.Equal(1, run.ExitCode);
            Assert.Equal(milliseconds + "\n", run.StandardOutput);
            Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Invalid time value\n", run.StandardError, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(0, run.ExitCode);
            Assert.Empty(run.StandardError);
            Assert.Equal($"{milliseconds}\n{iso}\n", run.StandardOutput);
        }
    }
}
