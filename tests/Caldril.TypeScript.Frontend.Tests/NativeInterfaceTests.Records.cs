using Caldril.Hosting;

namespace Caldril.TypeScript.Frontend.Tests;

// A union of a native handle and a record (profile section 8.9): the machine tells the host's object
// from the program's, and the program tells them by what TypeScript narrows with.
public sealed partial class NativeInterfaceTests
{
    private const string HandlesAndRecords = """
        export interface Row { readonly kind: 'row'; readonly id: string; readonly note?: string; }
        /** @library gen */
        export interface Arguments { readonly [name: string]: number | string | undefined; }
        /** @library gen */
        export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number | string])[]): Arguments; };
        /** @library gen */
        export interface Tagged { readonly kind: 'tagged'; readonly count: number; }
        /** @library gen */
        export interface IPart { readonly name: string; size(): number; }
        /** @library gen */
        export declare const Generators: {
            pick(what: Arguments | Row): Arguments | Row;
            all(what: readonly (IPart | Row | number | undefined)[]): (IPart | Row | number | undefined)[];
            tagged(): Tagged;
        };
        /** @library gen */
        export declare const Log: { note(text: string): void; };
        const part = create<IPart>();

        """;

    [Fact]
    public async Task AHandleAndARecordAreToldApart()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(HandlesAndRecords + """
            // 'in' names a member of one of them.
            function named(value: IPart | Row): string {
                if ('id' in value) return `row ${value.id}`;
                return `part ${value.name} ${value.size()}`;
            }
            function sized(value: IPart | Row): string { return 'size' in value ? `part ${value.size()}` : `row ${value.id}`; }
            const row: Row = { kind: 'row', id: "r" };
            Log.note(`${named(part)}, ${named(row)}, ${sized(part)}, ${sized(row)}`);
            class Local { own = "c"; }
            function owned(value: IPart | Local): string { return 'own' in value ? `class ${value.own}` : `part ${value.name}`; }
            Log.note(`${owned(part)}, ${owned(new Local())}`);
            // An optional member is in the values that have it.
            function noted(value: IPart | Row): string { return 'note' in value ? `row ${value.note ?? "?"}` : "other"; }
            Log.note(`${noted(part)}, ${noted(row)}, ${noted({ kind: 'row', id: "n", note: "yes" })}`);
            // With an index signature 'in' asks the host, and only its answer no tells them apart.
            function indexed(value: Arguments | Row): string {
                if (!('id' in value)) return `arguments ${value["length"] ?? "-"}`;
                return `id ${value.id}`;
            }
            Log.note(`${indexed(Generators.pick({ length: 10 }))}, ${indexed(Generators.pick({ id: 5 }))}, ${indexed(row)}`);
            // A literal field that both declare.
            function kind(value: Tagged | Row): string { return value.kind === 'row' ? `row ${value.id}` : `counts ${value.count}`; }
            Log.note(`${kind(Generators.tagged())}, ${kind(row)}`);
            // A predicate of the program's own.
            function isRow(value: Arguments | Row): value is Row { return value.kind === 'row'; }
            const picked = Generators.pick(row);
            Log.note(isRow(picked) ? `row ${picked.id} ${picked === row}` : "arguments");
            // Beside other members, in an array and absent.
            const mixed = Generators.all([part, row, 3, undefined]);
            Log.note(mixed.map(item => item === undefined ? "none" : typeof item === 'number' ? `${item}` : named(item)).join());
            Log.note(`${mixed[0] === part}`);
            """, (RecordLibrary(lines), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "part lid 4, row r, part 4, row r", "part lid, class c", "other, other, row yes", "arguments 10, id 5, id r", "counts 7, row r", "row r false",
            "part lid 4,row r,3,none", "true",
        ], lines);
    }

    // 'in' is the host's answer, so entries can have a record's names: the machine does not take them for the record.
    [Fact]
    public async Task EntriesWithARecordsNamesAreNeverReadAsTheRecord()
    {
        using var machine = await LoadAsync(HandlesAndRecords + """
            function isRow(value: Arguments | Row): value is Row { return 'id' in value; }
            const bag = Generators.pick({ id: 5 });
            if (isRow(bag)) Log.note(bag.id);
            """, (RecordLibrary([]), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal(RillExitStatus.Trapped, exit.Status);
    }

    // The record when the literal is one, and otherwise the handle's entries.
    [Fact]
    public async Task ALiteralIsTheRecordOrTheEntries()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(HandlesAndRecords + """
            function show(value: Arguments | Row): string { return 'note' in value && value.note === "x" ? "note" : `${value.kind ?? "-"}`; }
            Generators.pick({ kind: 'row', id: "a" });
            Generators.pick({ kind: 'row', id: "a", more: 1 });
            Generators.pick({ kind: 'row' });
            Generators.pick({});
            const open: Record<string, number> = { a: 1 };
            Generators.pick(open);
            const kept: Arguments | Row = { kind: 'other', id: "a" };
            Log.note(show(kept));
            """, (RecordLibrary(lines, trace: true), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "pick main.ts.Row{kind='row', id='a', note=null}", "entries [['kind', 'row'], ['id', 'a'], ['more', 1]]", "pick host 1", "entries [['kind', 'row']]", "pick host 2",
            "entries []", "pick host 3", "entries [['a', 1]]", "pick host 4", "entries [['kind', 'other'], ['id', 'a']]", "other",
        ], lines);
    }

    // 'object' holds a handle as it holds any other object, and gives back the same one.
    [Fact]
    public async Task AHandleIsAnObject()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(HandlesAndRecords + """
            function present(value: object | undefined): boolean { return value !== undefined; }
            function same(left: object | undefined, right: object | undefined): boolean { return left === right; }
            function find(flag: boolean): IPart | undefined { return flag ? part : undefined; }
            Log.note(`${present(find(true))} ${present(find(false))} ${same(find(true), part)} ${same(part, Generators.tagged())} ${same(part, {})}`);
            const kept: object = part;
            const maybe: {} | undefined = find(true);
            const all: readonly (object | undefined)[] = [part, find(false), find(true)];
            const mixed: IPart | Row | undefined = Generators.all([part])[0] as IPart;
            const wide: object | undefined = mixed;
            const byObject = new Map<object, string>([[kept, "part"]]);
            Log.note(`${typeof kept} ${all.map(each => same(each, kept)).join()} ${same(wide, part) && maybe === part && kept !== Generators.tagged()} ${byObject.get(part) ?? "none"}`);
            """, (RecordLibrary(lines), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["true false true false false", "object true,false,true true part"], lines);
    }

    [Theory]
    [InlineData("const cache = new WeakMap<IPart, number>();", "no value of the host")]
    [InlineData("const kept: object = part; const again: IPart = kept;", null)]
    [InlineData("function f(value: IPart): boolean { return 'name' in value; }", "has no fields to test for")]
    [InlineData("function f(value: IPart | Row): boolean { return 'other' in value; }", "declares no member 'other'")]
    [InlineData("function f(value: IPart | Row): string { return value.id; }", null)]
    [InlineData("function f(value: IPart | Row): Row { return value; }", null)]
    [InlineData("function f(value: Arguments | Row): boolean { return value['id'] === 'a'; }", "is read by its name, or by key once it is narrowed")]
    [InlineData("function f(open?: Record<string, number>): void { Generators.pick(open ?? { kind: 'row', id: 'a' }); }", "pass the two in calls of their own")]
    [InlineData("function f(value: IPart | Arguments): void {}", "a member the program cannot tell from it")]
    public async Task AHandleBesideARecordKeepsItsRules(string source, string? message) => await Refused(HandlesAndRecords + source, message);

    private static RillNativeLibrary RecordLibrary(List<string> lines, bool trace = false)
    {
        var made = new List<Dictionary<string, object?>>();
        var gen = new RillNativeLibrary("gen", 1);
        gen.Interface("IPart", create: call => call.Return(call.NewHost(call.ResultType, 1000)))
            .Method("IPart.name", call => call.Return(call.NewString("lid")))
            .Method("IPart.size", call => call.Return(RillValue.FromDouble(4)));
        gen.Interface("Log").Method("Log.note", call => lines.Add(call.ReadString(call.Argument(0))!));
        gen.Interface("Generators")
            .Method("Generators.pick", call =>
            {
                if (trace)
                    lines.Add($"pick {NativeCrossingTests.Show(call, call.Argument(0), call.ArgumentType(0))}");
                call.Return(NativeCrossingTests.Copy(call, call.Argument(0), call.ArgumentType(0), call.ResultType));
            })
            .Method("Generators.all", call => call.Return(NativeCrossingTests.Copy(call, call.Argument(0), call.ArgumentType(0), call.ResultType)))
            .Method("Generators.tagged", call => call.Return(call.NewHost(call.ResultType, 2000)));
        gen.Interface("Tagged").Method("Tagged.kind", call => call.Return(call.NewString("tagged"))).Method("Tagged.count", call => call.Return(RillValue.FromDouble(7)));
        NamedValues(gen, "Arguments", made, trace ? lines : null);
        return gen;
    }

    // The host's side of an interface with only an index signature: named values made of the program's entries.
    internal static void NamedValues(RillNativeLibrary gen, string name, List<Dictionary<string, object?>> made, List<string>? lines = null)
    {
        gen.Interface(name)
            .Method($"{name}.fromEntries", call =>
            {
                if (lines is not null)
                    lines.Add($"entries {NativeCrossingTests.Show(call, call.Argument(0), call.ArgumentType(0))}");
                var pair = call.Types.Items(call.ArgumentType(0))[0];
                var values = call.Types.Items(pair)[1];
                made.Add(Enumerable.Range(0, call.Length(call.Argument(0))).Select(at => call.Element(call.Argument(0), at)).ToDictionary(
                    entry => call.ReadString(call.Field(entry, pair, 0))!,
                    entry => call.Types.Kind(call.Types.Items(values)[call.Member(call.Field(entry, pair, 1), values)]) == RillTypeKind.F64
                        ? (object?)call.Unbox(call.Field(entry, pair, 1)).AsDouble() : call.ReadString(call.Field(entry, pair, 1))));
                call.Return(call.NewHost(call.ResultType, (ulong)made.Count));
            })
            .Method($"{name}.get", call => call.Return(made[(int)call.HostId(call.Argument(0)) - 1].GetValueOrDefault(call.ReadString(call.Argument(1))!) switch
            {
                double number => call.Box(call.Types.Items(call.ResultType).Single(type => call.Types.Kind(type) == RillTypeKind.F64), RillValue.FromDouble(number)),
                string text => call.NewString(text),
                _ => RillValue.FromInt32(0),
            }));
    }
}
