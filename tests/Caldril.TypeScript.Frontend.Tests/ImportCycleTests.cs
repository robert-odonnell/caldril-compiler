namespace Caldril.TypeScript.Frontend.Tests;

// A project whose files import each other. Functions are available from
// the start. Reading a class or another binding before its
// declaration has run traps, naming it. What a cycle refuses is in ProjectRefusalTests.cs.
public sealed class ImportCycleTests
{
    private static async Task<string> RunAsync((string Path, string Text)[] files, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], files, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput;
    }

    private static async Task TrapsAsync(string message, (string Path, string Text)[] files, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], files, test, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FunctionsAndBindingsOfFilesThatImportEachOtherWork()
    {
        Assert.Equal("true false\n3 5\n", await RunAsync(
        [
            ("app.ts", """
                import { isEven, calls } from "./even.ts";
                import { isOdd, limit } from "./odd.ts";
                console.log(isEven(4), isOdd(4));
                console.log(calls(), limit);
                """),
            ("even.ts", """
                import { isOdd, limit } from "./odd.ts";
                export let count = 0;
                export function isEven(n: number): boolean { count += n > limit ? 100 : 1; return n === 0 || isOdd(n - 1); }
                export function calls(): number { return count - 2; }
                """),
            ("odd.ts", """
                import { isEven } from "./even.ts";
                export const limit = 5;
                export function isOdd(n: number): boolean { return n !== 0 && isEven(n - 1); }
                """),
        ]));
    }

    [Fact]
    public async Task ClassesOfFilesThatImportEachOtherExtendConstructAndTestEachOther()
    {
        (string, string)[] Files(bool baseFirst) =>
        [
            ("app.ts", (baseFirst ? "import \"./kinds.ts\";\n" : "") + """
                import { Node, describe } from "./node.ts";
                import { Leaf, Group } from "./kinds.ts";
                console.log(describe(new Leaf()), describe(new Group([new Leaf(), new Leaf()])), new Leaf() instanceof Node);
                console.log(Node.root.name());
                """),
            ("node.ts", """
                import { Leaf, Group, Root } from "./kinds.ts";
                export abstract class Node {
                  static get root(): Node { return new Root(); }
                  abstract name(): string;
                }
                export function describe(node: Node): string {
                  if (node instanceof Leaf) return "leaf 1";
                  return node instanceof Group ? `group ${node.items.length}` : "other";
                }
                """),
            ("kinds.ts", """
                import { Node } from "./node.ts";
                export class Leaf extends Node { name(): string { return "leaf"; } }
                export class Root extends Node { name(): string { return "root"; } }
                export class Group extends Node {
                  constructor(readonly items: Node[]) { super(); }
                  name(): string { return "group"; }
                }
                """),
        ];
        await TrapsAsync("kinds.ts:2:1: FirstValue of class Node", Files(false));
        Assert.Equal("leaf 1 group 2 true\nroot\n", await RunAsync(Files(true)));
    }

    // The files of a cycle are built in the order the walk from the program finishes them, and
    // the one effectful file among them runs its effects there.
    [Fact]
    public async Task TheFilesOfACycleAreConstructedAsTheImportsAreFollowed()
    {
        (string, string)[] Files(string first, string second) => [
            ("app.ts", $"import \"./{first}.ts\";\nimport \"./{second}.ts\";\nimport {{ seen }} from \"./b.ts\";\nconsole.log(\"main\", seen);"),
            ("a.ts", "import { base } from \"./base.ts\";\nimport \"./b.ts\";\nexport const a = base + 1;\nexport function peek(): number { return a; }"),
            ("b.ts", "import { peek } from \"./a.ts\";\nexport const seen = peek();\nconsole.log(\"b\", seen);"),
            ("base.ts", "export const base = 1;")];
        Assert.Equal("b 2\nmain 2\n", await RunAsync(Files("b", "a")));
        await TrapsAsync("'a' is read before its declaration has run (FirstValue)", Files("a", "b"));
    }

    // Each way a function of one file reads another's binding early.
    [Theory]
    [InlineData("export const x = 1;", "import { x } from \"./a.ts\";", "x", "'x' is read before its declaration has run (FirstValue)")]
    [InlineData("export const x = \"s\";", "import * as a from \"./a.ts\";", "a.x", "'x' is read before its declaration has run (FirstValue)")]
    [InlineData("export const x = [1];", "import * as a from \"./a.ts\";\nconst held = a;", "held.x", "'x' is read before its declaration has run (FirstValue)")]
    [InlineData("export default 1 + 1;", "import x from \"./a.ts\";", "x", "'default' is read before its declaration has run (FirstValue)")]
    [InlineData("export class C { static n: number[] = []; }", "import { C } from \"./a.ts\";", "C.n", "FirstValue of class C")]
    [InlineData("export class C { static n = 0; }", "import { C } from \"./a.ts\";", "(C.n = 2)", "FirstValue of class C")]
    [InlineData("export const f = (): number => 1;", "import { f } from \"./a.ts\";", "f()", "'f' is read before its declaration has run (FirstValue)")]
    [InlineData("const n = 1;\nexport class C { m = n; }", "import { C } from \"./a.ts\";", "new C().m", "FirstValue of class C")]
    [InlineData("export namespace N { export const x = 1; }", "import { N } from \"./a.ts\";", "N.x", "FirstValue of N.x")]
    public async Task AnEarlyReadFromAnotherFileOfTheCycleTraps(string a, string import, string read, string message)
    {
        (string, string)[] Files(string body) => [
            ("app.ts", "import \"./a.ts\";\nimport { b } from \"./b.ts\";\nconsole.log(b);"),
            ("a.ts", "import \"./b.ts\";\n" + a),
            ("b.ts", $"{import}\n{body}")];
        await TrapsAsync(message, Files($"function get(): string {{ {read}; return \"got\"; }}\nexport const b = get();"));
        await TrapsAsync(message, Files($"export const b = (() => {{ {read}; return \"got\"; }})();"), nameof(AnEarlyReadFromAnotherFileOfTheCycleTraps) + "Closure");
        await TrapsAsync(message, Files($"class S {{ static s = [{read}].length; }}\nexport const b = S.s;"), nameof(AnEarlyReadFromAnotherFileOfTheCycleTraps) + "Static");
    }

    // A read in time sees the binding's current value.
    [Fact]
    public async Task ALateReadSeesTheCurrentValue()
    {
        Assert.Equal("1\n2\n9 s\n", await RunAsync(
        [
            ("app.ts", "import { bump } from \"./a.ts\";\nimport { get, all } from \"./b.ts\";\nconsole.log(get());\nbump();\nconsole.log(get());\nconsole.log(all());"),
            ("a.ts", "import \"./b.ts\";\nexport let x = 1;\nexport function bump(): void { x++; }\nexport class C { static n = 9; static readonly k = \"s\"; }"),
            ("b.ts", "import { x, C } from \"./a.ts\";\nexport const k = (): string => C.k;\nexport const get = (): number => x;\nexport function all(): string { return `${C.n} ${k()}`; }"),
        ]));
    }

    // `let x!: T` read from another file of the cycle: before the declaration has run, before the
    // first write, and after it.
    [Fact]
    public async Task AVariableAssignedLaterIsCheckedForBoth()
    {
        (string, string)[] Files(string early, string late) => [
            ("app.ts", "import { set } from \"./a.ts\";\nimport { get } from \"./b.ts\";\n" + late),
            ("a.ts", "import \"./b.ts\";\nexport let x!: number;\nexport function set(): void { x = 4; }"),
            ("b.ts", "import { x, set } from \"./a.ts\";\nexport const get = (): number => x;\nfunction early(): number { " + early + " }\nexport const b = early();")];
        await TrapsAsync("'x' is read before it is assigned (FirstValue)", Files("return x;", "set(); get();"));
        await TrapsAsync("FirstValue of 'x' is assigned before its declaration has run", Files("set(); return 1;", "set(); get();"));
        await TrapsAsync("'x' is read before it is assigned (FirstValue)", Files("return 1;", "console.log(get()); set();"));
        Assert.Equal("4\n", await RunAsync(Files("return 1;", "set();\nconsole.log(get());")));
    }

    // An import may leave out its extension, on a cycle too.
    [Fact]
    public async Task ACycleWithoutExtensionsIsTheSameCycle() => await TrapsAsync("'x' is read before its declaration has run (FirstValue)",
        [("app.ts", "import \"./a\";\nimport { b } from \"./b\";\nconsole.log(b);"),
        ("a.ts", "import \"./b\";\nexport const x = 1;"),
        ("b.ts", "import { x } from \"./a\";\nfunction get(): number { return x; }\nexport const b = get();")]);

    // A library's files may form a cycle too: with no program to start from, the walk starts
    // at the least path.
    [Fact]
    public async Task ALibrarysFilesMayImportEachOther()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [],
            ("a.ts", "import { half } from \"./b.ts\";\nexport const size: number = 8;\nexport function area(): number { return half() * 2; }"),
            ("b.ts", "import { size } from \"./a.ts\";\nexport function half(): number { return size / 2; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", "import { area, size } from \"Shapes/a.ts\";\nconsole.log(area(), size);")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("8 8\n", run.StandardOutput);
    }
}
