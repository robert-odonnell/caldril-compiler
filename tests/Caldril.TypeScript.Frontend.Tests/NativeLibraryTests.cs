using Caldril.Hosting;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend.Tests;

// Native interfaces a TypeScript library publishes: one library
// declares the natives of two host libraries, and several programs import it, hold and pass its
// handles and call their methods.
public sealed partial class NativeLibraryTests
{
    private const string Kernel = """
        /** A body of a document.
         * @library modelling.kernel
         * @version 2
         * @grants model
         * @namespace Modelling
         */
        export interface IBody {
            name(): string;
            volume(scale: number): number;
        }

        /** A document of the kernel.
         * @library modelling.kernel
         * @version 2
         * @grants model
         * @namespace Modelling
         */
        export interface IDocument {
            box(width: number, height: number): IBody;
            holds(body: IBody): boolean;
        }
        """;

    private const string Run = """
        import type { IDocument } from "./kernel.ts";

        /** The run that asked for the model. It has no namespace of its own.
         * @library modelling.run
         * @grants run
         *   log
         */
        export interface IRun {
            document(): IDocument;
            note(text: string, value: number): void;
            audit(): IAudit;
        }

        /** @library modelling.run
         * @grants audit */
        export interface IAudit { record(text: string): void; }
        """;

    // Ordinary TypeScript over the handles: a function, a class, a generic, a shape and a module variable.
    private const string Parts = """
        import type { IBody, IDocument } from "./kernel.ts";
        import type { IRun } from "./run.ts";
        export type { IBody } from "./kernel.ts";

        export interface Placed { readonly body: IBody; readonly at: number; }
        export class Part {
            readonly bodies: IBody[] = [];
            constructor(readonly doc: IDocument, public main?: IBody) {}
            add(width: number): IBody {
                const body = this.doc.box(width, 2);
                this.bodies.push(body);
                this.main ??= body;
                return body;
            }
        }
        export let count = 0;
        export function place(body: IBody, at: number): Placed { count++; return { body, at }; }
        export function last<T>(items: readonly T[]): T | undefined { return items[items.length - 1]; }
        export function named(bodies: readonly IBody[]): Map<string, IBody> {
            const map = new Map<string, IBody>();
            for (const body of bodies) map.set(body.name(), body);
            return map;
        }
        export class Box<T> { constructor(public value: T) {} map(change: (value: T) => T): Box<T> { return new Box(change(this.value)); } }
        export function each(doc: IDocument, widths: number[], made: (body: IBody, at: number) => void): IBody[] {
            return widths.map((width, at) => { const body = doc.box(width, 1); made(body, at); return body; });
        }
        export function find(bodies: IBody[], name?: string): IBody | undefined { return bodies.find(body => body.name() === name); }
        export async function later(body: IBody): Promise<IBody> { await Promise.resolve(); return body; }
        export let chosen: IBody | undefined;
        export function choose(body: IBody): void { chosen = body; }
        export function report(run: IRun, body: IBody): void { run.audit().record(`${body.name()}!`); }
        """;

    private static Task<TypeScriptLibrary> ModellingAsync() =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Modelling", [], ("kernel.ts", Kernel), ("run.ts", Run), ("parts.ts", Parts));

    private const string Open = """
        import type { IBody, IDocument } from "Modelling/kernel.ts";
        import type { IRun } from "Modelling/run.ts";
        function open(): IRun { return create<IRun>(); }

        """;

    private static async Task<HilUnit> ObjectAsync(TypeScriptLibrary library) =>
        HilLink.Create(await Toolchain.RuntimeLibraryAsync(), [library.Module]).Libraries.Single(u => u.Code.Name == library.Name);

