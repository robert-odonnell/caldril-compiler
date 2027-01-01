using Caldril.Backend.Debug;
using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The names a module compiled for a debugger gives its variables, and where in the source each one
// holds a value.
public sealed class VariableNameTests
{
    // spec: CMP-DRIVER-005(6), CMP-IR-015(3)
    [Fact]
    public async Task ParametersAndLocalsAreNamedFromTheirFirstValueOn()
    {
        var names = await NamesOf("""
            function sum(values: number[], from = 0): number {
                let total = 0;
                for (let i = from; i < values.length; i++) {
                    const value = values[i]!;
                    total += value;
                }
                let late: number;
                if (total > 1) late = 1;
                else late = 2;
                return total + late;
            }
            console.log(sum([1, 2]));
            """);
        // The argument becomes available once its default has been selected.
        // The declaration on line 7 reserves a slot but supplies no value.
        Assert.Equal(["arg from 2,3,4,5,7,8,9,10", "arg values 1,2,3,4,5,7,8,9,10", "let value 5", "mut i 4,5", "mut late 10", "mut total 3,4,5,7,8,9,10"],
            names.In("sum"));
    }

    // spec: CMP-DRIVER-005(6)
    [Fact]
    public async Task AnInnerNameHidesTheOuterOneThroughoutItsBlock()
    {
        var names = await NamesOf("""
            function shadow(x: number): number {
                let total = x;
                {
                    total++;
                    const x = "inner";
                    total += x.length;
                }
                return total + x;
            }
            console.log(shadow(1));
            """);
        Assert.Equal(["arg x 2,8", "let x 6", "mut total 4,5,6,8"], names.In("shadow"));
    }

    // spec: CMP-DRIVER-005(6)
    [Fact]
    public async Task ACapturedVariableIsNamedInTheClosureAndWhereItIsDeclared()
    {
        var names = await NamesOf("""
            class Lamp {
                level = 1;
                brighter(by: number): () => number {
                    let used = 0;
                    const step = by * 2;
                    return () => {
                        used++;
                        this.level += step;
                        return used;
                    };
                }
            }
            console.log(new Lamp().brighter(1)());
            """);
        Assert.Equal(["arg this", "let step", "mut used"], names.Held("(anonymous)", 7));
        Assert.Equal(["arg by", "arg this", "mut used"], names.Held("brighter", 5));
        Assert.Contains("let step", names.Held("brighter", 6));
        // `used` changes in the closure, so both read it where they share it.
        Assert.All(names.Variables.Where(static variable => variable.Local.Name == "used"), static variable => Assert.NotEmpty(variable.Local.Fields));
    }

    // spec: CMP-DRIVER-005(6)
    [Fact]
    public async Task GeneratorsAsyncFunctionsAndPatternsNameTheirVariables()
    {
        var names = await NamesOf("""
            function* count(limit: number): Generator<number> {
                let at = 0;
                while (at < limit) {
                    yield at;
                    const next = at + 1;
                    at = next;
                }
            }
            async function later(q: number): Promise<number> {
                const w = await Promise.resolve(q);
                return w + 1;
            }
            function parts({ x, y: [z] }: { x: number; y: number[] }): number {
                try {
                    throw new Error("bad");
                } catch (problem) {
                    return x + z!;
                }
            }
            for (const g of count(2)) console.log(g);
            void later(1).then(v => console.log(v));
            console.log(parts({ x: 1, y: [2] }));
            """);
        Assert.Equal(["arg limit", "mut at"], names.Held("count", 4));
        Assert.Equal(["arg limit", "let next", "mut at"], names.Held("count", 6));
        Assert.Equal(["arg q", "let w"], names.Held("later", 11));
        Assert.Equal(["arg x", "arg z", "mut problem"], names.Held("parts", 17));
        Assert.DoesNotContain("mut problem", names.Held("parts", 15));
    }

