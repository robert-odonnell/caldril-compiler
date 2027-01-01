using UpgradeCheck;

namespace UpgradeCheck.Tests;

public class UpgradeCheckTests
{
    private static List<Finding> Find(params (string Path, string Text)[] files) => [.. new Findings(CheckedInputs.Of(files)).Collect()];

    private static IEnumerable<FindingKind> Kinds(string program) =>
        Find(("App/app.ts", program)).Where(static finding => finding.Reached).Select(static finding => finding.Kind);

    // answers.txt has programs with what they print on each side. Every one that prints something else on main is
    // reported. The same place can hold null in one program and undefined in another, so some that print the
    // same are reported too; those whose types rule it out are not.
    [Fact]
    public void Every_program_with_another_answer_is_reported()
    {
        List<string> missed = [], quiet = [], noisy = [];
        var programs = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "answers.txt")).Split("\n### ")[1..].Select(static entry =>
        {
            var parts = entry.TrimEnd().Split("\n=== ");
            var name = parts[0][..parts[0].IndexOf('\n')];
            return (Name: name, Text: parts[0][(name.Length + 1)..], Changed: parts[1] != parts[2]);
        }).ToList();
        Assert.True(programs.Count(static program => program.Changed) > 150);

        var findings = Find([.. programs.Select(static (program, index) => ($"P{index}/app.ts", program.Text))])
            .Where(static finding => finding.Reached).Select(static finding => finding.Path).ToHashSet();
        for (var i = 0; i < programs.Count; i++)
        {
            var reported = findings.Contains($"P{i}/app.ts");
            if (programs[i].Changed)
                (reported ? [] : missed).Add(programs[i].Name);
            else
                (reported ? noisy : quiet).Add(programs[i].Name);
        }
        Assert.Empty(missed);
        // Only null, only undefined or neither can be there.
        Assert.DoesNotContain(noisy, static name => name.EndsWith(".N", StringComparison.Ordinal) && !name.StartsWith("m.asunk", StringComparison.Ordinal));
        Assert.True(quiet.Count > 3 * noisy.Count, $"{noisy.Count} reported without a change, {quiet.Count} not: {string.Join(", ", noisy)}");
    }

    [Theory]
    [InlineData("function f<T>(v: T | undefined, d: T): T { return v === undefined ? d : v; }\nf<number | null>(null, 7);", FindingKind.Test)]
    [InlineData("function f<T>(v: T): string { switch (v) { case undefined: return 'u'; default: return 'd'; } }\nf<number | null>(null);", FindingKind.Test)]
    [InlineData("function f(a: unknown, b: unknown): boolean { return a === b; }\nf(1, 2);", FindingKind.Comparison)]
    [InlineData("function f<T>(value: T | undefined, d: T): T { const { v = d } = { v: value }; return v; }\nf<number | null>(null, 7);", FindingKind.Default)]
    [InlineData("function f(x: string | null | undefined): string { return `${x}`; }\nf(null);", FindingKind.Text)]
    [InlineData("function f(x: unknown): string { return typeof x; }\nf(null);", FindingKind.TypeOf)]
    [InlineData("function f<T>(xs: readonly T[]): number { return new Set(xs).size; }\nf<number | null | undefined>([null]);", FindingKind.Key)]
    [InlineData("console.log([...new Set([1, 2]).intersection(new Set([2]))].length);", FindingKind.SetOrder)]
    [InlineData("const d: Record<string, number> = { b: 1, '2': 3 };\nconsole.log(JSON.stringify(d));", FindingKind.JsonOrder)]
    [InlineData("console.log(JSON.stringify(JSON.parse('{}')));", FindingKind.JsonOrder)]
    [InlineData("const d: Record<string, number> = {};\nconsole.log(JSON.stringify({ rows: [{ d }] }));", FindingKind.JsonOrder)]
    [InlineData("console.log(JSON.stringify({ b: 1, '2': 3 }));", FindingKind.JsonOrder)]
    public void Each_kind_is_found(string program, object kind) => Assert.Equal([(FindingKind)kind], Kinds(program));

    [Theory]
    [InlineData("function f<T>(v: T | undefined, d: T): T { return v ?? d; }\nf<number | null>(null, 7);")]
    [InlineData("function f<T>(v: T): boolean { return v == null; }\nf<number | null>(null);")]
    [InlineData("function f<T>(v: T): boolean { return v === null || v === undefined; }\nf<number | null | undefined>(null);")]
    [InlineData("function f<T>(v: T): string { switch (v) { case null: case undefined: return 'a'; default: return 'd'; } }\nf<number | null>(null);")]
    [InlineData("function f(x: unknown): boolean { return typeof x === 'object' && x !== null; }\nf(null);")]
    [InlineData("function f(x: unknown): boolean { const kind = typeof x; return kind === 'string' || kind === 'number'; }\nf(null);")]
    [InlineData("function f(x: string | null): string { return `${x}`; }\nf(null);")]
    [InlineData("const m = new Map<string | null, number>(); m.set(null, 1); console.log(m.get(null) === undefined);")]
    [InlineData("function f<T>(a: T, b: T): boolean { return a === b; }\nf<number | null>(null, 1); f<number | undefined>(undefined, 1);")]
    [InlineData("const id = 1;\nconsole.log(JSON.stringify({ id, names: ['a'], at: { x: 1 } }), JSON.stringify([1, 2]));")]
    public void A_form_with_the_same_answer_is_not(string program) => Assert.Empty(Kinds(program));

    // A library's code is judged by the types that another project gives it, and the report names the place.
    [Fact]
    public void A_library_is_judged_by_the_projects_that_use_it()
    {
        const string library = "export function orElse<T>(v: T | undefined, d: T): T { return v === undefined ? d : v; }";
        var alone = Assert.Single(Find(("Lib/or.ts", library), ("App/app.ts", "import { orElse } from \"Lib/or.ts\";\nconsole.log(orElse<number>(undefined, 7));")),
            static finding => finding.Kind == FindingKind.Test);
        Assert.False(alone.Reached);
        var used = Assert.Single(Find(("Lib/or.ts", library), ("App/app.ts", "import { orElse } from \"Lib/or.ts\";\nconsole.log(orElse<number | null>(null, 7));")),
            static finding => finding.Kind == FindingKind.Test);
        Assert.True(used.Reached);
        Assert.EndsWith("'T' is 'number | null' at App/app.ts:2:13", used.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void The_install_lines_projects_can_be_read()
    {
        using var directory = new Temporary();
        directory.Write("lib/Lib.rproj", "module: Lib\nlanguage: typescript\nfiles:\n  src/or.ts\n");
        directory.Write("lib/src/or.ts", "export function isMissing<T>(v: T): boolean { return v === undefined; }\n");
        directory.Write("app/App.rproj", "module: App\nlanguage: typescript\nmain: app.ts\npackage-view: @x/lib=lib.view.json\nfiles:\n  app.ts\nreferences:\n  ../lib/Lib.rhil\n");
        directory.Write("app/app.ts", "import { isMissing } from \"Lib/src/or.ts\";\nimport { count } from \"Caldril.TypeScript.Runtime/args.ts\";\nconsole.log(isMissing<string | null>(null), count());\n");
        var (code, text) = Run([directory.At("app/App.rproj"), directory.At("lib/Lib.rproj")]);
        Assert.StartsWith("Lib/src/or.ts:1:", text, StringComparison.Ordinal);
        Assert.Equal(1, code);
    }

    [Fact]
    public void A_program_with_an_error_is_not_complete()
    {
        using var directory = new Temporary();
        directory.Write("app.ts", "import { x } from \"Std/Text\";\nconsole.log(x === undefined);\n");
        var (code, text) = Run([directory.At("app.ts")]);
        Assert.Equal(2, code);
        Assert.Contains("NOT COMPLETE", text, StringComparison.Ordinal);
        Assert.Contains("app/app.ts:1:19: TS2307", text, StringComparison.Ordinal);
    }

    private static (int Code, string Text) Run(string[] inputs)
    {
        var program = CheckedInputs.Read(inputs, []);
        var output = new StringWriter { NewLine = "\n" };
        return (Report.Write(program, new Findings(program).Collect(), all: false, zero: false, output), output.ToString());
    }

    private sealed class Temporary : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("upgrade-check").FullName;
        internal string At(string path) => Path.Combine(root, path);
        internal void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
            File.WriteAllText(At(path), text);
        }
        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
