using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-009(2), CMP-HIL-024(2)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PrivateViewsInLibraryInitialization(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            const xs = [{ n: 1, s: "a" }];
            for (const { n, s } of xs) console.log(n, s);
            const alias = xs;
            for (const x of xs) x.n = 3;
            for (const { n } of alias) console.log(n);
            """, true));
        var app = ImageOf(AtLevel(level, "import 'Parts/file';", false, parts));
        await CheckLinkedOutput(app, "1 a\n3\n");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-011(2)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PrivateViewsInTwoLibraryFiles(int level)
    {
        var project = new TypeScriptProject("Parts", [
            new("rows.ts", """
                export function rows(): number {
                    const xs = [{ n: 1, s: 'a' }];
                    console.log(JSON.stringify(xs, null, 0));
                    let sum = 0;
                    for (const { n } of xs) sum += n;
                    return sum;
                }
                """),
            new("lib.ts", """
                import { rows } from './rows';
                function show() {
                    const xs = [{ n: 'b', s: rows() }];
                    for (const { n, s } of xs) console.log(n, s);
                }
                export function run(): void { show(); }
                """)], null, []) { RuntimeLibrary = Runtime };
        var parts = LibraryOf(TypeScriptCompiler.CompileHil(project, level, HilTests.Library.Value, TestContext.Current.CancellationToken));
        var app = ImageOf(AtLevel(level, "import { run } from 'Parts/lib'; run();", false, parts));
        await CheckLinkedOutput(app, "[{\"n\":1,\"s\":\"a\"}]\nb 1\n");
    }

    // spec: CMP-HIL-008(4), CMP-HIL-011(1)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PrivateViewsOnInferredCallbackResults(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            interface State { readonly n: number | null }
            export function run(): void {
                const step = (state: State, n: number) => ({ n: (state.n ?? 0) + n });
                console.log([1, 2].reduce<State>(step, { n: null }).n);
            }
            """, true));
        var app = ImageOf(AtLevel(level, "import { run } from 'Parts/file'; run();", false, parts));
        await CheckLinkedOutput(app, "3\n");
    }

    // spec: CMP-HIL-011(3), RMOD-IDENTITY-005(4), VM-LOAD-012(1)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PrivateViewsKeepTheImportContract(int level)
    {
        const string client = "import { Box, text, next } from 'Parts/file'; console.log(text(), next(new Box().value()));";
        const string tail = "export class Box { n = 4; value(): number { return this.n; } } export function next(n: number): number { return n + 1; }";
        var original = LibraryOf(AtLevel(level, """
            export function text(): string {
                console.log('start');
                return 'a1';
            }
            """ + tail, true));
        var initial = ImageOf(AtLevel(level, client, false, original));
        await CheckLinkedOutput(initial, "start\na1 5\n");

        var before = LibraryOf(AtLevel(level, """
            export function text(): string {
                console.log('start');
                const xs = [{ n: 1, s: 'a' }];
                let result = '';
                for (const row of xs) {
                    result += row.s + JSON.stringify(row.n, null, 0);
                }
                return result;
            }
            """ + tail, true));
        var first = ImageOf(AtLevel(level, client, false, before));
        await CheckLinkedOutput(first, "start\na1 5\n");

        var after = LibraryOf(AtLevel(level, """
            export function text(): string {
                console.log('start');
                const xs = [{ n: 1, s: 'a' }];
                let result = '';
                for (const row of xs) {
                    const slim: { n: number } = row;
                    result += row.s + JSON.stringify(slim.n, null, 0);
                }
                return result;
            }
            """ + tail, true));
        Assert.NotEqual(original.Digest, after.Digest);
        Assert.NotEqual(before.Digest, after.Digest);
        var second = ImageOf(AtLevel(level, client, false, after));
        await CheckLinkedOutput(second, "start\na1 5\n");
    }

    // spec: CMP-HIL-009(2,3), VM-LAYOUT-011(5)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void PrivateViewsKeepWriteChecks(int level)
    {
        const string rows = """
            const xs = [{ n: 1, s: "a" }];
            for (const { n, s } of xs) console.log(n, s);
            """;
        Refuse("""
            const alias = xs;
            const wide: { n: string | number, s: string }[] = xs;
            wide.push({ n: 'bad', s: 'b' });
            console.log(alias.length);
            """, "incompatible type");
        Refuse("""
            const row = { n: 1 };
            const list: { n: string | number }[] = [row];
            for (const x of list) x.n = 'bad';
            console.log(row.n);
            """, "incompatible type");
        Refuse("xs.push({ n: 'bad', s: 'a' });", "not assignable to type 'number'");

        Refuse("""
            const make = (n: number) => ({ n });
            const row = make(1);
            const wide: { n: string | number } = row;
            wide.n = 'bad';
            console.log(row.n);
            """, "incompatible type");

        void Refuse(string use, string reason)
        {
            foreach (var source in new[] { rows + use, "export function run(): void {" + rows +
                "console.log(JSON.stringify(xs, null, 2));" + use + "}" })
            {
                var result = AtLevel(level, source, true);
                Assert.Null(result.Image);
                Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
            }
        }
    }
}
