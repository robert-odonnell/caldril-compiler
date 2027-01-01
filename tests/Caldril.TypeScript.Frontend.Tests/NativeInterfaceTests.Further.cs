using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Further members of a native interface: a rest parameter, a writable index
// signature, a property of the constant, an interface without members, a record of a generic
// interface, and a write through a union with a class.
public sealed partial class NativeInterfaceTests
{
    private const string Forms = """
        export interface Page<T> { readonly items: readonly T[]; readonly next?: number; }
        export interface Pair<K, V> { readonly key: K; readonly value: V; }
        export interface Tree<T> { readonly value: T; readonly below: readonly Tree<T>[]; }
        export interface Size { readonly w: number; }
        export type Unit = "mm" | "inch";
        /** @library gen */
        export interface Token {}
        /** @library gen */
        export interface Bag { [name: string]: number | undefined; }
        /** @library gen */
        export declare const Bag: { fromEntries(entries: readonly (readonly [string, number])[]): Bag; };
        /** @library gen */
        export interface Cells { [index: number]: string; }
        /** @library gen */
        export interface IPart { name: string; get count(): number; set count(value: number); readonly id: string; size(): number; }
        /** @library gen */
        export interface IHost {
            sum(label: string, ...values: number[]): string;
            all(...values: readonly (IPart | Size | string | undefined)[]): string;
            pair(...values: [name: string, size: Size]): string;
            bags(first: Bag, ...more: Bag[]): string;
            strings(value: Page<string>): Page<string>;
            sizes(value: Page<Size>): Page<Size>;
            parts(value: Pair<IPart, number[]>): Pair<IPart, number[]>;
            tree(value: Tree<string | number>): Tree<string | number>;
            unit(value: Pair<Unit, Page<boolean> | undefined>): Pair<Unit, Page<boolean> | undefined>;
            token(value: Token | string | undefined): Token | string | undefined;
        }
        /** @library gen */
        export declare const IHost: { readonly version: number; readonly system: Unit; get part(): IPart; };
        /** @library gen */
        export declare const Log: { note(text: string): void; readonly level: string | undefined; };

        """;