    // spec: CMP-NATIVE-001(5)
    [Fact]
    public async Task TheObjectCarriesNativeContractsAndDeclarations()
    {
        var library = await ModellingAsync();
        var unit = await ObjectAsync(library);
        Assert.Equal("""
            /**
             * @library modelling.run
             * @grants run log
             */
            export interface IRun {
                document(): IDocument;
                note(text: string, value: number): void;
                audit(): IAudit;
            }
            /**
             * @library modelling.run
             * @grants audit
             */
            export interface IAudit { record(text: string): void; }

            """.ReplaceLineEndings("\n"), unit.Scopes.Single(s => s.Name == "run.ts").Text.ReplaceLineEndings("\n").Split(";\n", 2)[1]);
        Assert.Contains(" * @version 2\n * @grants model\n * @namespace Modelling\n */\nexport interface IDocument {", unit.Scopes.Single(s => s.Name == "kernel.ts").Text, StringComparison.Ordinal);
        var natives = unit.Project.LocalNatives.Values;
        Assert.Equal(["Modelling/IBody", "Modelling/IDocument", "run.ts/IAudit", "run.ts/IRun"],
            natives.Select(static type => (type.Contract.Namespace ?? Path.GetFileName(type.Id.File)) + "/" + type.Id.Name).Order(StringComparer.Ordinal));
        Assert.All(natives, static type => Assert.True(type.Members[""].IsFactory));
        var run = unit.Project.LocalNatives[new("Modelling/run.ts", "IRun")];
        Assert.Equal(["run", "log"], run.Contract.Grants);
        Assert.Equal("IDocument", run.Members["document"].Result.Id.Name);
        Assert.Equal("Modelling/kernel.ts", run.Members["document"].Result.Id.File);
        Assert.Empty(unit.Dependencies);
    }

