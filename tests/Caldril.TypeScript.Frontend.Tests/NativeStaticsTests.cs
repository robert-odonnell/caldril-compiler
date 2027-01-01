using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The native calls that need no handle: the static members of a native
// interface and 'create<T>()'. Its optional parameters are here too.
public sealed class NativeStaticsTests
{
    private const string Kernel = """
        /** @library test.parts
         * @version 3
         * @grants read write
         * @namespace Test */
        export interface IPart {
            size(unit?: string): number;
            move(x: number, y?: number, locked?: boolean, near?: IPart): string;
        }
        /** @library test.parts
         * @version 3
         * @grants write read
         * @namespace Test */
        export declare const IPart: {
            open(name: string, scale?: number): IPart;
            count(): number;
        };

        /** Statics only.
         * @library test.log
         * @namespace Test */
        export declare const Log: { line(text: string): void; };

        """;

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4), CMP-NATIVE-002(1), CMP-NATIVE-002(2)
    [Fact]
    public async Task ItsImportsAreTheOnesARillModuleMakes()
    {
        var compiled = await Toolchain.CompileAsync(Kernel + """
            export function use(): void {
                const part = create<IPart>();
                part.size();
                part.move(1);
                IPart.open("a");
                IPart.count();
                Log.line("a");
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var expected = NativeInterfaceTests.Natives(CaldrilPrograms.Read("NativeStatics"));
        Assert.Equal(6, expected.Length);
        Assert.Equal(expected, NativeInterfaceTests.Natives(compiled.Image!));
    }

    [Fact]
    public async Task AProgramCallsStaticsTheFactoryAndOptionalParameters()
    {
        var lines = await RunAsync("""
            const root = create<IPart>();
            Log.line(`${root.size()} ${root.size("mm")}`);
            const lid = IPart.open("lid");
            const box = IPart.open("box", 4);
            Log.line(`${lid.size()} ${box.size()} ${IPart.count()}`);
            Log.line(root.move(1));
            Log.line(root.move(1, 0, false, lid));
            let y: number | undefined;
            const near: IPart | undefined = box;
            Log.line(root.move(1, y, true));
            y = 2.5;
            Log.line(root.move(1, y, undefined, near));
            Log.line(`${root === create<IPart>()} ${root === box}`);   // the host's ID is the identity
            """);
        Assert.Equal(["1 25.4", "1 4 2", "1 - - -", "1 0 False 1", "1 - True -", "1 2.5 - 4", "true false"], lines);
    }

    [Fact]
    public async Task AFactoryThatMakesNothingTraps()
    {
        using var machine = await NativeInterfaceTests.LoadAsync(Kernel + "create<IPart>().size();", Parts(makes: false), Log([]));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal((RillExitStatus.Trapped, "NullDeref"), (exit.Status, exit.TrapName));
        Assert.Contains("The native method 'create<IPart>()' returned no value.", exit.Report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProjectsFilesShareItsStatics()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("kernel.ts", Kernel), ("again.ts", "export { Log as Out } from './kernel.ts';"), ("app.ts", """
            import { IPart } from "./kernel.ts";
            import * as kernel from "./kernel.ts";
            import { Out } from "./again.ts";
            function first(): IPart { return IPart.open("a"); }
            first().size();
            create<kernel.IPart>().size();
            kernel.IPart.count();
            kernel.Log.line("a");
            Out.line("b");
            """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(["", "IPart.count", "IPart.open", "IPart.size", "Log.line"],
            compiled.Image!.Imports.OfType<ModuleImport.Native>().Select(static n => n.Symbol).Order(StringComparer.Ordinal));
    }

    // 'create' is an ordinary name to a file that declares its own.
    [Fact]
    public async Task AProgramsOwnCreateIsItsOwn()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function create<T>(value: T): T { return value; }
            const make = create;
            console.log(create<string>("mine"), make(1));
            """);
        Assert.Equal(("", "mine 1\n"), (run.StandardError, run.StandardOutput));
    }

    // The profile's 'create' is the one global a module can export, under any name.
    [Fact]
    public async Task AModuleExportsCreate()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("kernel.ts", Kernel + "export { create, create as open };\nexport default create;\ncreate<IPart>().size();"),
            ("again.ts", "export { open as make } from './kernel.ts';\nexport * from './kernel.ts';"), ("app.ts", """
            import { create, make, type IPart } from "./again.ts";
            import * as kernel from "./kernel.ts";
            import root from "./kernel.ts";
            root<IPart>().size();
            create<IPart>().size();
            make<IPart>().size();
            kernel.open<IPart>().size();
            """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(["", "IPart.size"], compiled.Image!.Imports.OfType<ModuleImport.Native>().Select(static n => n.Symbol).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("export { parseInt };", "TS2661: Cannot export 'parseInt'")]
    [InlineData("export { setTimeout };", "TS2661: Cannot export 'setTimeout'")]
    [InlineData("export { Error as create };", "TS2661: Cannot export 'Error'")]
    [InlineData("export { creates };", "creates")]
    public async Task NoOtherUndeclaredNameIsExported(string source, string message)
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("a.ts", source), ("app.ts", "import * as a from './a.ts';\nexport { a };"));
        Assert.False(compiled.Succeeded);
        Assert.Contains(TypeScriptProjects.Messages(compiled), m => m.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AModulesOwnCreateIsTheOneItExports()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [("own.ts", "function create<T>(value: T): T { return value; }\nexport { create };"),
            ("app.ts", "import { create } from './own.ts';\nconst make = create;\nconsole.log(create('mine'), make(1));")]);
        Assert.Equal(("", "mine 1\n"), (run.StandardError, run.StandardOutput));
    }

    [Fact]
    public async Task AnAmbientCreateCannotBeReExportedAsAValue()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("a.ts", "export { create as open };"), ("app.ts", "import * as a from './a.ts';\nconst all = a;\nexport { all };"));
        Assert.Null(compiled.Image);
        var error = Assert.Single(compiled.Diagnostics.Items);
        Assert.Equal("TS2661", error.ExternalCode);
        Assert.Equal("Cannot export 'create'. Only local declarations can be exported from a module.", error.Message);
    }

    private const string Both = """
        /** @library a */ export interface A { get(): number; }
        /** @library a */ export declare const A: { open(x?: number): A; };
        interface Shape { get(): number; }

        """;

    [Theory]
    [InlineData("const a = A;", "names the static methods of a native interface, not a value")]
    [InlineData("const a = { A };", "names the static methods of a native interface, not a value")]
    [InlineData("const open = A.open;", null)]
    [InlineData("A['open']();", "names the static methods of a native interface, not a value")]
    [InlineData("const { open } = A;", "names the static methods of a native interface, not a value")]
    [InlineData("A?.open();", "names the static methods of a native interface, not a value")]
    [InlineData("console.log(typeof A);", "names the static methods of a native interface, not a value")]
    [InlineData("const make = create;", "'create' can only be called")]
    [InlineData("create();", "makes the host's handle of one native interface")]
    [InlineData("create<Shape>();", "makes the host's handle of one native interface")]
    [InlineData("create<A | undefined>();", "makes the host's handle of one native interface")]
    [InlineData("function f<T extends A>(): T { return create<T>(); }", "makes the host's handle of one native interface")]
    [InlineData("globalThis.create<A>();", "is not read through 'globalThis'. Write 'create'")]
    public async Task OnlyACallNamesThem(string source, string? message) => await NativeInterfaceTests.Refused(Both + source, message);

    [Fact]
    public async Task AModuleWithStaticsIsNoValue()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("a.ts", Both), ("app.ts", "import * as a from './a.ts';\nconst all = a;\nexport { all };"));
        Assert.Contains(compiled.Diagnostics.Items, static d => d.Message.Contains("This module is used as a value, but 'A' has none", StringComparison.Ordinal));
    }

    private const string A = "/** @library a */ export interface A { f(): void; }\n";

    [Theory]
    [InlineData("/** @library a */ declare const S: { f(): void; };", "must be declared with 'export'")]
    [InlineData("/** @library a */ export const S: { f(): void; } = { f() {} };", "are written 'export declare const IName")]
    [InlineData("/** @library a */ export declare let S: { f(): void; };", "are written 'export declare const IName")]
    [InlineData("/** @library a */ export declare const S: { f(): void; }, R: { f(): void; };", "are written 'export declare const IName")]
    [InlineData("/** @library a */ export declare const S: number;", "are written 'export declare const IName")]
    [InlineData("/** @library a */ export declare const S: {};", "declares no static member")]
    [InlineData("/** @library */ export declare const S: { f(): void; };", "'@library' takes one library name")]
    [InlineData(A + "/** @library b */ export declare const A: { g(): void; };", "must have the same '@library', '@version', '@grants' and '@namespace' tags")]
    [InlineData(A + "/** @library a\n * @version 2 */ export declare const A: { g(): void; };", "must have the same")]
    [InlineData("export interface S { f(): void; }\n/** @library a */ export declare const S: { g(): void; };", "must have the same")]
    [InlineData(A + "/** @library a */ export declare const A: { f(): void; };", "more than one signature")]
    [InlineData("/** @library a */ export declare const S: { f(): void; f(x: number): void; };", "more than one signature")]
    [InlineData("/** @library a */ export declare const S: { f?(): void; };", "cannot be optional")]
    [InlineData("/** @library a */ export declare const S: { f<T>(): void; };", "cannot have type parameters")]
    [InlineData("/** @library a */ export declare const S: { f(x: Map<string, number>): void; };", "The parameter 'x' of the native method 'S.f' does not cross to the host")]
    [InlineData("/** @library a */ export declare const S: { f(x?: number | null): void; };", "it may be omitted or absent")]
    [InlineData("/** @library a */ export declare const S: { f(x: number = 1): void; };", null)]
    public async Task AMalformedOrUnbuiltDeclarationIsRefused(string source, string? message) => await NativeInterfaceTests.Refused(source, message);

    [Fact]
    public async Task UnmarkedAmbientStaticsHaveNoLayout()
    {
        var diagnostics = (await Toolchain.CompileAsync("export declare const S: { f(): void; };")).Diagnostics;
        var error = Assert.Single(diagnostics.Items);
        Assert.True(error.IsError);
        Assert.Equal("declare-on-value", error.Rule);
    }

    private static async Task<List<string>> RunAsync(string source)
    {
        var lines = new List<string>();
        using var machine = await NativeInterfaceTests.LoadAsync(Kernel + source, Parts(), Log(lines));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        return lines;
    }

    private static (RillNativeLibrary, uint) Log(List<string> lines)
    {
        var log = new RillNativeLibrary("test.log", 1);
        log.Interface("Log").Method("Log.line", call => lines.Add(call.ReadString(call.Argument(0))!), slots: "v:s");
        return (log, 0);
    }

    // A part's host ID is its scale. An absent argument is the null cell; a scalar given to an
    // optional parameter is boxed.
    private static (RillNativeLibrary, uint) Parts(bool makes = true)
    {
        var opened = 0;
        var parts = new RillNativeLibrary("test.parts", 3, "read", "write");
        parts.Interface("IPart", requiredRights: 1, create: call => call.Return(makes ? call.NewHost(call.ResultType, 1) : default))
            .Method("IPart.size", call => call.Return(RillValue.FromDouble(
                call.HostId(call.Argument(0)) * (call.ReadString(call.Argument(1)) == "mm" ? 25.4 : 1))), slots: "d:os")
            .Method("IPart.move", call => call.Return(call.NewString(string.Join(' ',
                FormattableString.Invariant($"{call.Argument(1).AsDouble()}"),
                Given(call, 2, value => FormattableString.Invariant($"{call.Unbox(value).AsDouble()}")),
                Given(call, 3, value => $"{call.Unbox(value).AsBoolean()}"),
                Given(call, 4, value => $"{call.HostId(value)}")))), slots: "s:odooo")
            .Method("IPart.open", call =>
            {
                opened++;
                call.Return(call.NewHost(call.ResultType, call.Argument(1).Cell == 0 ? 1 : (ulong)call.Unbox(call.Argument(1)).AsDouble()));
            }, slots: "o:so")
            .Method("IPart.count", call => call.Return(RillValue.FromDouble(opened)), slots: "d:");
        return (parts, 3);

        static string Given(RillNativeCall call, int index, Func<RillValue, string> text) =>
            call.Argument(index) is { Cell: not 0 } value ? text(value) : "-";
    }
}