    // spec: CMP-DRIVER-005(7)
    [Fact]
    public async Task AGenericBodyIsNamedByItsNameAndSource()
    {
        const string source = """
            class Box<T> {
                constructor(public value: T) {}
                get(extra: number): T {
                    const held = this.value;
                    return held;
                }
            }
            function get<T>(items: T[], at: number): T {
                return items[at]!;
            }
            console.log(new Box("s").get(1), get([1, 2], 1));
            """;
        var compilation = await CompileAsync(source, debug: true);
        var generics = compilation.DebugNames!.Functions.Where(static fn => fn.Source.Name == "get").ToArray();
        Assert.Equal(2, generics.Length);
        Assert.Equal(2, generics.Select(static fn => fn.Source.Span!.Value.Start).Distinct().Count());
        Assert.Contains(generics, static generic => generic.Locals.Select(static local => local.Name).SequenceEqual(["this", "extra", "held"]));
        Assert.Contains(generics, static generic => generic.Locals.Select(static local => local.Name).SequenceEqual(["items", "at"]));
    }

    // spec: CMP-DRIVER-005(11)
    [Fact]
    public async Task AFilesTopLevelVariablesAreNamedInItsModuleObject()
    {
        const string source = """
            let count = 0;
            const { first, rest: [second] } = { first: 1, rest: [2] };
            let late!: string;
            const mine = 3;
            namespace Inner { export let hidden = 1; }
            class Counter { static total = 1; static readonly made = new Date(0); }
            function bump(): number {
                count += first + second! + Inner.hidden;
                late = "set";
                Counter.total++;
                return Counter.made.getTime() + late.length;
            }
            console.log(bump(), mine);
            """;
        var names = (await CompileAsync(source, debug: true)).DebugNames!;
        var file = Assert.Single(names.Files, static entry => entry.Path == "names.ts").Variables;
        // `mine` is a local of the top-level code, which alone uses it.
        Assert.Equal(["mut count", "let first", "let second", "mut Counter.total", "let Counter.made", "mut late"],
            file.Variables.Select(static variable => $"{(variable.Kind == IrLocalKind.Let ? "let" : "mut")} {variable.Name}"));
        var fields = names.Types.Single(static type => type.DisplayName.EndsWith(".<>state", StringComparison.Ordinal)).Fields;
        Assert.Equal("<>stage", fields[file.Stage].Name);
        Assert.All(file.Variables, variable =>
        {
            Assert.NotNull(variable.Assigned);
            Assert.Equal("names.ts" + (variable.Name.Contains('.') ? "/" : ".") + variable.Name, fields[variable.Field].Name);
        });
        var render = names.Render([]);
        var late = file.Variables.Single(static variable => variable.Name == "late");
        var count = file.Variables[0];
        Assert.Contains($"\nfile {file.Field} {file.Stage} names.ts\n  mut {count.Field} {count.Ordinal}.{count.Assigned} count\n", render, StringComparison.Ordinal);
        Assert.Contains($"\n  mut {late.Field} {late.Ordinal}.{late.Assigned} late\n", render, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-005(2), CMP-DRIVER-005(3), CMP-DRIVER-005(4), CMP-DRIVER-005(5)
    [Fact]
    public async Task ATypeIsNamedOnceAsTheLoaderNamesItWithItsFieldsInLayoutOrder()
    {
        var compilation = await CompileAsync("""
            class Person { constructor(public name: string, public age: number) {} }
            class Box<T> { constructor(public value: T) {} }
            console.log(new Person("ada", 36).name, new Box(1).value, new Box("s").value);
            """, debug: true);
        var bytes = ModuleContentDigest.Serialize(compilation.Image!);
        var text = compilation.DebugNames!.Render(bytes);
        Assert.StartsWith($"rdbg 3\nmodule names\nbytes {Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))}\ntype ", text, StringComparison.Ordinal);
        Assert.Contains("type names.names.ts.Person\n  field 0 name\n    type string\n  field 1 age\n    type number\n", text, StringComparison.Ordinal);
        Assert.Contains("type names.names.ts.Box\n  field 0 value\n", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split("type names.names.ts.Box").Length);
        Assert.True(text.LastIndexOf("\ntype ", StringComparison.Ordinal) < text.IndexOf("\nfn ", StringComparison.Ordinal));
    }

    // spec: CMP-DRIVER-005(12)
    [Fact]
    public async Task VariablesMembersAndFunctionsAreWrittenAsTheSourceHasThem()
    {
        var text = (await CompileAsync("""
            interface Shape { kind: "circle" | "square"; size?: number }
            enum Color { Red, Green }
            const shapes = new Map<string, Shape>();
            class Box<T> {
                constructor(public value: T, private label = "b") {}
                get twice(): T[] { const both = [this.value, this.value]; return both; }
                static of(count: number): Box<number> { return new Box(count); }
            }
            const pick = <T>(first: T): T => first;
            async function load(id: string | number): Promise<number> {
                const n = 5;
                const paint = Color.Green;
                const shape: Shape = { kind: "circle" };
                shapes.set("a", shape);
                [1].forEach(each => { console.log(each, shapes.size, shape.kind); });
                return await Promise.resolve(n + paint);
            }
            await load(1);
            console.log(new Box("a").twice.length, Box.of(1).value, pick(2));
            """, debug: true)).DebugNames!.Render([]);
        void Has(string pattern) => Assert.Matches(new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.Multiline), text);
        Has("^  let \\d+ \\d+\\.\\d+ shapes\n    type Map<string, Shape>$");
        Has("^  arg 0 id .*\n    type string \\| number$");
        Has("^  let \\S+ n .*\n    type number$");               // not `5`, which its value says
        Has("^  let \\S+ paint .*\n    type Color(\\.Green)?$");
        Has("^  field \\d+ size\n    present \\d+ 1\n    type number( \\| undefined)?$");
        // A type parameter says less than the value: such a type is left out.
        Has("^type names\\.names\\.ts\\.Box\n  field 0 value\n  field 1 <>set1\n  field 2 label\n    type string$");
        Has("^  let \\S+ both .*\n(?!    type)");
        // What a call stack shows: the source's names, and not the functions that run an async one.
        Has("^fn \\d+ .*Box\\.of\n  name of$");
        Has("^  name get Box\\.twice$");
        Has("^  name pick$");
        Has("^fn \\d+ [^\\n]+\n  name \\(anonymous\\)$");
        Has("^fn \\d+ names\\.ts\\.load\n  name load\n  span \\d+-\\d+\n  adapter$");
        Has("^fn \\d+ names\\.ts\\.load<>body\\d+\n  name load\n  span \\d+-\\d+\n  arg");
        Has("^fn \\d+ load<>worker\\d+\n  span \\d+-\\d+\n  adapter$");
    }

    // spec: CMP-DRIVER-005(12)
    [Fact]
    public async Task AProgramNamesFieldsOfTheRuntimeClassesItLinks()
    {
        var names = (await CompileAsync("""
            const dates = [new Date(100)];
            const m = new Map<string, number>();
            m.set("x", 2);
            console.log(dates[0].getTime(), m.size, new RangeError("test").message);
            """, debug: true)).DebugNames!.Render([]);
        Assert.Contains("type Caldril.TypeScript.Runtime.collections.ts.Map`2\n  field 0 entries\n  field 1 hashes\n", names, StringComparison.Ordinal);
        Assert.Contains("type Caldril.TypeScript.Runtime.date.ts.DateValue\n  field 0 milliseconds\n", names, StringComparison.Ordinal);
        Assert.Contains("type Caldril.TypeScript.Runtime.errors.ts.RangeError\n  field 0 message\n  field 1 name\n  field 2 cause\n", names, StringComparison.Ordinal);
        Assert.DoesNotContain("type Caldril.TypeScript.Runtime.collections.ts.Set`1", names, StringComparison.Ordinal);
        var plain = (await CompileAsync("console.log(1);", debug: true)).DebugNames!.Render([]);
        Assert.DoesNotContain("type Caldril.TypeScript.Runtime.collections.ts.", plain, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-005(13)
    [Fact]
    public async Task TheNamesOfAReleaseModuleLeaveItsBytesAsTheyAre()
    {
        using var directory = TestDirectories.Create("release-names");
        var source = Path.Combine(directory.FullName, "app.ts");
        await File.WriteAllTextAsync(source, """
            let calls = 0;
            class Box { value = 1; get twice(): number { calls++; return this.value * 2; } }
            async function load(box: Box): Promise<number> { const got = box.twice; return got; }
            console.log(await load(new Box()), [1, 2].map(item => item + calls).length);
            """);
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(directory.FullName, "std"));
        string At(string name) => Path.Combine(directory.FullName, name);
        async Task<(int, string)> Compile(string name, params string[] options)
        {
            using var error = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            var compileTool = new Caldril.Tools.CompileTool.CompileToolApplication(TextWriter.Null, error, directory.FullName, At("std"));
            return (await compileTool.RunAsync(["compile", source, "-o", At(name), .. options]), error.ToString());
        }
        // The output's name is the module's, so each goes in its own directory.
        foreach (var name in (string[])["plain", "named", "both"]) Directory.CreateDirectory(At(name));
        Assert.Equal((0, ""), await Compile("plain/app.rmod"));
        Assert.Equal((0, ""), await Compile("named/app.rmod", "--names"));
        Assert.False(File.Exists(At("plain/app.rdbg")));
        var module = await File.ReadAllBytesAsync(At("named/app.rmod"));
        Assert.Equal(await File.ReadAllBytesAsync(At("plain/app.rmod")), module);
        var names = await File.ReadAllTextAsync(At("named/app.rdbg"));
        Assert.Contains($"\nbytes {Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(module))}\n", names, StringComparison.Ordinal);
        Assert.Matches("(?m)^  field 0 value$", names);
        Assert.Matches("(?m)^  name get Box\\.twice$", names);
        Assert.Matches("(?m)^  adapter$", names);
        Assert.DoesNotMatch("(?m)^ +(arg|let|mut) |^file ", names);
        Assert.NotEqual(0, (await Compile("both/app.rmod", "--names", "--debug")).Item1);
    }

    // spec: CMP-DRIVER-005(1), CMP-IR-015(3)
    [Fact]
    public async Task AReleaseBuildHasNoNamesAndTheProgramMeansTheSameWithThem()
    {
        const string source = """
            function run(): number {
                let total = 0;
                for (let i = 0; i < 3; i++) { const add = () => { total += i; }; add(); }
                return total;
            }
            console.log(run());
            """;
        var release = await CompileAsync(source, debug: false);
        var debug = await CompileAsync(source, debug: true);
        Assert.Null(release.DebugNames);
        Assert.NotNull(debug.DebugNames);
        Assert.Equal(ModuleContentDigest.Serialize(release.Image!), ModuleContentDigest.Serialize((await CompileAsync(source, debug: false)).Image!));
        Assert.Equal("3\n", (await Toolchain.RunImageAsync(debug.Image!, nameof(VariableNameTests), [])).StandardOutput);
    }

    private static async Task<TypeScriptCompilation> CompileAsync(string source, bool debug)
    {
        var compilation = Toolchain.CompileAtLevel(Toolchain.Level3.Value,
            new TypeScriptProject("names", [new("names.ts", source)], "names.ts", [])
            {
                RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
                Debug = debug,
            });
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        return compilation;
    }

    private static async Task<Names> NamesOf(string source) => new(await CompileAsync(source, debug: true), source);

    // Each variable of the module's functions with the source lines whose code it holds a value in:
    // a line counts where the variable holds one at the line's first instruction.
    private sealed class Names
    {
        public Names(TypeScriptCompilation compilation, string source)
        {
            var image = compilation.Image!;
            foreach (var function in compilation.DebugNames!.Functions)
            {
                if (function.Source.IsAdapter || function.Source.Name is not { } name) continue;
                var first = image.Functions[(int)function.FunctionIndex].Body.DebugSpans
                    .Where(span => image.Strings[span.Source.Document] == "names.ts")
                    .GroupBy(span => source.AsSpan(0, (int)span.Source.Start).Count('\n') + 1)
                    .ToDictionary(static group => group.Key, static group => group.Min(static span => span.Start.Value));
                if (first.Count == 0) continue;
                foreach (var local in function.Locals)
                    Variables.Add((name, local, [.. first.Where(line => local.Ranges.Any(range => range.Start <= line.Value && line.Value < range.End))
                        .Select(static line => line.Key).Order()]));
            }
        }

        public List<(string Function, IrLocalDebugName Local, int[] Lines)> Variables { get; } = [];

        // The variables that hold a value at a line, sorted.
        public string[] Held(string function, int line) => [.. Variables
            .Where(variable => variable.Function.StartsWith(function, StringComparison.Ordinal) && variable.Lines.Contains(line))
            .Select(static variable => Kind(variable.Local)).Order(StringComparer.Ordinal)];

        // A function's variables, each with its lines, sorted.
        public string[] In(string function) => [.. Variables.Where(variable => variable.Function == function)
            .Select(static variable => $"{Kind(variable.Local)} {string.Join(',', variable.Lines)}").Order(StringComparer.Ordinal)];

        private static string Kind(IrLocalDebugName local) =>
            (local.Kind switch { IrLocalKind.Parameter => "arg ", IrLocalKind.Mutable => "mut ", _ => "let " }) + local.Name;
    }
}
