using System.Globalization;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The types that cross a native call: the host is told what a Caldril module of
// the same contract tells it, and a structure is copied in both directions.
public sealed class NativeCrossingTests
{
    private const string Host = "/** @library test.host\n * @namespace N */\nexport interface IHost ";
    private const string Logging = "/** @library test.host\n * @namespace N */\nexport interface ILog { note(text: string): void; }\n" +
        "/** @library test.host\n * @namespace N */\nexport interface IHost extends ILog ";
    private const string Open = """
        const host = create<IHost>();
        function print(...parts: (string | number | boolean)[]): void { host.note(parts.map(part => `${part}`).join(" ")); }

        """;

    private const string Records = """
        /** @namespace N */
        interface Named { readonly name: string; note?: string }
        /** @namespace N */
        interface Point { x: number; y: number }
        /** @namespace N */
        type Style = { width?: number; dash: boolean | null; kind: 'solid' | 'dashed' };
        /** @namespace N */
        interface Part extends Named {
            at: Point;
            style?: Style;
            path: Point[];
            tags: readonly string[];
            children: Part[];
            owner?: IHost;
        }

        """;

    // spec: CMP-NATIVE-001(4), CMP-NATIVE-003(1), CMP-NATIVE-003(3)
    [Fact]
    public async Task RecordsAreTheOnesARillModuleTells()
    {
        await SameContractAsync(Records + Host + """
            {
                part(part: Part, named: Named | undefined): Part;
                find(kind: 'solid' | 'dashed'): number | undefined;
                ratios(values: number[]): boolean[] | null;
                unused(point: Unused): void;
            }
            interface Unused { z: number }
            export function use(host: IHost, part: Part): void { host.part(part, part); host.find('solid'); host.ratios([1]); }
            """, "CrossingRecords");
    }

    [Fact]
    public async Task ARecordIsCopiedToTheHostAndBack()
    {
        await RunAsync(Records + Logging + "{ part(part: Part): Part; }\n" + Open + """
            const point = { x: 1, y: 2 };
            const leaf: Part = { name: "leaf", at: point, path: [], tags: [], children: [] };
            const part: Part = {
                name: "root", note: "n", at: point, style: { width: 0.5, dash: null, kind: 'dashed' }, path: [point, point],
                tags: ["a", "b"], children: [leaf], owner: host,
            };
            const back = host.part(part);
            const first = back.path.at(0);
            const child = back.children.at(0);
            if (first === undefined || child === undefined) throw new Error("incomplete part");
            first.x = 9;
            child.tags;
            print(back.name, back.note ?? "-", back.at.x, back.style?.width ?? -1, back.style?.dash == null, back.style?.kind ?? "-");
            print(back.path.length, first.x, point.x, back.tags.join("+"));
            print(child.name, child.style === undefined, back.owner === host, back === part);
            """, [
            "part(N.Part{name='root', note='n', at=N.Point{x=1, y=2}, style=N.Style{width=0.5, dash=null, kind='dashed'}, " +
                "path=[N.Point{x=1, y=2}, N.Point{x=1, y=2}], tags=['a', 'b'], " +
                "children=[N.Part{name='leaf', note=null, at=N.Point{x=1, y=2}, style=null, path=[], tags=[], children=[], owner=null}], owner=host 1})",
        ], "root n 1 0.5 true dashed\n2 9 1 a+b\nleaf true true false\n");
    }

    [Fact]
    public async Task ArraysOfUnionsAndOfArraysCross()
    {
        await RunAsync("/** @namespace N */ interface Gaps { kinds: ('a' | 1)[]; rows: boolean[][] }\n" + Logging + "{ take(gaps: Gaps): Gaps; }\n" + Open + """
            const back = host.take({ kinds: ['a', 1], rows: [[true], []] });
            print(back.kinds.length, back.rows.at(0)?.length ?? -1, back.rows.at(1)?.length ?? -1);
            """, ["take(N.Gaps{kinds=['a', 1], rows=[[True], []]})"], "2 1 0\n");
    }

    // CMP-NATIVE-003. A readonly view can read a narrower array, or be absent altogether.
    [Fact]
    public async Task AbsentReadonlyRecordArraysCrossBothWays()
    {
        await RunAsync("""
            /** @namespace N */
            interface Row { x: number }
            /** @namespace N */
            interface Options { rows?: readonly Row[]; a: readonly Row[] | null; b: readonly Row[] | undefined; child?: Row }

            """ + Logging + "{ take(options?: Options): Options; }\n" + Open + """
            const back = host.take({ a: null, b: undefined });
            print(back.rows === undefined, back.a === null, back.b === undefined, back.child === undefined);
            """, ["take(N.Options{rows=null, a=null, b=null, child=null})"], "true true true true\n");
    }