    [Fact]
    public async Task ARestParameterIsAnArrayOfTheHosts()
    {
        await RunFormsAsync("""
            const host = create<IHost>();
            Log.note(host.sum("none"));
            Log.note(host.sum("two", 1, 2.5));
            const more = [3, 4];
            Log.note(host.sum("spread", 1, ...more, 5, ...new Set([6])));
            Log.note(host.sum("whole", ...more));
            const part = IHost.part;
            const absent: string | undefined = undefined;
            const size: Size = { w: 2 };
            Log.note(host.all(part, size, "x", absent, { w: 3 }));
            Log.note(host.all());
            Log.note(host.pair("a", { w: 1 }));
            const both: [string, Size] = ["b", size];
            Log.note(host.pair(...both));
            let turn = 0;
            function next(): number { return ++turn; }
            Log.note(host.sum(`${next()}`, next(), next()));
            Log.note(host.bags({ a: 1 }, { b: 2 }, { c: 3 }));
            """,
            "sum('none', [])", "sum('two', [1, 2.5])", "sum('spread', [1, 3, 4, 5, 6])", "sum('whole', [3, 4])",
            "all([host 1000, main.ts.Size{w=2}, 'x', null, main.ts.Size{w=3}])", "all([])", "pair(['a', main.ts.Size{w=1}])", "pair(['b', main.ts.Size{w=2}])", "sum('1', [2, 3])", "bags(host 3, [host 1, host 2])");
        var compiled = await Toolchain.CompileAsync(Forms + "export function f(host: IHost): void { host.sum('', 1); }");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Contains("array<", Assert.Single(Natives(compiled.Image!)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWriteThroughAnIndexSignatureCallsTheHost()
    {
        await RunFormsAsync("""
            const bag: Bag = { a: 1 };
            bag["b"] = 2;
            bag.c = 3;
            bag["a"] = undefined;
            Log.note(`${bag.a ?? "-"} ${bag["b"] ?? "-"} ${bag.c ?? "-"}`);
            if (bag.b !== undefined) bag.b += 5;
            if (bag["c"] !== undefined) bag["c"]++;
            bag.d ??= 9;
            bag["d"] ??= 10;
            [bag.e, bag["f"]] = [5, 6];
            const last = (bag["g"] = 7);
            Log.note(`${bag.b ?? "-"} ${bag.c ?? "-"} ${bag.d ?? "-"} ${bag.e ?? "-"} ${bag.f ?? "-"} ${last}`);
            let turn = 0;
            function key(): string { turn++; return "b"; }
            function held(): Bag { turn += 10; return bag; }
            held()[key()] = 1;
            Log.note(`${turn} ${bag.b ?? "-"}`);
            const cells = create<Cells>();
            cells[2] = "two";
            cells[2] += "!";
            Log.note(cells[2]);
            for (const name of ["x", "y"]) bag[name] = name.length;
            for (bag.z of [1, 2]) { }
            Log.note(`${bag.x ?? "-"} ${bag.z ?? "-"}`);
            """,
            "- 2 3", "7 4 9 5 6 7", "11 1", "two!", "1 2");
        var compiled = await Toolchain.CompileAsync(Forms + "export function f(bag: Bag): void { bag['a'] = 1; }");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var set = Assert.Single(compiled.Image!.Imports.OfType<ModuleImport.Native>());
        Assert.Equal(("Bag.set", false, 2), (set.Symbol, set.IsStatic, set.ExpectedSignature.Parameters.Length));
    }

    // A compound form evaluates the handle and the key once, reads and then writes.
    [Fact]
    public async Task ACompoundWriteByKeyEvaluatesItsPartsOnce() => await RunFormsAsync("""
        const cells = create<Cells>();
        let order = "";
        function held(): Cells { order += "h"; return cells; }
        function key(): number { order += "k"; return 1; }
        function value(): string { order += "v"; return "x"; }
        held()[key()] = value();
        held()[key()] += value();
        const text = (held()[key()] += value());
        Log.note(`${order} ${cells[1]} ${text}`);
        """, "hkvhkvhkv xxx xxx");

    [Fact]
    public async Task APropertyOfTheConstantIsAStaticOfTheHosts()
    {
        await RunFormsAsync("""
            Log.note(`${IHost.version + 1} ${IHost.system} ${IHost.part.name.length} ${Log.level ?? "no level"}`);
            const unit: Unit = IHost.system;
            if (IHost.system === "mm") Log.note(`metric ${unit}`);
            IHost.part.count = IHost.version;
            Log.note(`${IHost.part.count} ${IHost.part === IHost.part} ${typeof IHost.version}`);
            """, "4 mm 3 no level", "metric mm", "3 true number");
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("kernel.ts", Forms), ("app.ts", """
            import * as kernel from "./kernel.ts";
            import { IHost } from "./kernel.ts";
            export function f(): number { return IHost.version + kernel.IHost.version; }
            """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var version = Assert.Single(compiled.Image!.Imports.OfType<ModuleImport.Native>());
        Assert.Equal(("IHost.version", true, false, 0), (version.Symbol, version.IsStatic, version.IsCreate, version.ExpectedSignature.Parameters.Length));
    }

    [Fact]
    public async Task AnInterfaceWithoutMembersIsAHandle()
    {
        await RunFormsAsync("""
            const token = create<Token>();
            const host = create<IHost>();
            const again = host.token(token);
            const text = host.token("t");
            Log.note(`${again === token} ${text === "t"} ${host.token(undefined) === undefined}`);
            const names = new Map<Token, string>([[token, "first"]]);
            if (again !== undefined && typeof again !== "string") Log.note(names.get(again) ?? "none");
            const kept: readonly (Token | string)[] = [token, "a"];
            Log.note(kept.map(item => typeof item === "string" ? item : "token").join());
            class Own { x = 1; }
            function which(value: Token | Own): string { return value instanceof Own ? `own ${value.x}` : "token"; }
            Log.note(`${which(token)} ${which(new Own())}`);
            """, "true true true", "first", "token,a", "token own 1");
    }

    // It is as nominal as any other: TypeScript itself takes any value for a type without members.
    [Theory]
    [InlineData("const token: Token = {};")]
    [InlineData("const token: Token = 'x';")]
    [InlineData("const token: Token = 1;")]
    [InlineData("const token: Token = [1];")]
    [InlineData("function f(part: IPart): Token { return part; }")]
    [InlineData("function f(value: { x: number }): Token { return value; }")]
    [InlineData("class C {}\nconst token: Token = new C();")]
    [InlineData("class C implements Token {}")]
    [InlineData("function f(token: Token): IPart { return token; }")]
    [InlineData("function f(value: unknown): Token { return value as Token; }")]
    [InlineData("function f(token: Token, part: IPart): boolean { return token === part; }")]
    [InlineData("function f(host: IHost): void { host.token(1); }")]
    [InlineData("function f(token: Token | IPart): void {}")]
    [InlineData("function f(c: boolean, token: Token): Token { return c ? token : 'x'; }")]
    [InlineData("function f(token: Token): Token[] { return [token, 'x']; }")]
    public async Task ItTakesNoOtherValue(string source) => await Refused(Forms + source, null);

    // TypeScript's own union of the two sides is the interface alone.
    [Fact]
    public async Task ItNeverHidesTheOtherSideOfAJoin() => await RunFormsAsync("""
        const token = create<Token>();
        function either(c: boolean) { return c ? token : "x"; }
        function both() { return [token, "y"]; }
        function given(value: Token | undefined) { return value ?? "z"; }
        function text(value: Token | string): string { return typeof value === "string" ? value : "token"; }
        Log.note(`${text(either(true))} ${text(either(false))} ${both().map(text).join()} ${text(given(token))} ${text(given(undefined))}`);
        function length(value: Token | string[]): number { return Array.isArray(value) ? value.length : -1; }
        Log.note(`${length(token)} ${length(["a", "b"])}`);
        interface Row { id: string; }
        function isRow(value: Token | Row): value is Row { return value !== token; }
        function shown(value: Token | Row): string { return isRow(value) ? value.id : "token"; }
        function named(value: Token | Row): string { return "id" in value ? value.id : "token"; }
        Log.note(`${shown(token)} ${shown({ id: "r" })} ${named(token)} ${named({ id: "r" })}`);
        """, "token x token,y token z", "-1 2", "token r token r");

    [Fact]
    public async Task APatternAndAChainWriteByKey() => await RunFormsAsync("""
        const bag: Bag = {};
        const other: Bag = {};
        ({ x: bag.b } = { x: 3 });
        bag.c = other.c = 2;
        [bag.b, bag.c] = [bag.c, bag.b];
        Log.note(`${bag.b ?? "-"} ${bag.c ?? "-"} ${other.c ?? "-"}`);
        """, "2 3 2");

    [Fact]
    public async Task ARecordOfAGenericInterfaceIsNamedByItsTypeArguments()
    {
        await RunFormsAsync("""
            const host = create<IHost>();
            const strings = host.strings({ items: ["a", "b"], next: 2 });
            Log.note(`${strings.items.join()} ${strings.next ?? "-"}`);
            const page: Page<Size> = { items: [{ w: 1 }] };
            const sizes = host.sizes(page);
            Log.note(`${sizes.items[0].w} ${sizes.next ?? "-"} ${sizes === page}`);
            const pair = host.parts({ key: IHost.part, value: [1, 2] });
            Log.note(`${pair.key === IHost.part} ${pair.value.length}`);
            const tree = host.tree({ value: "top", below: [{ value: 1, below: [] }] });
            Log.note(`${tree.value} ${tree.below[0].value}`);
            const unit = host.unit({ key: "mm", value: { items: [true] } });
            Log.note(`${unit.key} ${unit.value?.items[0] ?? "-"}`);
            """,
            "strings(main.ts.Page_string{items=['a', 'b'], next=2})", "a,b 2", "sizes(main.ts.Page_Size{items=[main.ts.Size{w=1}], next=null})", "1 - false",
            "parts(main.ts.Pair_IPart_number_array{key=host 1000, value=[1, 2]})", "true 2",
            "tree(main.ts.Tree_number_or_string{value='top', below=[main.ts.Tree_number_or_string{value=1, below=[]}]})", "top 1",
            "unit(main.ts.Pair_Unit_Page_boolean_or_undefined{key='mm', value=main.ts.Page_boolean{items=[True], next=null}})", "mm true");
    }

    [Theory]
    [InlineData("export interface H { f(x: Page<{ a: number }>): void; }", "the type argument '{ a: number; }' of 'Page<{ a: number; }>' has no name for the host: declare an interface that extends")]
    [InlineData("export interface H { f(x: Page<'a' | 'b'>): void; }", "has no name for the host: declare an interface that extends")]
    [InlineData("export interface H { f(x: Page<[number, string]>): void; }", "has no name for the host: declare an interface that extends")]
    [InlineData("export interface H { f(x: Page<() => void>): void; }", "has no name for the host")]
    [InlineData("export interface H { f(x: Nest<string>): void; }\nexport interface Nest<T> { next?: Nest<T[]>; }", "nested more than 8 deep")]
    [InlineData("export interface H { f(x: Page<string>, y: Page_string): void; }\nexport interface Page_string { a: number; }", "another type of this module already has its name there")]
    [InlineData("export interface H { f(x: Box<string>): void; }\nexport type Box<T> = { v: T };", "is generic, and the host is told one closed type")]
    [InlineData("export interface H { f(x: Page<Map<string, number>>): void; }", "does not cross to the host")]
    [InlineData("export interface H { f(...x: object[]): void; }", "'object' crosses only as the type of a parameter")]
    [InlineData("export interface H { f(...x: Map<string, number>[]): void; }", "does not cross to the host")]
    [InlineData("export interface H { f(...x: [number, string?]): void; }", "is a tuple without a fixed number of elements")]
    [InlineData("export interface H { [key: string]: Map<string, number>; }", "does not cross to the host")]
    [InlineData("export interface H { [key: string]: number; f(): number; }", "is not assignable to 'string' index type")]
    [InlineData("export declare const H: { [key: string]: number; };", "an index signature of the constant 'H' of a native interface")]
    [InlineData("export declare const H: { count: number; };", "a writable property of the constant 'H' of a native interface; declare it 'readonly'")]
    [InlineData("export declare const H: { get count(): number; set count(value: number); };", "a writable property of the constant 'H'")]
    [InlineData("export declare const H: { readonly count?: number; };", "cannot be optional")]
    [InlineData("export declare const H: { readonly count: Map<string, number>; };", "does not cross to the host")]
    [InlineData("export declare const H: { readonly count: number; count(): number; };", null)]
    public async Task AFormTheHostHasNoNameForIsRefused(string declaration, string? message) => await Refused(Forms + "/** @library gen */ " + declaration, message);

    [Theory]
    [InlineData("function f(host: IHost, bag: Record<string, number>): void { host.bags({}, bag); }", "only as an argument of a native method")]
    [InlineData("function f(bag: Bag): void { delete bag['a']; }", "'delete' removes an entry of a dictionary, and this is no such entry")]
    [InlineData("function f(bag: Bag): void { bag['a'] = 'x'; }", null)]
    [InlineData("const kept = IHost;", "names the static methods of a native interface, not a value")]
    [InlineData("const { version } = IHost;", "names the static methods of a native interface, not a value")]
    [InlineData("const version = IHost['version'];", "names the static methods of a native interface, not a value")]
    [InlineData("const version = IHost?.version;", "names the static methods of a native interface, not a value")]
    [InlineData("function f(): void { IHost.version = 2; }", null)]
    public async Task AUseTheHostDoesNotServeIsRefused(string source, string? message) => await Refused(Forms + source, message);

    // The host has one method for the name, which a key reads or writes with too.
    [Theory]
    [InlineData("get")]
    [InlineData("set")]
    public async Task AWritableIndexSignatureKeepsItsMethodsNames(string name) => await Refused(
        $"/** @library a */ export interface A {{ [key: string]: number; }}\n/** @library a */ export declare const A: {{ {name}(): void; }};", "more than one signature");

    [Fact]
    public async Task AWriteThroughAUnionWithAClassCallsTheHostsSetter()
    {
        await RunFormsAsync("""
            class Local { name = "local"; count = 0; }
            interface Row { name: string; count: number; other: number; }
            function rename(value: IPart | Local, name: string): void { value.name = name; }
            function count(value: IPart | Local, n: number): number { return value.count = n; }
            function row(value: Row | IPart | Local): void { value.name = "row"; }
            const local = new Local();
            const part = IHost.part;
            rename(local, "a"); rename(part, "b");
            Log.note(`${local.name} ${part.name}`);
            Log.note(`${count(local, 1)} ${count(part, 2)} ${local.count} ${part.count}`);
            const plain: Row = { name: "", count: 0, other: 1 };
            row(plain); row(local); row(part);
            Log.note(`${plain.name} ${local.name} ${part.name}`);
            let turn = 0;
            function next(): IPart | Local { turn++; return part; }
            next().name = `${turn}`;
            Log.note(`${turn} ${part.name}`);
            function add(value: IPart | Local, n: number): number { value.name += n; value.count++; return value.count -= n; }
            Log.note(`${add(local, 5)} ${add(part, 6)} ${local.name} ${part.name} ${local.count} ${part.count}`);
            next().name += "x";
            Log.note(`${turn} ${part.name}`);
            """, "a b", "1 2 1 2", "row row row", "1 1", "-3 -3 row5 16 -3 -3", "2 16x");
    }

    [Theory]
    [InlineData("class C { id = ''; }\nfunction f(v: IPart | C): void { v.id = 'x'; }", null)]
    [InlineData("class C { name = 1; }\nfunction f(v: IPart | C): void { v.name = 'x'; }", null)]
    [InlineData("class C { count: number | string = 1; }\nfunction f(v: IPart | C, n: number | string): void { v.count = n; }", null)]
    [InlineData("class C { x = 1; }\nfunction f(v: Bag | C): void { v.x = 1; }", null)]
    public async Task AWriteThatAMemberDoesNotTakeIsRefused(string source, string? message) => await Refused(Forms + source, message);

    // The class can be another project's.
    [Fact]
    public async Task AWriteReachesAnotherProjectsClass() => await RunImporterAsync("export class Named { count = 0; name = 'n'; }", """
        import { IHost, type IPart, Log, Named } from "Gen/gen.ts";
        class Local { name = "l"; }
        function local(v: IPart | Local, to: string): void { v.name = to; }
        function named(v: IPart | Named, to: string): void { v.name = to; }
        function all(v: Local | IPart | Named, to: string): void { v.name = to; }
        const part = IHost.part;
        const a = new Local();
        const b = new Named();
        local(a, "1"); local(part, "2");
        Log.note(`${a.name} ${part.name}`);
        named(b, "3"); named(part, "4");
        Log.note(`${b.name} ${b.count} ${part.name}`);
        all(a, "5"); all(b, "6"); all(part, "7");
        Log.note(`${a.name} ${b.name} ${part.name}`);
        """, "1 2", "3 0 4", "5 6 7");

    // Another project uses a library's forms as its own.
    [Fact]
    public async Task AnImporterUsesALibrarysFurtherMembers() => await RunImporterAsync("", """
        import { type Bag, IHost, Log, type Page, type Size, type Token } from "Gen/gen.ts";
        const host = create<IHost>();
        Log.note(host.sum("n", IHost.version, 2));
        const bag: Bag = { a: 1 };
        bag.b = 2;
        Log.note(`${bag.b ?? "-"}`);
        const page: Page<Size> = { items: [{ w: 4 }] };
        Log.note(`${host.sizes(page).items[0].w}`);
        const token = create<Token>();
        Log.note(`${host.token(token) === token}`);
        """, "sum('n', [3, 2])", "2", "sizes(gen.ts.Page_Size{items=[gen.ts.Size{w=4}], next=null})", "4", "true");

    private static async Task RunImporterAsync(string more, string source, params string[] expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Gen", [], ("gen.ts", Forms + more));
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", source));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        var lines = new List<string>();
        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        using var machine = RillMachine.Create();
        machine.LoadModule(ModuleContentDigest.Serialize(program.Image!));
        machine.RegisterNatives(FormsLibrary(lines), 0);
        machine.SelectEntry();
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(expected, lines);
    }

    // The two could have one name for the host.
    [Fact]
    public async Task ATypeArgumentOfAnotherProjectIsRefused()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Gen", [], ("gen.ts", Forms));
        foreach (var (declaration, message) in new[]
        {
            ("export interface Box<T> { readonly v: T; }\n/** @library own */ export interface H { f(x: Box<Size>): void; }", "belongs to another project than the interface 'Box'"),
            ("export interface Size { readonly h: number; }\n/** @library own */ export interface H { f(x: Page<Size>): void; }", "belongs to another project than the interface 'Page'"),
            ("/** @library own */ export interface H { f(x: Page<number>): void; }", "no native interface of that project passes it"),
        })
        {
            var import = declaration.Contains("interface Size", StringComparison.Ordinal) ? "type Page" : "type Page, type Size";
            var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", $"import {{ {import} }} from \"Gen/gen.ts\";\n{declaration}"));
            Assert.Contains(program.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
        }
    }

    private static async Task RunFormsAsync(string source, params string[] expected)
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Forms + source, (FormsLibrary(lines), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(expected, lines);
    }

    // The host's side. A record method notes what it is given and gives it back, copied; another answers with the note.
    private static RillNativeLibrary FormsLibrary(List<string> lines)
    {
        var (name, count) = ("lid", 0.0);
        var cells = new Dictionary<double, string>();
        var bags = new List<Dictionary<string, object?>>();
        var gen = new RillNativeLibrary("gen", 1);
        gen.Interface("Token", create: call => call.Return(call.NewHost(call.ResultType, 3000)));
        gen.Interface("Log")
            .Method("Log.note", call => lines.Add(call.ReadString(call.Argument(0))!))
            .Method("Log.level", call => call.Return(RillValue.FromInt32(0)));
        gen.Interface("IPart")
            .Method("IPart.name", call => call.Return(call.NewString(name)))
            .Method("IPart.set:name", call => name = call.ReadString(call.Argument(1))!)
            .Method("IPart.count", call => call.Return(RillValue.FromDouble(count)))
            .Method("IPart.set:count", call => count = call.Argument(1).AsDouble());
        gen.Interface("Cells", create: call => call.Return(call.NewHost(call.ResultType, 2000)))
            .Method("Cells.get", call => call.Return(call.NewString(cells[call.Argument(1).AsDouble()])))
            .Method("Cells.set", call => cells[call.Argument(1).AsDouble()] = call.ReadString(call.Argument(2))!);
        var host = gen.Interface("IHost", create: call => call.Return(call.NewHost(call.ResultType, 4000)))
            .Method("IHost.version", call => call.Return(RillValue.FromDouble(3)))
            .Method("IHost.system", call => call.Return(call.NewString("mm")))
            .Method("IHost.part", call => call.Return(call.NewHost(call.ResultType, 1000)))
            .Method("IHost.token", call => call.Return(call.Argument(1)));
        foreach (var method in new[] { "sum", "all", "pair", "bags" })
            host.Method($"IHost.{method}", call => call.Return(call.NewString(Noted(call, method))));
        foreach (var method in new[] { "strings", "sizes", "parts", "tree", "unit" })
            host.Method($"IHost.{method}", call => Echo(call, method));
        gen.Interface("Bag")
            .Method("Bag.fromEntries", call =>
            {
                var pair = call.Types.Items(call.ArgumentType(0))[0];
                bags.Add(Enumerable.Range(0, call.Length(call.Argument(0))).Select(at => call.Element(call.Argument(0), at))
                    .ToDictionary(entry => call.ReadString(call.Field(entry, pair, 0))!, entry => (object?)call.Field(entry, pair, 1).AsDouble()));
                call.Return(call.NewHost(call.ResultType, (ulong)bags.Count));
            })
            .Method("Bag.get", call => call.Return(bags[(int)call.HostId(call.Argument(0)) - 1].GetValueOrDefault(call.ReadString(call.Argument(1))!) is double value
                ? call.Box(call.ResultType, RillValue.FromDouble(value)) : RillValue.FromInt32(0)))
            .Method("Bag.set", call => bags[(int)call.HostId(call.Argument(0)) - 1][call.ReadString(call.Argument(1))!] =
                call.Argument(2).IsNull ? null : call.Unbox(call.Argument(2)).AsDouble());
        return gen;

        void Echo(RillNativeCall call, string method)
        {
            lines.Add(Noted(call, method));
            call.Return(NativeCrossingTests.Copy(call, call.Argument(1), call.ArgumentType(1), call.ResultType));
        }

        static string Noted(RillNativeCall call, string method) =>
            $"{method}({string.Join(", ", Enumerable.Range(1, call.ArgumentCount - 1).Select(at => NativeCrossingTests.Show(call, call.Argument(at), call.ArgumentType(at))))})";
    }
}
