using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The other forms of native interface in a library: statics, properties, index signatures, maps,
// the records that cross, and parameters of type 'object'.
public sealed partial class NativeLibraryTests
{
    private const string Shop = """
        /** @namespace Shop */
        export interface Size { width: number; height?: number; kind: "round" | "flat"; tags: string[]; }
        /** @library shop */
        export interface IPart {
            readonly id: string;
            size: Size;
            resize(size: Size, by?: { factor: number }): [string, Size];
        }
        /** @library shop */
        export declare const IPart: { make(size: Size): IPart; total(sizes: SizeMap): number; };
        /** @library shop */
        export type SizeMap = ReadonlyMap<"a" | "b", Size>;
        /** @library shop */
        export type PartMap = ReadonlyMap<string, IPart>;
        /** @library shop */
        export interface Named { readonly [name: string]: Size | undefined; }
        /** @library shop */
        export interface IShop { sizes(): SizeMap; parts(): PartMap; readonly named: Named; }
        /** @library shop */
        export declare const Log: { line(text: string): void; };

        export function grow(part: IPart, size: Size): Size { part.size = size; return part.resize(size, { factor: 2 })[1]; }
        export function sum(sizes: SizeMap): number { return IPart.total(sizes); }
        """;

    // A record is a class of the library's module, for its own calls, the program's, and those of a
    // native interface the program declares.
    // spec: CMP-NATIVE-001(2), CMP-NATIVE-003(1)
    [Fact]
    public async Task AProgramUsesTheStaticsPropertiesMapsAndRecordsOfALibrary()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shop", [], ("kernel.ts", Shop));
        Assert.Equal(["Shop/Size", "kernel.ts/IPart_resize_by"], (await ObjectAsync(library)).Project.NativeRecords.Values
            .Select(static type => (type.Namespace ?? Path.GetFileName(type.Id.File)) + "/" + type.Id.Name).Order(StringComparer.Ordinal));
        var calls = new List<string>();
        using var machine = await LoadAsync([library], """
            import { IPart, Log, grow, sum, type IShop, type Size, type SizeMap } from "Shop/kernel.ts";
            /** @library app */
            export interface IApp { take(size: Size, part: IPart, all: SizeMap): Size; }

            const text = (size: Size): string => `${size.width} ${size.height ?? "-"} ${size.kind} ${size.tags.length}`;
            const part = IPart.make({ width: 1, kind: "round", tags: ["x"] });
            part.size = { width: 3, height: 4, kind: "flat", tags: [] };
            Log.line(part.id + " " + text(part.size));
            const [name, more] = part.resize({ width: 5, kind: "flat", tags: ["y", "z"] });
            Log.line(name + " " + text(more));
            Log.line(text(grow(part, more)));
            const sizes = new Map<"a" | "b", Size>([["b", more]]);
            Log.line(`${IPart.total(sizes)} ${sum(sizes)}`);
            const shop = create<IShop>();
            for (const [key, value] of shop.sizes()) Log.line(key + " " + text(value));
            Log.line(`${shop.sizes().get("b")?.width} ${shop.parts().get("p")?.id} ${shop.parts().get("q")?.id} ${sum(shop.sizes())}`);
            Log.line(`${shop.named["seven"]?.width} ${shop.named["none"]?.width}`);
            Log.line(text(create<IApp>().take(more, part, sizes)));
            """, machine => RegisterShop(machine, calls));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        const string more = "Shop.Size{width=5, height=null, kind='flat', tags=['y', 'z']}";
        Assert.Equal([
            "make(Shop.Size{width=1, height=null, kind='round', tags=['x']})",
            "set:size(Shop.Size{width=3, height=4, kind='flat', tags=[]})",
            "= part1 7 - round 0",
            "resize(Shop.Size{width=5, height=null, kind='flat', tags=['y', 'z']}, null)",
            "= part1 5 - flat 2",
            $"set:size({more})",
            $"resize({more}, kernel.ts.IPart_resize_by{{factor=2}})",
            "= 5 - flat 2",
            $"fromEntries([['b', {more}]])", "total(host 9)", $"fromEntries([['b', {more}]])", "total(host 9)",
            "= 1 1",
            "= a 7 - round 0", "= b 8 - round 0",
            "total(host 3)", "= 8 part5 undefined 1",
            "= 7 undefined",
            $"fromEntries([['b', {more}]])", $"take({more}, host 1, host 9)",
            "= 5 - flat 2",
        ], calls);
    }

    // The records of a native interface the library declares and never calls are exported with their fields.
    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task ALibraryNeedNotCallTheInterfacesItDeclares()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("kernel.ts", """
            export interface E { readonly faces: readonly string[]; }
            export interface M { sizes?: number[]; byName: Record<string, number>; pair: [string, number | null] | null; deep: readonly (readonly M[])[]; on?: boolean; }
            /** @library shapes */
            export interface IS { f(a: E): number; g(m: M): M; }
            """));
        Assert.Equal(["E: faces", "M: sizes byName pair deep on"], (await ObjectAsync(library)).Project.NativeRecords.Values
            .Select(static type => $"{type.Id.Name}: {string.Join(' ', type.Fields.Select(static field => field.Name))}").Order(StringComparer.Ordinal));
        var calls = new List<string>();
        using var machine = await LoadAsync([library], """
            import type { IS } from "Shapes/kernel.ts";
            const host = create<IS>();
            host.f({ faces: ["a", "b"] });
            host.g({ byName: { x: 1 }, pair: ["p", null], deep: [[]], sizes: [3] });
            """, machine =>
        {
            var shapes = new RillNativeLibrary("shapes", 1);
            shapes.Interface("IS", create: call => call.Return(call.NewHost(call.ResultType, 1)))
                .Method("IS.f", call => { calls.Add(NativeCrossingTests.Show(call, call.Argument(1), call.ArgumentType(1))); call.Return(RillValue.FromDouble(1)); })
                .Method("IS.g", call => { calls.Add(NativeCrossingTests.Show(call, call.Argument(1), call.ArgumentType(1))); call.Return(call.Argument(1)); });
            machine.RegisterNatives(shapes, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["kernel.ts.E{faces=['a', 'b']}", "kernel.ts.M{sizes=[3], byName=[['x', 1]], pair=['p', null], deep=[[]], on=null}"], calls);
    }

    // The program makes the copy, of the library's own records, and asks the host for the conversion.
    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task AProgramGivesALibrarysInterfaceEntries()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("kernel.ts", """
            export interface Size { readonly w: number }
            export interface Text { readonly text: string }
            /** @library shapes */
            export interface Arguments { readonly [name: string]: number | Size | Text | undefined }
            /** @library shapes */
            export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number | Size | Text])[]): Arguments; };
            /** @library shapes */
            export declare const Generators: { compose(args: Arguments, more?: Arguments): void; };
            """));
        Assert.DoesNotContain((await ObjectAsync(library)).Project.NativeCalls.Values, static native => native.Symbol == "Arguments.fromEntries");
        var calls = new List<string>();
        using var machine = await LoadAsync([library], """
            import { Generators, type Size } from "Shapes/kernel.ts";
            const size: Size = { w: 2 };
            const sizes: Record<string, Size> = { a: size };
            Generators.compose({ length: 10, size, text: { text: "t" } });
            Generators.compose(sizes, { b: size.w });
            """, machine =>
        {
            var shapes = new RillNativeLibrary("shapes", 1);
            shapes.Interface("Arguments").Method("Arguments.fromEntries", call =>
            {
                calls.Add(NativeCrossingTests.Show(call, call.Argument(0), call.ArgumentType(0)));
                call.Return(call.NewHost(call.ResultType, (ulong)calls.Count));
            });
            shapes.Interface("Generators").Method("Generators.compose", call => calls.Add($"compose {call.HostId(call.Argument(0))}"));
            machine.RegisterNatives(shapes, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "[['length', 10], ['size', kernel.ts.Size{w=2}], ['text', kernel.ts.Text{text='t'}]]", "compose 1",
            "[['a', kernel.ts.Size{w=2}]]", "[['b', 2]]", "compose 3",
        ], calls);
    }

    // A library's ordinary functions take the entries, through overloads whose implementation tells them from a record.
    [Fact]
    public async Task AProgramCallsALibrarysOverloadsWithALiteral()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sample", [], ("generators.ts", """
            /** @library sample.kernel
             * @version 1
             * @grants model */
            export interface Expr { text(): string; }
            /** @library sample.kernel
             * @version 1
             * @grants model */
            export declare const Expr: { of(value: number): Expr; };
            /** @library sample.kernel */
            export declare const Log: { note(text: string): void };
            export type GeneratorArgument = Expr | number | string | boolean;
            /** @library sample.kernel
             * @version 1
             * @grants model */
            export interface GeneratorArguments { readonly [input: string]: GeneratorArgument | undefined; }
            /** @library sample.kernel
             * @version 1
             * @grants model */
            export declare const GeneratorArguments: { fromEntries(entries: readonly (readonly [string, GeneratorArgument])[]): GeneratorArguments };
            export interface CatalogueRowRef { readonly catalogue: string; readonly key: string; readonly rowDigest: string }
            export interface PartProvider { readonly name: string; build(): number }
            function isRow(value: GeneratorArguments | CatalogueRowRef): value is CatalogueRowRef { return 'catalogue' in value && 'rowDigest' in value; }
            export function describe(value: GeneratorArguments | CatalogueRowRef | undefined): string {
                if (value === undefined) return "nothing";
                if (isRow(value)) return `row ${value.catalogue}/${value.key}`;
                const length = value.length;
                return `length ${typeof length === 'number' ? length : -1}, style ${value['end style'] === 'square'}`;
            }
            export class Composer {
                compose(id: string, provider: PartProvider, args?: GeneratorArguments): Promise<string>;
                compose(provider: PartProvider, args?: GeneratorArguments, row?: CatalogueRowRef): Promise<string>;
                async compose(first: string | PartProvider, second?: PartProvider | GeneratorArguments, third?: GeneratorArguments | CatalogueRowRef): Promise<string> {
                    if (typeof first === 'string') return `${first}: ${describe(third)}`;
                    return `${first.name}: ${second === undefined ? "none" : describe(second as GeneratorArguments)}, ${describe(third)}`;
                }
            }
            export const Generators = new Composer();
            """));
        Assert.DoesNotContain((await ObjectAsync(library)).Project.NativeCalls.Values, static native => native.Symbol.EndsWith("fromEntries", StringComparison.Ordinal));
        var (calls, lines) = (new List<string>(), new List<string>());
        using var machine = await LoadAsync([library], """
            import { Expr, Generators, Log, describe, type PartProvider } from "Sample/generators.ts";
            const rod: PartProvider = { name: "rod", build: () => 1 };
            async function main(): Promise<void> {
                Log.note(await Generators.compose(rod, { length: 10 }));
                Log.note(await Generators.compose('left', rod, { length: 10, 'end style': 'square', drilled: true }));
                Log.note(await Generators.compose(rod, { width: Expr.of(3), none: undefined }, { catalogue: "bolts", key: "m6", rowDigest: "d" }));
                Log.note(await Generators.compose(rod));
                Log.note(describe({ catalogue: "bolts", length: 2 }));
            }
            await main();
            """, machine =>
        {
            var made = new List<Dictionary<string, object>>();
            var kernel = new RillNativeLibrary("sample.kernel", 1, "model");
            kernel.Interface("Log").Method("Log.note", call => lines.Add(call.ReadString(call.Argument(0))!));
            kernel.Interface("Expr", requiredRights: 1).Method("Expr.of", call => call.Return(call.NewHost(call.ResultType, 1000)));
            kernel.Interface("GeneratorArguments", requiredRights: 1)
                .Method("GeneratorArguments.fromEntries", call =>
                {
                    calls.Add(NativeCrossingTests.Show(call, call.Argument(0), call.ArgumentType(0)));
                    var pair = call.Types.Items(call.ArgumentType(0))[0];
                    var values = call.Types.Items(pair)[1];
                    var bag = new Dictionary<string, object>();
                    for (var at = 0; at < call.Length(call.Argument(0)); at++)
                    {
                        var entry = call.Element(call.Argument(0), at);
                        var value = call.Field(entry, pair, 1);
                        switch (call.Types.Kind(call.Types.Items(values)[call.Member(value, values)]))
                        {
                            case RillTypeKind.F64: bag[call.ReadString(call.Field(entry, pair, 0))!] = call.Unbox(value).AsDouble(); break;
                            case RillTypeKind.String: bag[call.ReadString(call.Field(entry, pair, 0))!] = call.ReadString(value)!; break;
                        }
                    }
                    made.Add(bag);
                    call.Return(call.NewHost(call.ResultType, (ulong)made.Count));
                })
                .Method("GeneratorArguments.get", call => call.Return(made[(int)call.HostId(call.Argument(0)) - 1].GetValueOrDefault(call.ReadString(call.Argument(1))!) switch
                {
                    double number => call.Box(call.Types.Items(call.ResultType).Single(type => call.Types.Kind(type) == RillTypeKind.F64), RillValue.FromDouble(number)),
                    string text => call.NewString(text),
                    _ => RillValue.FromInt32(0),
                }));
            machine.RegisterNatives(kernel, 1);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "[['length', 10]]", "[['length', 10], ['end style', 'square'], ['drilled', True]]", "[['width', host 1000]]", "[['catalogue', 'bolts'], ['length', 2]]",
        ], calls);
        Assert.Equal(["rod: length 10, style false, nothing", "left: length 10, style true", "rod: length -1, style false, row bolts/m6", "rod: none, nothing", "length 2, style false"], lines);
    }

    // A union's records are the library's too, wherever in a declared type the union is.
    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task ALibraryExportsTheRecordsOnlyAUnionReaches()
    {
        const string source = """
            export interface Bad { readonly ok: false; readonly code: string }
            export interface Good { readonly ok: true; readonly value: number; readonly next?: Deep | Flat }
            export interface Deep { readonly deep: readonly (Leaf | string)[] }
            export interface Flat { readonly flat: number }
            export interface Leaf { readonly leaf: number }
            export interface Red { readonly red: number }
            export interface Blue { readonly blue: number }
            /** @library shapes */
            export declare const K: { evaluate(t: string): Good | Bad; all(items: readonly (Good | Bad)[]): void; };
            /** @library shapes */
            export type Paints = ReadonlyMap<string, Red | Blue>;
            """;
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("kernel.ts", source));
        var unit = await ObjectAsync(library);
        Assert.Equal(["Bad", "Blue", "Deep", "Flat", "Good", "Leaf", "Red"], unit.Project.NativeRecords.Values
            .Select(static type => type.Id.Name).Order(StringComparer.Ordinal));
        // The declarations alone: no code is written for them.
        Assert.Empty(unit.Project.NativeCalls);
        var calls = new List<string>();
        using var machine = await LoadAsync([library], """
            import { K } from "Shapes/kernel.ts";
            const r = K.evaluate("1");
            K.all([r, { ok: false, code: r.ok ? `${r.value}` : r.code }, { ok: true, value: 2, next: { deep: ["x", { leaf: 3 }] } }]);
            """, machine =>
        {
            var shapes = new RillNativeLibrary("shapes", 1);
            shapes.Interface("K")
                .Method("K.evaluate", call =>
                {
                    var good = call.Types.Items(call.ResultType).Single(type => call.Types.Name(type).EndsWith("Good", StringComparison.Ordinal));
                    var made = call.NewRecord(good);
                    call.SetField(made, good, 0, RillValue.FromBoolean(true));
                    call.SetField(made, good, 1, RillValue.FromDouble(7));
                    call.Return(made);
                })
                .Method("K.all", call => calls.Add(NativeCrossingTests.Show(call, call.Argument(0), call.ArgumentType(0))));
            machine.RegisterNatives(shapes, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["[kernel.ts.Good{ok=True, value=7, next=null}, kernel.ts.Bad{ok=False, code='7'}, kernel.ts.Good{ok=True, value=2, next=kernel.ts.Deep{deep=['x', kernel.ts.Leaf{leaf=3}]}}]"], calls);
    }

    // A library's declarations have no comment of the file: each declaration states its namespace.
    [Fact]
    public async Task ALibrarysFileStatesItsNamespace()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("kernel.ts", """
            /** @namespace Sample */

            export interface E { readonly faces: readonly string[]; }
            /** @namespace Own */
            export interface F { readonly e: E; }
            /** @library shapes */
            export interface IS { f(a: F): E; }
            """));
        var objectFile = (await ObjectAsync(library)).Project;
        Assert.Equal(["Own.F", "Sample.E", "Sample.IS"], objectFile.NativeRecords.Values.Select(type => type.Namespace + "." + type.Id.Name)
            .Concat(objectFile.LocalNatives.Values.Select(type => type.Contract.Namespace + "." + type.Id.Name)).Order(StringComparer.Ordinal));
        var calls = new List<string>();
        using var machine = await LoadAsync([library], """
            import type { IS } from "Shapes/kernel.ts";
            create<IS>().f({ e: { faces: ["a"] } });
            """, machine =>
        {
            var shapes = new RillNativeLibrary("shapes", 1);
            shapes.Interface("IS", create: call => call.Return(call.NewHost(call.ResultType, 1)))
                .Method("IS.f", call =>
                {
                    calls.Add(NativeCrossingTests.Show(call, call.Argument(1), call.ArgumentType(1)));
                    var made = call.NewRecord(call.ResultType);
                    call.SetField(made, call.ResultType, 0, call.NewArray(call.Types.Items(call.ResultType)[0], 0));
                    call.Return(made);
                });
            machine.RegisterNatives(shapes, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["Own.F{e=Sample.E{faces=['a']}}"], calls);
    }

    private static void RegisterShop(RillMachine machine, List<string> calls)
    {
        var shop = new RillNativeLibrary("shop", 1);
        shop.Interface("IPart")
            .Method("IPart.make", call => { Note("make", call, 0); call.Return(call.NewHost(call.ResultType, 1)); })
            .Method("IPart.total", call => { Note("total", call, 0); call.Return(RillValue.FromDouble(1)); })
            .Method("IPart.id", call => call.Return(call.NewString($"part{call.HostId(call.Argument(0))}")))
            .Method("IPart.size", call => call.Return(Size(call, call.ResultType, 7)))
            .Method("IPart.set:size", call => Note("set:size", call, 1))
            .Method("IPart.resize", call =>
            {
                Note("resize", call, 1);
                var pair = call.NewRecord(call.ResultType);
                call.SetField(pair, call.ResultType, 0, call.NewString("part1"));
                call.SetField(pair, call.ResultType, 1, NativeCrossingTests.Copy(call, call.Argument(1), call.ArgumentType(1), call.Types.Items(call.ResultType)[1]));
                call.Return(pair);
            });
        shop.Interface("Log").Method("Log.line", call => calls.Add("= " + call.ReadString(call.Argument(0))));
        shop.Interface("IShop", create: call => call.Return(call.NewHost(call.ResultType, 2)))
            .Method("IShop.sizes", call => call.Return(call.NewHost(call.ResultType, 3)))
            .Method("IShop.parts", call => call.Return(call.NewHost(call.ResultType, 4)))
            .Method("IShop.named", call => call.Return(call.NewHost(call.ResultType, 6)));
        shop.Interface("Named").Method("Named.get", call => call.Return(Key(call) == "seven" ? Size(call, call.ResultType, 7) : RillValue.FromInt32(0)));
        shop.Interface("PartMap").Method("PartMap.get", call => call.Return(Key(call) == "p" ? call.NewHost(call.ResultType, 5) : RillValue.FromInt32(0)));
        shop.Interface("SizeMap")
            .Method("SizeMap.fromEntries", call => { Note("fromEntries", call, 0); call.Return(call.NewHost(call.ResultType, 9)); })
            .Method("SizeMap.keys", call =>
            {
                var keys = call.NewArray(call.ResultType, 2);
                call.SetElement(keys, 0, call.NewString("a"));
                call.SetElement(keys, 1, call.NewString("b"));
                call.Return(keys);
            })
            .Method("SizeMap.get", call => call.Return(Size(call, call.ResultType, Key(call) == "a" ? 7 : 8)));
        machine.RegisterNatives(shop, 0);
        var app = new RillNativeLibrary("app", 1);
        app.Interface("IApp", create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IApp.take", call => { Note("take", call, 1); call.Return(NativeCrossingTests.Copy(call, call.Argument(1), call.ArgumentType(1), call.ResultType)); });
        machine.RegisterNatives(app, 0);

        void Note(string name, RillNativeCall call, int first) => calls.Add(name + "(" +
            string.Join(", ", Enumerable.Range(first, call.ArgumentCount - first).Select(at => NativeCrossingTests.Show(call, call.Argument(at), call.ArgumentType(at)))) + ")");

        static string Key(RillNativeCall call) => call.ReadString(call.Argument(1))!;

        static RillValue Size(RillNativeCall call, RillType type, double width)
        {
            var size = call.NewRecord(type);
            call.SetField(size, type, 0, RillValue.FromDouble(width));
            call.SetField(size, type, 2, call.NewString("round"));
            call.SetField(size, type, 3, call.NewArray(call.Types.Items(type)[3], 0));
            return size;
        }
    }

    // The host reads an object by the fields its own module describes, and only that module can.
    // spec: CMP-NATIVE-003(1), VM-NATIVE-002(2)
    [Fact]
    public async Task AnObjectMadeInTheProgramIsDescribedForALibrarysNative()
    {
        var values = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Values", [], ("values.ts", """
            /** @library test.values */
            export declare const Values: { show(values: object): void; };
            export interface Item { width: number; name: string; size?: { x: number } }
            export function show(item: Item): void { Values.show(item); }
            export function showAny(values: object): void { Values.show(values); }
            """));
        var wrapper = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Wrapper", [values], ("wrapper.ts", """
            import { show, type Item } from "Values/values.ts";
            export function wrapped(item: Item): void { show(item); show({ width: 1, name: "own" }); }
            """));
        var lines = new List<string>();
        using var machine = await LoadAsync([values, wrapper], """
            import { wrapped } from "Wrapper/wrapper.ts";
            import { showAny } from "Values/values.ts";
            wrapped({ width: 40, name: "lid", size: { x: 1 } });
            showAny({ any: "field" });
            """, machine =>
        {
            var library = new RillNativeLibrary("test.values", 1);
            library.Interface("Values").Method("Values.show", call => lines.Add(Describe(call, call.Argument(0))));
            machine.RegisterNatives(library, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["width=40, name='lid', size={x=1}",  "width=1, name='own', size={}", "any='field'"], lines);

        static string Describe(RillNativeCall call, RillValue value)
        {
            if (value.IsNull)
                return "";
            var type = call.TypeOf(value);
            if (type == RillType.None)
                throw new RillNativeException("not a plain object");
            return string.Join(", ", call.Types.Items(type).Select((field, at) => $"{call.Types.FieldName(type, at)}=" +
                (call.Types.Kind(field) is RillTypeKind.F64 or RillTypeKind.String ? NativeCrossingTests.Show(call, call.Field(value, type, at), field) : $"{{{Describe(call, call.Field(value, type, at))}}}")));
        }
    }

    // One module can declare the natives of several host libraries, and an isolate that is granted
    // some of them loads it. A call of another traps there.
    // spec: VM-NATIVE-001(3)
    [Fact]
    public async Task AnIsolateGrantedOneLibraryLoadsAModuleThatDeclaresTwo()
    {
        var natives = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Natives", [], ("natives.ts", """
            /** @library test.first
             * @grants use */
            export declare const First: { name(): string; line(text: string): void; };
            /** @library test.second
             * @grants use */
            export declare const Second: { name(): string; };
            export function first(): string { return First.name(); }
            export function second(): string { return Second.name(); }
            """));
        var lines = new List<string>();
        using var machine = await LoadAsync([natives], """
            import { First, first, second } from "Natives/natives.ts";
            First.line(second());
            First.line(runIsolated(() => first(), { grants: ["test.first"] }));
            try {
                runIsolated(() => second(), { grants: ["test.first"] });
            } catch (error) {
                First.line((error as Error).message);
            }
            """, machine =>
        {
            var one = new RillNativeLibrary("test.first", 1, "use");
            one.Interface("First", requiredRights: 1).Method("First.name", call => call.Return(call.NewString("first"))).Method("First.line", call => lines.Add(call.ReadString(call.Argument(0))!));
            var two = new RillNativeLibrary("test.second", 1, "use");
            two.Interface("Second", requiredRights: 1).Method("Second.name", call => call.Return(call.NewString("second")));
            machine.RegisterNatives(one, 1);
            machine.RegisterNatives(two, 1);
            machine.GrantRoot(5, ServiceRights.Invoke | ServiceRights.Delegate);   // spawn
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["second", "first"], lines.Take(2));
        Assert.Equal("Second.name: isolate lacks the native grant for 'test.second'", Assert.Single(lines.Skip(2)));
    }

    // The object declaring the map, the object accepting the map, and the
    // application supplying the host handle can all be separate.
    [Fact]
    public async Task AHostMapReachesAWrapperCompiledWithTheImportedAlias()
    {
        var shop = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shop", [], ("kernel.ts", Shop));
        var wrapper = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Wrapper", [shop], ("sum.ts", """
            import { IPart, type SizeMap } from "Shop/kernel.ts";
            export function sum(sizes: SizeMap): number { return IPart.total(sizes) + (sizes.get("a")?.width ?? 0); }
            """));
        var calls = new List<string>();
        using var machine = await LoadAsync([shop, wrapper], """
            import { Log, type IShop } from "Shop/kernel.ts";
            import { sum } from "Wrapper/sum.ts";
            Log.line(String(sum(create<IShop>().sizes())));
            """, machine => RegisterShop(machine, calls));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["total(host 3)", "= 8"], calls);
    }

    // Without the alias a library's ReadonlyMap is its own table, which the host's map is not.
    [Fact]
    public async Task AHostsMapDoesNotReachALibraryThatDoesNotKnowIt()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sums", [], ("sum.ts", "export function sum(sizes: ReadonlyMap<string, number>): number { let all = 0; for (const [, size] of sizes) all += size; return all; }"));
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", """
            import { sum } from "Sums/sum.ts";
            /** @library maps */
            export type Sizes = ReadonlyMap<string, number>;
            /** @library maps */
            export declare const Maps: { sizes(): Sizes; };
            sum(new Map([["a", 1]]));
            sum(new Map(Maps.sizes()));
            sum(Maps.sizes());
            """));
        Assert.Contains("passing a value of type 'Sizes', which may be the host's map", Assert.Single(TypeScriptProjects.Messages(compiled)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReferenceToAnotherFileDoesNotImplyTheHostMapLayout()
    {
        var maps = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Maps", [], ("api.ts", """
            /** @library maps */
            export type Sizes = ReadonlyMap<string, number>;
            /** @library maps */
            export declare const Maps: { sizes(): Sizes; };
            """), ("math.ts", "export function twice(x: number): number { return 2 * x; }"));
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Sums", [maps], ("sum.ts", """
            import { twice } from "Maps/math.ts";
            export function sum(sizes: ReadonlyMap<string, number>): number { return twice(sizes.size); }
            """));
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts",
            [maps.Module, library.Module], ("app.ts", """
                import { Maps } from "Maps/api.ts";
                import { sum } from "Sums/sum.ts";
                sum(Maps.sizes());
                """));
        Assert.Null(app.Image);
        Assert.Contains("passing a value of type 'Sizes', which may be the host's map",
            Assert.Single(TypeScriptProjects.Messages(app)), StringComparison.Ordinal);
    }

    // Two maps of one key and value type are one type, whichever projects declare them.
    [Fact]
    public async Task TwoLibrariesCannotDeclareOneMap()
    {
        const string text = "/** @library maps */\nexport type Sizes = ReadonlyMap<string, number>;";
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "First", [], ("a.ts", text));
        var second = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Second", [], ("b.ts", text));
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [first.Module, second.Module], ("app.ts", """
            import type { Sizes } from "First/a.ts";
            import type { Sizes as Others } from "Second/b.ts";
            export function f(sizes: Sizes, others: Others): number { return sizes.size + others.size; }
            """));
        Assert.Contains(compiled.Diagnostics.Items, static d => d.Message.Contains("have one key type and one value type", StringComparison.Ordinal));
    }
}