    [Fact]
    public async Task ARequiredReadonlyArrayCannotBeSuppliedByAnUncheckedAssertion()
    {
        var compiled = await Toolchain.CompileAsync("""
            interface Row { x: number }
            interface Options { rows: readonly Row[] }

            """ + Logging + "{ take(options: Options): void; }\n" + Open + """
            const options = {} as Options;
            host.take(options);
            """);
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d =>
            d.Message.Contains("Asserting an object type without a distinguishing tag", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AbsentNativeMapFieldCrossesBothWays()
    {
        await RunAsync("""
            /** @library test.host
             * @namespace N */
            export type Sizes = ReadonlyMap<string, number>;
            /** @namespace N */
            interface Options { sizes?: Sizes }

            """ + Logging + "{ take(options: Options): Options; }\n" + Open + """
            print(host.take({}).sizes === undefined);
            """, ["take(N.Options{sizes=null})"], "true\n");
    }

    // The host has one absent value: a field left out, one set to undefined, and null arrive alike.
    [Fact]
    public async Task AMissingFieldAndAnExplicitUndefinedAreOneAbsentValue()
    {
        await RunAsync("""
            /** @namespace N */
            interface A { x?: number; y: number | undefined; z: string | null }

            """ + Logging + "{ take(a: A): A; }\n" + Open + """
            const missing = host.take({ y: undefined, z: null });
            const given = host.take({ x: undefined, y: undefined, z: null });
            print(missing.x === undefined, given.x === undefined, given.y === undefined, given.z === null);
            """, ["take(N.A{x=null, y=null, z=null})", "take(N.A{x=null, y=null, z=null})"], "true true true true\n");
    }

    // Every argument is evaluated before the first is copied, and the host's copy is its own.
    [Fact]
    public async Task ACopyIsMadeAtTheCall()
    {
        await RunAsync(Logging + "{ add(first: number[], second: number): number[]; }\n" + Open + """
            const list = [1, 2];
            function change(): number { list[0] = 5; return 3; }
            const back = host.add(list, change());
            back[1] = 8;
            print(list.join(), back.join());
            """, ["add([5, 2], 3)"], "5,2 5,8\n", TestLevel.Level3);
    }

    private const string Unions = """
        /** @namespace N */
        interface Circle { kind: 'circle'; radius: number }
        /** @namespace N */
        interface Box { kind: 'box'; width: number; height?: number }
        /** @namespace N */
        interface ById { id: string }
        /** @namespace N */
        interface ByIndex { index: number }
        type Expr = Circle | number | string;

        """;

    [Fact]
    public async Task UnionsAreTheOnesARillModuleTells()
    {
        await SameContractAsync(Unions + Host + """
            {
                shape(shape: Circle | Box): Box | Circle | undefined;
                find(by: ById | ByIndex): boolean;
                eval(expr: Expr): number | string | boolean;
                either(value: 'on' | 'off' | number): number[] | string;
            }
            export function use(host: IHost, circle: Circle): void { host.shape(circle); host.find({ id: "" }); host.eval(1); host.either('on'); }
            """, "CrossingUnions");
    }

    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task AHandleBesideARecordIsTheUnionARillModuleTells()
    {
        await SameContractAsync(Unions + Host + """
            { pick(value: IHost | ById | undefined): (IHost | ById)[]; }
            export function use(host: IHost): void { host.pick(host); }
            """, "CrossingHandle");
    }

    [Fact]
    public async Task AUnionsValueIsCopiedAsItsMember()
    {
        await RunAsync(Unions + Logging + """
            {
                shape(shape: Circle | Box | null): Circle | Box | null;
                find(by: ById | ByIndex): ById | ByIndex;
                eval(expr: Expr): Expr;
                list(items: (Expr | boolean)[]): (Expr | boolean)[];
                either(value: number[] | 'on' | 'off'): number[] | 'on' | 'off';
            }

            """ + Open + """
            function show(shape: Circle | Box | null): string {
                return shape === null ? "none" : shape.kind === 'circle' ? `circle ${shape.radius}` : `box ${shape.width} ${shape.height ?? "-"}`;
            }
            print(show(host.shape({ kind: 'circle', radius: 2 })), show(host.shape({ kind: 'box', width: 3 })), show(host.shape(null)));
            const byId = host.find({ id: "a" });
            const byIndex = host.find({ index: 4 });
            print('id' in byId ? byId.id : "?", 'index' in byIndex ? byIndex.index : -1);
            const text = host.eval("t");
            const nested = host.eval({ kind: 'circle', radius: 1 });
            print(typeof text === 'string' ? text : "?", typeof nested === 'object' ? nested.radius : -1);
            print(host.list([1, "b", true, { kind: 'circle', radius: 7 }]).map(item => typeof item).join());
            const on = host.either('on');
            const many = host.either([1, 2]);
            print(on === 'on', typeof many === 'object' ? many.length : -1);
            """, [
            "shape(N.Circle{kind='circle', radius=2})", "shape(N.Box{kind='box', width=3, height=null})", "shape(null)",
            "find(N.ById{id='a'})", "find(N.ByIndex{index=4})", "eval('t')", "eval(N.Circle{kind='circle', radius=1})",
            "list([1, 'b', True, N.Circle{kind='circle', radius=7}])", "either('on')", "either([1, 2])",
        ], "circle 2 box 3 - none\na 4\nt 1\nnumber,string,boolean,object\ntrue 2\n");
    }

    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task TuplesAreTheOnesARillModuleTells()
    {
        await SameContractAsync("/** @namespace N */ interface Point { x: number }\n" + Host + """
            { pair(pair: [string, number | undefined]): [Point, ('a' | 'b')[]]; plain(value: readonly [number, boolean, Point | null]): void; }
            export function use(host: IHost, point: Point): void { host.pair(["", 1]); host.plain([1, true, point]); }
            """, "CrossingTuples");
    }

    // The contract tells a choice from a string, but both tuples are stored alike and are one class,
    // whose witness says what is stored, in whichever order they are met.
    [Theory]
    [InlineData("choice", "['a' | 'b', number]", "text", "[string, number]")]
    [InlineData("text", "[string, number]", "choice", "['a' | 'b', number]")]
    public async Task TuplesStoredAlikeHaveOneWitness(string first, string firstType, string second, string secondType)
    {
        var compiled = await Toolchain.CompileAsync(Host + $"{{ {first}(value: {firstType}): void; {second}(value: {secondType}): void; }}\nexport function use(host: IHost): void {{ host.{first}(['a', 1]); host.{second}(['b', 2]); }}");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.StartsWith("BuiltIn { Kind = String }", NativeInterfaceTests.Text(Assert.Single(compiled.Image!.NativeTypes).Fields[0].Type), StringComparison.Ordinal);
        await RunAsync(Logging + $"{{ {first}(value: {firstType}): {firstType}; {second}(value: {secondType}): {secondType}; }}\n" + Open +
            $"""print(host.{first}(["a", 1])[0], host.{second}(["b", 2])[1]);""", [$"{first}(['a', 1])", $"{second}(['b', 2])"], "a 2\n");
    }

    // A string-keyed record is its entries: what Object.entries gives, in the same order.
    [Fact]
    public async Task AStringKeyedRecordIsAnArrayOfItsEntries()
    {
        await SameContractAsync(Host + """
            { all(values: Readonly<Record<string, number>>): Record<string, string[]> | null; }
            export function use(host: IHost): void { host.all({}); }
            """, "CrossingEntries");
    }

    [Fact]
    public async Task TuplesAndStringKeyedRecordsAreCopied()
    {
        await RunAsync("""
            /** @namespace N */
            interface Point { x: number }
            /** @namespace N */
            interface Table { rows: Record<string, Point>; extra?: Readonly<{ [key: string]: number | null }> }

            """ + Logging + """
            {
                pair(pair: [string, number | undefined, Point]): [string, number | undefined, Point];
                pairs(pairs: [number, boolean][]): [number, boolean][];
                gaps(gaps: (number | null)[]): (number | null)[];
                table(table: Table): Table;
            }

            """ + Open + """
            const pair: [string, number | undefined, Point] = ["a", 1, { x: 2 }];
            const back = host.pair(pair);
            back[0] = "changed";
            print(pair[0], back[0], back[1] ?? -1, back[2].x, host.pair(["b", undefined, { x: 3 }])[1] === undefined);
            print(host.pairs([[1, true], [2, false]]).map(([n, b]) => `${n}${b}`).join());
            const gaps = host.gaps([1, null, 3]);
            print(gaps.length, gaps[0] ?? -1, gaps[1] === null);
            const table = host.table({ rows: { b: { x: 1 }, a: { x: 2 } }, extra: { n: null, one: 1 } });
            print(Object.keys(table.rows).join(), table.rows["a"]?.x ?? -1, table.extra?.["n"] == null, table.extra?.["one"] ?? -1);
            print(Object.keys(host.table({ rows: {} }).rows).length);
            """, [
            "pair(['a', 1, N.Point{x=2}])", "pair(['b', null, N.Point{x=3}])", "pairs([[1, True], [2, False]])", "gaps([1, null, 3])",
            "table(N.Table{rows=[['b', N.Point{x=1}], ['a', N.Point{x=2}]], extra=[['n', null], ['one', 1]]})", "table(N.Table{rows=[], extra=null})",
        ], "a changed 1 2 true\n1true,2false\n3 1 true\nb,a 2 true 1\n0\n");
    }

    [Fact]
    public async Task ARepeatedKeyTraps()
    {
        using var machine = await LoadAsync(Logging + "{ get(): Record<string, number>; }\n" + Open + "host.get();", [], (call, _) =>
        {
            var entries = call.NewArray(call.ResultType, 2);
            var entryType = call.Types.Items(call.ResultType)[0];
            for (var at = 0; at < 2; at++)
            {
                var entry = call.NewRecord(entryType);
                call.SetField(entry, entryType, 0, call.NewString("k"));
                call.SetElement(entries, at, entry);
            }
            return entries;
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Contains("The host returned a string-keyed record that has one key twice.", exit.Report, StringComparison.Ordinal);
    }

    // An object type written in place is named by the names it is written under.
    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task AnObjectTypeWrittenInPlaceIsNamedByItsPlace()
    {
        await SameContractAsync("""
            /** @namespace N */ interface Part { style?: { width: number }; marks: { at: { x: number } }[] }
            /** @namespace N */ type Rows = { id: number }[];

            """ + Host + """
            { find(options: { limit: number }, part: Part): { rows: Rows; more: boolean } | null; }
            export function use(host: IHost, part: Part): void { host.find({ limit: 1 }, part); }
            """, "CrossingInlineObjects");
        await RunAsync(Logging + "{ take(value: { x: number; tag?: 'a' | 'b' }): { x: number; tag?: 'a' | 'b' }; }\n" + Open + "print(host.take({ x: 1, tag: 'b' }).tag ?? '-');",
            ["take(N.IHost_take_value{x=1, tag='b'})"], "b\n");
    }

    private const string Nodes = """
        /** @namespace N */
        interface Node { name: number; next?: Node; others: Node[]; named: Record<string, Node>; pair: [Node, number] | null }
        function node(name: number): Node { return { name, others: [], named: {}, pair: null }; }
        function required(all: Node[], at: number): Node {
            const value = all.at(at);
            if (value === undefined) throw new Error("missing node");
            return value;
        }
        function chain(length: number): Node[] {
            const all: Node[] = [];
            for (let at = 0; at < length; at++) all.push(node(at));
            for (let at = 1; at < length; at++) required(all, at - 1).next = required(all, at);
            return all;
        }

        """;

    private const string Topology = """
        /** @namespace N */
        export interface Edge { readonly k: 'e'; readonly faces: readonly Face[]; }
        /** @namespace N */
        export interface Vertex { readonly k: 'v'; readonly faces: readonly Face[]; }
        /** @namespace N */
        export interface Face { readonly anchor?: Edge | Vertex; }
        /** @namespace N */
        export interface Pad { readonly output: readonly Feature[]; readonly depth: number; }
        /** @namespace N */
        export interface Hole { readonly output: readonly Feature[]; readonly radius: number; }
        export type Feature = Pad | Hole;

        """;

    // Each type contains itself, always through a record: an array met twice on the way, and unions
    // whose records are still being described when their members are told apart.
    // spec: CMP-NATIVE-003(1)
    [Fact]
    public async Task ATypeMayContainItselfThroughRecords()
    {
        await SameContractAsync(Topology + Host + """
            { f(a: Edge): Edge; g(all: readonly Feature[]): Feature; }
            export function use(host: IHost, a: Edge, all: readonly Feature[]): void { host.f(a); host.g(all); }
            """, "CrossingRecursion");
    }

    [Fact]
    public async Task ValuesOfTypesThatContainThemselvesAreCopied()
    {
        const string value = "N.Edge{k='e', faces=[N.Face{anchor=N.Vertex{k='v', faces=[N.Face{anchor=null}]}}, N.Face{anchor=N.Edge{k='e', faces=[]}}]}";
        await RunAsync(Topology + Logging + "{ f(a: Edge): Edge; }\n" + Open + """
            const back = host.f({ k: 'e', faces: [{ anchor: { k: 'v', faces: [{}] } }, { anchor: { k: 'e', faces: [] } }] });
            const first = back.faces.at(0)?.anchor;
            const second = back.faces.at(1)?.anchor;
            if (first === undefined || second === undefined) throw new Error("missing anchor");
            print(back.faces.length, first.k, first.faces.length, second.k);
            """, [$"f({value})"], "2 v 1 e\n");

        using var machine = await LoadAsync(Topology + Logging + "{ g(all: readonly Feature[]): void; }\n" + Open +
            "const inner: Feature[] = []; const pad: Pad = { output: inner, depth: 1 }; inner.push({ output: [pad], radius: 2 }); host.g([pad]);",
            [], (_, _) => throw new InvalidOperationException("called"));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Contains("The parameter 'all' of the native method 'IHost.g' contains itself, so a copy of it has no end.", exit.Report, StringComparison.Ordinal);
    }

    // A copy of an object that contains itself has no end. The trap names the argument, and comes
    // long before the stack is spent.
    [Theory]
    [InlineData("const a = node(0); a.next = a; host.take(1, a);")]
    [InlineData("const a = node(0); a.others = [node(1), a]; host.take(1, a);")]
    [InlineData("const a = node(0); a.named = { x: node(1), y: a }; host.take(1, a);")]
    [InlineData("const a = node(0); a.pair = [a, 1]; host.take(1, a);")]
    [InlineData("const a = node(0); const b = node(1); a.next = b; b.others = [node(2), a]; host.take(1, a);")]
    [InlineData("const all = chain(100); required(all, 99).next = required(all, 60); host.take(1, required(all, 0));")]
    [InlineData("const all = chain(100); required(all, 99).next = required(all, 0); host.take(1, required(all, 0));")]
    public async Task AnObjectThatContainsItselfTraps(string program)
    {
        using var machine = await LoadAsync(Nodes + Logging + "{ take(first: number, graph: Node): void; }\n" + Open + program, [], (_, _) => throw new InvalidOperationException("called"));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Contains("The parameter 'graph' of the native method 'IHost.take' contains itself, so a copy of it has no end.", exit.Report, StringComparison.Ordinal);
    }

    // One object in two places does not contain itself.
    [Fact]
    public async Task AnObjectInTwoPlacesIsCopiedTwice()
    {
        await RunAsync(Nodes + Logging + "{ take(graph: Node): Node; }\n" + Open + """
            const shared = node(1);
            const a = node(0);
            a.next = shared;
            a.others = [shared, shared];
            a.pair = [shared, 2];
            const back = host.take(a);
            print(back.next === back.others.at(0), back.others.length, back.pair === null ? -1 : back.pair[0].name);
            """, ["take(" + Shown(0, Shown(1), $"{Shown(1)}, {Shown(1)}", $"[{Shown(1)}, 2]") + ")"], "false 2 1\n");

        static string Shown(int name, string next = "null", string others = "", string pair = "null") =>
            $"N.Node{{name={name}, next={next}, others=[{others}], named=[], pair={pair}}}";
    }

    // A ring too long to find that way, and a chain as deep, stop at a depth of their own, before the
    // machine's call depth is spent.
    [Theory]
    [InlineData("required(chain(510), 0)", false)]
    [InlineData("required(chain(511), 0)", true)]
    [InlineData("required(chain(20000), 0)", true)]
    [InlineData("ring(20000)", true)]
    public async Task ACopyHasALimitOfDepth(string graph, bool traps)
    {
        using var machine = await LoadAsync(Nodes + "function ring(length: number): Node { const all = chain(length); required(all, length - 1).next = required(all, 0); return required(all, 0); }\n" +
            Logging + "{ take(graph: Node): void; }\n" + Open + $"host.take({graph});", [], (_, _) => default);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        if (traps)
            Assert.Contains("The parameter 'graph' of the native method 'IHost.take' contains itself, or holds more than 510 records inside one another", exit.Report, StringComparison.Ordinal);
        else
            Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
    }

    [Fact]
    public async Task AHostsRecordThatContainsItselfTraps()
    {
        using var machine = await LoadAsync("""
            /** @namespace N */
            interface Ring { next: Ring | null }

            """ + Logging + "{ get(): Ring[]; }\n" + Open + "host.get();", [], (call, _) =>
        {
            var type = call.Types.Items(call.ResultType)[0];
            var (a, b) = (call.NewRecord(type), call.NewRecord(type));
            call.SetField(a, type, 0, b);
            call.SetField(b, type, 0, a);
            var rings = call.NewArray(call.ResultType, 1);
            call.SetElement(rings, 0, a);
            return rings;
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Contains("The result of the native method 'IHost.get' contains itself, so a copy of it has no end.", exit.Report, StringComparison.Ordinal);
    }

    // The check costs nothing where the types cannot hold themselves.
    [Fact]
    public async Task OnlyACopyThatCanRepeatIsChecked()
    {
        var compiled = await Toolchain.CompileAsync("interface P { x: number }\ninterface Q { p: P; ps: P[] }\ninterface R { r?: R }\n" + Host +
            "{ plain(q: Q): Q; again(r: R): void }\nexport function use(host: IHost, q: Q, r: R): void { host.plain(q); host.again(r); }\nuse(create<IHost>(), { p: { x: 1 }, ps: [] }, {});");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var copies = compiled.Image!.Functions.Where(static function => function.Identity.Name.StartsWith("<>toHost", StringComparison.Ordinal) || function.Identity.Name.StartsWith("<>fromHost", StringComparison.Ordinal)).ToList();
        Assert.Equal([1, 4], copies.Select(static copy => copy.Signature.Parameters.Length).Distinct().Order());
        // The recursive record has a root copy, an optional field and a nested copy.
        var guarded = copies.Where(static copy => copy.Signature.Parameters.Length == 4).ToArray();
        Assert.Equal(3, guarded.Length);
        Assert.All(guarded, static copy => Assert.StartsWith("<>toHost", copy.Identity.Name, StringComparison.Ordinal));
    }

    // Each type with a value and its absence, there and back, directly, through a generic function
    // and in a callback.
    // spec: CMP-NATIVE-003(1)
    [Theory]
    [InlineData("number[][] | undefined", "[[1, -0], []]", "[[1, -0], []]", "r !== undefined && r.at(0)?.length === 2 && Object.is(r.at(0)?.at(1), -0) && r.at(1)?.length === 0")]
    [InlineData("string[][] | number", "[['a'], ['b', '']]", "[['a'], ['b', '']]", "typeof r === 'object' && r.at(1)?.join('+') === 'b+'")]
    [InlineData("string[][] | number", "4", "4", "r === 4")]
    [InlineData("P[][] | string", "[[{ x: 1 }]]", "[[N.P{x=1, rows=null}]]", "typeof r === 'object' && r.at(0)?.at(0)?.x === 1 && r.at(0)?.at(0)?.rows === undefined")]
    [InlineData("P", "{ x: 1, rows: [[2], [3]] }", "N.P{x=1, rows=[[2], [3]]}", "r.rows !== undefined && r.rows.at(1)?.at(0) === 3")]
    [InlineData("P | string", "{ x: 1, rows: [[2]] }", "N.P{x=1, rows=[[2]]}", "typeof r === 'object' && r.rows !== undefined && r.rows.at(0)?.length === 1")]
    [InlineData("(number | null)[][] | undefined", "[[1, null]]", "[[1, null]]", "r !== undefined && r.at(0)?.at(0) === 1 && r.at(0)?.at(1) === null")]
    [InlineData("(number[] | null)[] | string", "[[1], null]", "[[1], null]", "typeof r === 'object' && r.at(0)?.length === 1 && r.at(1) === null")]
    [InlineData("(string[][] | null)[] | undefined", "[[['a']], null]", "[[['a']], null]", "r !== undefined && r.at(0)?.at(0)?.at(0) === 'a' && r.at(1) === null")]
    [InlineData("Record<string, number>[] | undefined", "[{ a: 1 }, {}]", "[[['a', 1]], []]", "r !== undefined && r.some(entry => 'a' in entry && entry['a'] === 1) && r.some(entry => Object.keys(entry).length === 0)")]
    [InlineData("Record<string, number[][]> | undefined", "{ a: [[1]] }", "[['a', [[1]]]]", "r !== undefined && 'a' in r && r['a'].at(0)?.at(0) === 1")]
    [InlineData("[number[][] | null, string[][] | number]", "[[[1]], [['a']]]", "[[[1]], [['a']]]", "r[0] !== null && r[0].at(0)?.at(0) === 1 && typeof r[1] === 'object' && r[1].at(0)?.at(0) === 'a'")]
    [InlineData("IHost[][] | IHost", "[[host], []]", "[[host 1], []]", "'length' in r && r.at(0)?.at(0) === host && r.at(1)?.length === 0")]
    [InlineData("('a' | 'b')[][] | boolean", "[['a'], ['b']]", "[['a'], ['b']]", "typeof r === 'object' && r.at(1)?.at(0) === 'b'")]
    [InlineData("number", "NaN", "NaN", "r !== r")]
    [InlineData("number", "5e-324", "5E-324", "r === 5e-324 && r > 0")]
    [InlineData("number | null", "-Infinity", "-Infinity", "r === -Infinity")]
    [InlineData("string | undefined", "'a\\0\\u{1F600}e\\u0301\\uFEFF'", "'a\0\U0001F600e\u0301\uFEFF'", "r === 'a\\0\\u{1F600}e\\u0301\\uFEFF'")]
    [InlineData("(string | number | boolean | null)[]", "[-0, '', false, null, '0']", "[-0, '', False, null, '0']", "r.map(x => x === null ? 'null' : typeof x).join() === 'number,string,boolean,null,string' && r.at(1) === ''")]
    public async Task AValueCrossesUnchanged(string type, string value, string shown, string holds)
    {
        await RunAsync($"/** @namespace N */ interface P {{ x: number; rows?: number[][] }}\ntype T = {type};\n" + Logging + "{ take(value: T): T; }\n" + Open + $$"""
            function through<V>(send: (value: V) => V, value: V): V { return send(value); }
            function check(r: T): boolean { return {{holds}}; }
            const given: T = {{value}};
            const back = host.take(given);
            print(check(given), check(back), check(through<T>(each => host.take(each), given)), check(host.take(back)));
            print([given, back].map(each => host.take(each)).every(check));
            """, [.. Enumerable.Repeat($"take({shown})", 5)], "true true true true\ntrue\n");
    }

    // A handle is the host's object wherever the program keeps it, and however long.
    [Fact]
    public async Task AHandleIsOneObjectWhereverItIsKept()
    {
        var notes = new List<string>();
        using var machine = await LoadAsync(Logging + "{ make(id: number): IHost; id(): number; }\n" + Open + """
            interface Kept { host: IHost; next: Kept | null }
            const ages = new Map<IHost | string, number>();
            ages.set(host.make(5), 1).set("5", 2).set(host.make(5), 3);
            const seen = new Set<IHost | undefined>([host.make(6), undefined, host.make(6), host.make(7)]);
            let list: Kept | null = null;
            for (let i = 10; i < 200; i++) list = { host: host.make(i), next: list };
            const late = ((kept: IHost) => () => kept.id())(host.make(300));
            let made = 0;
            for (let i = 0; i < 20000; i++) made += [`${i}`].length;
            print(made, ages.size, ages.get(host.make(5)) ?? -1, seen.size, seen.has(host.make(7)), seen.has(host.make(8)));
            print([...ages.keys()].map(key => typeof key === "string" ? key : key.id()).join(), [...seen].map(each => each?.id() ?? -1).join());
            let sum = 0;
            for (let each = list; each !== null; each = each.next) sum += each.host.id();
            print(sum, late());
            """, notes, static (call, name) => name == "make"
                ? call.NewHost(call.ResultType, (ulong)call.Argument(1).AsDouble())
                : RillValue.FromDouble(call.HostId(call.Argument(0))));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["20000 2 3 3 true false", "5,5 6,-1,7", "19855 300"], notes);
    }

    // A program never sees a value its host did not give, or gave wrong.
    [Theory]
    [InlineData("string", "absent", "The native method 'IHost.get' returned no value.")]
    [InlineData("number[][]", "absent", "The native method 'IHost.get' returned no value.")]
    [InlineData("number[][] | undefined", "missing", "The host returned an array with a missing element.")]
    [InlineData("string[][] | number", "missing", "The host returned an array with a missing element.")]
    [InlineData("string", "half", "the host gave a string with half of a surrogate pair")]
    [InlineData("string", "refuse", "IHost.get: no part")]
    [InlineData("string", "throw", "IHost.get: the host's native threw InvalidOperationException")]
    public async Task AHostsMistakeTraps(string type, string answer, string message)
    {
        var notes = new List<string>();
        using var machine = await LoadAsync(Logging + $"{{ get(): {type}; }}\n" + Open + """
            try { host.get(); print("returned"); } catch { print("caught"); } finally { print("finally"); }
            """, notes, (call, _) => answer switch
        {
            "absent" => default,
            "missing" => call.NewArray(call.Types.Kind(call.ResultType) == RillTypeKind.Union ? call.Types.Items(call.ResultType)[0] : call.ResultType, 1),
            "half" => call.NewString("a\ud800"),
            "refuse" => throw new RillNativeException("no part"),
            _ => throw new InvalidOperationException("the host's own"),
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal(RillExitStatus.Trapped, exit.Status);
        Assert.Contains(message, exit.Report, StringComparison.Ordinal);
        Assert.DoesNotContain("the host's own", exit.Report, StringComparison.Ordinal);
        Assert.Empty(notes);
    }

    // The host's values are checked where they enter the program.
    [Theory]
    [InlineData("interface Row { x: number } interface P { rows: readonly Row[] }", "P", "The host returned a 'P' with no value for 'rows'.")]
    [InlineData("interface P { x: string }", "P", "The host returned a 'P' with no value for 'x'.")]
    [InlineData("", "string[]", "The host returned an array with a missing element.")]
    [InlineData("interface P { x: 1 | 2 }", "P", "The host returned a value that is none of 1, 2.")]
    [InlineData("interface P { x: 1 | 2 }", "P[]", "The host returned an array with a missing element.")]
    [InlineData("interface P { x: number }", "P", null)]
    public async Task AValueTheTypeDoesNotHaveTraps(string declarations, string type, string? message)
    {
        using var machine = await LoadAsync(declarations + "\n" + Logging + $"{{ get(): {type}; }}\n" + Open + "host.get();", [], (call, _) =>
            call.Types.Kind(call.ResultType) == RillTypeKind.Array ? call.NewArray(call.ResultType, 1) : call.NewRecord(call.ResultType));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal(message is null ? RillExitStatus.Returned : RillExitStatus.Trapped, exit.Status);
        if (message is not null)
        {
            Assert.Contains(message, exit.Report, StringComparison.Ordinal);
            if (message.Contains("no value for", StringComparison.Ordinal))
                Assert.Contains("TypeMismatch", exit.Report, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("", "{ k: 'a' } | { k: 'b' }", "another type of this module already has its name there: declare an interface for this object type")]
    [InlineData("/** @namespace N */ interface IHost_f_value { x: number }\n/** @namespace N */ interface IHost_f_result { x: number }\ninterface P { p: IHost_f_value; q: IHost_f_result }", "{ p: P }", "another type of this module already has its name there")]
    [InlineData("type Box<T> = { v: T }[];", "Box<number>", "has no name for the host")]
    [InlineData("const it = { x: 1 };", "typeof it", "has no name for the host")]
    [InlineData("interface P { 'a b': { x: number } }", "P", "has no name for the host")]
    [InlineData("interface P<T> { x: T }", "P<{ y: number }>", "has no name for the host")]
    [InlineData("type P<T> = { x: T };", "P<number>", "is generic")]
    [InlineData("interface P { x: number }", "Readonly<P>", "is generic")]
    [InlineData("interface P { x: number }", "Partial<P>[]", "is generic")]
    [InlineData("interface P { m(): void }", "P", "'P.m' is a method")]
    [InlineData("interface P { m: () => void }", "P", "'P.m': '() => void' has no form for the host")]
    [InlineData("class P { x = 1; }", "P", "'P' has no form for the host")]
    [InlineData("enum E { a, b }", "E", "is an enum")]
    [InlineData("enum E { a, b }", "E.a | string", "is an enum")]
    [InlineData("", "Map<string, number>", "has no form for the host")]
    [InlineData("", "[number, string?]", "without a fixed number of elements")]
    [InlineData("", "[number, ...string[]]", "without a fixed number of elements")]
    [InlineData("", "Record<'a' | 'b', number>", "is generic")]
    [InlineData("interface T { [key: string]: number; n: number }", "T", "'T' has no form for the host")]
    [InlineData("", "Record<string, number> | string", "only records, one array, one native interface and primitives")]
    [InlineData("type Nest = readonly Nest[];", "Nest", "")]
    [InlineData("interface P { x: { [key: string]: Nest } }\ntype Nest = readonly Nest[];", "P", "")]
    [InlineData("interface P { k: 'a'; q: Q[] }\ninterface Q { x?: P | R }\ninterface R { k: 'a'; q: Q[] }", "P", "are not told apart")]
    [InlineData("", "[number] | string", "only records, one array, one native interface and primitives")]
    [InlineData("", "() => void", "has no form for the host")]
    [InlineData("", "unknown", "")]
    [InlineData("", "undefined", "has no value to give the host")]
    [InlineData("", "number | null | undefined", "tells undefined from null")]
    [InlineData("interface P { x?: number | null }", "P", "may be missing or null")]
    [InlineData("interface P { x: number }\ninterface Q { x: number; y?: number }", "P | Q", "are not told apart")]
    [InlineData("interface P { k: 'a' | 'b' }\ninterface Q { k: 'b' | 'c' }", "P | Q", "are not told apart")]
    [InlineData("", "number[] | string[]", "")]
    [InlineData("/** @namespace a b */ interface P { x: number }", "P", "'@namespace' takes one dotted name")]
    [InlineData("/** @namespace N */ interface IHost2 { x: number }\n/** @namespace N\n * @library other */ export interface I { f(): void }", "IHost2", null)]
    public async Task ATypeTheHostIsNotToldIsRefused(string declarations, string type, string? message)
    {
        foreach (var signature in new[] { $"f(value: {type}): void", $"f(): {type}" })
        {
            var source = $"{declarations}\n{Host}{{ {signature}; }}";
            if (message is null)
                Assert.True((await Toolchain.CompileAsync(source)).Succeeded);
            else
                await NativeInterfaceTests.Refused(source, message);
        }
    }

    [Fact]
    public async Task ANameTheHostSeesIsUsedOnce()
    {
        const string record = "/** @namespace N */ export interface P { x: number }\n";
        var compiled = await Toolchain.CompileProjectAsync("b.ts", ("a.ts", record), ("b.ts",
            "import type { P as Q } from './a.ts';\n" + record + Host + "{ f(p: P, q: Q): void; }"));
        Assert.Contains(compiled.Diagnostics.Items, static d => d.Message.Contains("another type of this module already has its name", StringComparison.Ordinal));
    }

    private static async Task SameContractAsync(string typescript, string rillModule)
    {
        var compiled = await Toolchain.CompileAsync(typescript);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var expected = CaldrilPrograms.Read(rillModule);
        Assert.Equal(NativeInterfaceTests.Natives(expected), NativeInterfaceTests.Natives(compiled.Image!));
        Assert.Equal(Witnesses(expected), Witnesses(compiled.Image!));
    }

    // Each witness with its fields, and the layout its fields are stored in.
    private static string[] Witnesses(ModuleImage image) =>
        [.. image.NativeTypes.Select(witness =>
        {
            var layout = image.TypeLayouts[witness.Type];
            return $"{NativeInterfaceTests.Text(Closed(image.Types[witness.Type]))} {layout.Kind} {layout.IsRecord} {layout.Size}: " + string.Join(", ", witness.Fields.Zip(layout.Fields, (field, stored) =>
                $"{field.Name} {NativeInterfaceTests.Text(field.Type)} @{stored.Offset} {NativeInterfaceTests.Text(Closed(image.Types[stored.Type!.Value]))}"));
        }).Order(StringComparer.Ordinal)];

    private static ModuleTypeReference.Closed Closed(ModuleTypeIdentity type) => new(new ClosedModuleTypeUse(type, ModuleNullability.Oblivious));

    // Runs the program with a host that notes each call and gives its first argument back, copied.
    private static async Task RunAsync(string source, string[] calls, string output, TestLevel level = TestLevel.Level4)
    {
        var lines = new List<string>();
        var notes = new List<string>();
        using var machine = await LoadAsync(source, notes, (call, name) =>
        {
            lines.Add($"{name}({string.Join(", ", Enumerable.Range(1, call.ArgumentCount - 1).Select(at => Show(call, call.Argument(at), call.ArgumentType(at))))})");
            return Copy(call, call.Argument(1), call.ArgumentType(1), call.ResultType);
        }, level);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(calls, lines);
        Assert.Equal(output, string.Concat(notes.Select(static note => note + "\n")));
    }

    private static bool IsScalar(RillTypeKind kind) => kind is RillTypeKind.F64 or RillTypeKind.Bool;

    internal static string Show(RillNativeCall call, RillValue value, RillType type)
    {
        var types = call.Types;
        var kind = types.Kind(type);
        if (types.IsNullable(type) || !IsScalar(kind))
        {
            if (value.IsNull)
                return "null";
            if (IsScalar(kind))
                value = call.Unbox(value);
        }
        if (kind == RillTypeKind.Union)
        {
            var member = types.Items(type)[call.Member(value, type)];
            return Show(call, IsScalar(types.Kind(member)) ? call.Unbox(value) : value, member);
        }
        return kind switch
        {
            RillTypeKind.F64 => value.AsDouble().ToString(CultureInfo.InvariantCulture),
            RillTypeKind.Bool => value.AsBoolean().ToString(),
            RillTypeKind.Array => $"[{string.Join(", ", Enumerable.Range(0, call.Length(value)).Select(at => Show(call, call.Element(value, at), types.Items(type)[0])))}]",
            RillTypeKind.Tuple => $"[{string.Join(", ", types.Items(type).Select((element, at) => Show(call, call.Field(value, type, at), element)))}]",
            RillTypeKind.Record => $"{types.Name(type)}{{{string.Join(", ", types.Items(type).Select((field, at) => $"{types.FieldName(type, at)}={Show(call, call.Field(value, type, at), field)}"))}}}",
            RillTypeKind.Native => $"host {call.HostId(value)}",
            _ => $"'{call.ReadString(value)}'",
        };
    }

    internal static RillValue Copy(RillNativeCall call, RillValue value, RillType type, RillType result)
    {
        var types = call.Types;
        var kind = types.Kind(type);
        if (value.IsNull && (types.IsNullable(type) || !IsScalar(kind)))
            return value;
        switch (kind)
        {
            case RillTypeKind.Union:
                return Copy(call, value, types.Items(type)[call.Member(value, type)], types.Items(type)[call.Member(value, type)]);
            case RillTypeKind.Array:
                var array = call.NewArray(result, call.Length(value));
                for (var at = 0; at < call.Length(value); at++)
                    call.SetElement(array, at, Copy(call, call.Element(value, at), types.Items(type)[0], types.Items(result)[0]));
                return array;
            case RillTypeKind.Record or RillTypeKind.Tuple:
                var record = call.NewRecord(result);
                for (var at = 0; at < types.Items(type).Count; at++)
                    call.SetField(record, result, at, Copy(call, call.Field(value, type, at), types.Items(type)[at], types.Items(result)[at]));
                return record;
            default:
                return value;
        }
    }

    private static async Task<RillMachine> LoadAsync(string source, List<string> notes, Func<RillNativeCall, string, RillValue> answer, TestLevel level = TestLevel.Level4)
    {
        var compiled = level == TestLevel.Level3
            ? await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source)
            : await Toolchain.CompileAsync(source);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        var machine = RillMachine.Create();
        try
        {
            machine.LoadModule(ModuleContentDigest.Serialize(compiled.Image!));
            var library = new RillNativeLibrary("test.host", 1);
            var host = library.Interface("IHost", create: call => call.Return(call.NewHost(call.ResultType, 1)));
            library.Interface("ILog").Method("ILog.note", call => notes.Add(call.ReadString(call.Argument(1))!));
            foreach (var symbol in compiled.Image!.Imports.OfType<ModuleImport.Native>().Where(static native => !native.IsCreate).Select(static native => native.Symbol).Where(static symbol => symbol != "ILog.note"))
                host.Method(symbol, call => call.Return(answer(call, symbol["IHost.".Length..])));
            machine.RegisterNatives(library, 0);
            machine.SelectEntry();
            return machine;
        }
        catch
        {
            machine.Dispose();
            throw;
        }
    }
}