    // The import an importing program makes is the library's own, so one host registration serves both.
    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4)
    [Fact]
    public async Task AProgramsImportsAreTheLibrarysOwn()
    {
        var library = await ModellingAsync();
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", Open + """
            const run = open();
            const body = run.document().box(1, 2);
            run.note(body.name(), body.volume(1));
            """));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        var own = (await ObjectAsync(library)).Project;
        var imported = program.Image!.Imports.OfType<ModuleImport.Native>().ToDictionary(static native => native.Symbol);
        Assert.Empty(program.Image.References);
        Assert.Equal(["", "IAudit.record", "IBody.name", "IBody.volume", "IDocument.box", "IRun.audit", "IRun.document", "IRun.note"], imported.Keys.Order(StringComparer.Ordinal));
        foreach (var operation in own.NativeCalls.Values)
        {
            var native = imported[operation.Symbol];
            var declared = own.LocalNatives[operation.Owner].Contract;
            Assert.Equal((declared.Library, declared.Version, operation.Owner.Name, operation.IsStatic, operation.IsFactory),
                (native.Library, native.Version, native.Interface, native.IsStatic, native.IsCreate));
            Assert.Equal(declared.Grants.AsEnumerable(), native.Rights);
            Assert.Equal(operation.Parameters.Length, native.ExpectedSignature.Parameters.Length);
            Assert.Equal("app", ((ModuleTypeIdentity.Nominal)((ModuleTypeReference.Closed)native.InterfaceType).Type.Identity).Module.Value);
        }
    }

    // Several programs over one library, each holding the handles in its own way.
    [Theory]
    [InlineData("""
        const run = open();
        const doc = run.document();
        const first: IBody = doc.box(1, 2);
        const kept = [first, doc.box(3, 4)];
        let seen: IBody | undefined;
        for (const body of kept) { if (body === first) seen = body; }
        run.note(seen?.name() ?? "none", kept.length);
        run.note(kept[1].name(), kept[1].volume(2));
        run.note(doc.holds(first) ? "held" : "lost", 0);
        """, new[] { "body2 2", "body12 24", "held 0" })]
    [InlineData("""
        import { Part, count, last, named, place, report, type Placed } from "Modelling/parts.ts";
        class Lid extends Part { lid(): IBody { return this.add(5); } }
        const run = open();
        const part = new Lid(run.document());
        const lid = part.lid();
        part.add(6);
        report(run, lid);
        report(run, last(part.bodies)!);
        const placed: Placed = place(lid, 3);
        run.note(placed.body === part.main ? "same" : "other", placed.at + count);
        run.note(named(part.bodies).get("body12")!.name(), part.bodies.length);
        """, new[] { "audit body10!", "audit body12!", "same 4", "body12 2" })]
    [InlineData("""
        import { Box, choose, chosen, each, find, later, type Placed } from "Modelling/parts.ts";
        const run = open();
        const bodies = each(run.document(), [1, 2, 3], (body, at) => run.note(body.name(), at));
        run.note(find(bodies)?.name() ?? "none", 0);
        const two = find(bodies, "body2");
        const box = new Box(bodies[0]).map(body => two ?? body);
        run.note(box.value.name(), box.value === bodies[1] ? 1 : 0);
        choose(bodies[2]);
        run.note(chosen!.name(), chosen!.volume(2));
        const placed: Placed[] = bodies.map((body, at) => ({ body, at }));
        const { body, at } = { ...placed[1], at: 9 };
        run.note(body.name(), at);
        async function wait(): Promise<void> { const body = await later(bodies[0]); run.note(body.name(), body === bodies[0] ? 1 : 0); }
        await wait();
        """, new[] { "body1 0", "body2 1", "body3 2", "none 0", "body2 1", "body3 6", "body2 9", "body1 1" })]
    public async Task AProgramHoldsTheLibrarysHandles(string source, string[] expected)
    {
        var lines = new List<string>();
        using var machine = await LoadAsync([await ModellingAsync()], source, lines);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(expected, lines);
    }

    // A library over the library: its signatures name the first one's interfaces.
    [Fact]
    public async Task AnotherLibraryPassesTheHandlesOn()
    {
        var modelling = await ModellingAsync();
        var fittings = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Fittings", [modelling], ("bolt.ts", """
            import type { IDocument } from "Modelling/kernel.ts";
            import type { IBody } from "Modelling/parts.ts";
            /** @library fittings
             * @namespace Fittings */
            export interface IFinish { apply(body: IBody): IBody; }
            export function bolt(doc: IDocument): IBody { return doc.box(4, 1); }
            """));
        var lines = new List<string>();
        using var machine = await LoadAsync([modelling, fittings], """
            import { bolt, type IFinish } from "Fittings/bolt.ts";
            function finish(finish: IFinish, body: IBody): IBody { return finish.apply(body); }
            const run = open();
            const made = bolt(run.document());
            run.note(made.name(), made.volume(1));
            """, lines);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["body4 4"], lines);
    }

    // The program itself records nothing: the only call that needs `audit` is the library's.
    // spec: VM-NATIVE-001(2), VM-NATIVE-001(3)
    [Fact]
    public async Task AGrantTheLibrarysCallNeedsIsTheProgramsToHave()
    {
        const string source = """
            import { report } from "Modelling/parts.ts";
            const run = open();
            report(run, run.document().box(1, 1));
            """;
        var lines = new List<string>();
        var library = await ModellingAsync();
        var refused = await Assert.ThrowsAsync<RillException>(() => LoadAsync([library], source, lines, run: 3));
        Assert.Contains("grant modelling.run:audit is not given; needed by IAudit.record", refused.Message, StringComparison.Ordinal);
        Assert.Empty(lines);
        using var machine = await LoadAsync([library], source, lines);
        Assert.Equal(RillExitStatus.Returned, machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken).Status);
        Assert.Equal(["audit body1!"], lines);
    }

    [Theory]
    [InlineData("const body: IBody = { name() { return ''; }, volume(scale) { return scale; } };", "Only the host makes a value of a native interface")]
    [InlineData("class Fake implements IBody { name(): string { return ''; } volume(scale: number): number { return scale; } }", "a class cannot implement it")]
    [InlineData("interface More extends IBody { more(): void; }", "an ordinary interface cannot extend it")]
    [InlineData("/** @library modelling.kernel */ export interface IOwn { name(): string; volume(scale: number): number; }\nfunction f(own: IOwn): IBody { return own; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(doc: IDocument): IBody { return doc as unknown as IBody; }", "cannot be asserted")]
    [InlineData("function f(body: IBody): () => string { return body.name; }", "can only be called")]
    [InlineData("function f({ name }: IBody): void {}", "its methods can only be called")]
    [InlineData("function f(body: IBody, doc: IDocument): boolean { return body === doc; }", "This comparison appears to be unintentional because the types 'IBody' and 'IDocument' have no overlap.")]
    public async Task AnImportedHandleIsNominalAndOpaque(string source, string message)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [(await ModellingAsync()).Module], ("app.ts", Open + source));
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    // A library whose text and contract disagree was not written by this compiler, or was altered.
    [Theory]
    [InlineData("@version 2", "@version two", "'@version' takes one whole number")]
    [InlineData("@namespace Modelling", "@namespace Other", "disagrees with its declarations")]
    [InlineData("volume(scale: number)", "volume(scale: string)", "disagrees with its declarations")]
    public async Task AnAlteredLibraryIsRefused(string from, string to, string message)
    {
        var library = await ModellingAsync();
        var altered = await LibraryObjects.ChangeDeclarationAsync(library.Module, "kernel.ts",
            text => text.Replace(from, to, StringComparison.Ordinal));
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [altered], ("app.ts", """
            import type { IBody } from "Modelling/kernel.ts";
            export function name(body: IBody): string { return body.name(); }
            """));
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    private static Task<RillMachine> LoadAsync(TypeScriptLibrary[] libraries, string source, List<string> lines, uint run = 7) =>
        LoadAsync(libraries, Open + source, machine => Register(machine, lines, run));

    private static async Task<RillMachine> LoadAsync(TypeScriptLibrary[] libraries, string source, Action<RillMachine> register, params (string Path, string Text)[] others)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [.. libraries.Select(static library => library.Module)], [("app.ts", source), .. others]);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        var machine = RillMachine.Create();
        try
        {
            machine.LoadModule(ModuleContentDigest.Serialize(compiled.Image!));
            register(machine);
            machine.SelectEntry();
            return machine;
        }
        catch
        {
            machine.Dispose();
            throw;
        }
    }

    // The host's side of the library: a body's id is its volume.
    private static void Register(RillMachine machine, List<string> lines, uint run)
    {
        var kernel = new RillNativeLibrary("modelling.kernel", 2, "model")
        {
            // The names the host reads its types by, whichever module calls them.
            Bind = static types => types.Find(RillTypeKind.Native, "Modelling.IDocument") != RillType.None &&
                types.Find(RillTypeKind.Native, "run.ts.IRun") != RillType.None ? null : "the library's types have other names",
        };
        kernel.Interface("IBody", requiredRights: 1)
            .Method("IBody.name", call => call.Return(call.NewString(FormattableString.Invariant($"body{Id(call)}"))), slots: "s:o")
            .Method("IBody.volume", call => call.Return(RillValue.FromDouble(Id(call) * call.Argument(1).AsDouble())), slots: "d:od");
        kernel.Interface("IDocument", requiredRights: 1)
            .Method("IDocument.box", call => call.Return(call.NewHost(call.ResultType, (ulong)(call.Argument(1).AsDouble() * call.Argument(2).AsDouble()))), slots: "o:odd")
            .Method("IDocument.holds", call => call.Return(RillValue.FromBoolean(true)));
        var runs = new RillNativeLibrary("modelling.run", 1, "run", "log", "audit");
        runs.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.document", call => call.Return(call.NewHostIn(call.ResultType, 0, 7)), slots: "o:o")
            .Method("IRun.audit", call => call.Return(call.NewHost(call.ResultType, 2)), slots: "o:o")
            .Method("IRun.note", call => lines.Add(FormattableString.Invariant($"{call.ReadString(call.Argument(1))} {call.Argument(2).AsDouble()}")), requiredRights: 2);
        runs.Interface("IAudit", requiredRights: 4).Method("IAudit.record", call => lines.Add("audit " + call.ReadString(call.Argument(1))));
        var fittings = new RillNativeLibrary("fittings", 1);
        fittings.Interface("IFinish").Method("IFinish.apply", call => call.Return(call.Argument(1)), slots: "o:oo");
        machine.RegisterNatives(kernel, 1);
        machine.RegisterNatives(runs, run);
        machine.RegisterNatives(fittings, 0);

        static ulong Id(RillNativeCall call) => call.HostId(call.Argument(0));
    }
}
