using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// An alias of ReadonlyMap tagged '@library' (profile section 8.9): the host's map, with
// ReadonlyMap's members, and an ordinary Map copied where a native call takes one.
public sealed partial class NativeInterfaceTests
{
    private const string Maps = """
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export interface IPart { readonly id: string; }
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export type PartMap = ReadonlyMap<string, IPart>;
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export type NumberMap = ReadonlyMap<string, number>;
        /** @library sample.run
         * @grants run log
         * @namespace Sample */
        export interface IRun {
            readonly parts: PartMap;
            sizes(): NumberMap;
            total(sizes: NumberMap, text: string): number;
            show(parts: PartMap): void;
            note(text: string): void;
        }

        """;

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4), CMP-NATIVE-002(1), CMP-NATIVE-002(2)
    [Fact]
    public async Task AMapsMembersAreTheHostsMethods()
    {
        var compiled = await Toolchain.CompileAsync(Maps + """
            export function use(run: IRun): void {
                const parts = run.parts;
                run.show(parts);
                parts.get("a");
                parts.has("a");
                for (const key of parts.keys()) run.sizes().get(key);
                for (const part of parts.values()) part;
                parts.size;
                run.total(new Map([["a", 1]]), "");
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var expected = Natives(CaldrilPrograms.Read("NativeMaps"));
        Assert.Equal(11, expected.Length);
        Assert.Equal(expected, Natives(compiled.Image!));
    }

    [Fact]
    public async Task AProgramReadsAndIteratesTheHostsMap()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Maps + Open + """
            const run = open();
            const parts = run.parts;
            run.note(`${parts.size} ${parts.has("a")} ${parts.has("z")} ${parts.get("b")?.id ?? "none"} ${parts.get("z")?.id ?? "none"}`);
            let seen = "";
            for (const [key, part] of parts) seen += `${key}=${part.id};`;
            for (const key of parts.keys()) seen += key;
            for (const part of parts.values()) seen += part.id;
            for (const [key, part] of parts.entries()) seen += key + part.id;
            parts.forEach((part, key) => { seen += key + part.id; });
            run.note(seen);
            run.note([...parts.keys()].join() + [...parts.values()].map(part => part.id).join() + Array.from(parts, ([key]) => key).join());
            const sizes = run.sizes();
            const { size } = sizes;
            run.note(`${size} ${sizes.get("a")} ${sizes.get("z")} ${[...sizes.values()].join()} ${[...sizes].map(([key, value]) => key + value).join()}`);
            const copy = new Map(sizes);
            copy.set("c", 5);
            run.note(`${copy.size} ${sizes.size}`);
            function sum(map: ReadonlyMap<string, number>): number {
                let total = 0;
                for (const [, value] of map) total += value;
                return total;
            }
            run.note(`${sum(sizes)} ${sum(copy)}`);
            let maybe: NumberMap | undefined = copy.size > 100 ? sizes : undefined;
            run.note(`${maybe?.size ?? "none"}`);
            maybe = sizes;
            run.note(`${maybe.size} ${maybe === sizes} ${run.sizes() === sizes} ${maybe === copy}`);
            """, MapLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["2 true false b none", "a=a;b=b;ababaabbaabb", "a,ba,ba,b", "2 1 undefined 1,2 a1,b2", "3 2", "3 8", "none", "2 true true false"], lines);
    }

    // spec: TS-ITERATION-001(40), TS-ITERATION-003(25)
    [Fact]
    public async Task AGeneratorYieldsInALoopOverTheHostsMap()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Maps + Open + """
            const run = open();
            function* each(map: NumberMap): Generator<string> {
                for (const [key, value] of map) { yield key; yield `${value}`; }
                for (const key of map.keys()) yield key;
                for (const value of map.values()) yield `${value}`;
            }
            async function* later(map: NumberMap): AsyncGenerator<string> {
                for await (const [key, value] of map) { yield key; yield `${value}`; }
                for await (const key of map.keys()) yield key;
            }
            const own = new Map([["x", 10], ["y", 20]]);
            const own2: NumberMap = own;
            run.note([...each(run.sizes())].join());
            let seen = "";
            for (const text of each(own2)) { seen += text + ";"; if (text === "10") { own.delete("y"); own.set("z", 30); } }
            run.note(seen);
            seen = "";
            for await (const text of later(run.sizes())) seen += text + ";";
            for await (const text of later(own2)) seen += text + ";";
            run.note(seen);
            """, MapLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["a,1,b,2,a,b,1,2", "x;10;z;30;x;z;10;30;", "a;1;b;2;a;b;x;10;z;30;x;z;"], lines);
    }

    // The copy is made once every argument is evaluated, and the host's own map is passed as it is.
    [Fact]
    public async Task AnOrdinaryMapIsCopiedAtTheCall()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Maps + Open + """
            const run = open();
            const sizes = new Map([["x", 10], ["y", 20]]);
            function change(): string { sizes.set("x", 11); sizes.delete("y"); sizes.set("w", 4); return "changed"; }
            run.note(`${run.total(sizes, change())}`);
            sizes.set("x", 100);
            run.note(`${run.total(run.sizes(), "host")} ${run.total(new Map<string, number>(), "empty")}`);
            const either: readonly NumberMap[] = [run.sizes(), sizes];
            for (const map of either) run.total(map, "either");
            function one<T>(key: string, value: T): ReadonlyMap<string, T> { return new Map([[key, value]]); }
            run.total(one("k", 7), "generic");
            """, MapLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["changed 1000:x=11,w=4", "15", "host 3:", "empty 1001:", "3 0", "either 3:", "either 1002:x=100,w=4", "generic 1003:k=7"], lines);
    }

    // The host of a map no program makes need not make one: its import would refuse the module.
    [Fact]
    public async Task AMapTheProgramOnlyPassesOnImportsNoFactory()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Maps + Open + """
            const run = open();
            const parts = run.parts;
            const own = new Map<string, IPart>();
            for (const [key, part] of parts) own.set(key, part);
            run.show(parts);
            run.note(`${own.size}`);
            """, MapLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["show 2", "2"], lines);
    }

    [Theory]
    [InlineData("/** @library a */ export type A = { readonly id: string };", "names a ReadonlyMap<K, V> the host implements, which 'A' does not")]
    [InlineData("/** @library a */ export type A = Map<string, number>;", "names a ReadonlyMap<K, V> the host implements, which 'A' does not")]
    [InlineData("/** @library a */ type A = ReadonlyMap<string, number>;", "must be declared with 'export' at the top level")]
    [InlineData("/** @library a b */ export type A = ReadonlyMap<string, number>;", "'@library' takes one library name")]
    [InlineData("/** @library a */ export type A<T> = ReadonlyMap<string, T>;", "cannot have type parameters")]
    [InlineData("/** @library a */ export type A = ReadonlyMap<number[], number>;", "the key 'number[]' is copied at each call")]
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number | null>;", "the value 'number | null' may be absent")]
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number>;\n/** @library a */ export type B = ReadonlyMap<string, number>;", "The native maps 'A' and 'B' have one key type and one value type")]
    [InlineData("/** @library a\n * @namespace N */ export type A = ReadonlyMap<string, number>;\n/** @library a */ export interface I { m(a: A): void; }\nfunction f(a: A): void { a.set('x', 1); }", null)]
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number>;\n/** @library a */ export interface I { m(a: A): void; }\nfunction f(i: I): void { i.m(new Map([['a', 'b']])); }", null)]
    // TS-ITERATION-007(15)
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number>;\nfunction f(a: A): void { const it = a.entries(); }", "cannot yet keep the iterator that 'entries()' of a host's ReadonlyMap gives")]
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number>;\nfunction f(a: A): void { const it = a[Symbol.iterator](); }", "cannot yet read '[Symbol.iterator]' of a value of type 'A'")]
    [InlineData("/** @library a */ export type A = ReadonlyMap<string, number>;\nfunction size<V>(map: ReadonlyMap<string, V>): number { return map.size; }\nfunction f(a: A): number { return size(a); }", "passing a value of type 'A', which may be the host's map")]
    public async Task AMapTheHostCannotServeIsRefused(string source, string? message) => await Refused(source, message);

    private static (RillNativeLibrary Kernel, RillNativeLibrary Run) MapLibraries(List<string> lines)
    {
        string[] names = ["a", "b"];
        var copies = 1000ul;
        var entries = "";
        var kernel = new RillNativeLibrary("sample.kernel", 2, "model");
        kernel.Interface("IPart", requiredRights: 1)
            .Method("IPart.id", call => call.Return(call.NewString(names[(int)call.HostId(call.Argument(0)) - 10])));
        kernel.Interface("PartMap", requiredRights: 1)
            .Method("PartMap.get", call => call.Return(Index(call) is >= 0 and var i ? call.NewHost(call.ResultType, (ulong)(10 + i)) : RillValue.FromInt32(0)))
            .Method("PartMap.has", call => call.Return(RillValue.FromBoolean(Index(call) >= 0)))
            .Method("PartMap.keys", call => call.Return(Items(call, i => call.NewString(names[i]))))
            .Method("PartMap.values", call => call.Return(Items(call, i => call.NewHost(call.Types.Items(call.ResultType)[0], (ulong)(10 + i)))))
            .Method("PartMap.size", call => call.Return(RillValue.FromDouble(names.Length)));
        kernel.Interface("NumberMap", requiredRights: 1)
            .Method("NumberMap.get", call => call.Return(Index(call) is >= 0 and var i ? call.Box(call.ResultType, RillValue.FromDouble(i + 1)) : RillValue.FromInt32(0)))
            .Method("NumberMap.has", call => call.Return(RillValue.FromBoolean(Index(call) >= 0)))
            .Method("NumberMap.keys", call => call.Return(Items(call, i => call.NewString(names[i]))))
            .Method("NumberMap.values", call => call.Return(Items(call, i => RillValue.FromDouble(i + 1))))
            .Method("NumberMap.size", call => call.Return(RillValue.FromDouble(names.Length)))
            .Method("NumberMap.fromEntries", call =>
            {
                var pair = call.Types.Items(call.ArgumentType(0))[0];
                entries = string.Join(",", Enumerable.Range(0, call.Length(call.Argument(0))).Select(i => call.Element(call.Argument(0), i)).Select(entry =>
                    $"{call.ReadString(call.Field(entry, pair, 0))}={call.Field(entry, pair, 1).AsDouble()}"));
                call.Return(call.NewHost(call.ResultType, copies++));
            });
        var run = new RillNativeLibrary("sample.run", 1, "run", "log");
        run.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.parts", call => call.Return(call.NewHostIn(call.ResultType, 0, 2)))
            .Method("IRun.sizes", call => call.Return(call.NewHostIn(call.ResultType, 0, 3)))
            .Method("IRun.total", call =>
            {
                var id = call.HostId(call.Argument(1));
                lines.Add($"{call.ReadString(call.Argument(2))} {id}:{(id >= 1000 ? entries : "")}");
                call.Return(RillValue.FromDouble(id == 3 ? 3 : entries.Split(',', StringSplitOptions.RemoveEmptyEntries).Sum(static e => double.Parse(e.Split('=')[1], System.Globalization.CultureInfo.InvariantCulture))));
            })
            .Method("IRun.show", call => lines.Add($"show {call.HostId(call.Argument(1))}"))
            .Method("IRun.note", call => lines.Add(call.ReadString(call.Argument(1))!), requiredRights: 2);
        return (kernel, run);

        int Index(RillNativeCall call) => Array.IndexOf(names, call.ReadString(call.Argument(1)));
        RillValue Items(RillNativeCall call, Func<int, RillValue> item)
        {
            var array = call.NewArray(call.ResultType, names.Length);
            for (var i = 0; i < names.Length; i++)
                call.SetElement(array, i, item(i));
            return array;
        }
    }
}
