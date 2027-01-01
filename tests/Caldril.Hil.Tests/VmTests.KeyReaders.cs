using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-001(6), TS-RECORD-004(14,15), INTRINSIC-015
    [Fact]
    public async Task LinkedOptionalWritesKeepTheirOrder()
    {
        await CheckLayouts("""
            export interface Row { id: string; a?: string; b?: string; last?: string }
            export function make(): Row { return { id: "x" }; }
            export function show(row: Row): string { return Object.keys(row).join() + ":" + JSON.stringify(row); }
            """, """
            import { make, show } from 'Parts/lib';
            const row = make();
            row.last = "L";
            row.a = undefined;
            row.b = "B";
            row.last = "Z";
            console.log(show(row));
            """, "id,last,a,b:{\"id\":\"x\",\"last\":\"Z\",\"b\":\"B\"}\n");
    }

    // spec: TS-JSON-001(30,46), CMP-HIL-015(1)
    [Fact]
    public async Task ConstantUnknownKeysAndScalarJson()
    {
        await CheckLayouts("""
            export function encode(name: string): string {
                return JSON.stringify({ name, active: true, n: 4 });
            }
            export function decode(text: string): string {
                const x: unknown = JSON.parse(text);
                if (typeof x === "object" && x !== null && "name" in x && typeof x.name === "string")
                    return x.name;
                return "missing";
            }
            """, """
            import { encode, decode } from 'Parts/lib';
            const text = encode("hello");
            console.log(text, decode(text), decode("{}"), decode("null"));
            """, "{\"name\":\"hello\",\"active\":true,\"n\":4} hello missing missing\n");
    }

    // spec: TS-ASSIGN-024(10), TS-RECORD-004(15)
    [Fact]
    public async Task ComputedReadDoesNotLimitMembership()
    {
        await CheckLayouts("""
            export function sample(): string { return '{"id":3,"note":"ok","2":7}'; }
            """, """
            import { sample } from 'Parts/lib';
            function read(text: string, key: string): unknown {
                const row: unknown = JSON.parse(text);
                if (typeof row === "object" && row !== null && "id" in row)
                    return JSON.stringify(row, [key]);
                return undefined;
            }
            const row = sample();
            console.log(read(row, "note"), read(row, "2"), read(row, "absent"));
            """, "{\"note\":\"ok\"} {\"2\":7} {}\n");
    }

    // spec: CMP-HIL-004(4), CMP-HIL-005(3)
    [Fact]
    public async Task ComputedIndexAfterUnknownRecordGuard()
    {
        await CheckLayouts("""
            function record(value: unknown): value is Record<string, unknown> {
                return typeof value === "object" && value !== null && !Array.isArray(value);
            }
            export function get(text: string, key: string): unknown {
                const row: unknown = JSON.parse(text);
                if (record(row) && "id" in row) return row[key];
                return undefined;
            }
            """, """
            import { get } from 'Parts/lib';
            const row = '{"id":3,"note":"ok","2":7}';
            console.log(get(row, "note"), get(row, "2"), get(row, "no"));
            """, "ok 7 undefined\n",
            libraryRefusal: "Relying on a user-defined type predicate is not in Caldril at level 4");
    }

    // spec: TS-LINK-001(6), TS-JSON-001(30)
    [Fact]
    public async Task ClientAndLibraryAskDifferentKeys()
    {
        // The default route traps on an erased foreign object. Link two
        // HIL modules so the client can dispatch a key new to the library.
        var library = Project(new("Parts", [new("lib.ts", """
            export function make(): unknown { return { other: "client" }; }
            export function read(value: unknown): unknown {
                if (typeof value === "object" && value !== null && "name" in value) return value.name;
                return undefined;
            }
            """)], null, []));
        var parts = LibraryOf(library);
        var client = Project(new("App", [new("main.ts", """
            import { read, make } from 'Parts/lib';
            const row = make();
            if (typeof row === "object" && row !== null && "other" in row) console.log(row.other);
            console.log(read({ name: "library" }), read(null), read(undefined));
            """)], "main.ts", [parts]));
        var app = ImageOf(client);
        Assert.Contains(app.Image.TypeLayouts.Values, l => l.Access.HasFlag(Caldril.Modules.LayoutAccess.Read) &&
            l.Fields.Any(f => f.OutputName == "other"));
        await CheckLinkedOutput(app, "client\nlibrary undefined undefined\n");
    }

    // spec: TS-RECORD-004(15), TS-JSON-001(30)
    [Fact]
    public async Task OptionalKeysStayLive()
    {
        await CheckLayouts("""
            interface Row { n?: number | undefined; extra?: string; }
            function has(x: unknown): boolean { return typeof x === "object" && x !== null && "n" in x; }
            export function run(): string {
                const row: Row = {};
                const before = has(row);
                row.n = undefined;
                const after = has(row);
                row.extra = "y";
                return String(before) + ":" + String(after) + ":" + JSON.stringify(row);
            }
            """, """
            import { run } from 'Parts/lib';
            console.log(run());
            """, "false:true:{\"extra\":\"y\"}\n");
    }

    // spec: TS-RECORD-004(15), CMP-HIL-015(1)
    [Fact]
    public async Task SharedOptionalKeysUseEachObjectsPresence()
    {
        await CheckLayouts("""
            interface Row { n?: unknown; a?: unknown; b?: unknown; c?: unknown; d?: unknown; }
            function read(x: unknown): string {
                if (typeof x === "object" && x !== null && "n" in x) return String(x.n);
                return "no";
            }
            export function run(): string {
                const one: Row = {};
                const two: Row = { a: 1 };
                const three: Row = { b: 2 };
                const four: Row = { c: 3 };
                const before = read(one);
                one.n = undefined;
                two.n = "two";
                return before + ":" + read(one) + ":" + read(two) + ":" + read(three) + ":" + read(four);
            }
            """, """
            import { run } from 'Parts/lib';
            console.log(run());
            """, "no:undefined:two:no:no\n");
    }

    // spec: TS-LIBRARY-011(34), TS-CLASS-029(4). Keep the existing
    // class dispatch separate from the public layout contract.
    [Fact]
    public async Task NonPublicFieldsHaveNoLayoutLookup()
    {
        const string source = """
            class Row { private secret = 1; protected hidden = 2; shown = 3; }
            function read<T extends object>(value: T, key: string): unknown { return value[key as keyof T]; }
            const row = new Row();
            console.log(read(row, "shown"), read(row, "missing"));
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", Runtime);
        Assert.Empty(reasons);
        Assert.NotNull(typed);
        Assert.Contains(typed.Classes, c => c.Fields.Any(f => f.Name == "secret"));
        Assert.DoesNotContain(typed.Classes, c => c.Fields.Any(f => f.Name is "secret" or "hidden") &&
            (c.Access != Caldril.Modules.LayoutAccess.None || c.Fields.Any(f => f.LookupMember)));
        var (printed, errors) = await RunProgram("main.ts", program);
        Assert.Empty(errors);
        Assert.Equal("3 undefined", printed.TrimEnd());
    }

    // spec: CMP-HIL-015(1)
    [Fact]
    public async Task UnrelatedLiteralsShareTheMissingAnswer()
    {
        const string source = """
            function probe(value: unknown): string {
                if (typeof value === "object" && value !== null && "name" in value) return String(value.name);
                return "-";
            }
            console.log(probe({name:"yes"}), probe({other:1}), probe({third:true}), probe(null), probe(undefined));
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", Runtime);
        Assert.Empty(reasons);
        Assert.NotNull(typed);
        var (printed, errors) = await RunProgram("main.ts", program);
        Assert.Empty(errors);
        Assert.Equal("yes - - - -", printed.TrimEnd());
    }
}
