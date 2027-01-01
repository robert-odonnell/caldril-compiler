using Caldril.Hosting;

namespace Caldril.TypeScript.Frontend.Tests;

// Overloads whose parameters shift, so that one position takes the host's named values or a record
// (profile sections 8.7 and 8.9). The first parameter says which overload was called, and an assertion,
// which is checked, gives each other value its type. `'catalogue' in third` would not do: it is true of
// named values that hold that name.
public sealed partial class NativeLibraryTests
{
    private const string Compose = """
        /** @library gen */
        export interface Args { readonly [name: string]: number | string | undefined; }
        /** @library gen */
        export declare const Args: { fromEntries(entries: readonly (readonly [string, number | string])[]): Args; };
        export interface Row { readonly catalogue: string; readonly key: string; readonly digest: string; }
        /** @library gen */
        export declare const Log: { note(text: string): void; };
        export interface Provider { readonly inputs?: readonly string[]; build(args?: Args): string | Promise<string>; }

        async function run(id: string | undefined, provider: Provider, args: Args | undefined, row: Row | undefined): Promise<string> {
            const given = args === undefined ? "no arguments" : `catalogue ${args.catalogue ?? "-"}`;
            return `${id ?? "-"}: ${await provider.build(args)}, ${given}, ${row === undefined ? "no row" : `row ${row.catalogue}/${row.key}`}`;
        }

        export class Generators {
            private constructor() {}
            static compose(id: string, provider: Provider, args?: Args): Promise<string>;
            static compose(provider: Provider, args?: Args, row?: Row): Promise<string>;
            static compose(first: string | Provider, second?: Provider | Args, third?: Args | Row): Promise<string> {
                if (typeof first === "string") return run(first, second as Provider, third as Args | undefined, undefined);
                return run(undefined, first, second as Args | undefined, third as Row | undefined);
            }
        }

        export function asRow(value: Args | Row): Row { return value as Row; }
        export function asArgs(value: Args | Row): Args { return value as Args; }
        """;

    // spec: CMP-NATIVE-001(1), CMP-NATIVE-003(1)
    [Fact]
    public async Task AnOverloadTellsNamedValuesFromARecordByItsFirstArgument()
    {
        var (lines, exit) = await RunComposeAsync("""
            const row: Row = { catalogue: "bolts", key: "M3", digest: "d" };
            Log.note(await Generators.compose("a", part));
            Log.note(await Generators.compose("a", part, { length: 10 }));
            Log.note(await Generators.compose("a", part, { catalogue: "x", key: "k", digest: "z" }));
            Log.note(await Generators.compose(part));
            Log.note(await Generators.compose(part, { catalogue: "x", key: "k", digest: "z" }));
            Log.note(await Generators.compose(part, { catalogue: "x", key: "k", digest: "z" }, row));
            Log.note(await Generators.compose(part, undefined, row));
            Log.note(await Generators.compose(part, {}, { catalogue: "nuts", key: "M4", digest: "e" }));
            """);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "a: built 0, no arguments, no row", "a: built 10, catalogue -, no row", "a: built 1, catalogue x, no row",
            "-: built 0, no arguments, no row", "-: built 1, catalogue x, no row", "-: built 1, catalogue x, row bolts/M3",
            "-: built 0, no arguments, row bolts/M3", "-: built 1, catalogue -, row nuts/M4",
        ], lines);
    }

    // The assertion asks the value: named values with every name of the record are still no record.
    [Theory]
    [InlineData("const named: Args = { catalogue: 'x', key: 'k', digest: 'z' }; Log.note(asRow(named).key);")]
    [InlineData("const bolt: Row = { catalogue: 'x', key: 'k', digest: 'z' }; Log.note(`${asArgs(bolt).key}`);")]
    public async Task AnAssertionOfTheOtherMemberTraps(string source)
    {
        var (lines, exit) = await RunComposeAsync(source);
        Assert.True(exit.Status == RillExitStatus.Trapped, exit.Report);
        Assert.Contains("TypeMismatch", exit.Report, StringComparison.Ordinal);
        Assert.Empty(lines);
    }

    private static async Task<(List<string> Lines, RillExit Exit)> RunComposeAsync(string source)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Gen", [], ("gen.ts", Compose));
        var lines = new List<string>();
        using var machine = await LoadAsync([library], """
            import { Generators, Log, asArgs, asRow, type Args, type Provider, type Row } from "Gen/gen.ts";
            class Part implements Provider {
                readonly inputs: readonly string[] = [];
                build(args?: Args): string { return `built ${args === undefined ? 0 : args.length ?? 1}`; }
            }
            const part = new Part();

            """ + source, machine =>
        {
            var gen = new RillNativeLibrary("gen", 1);
            gen.Interface("Log").Method("Log.note", call => lines.Add(call.ReadString(call.Argument(0))!));
            NativeInterfaceTests.NamedValues(gen, "Args", []);
            machine.RegisterNatives(gen, 0);
        });
        return (lines, machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken));
    }
}
