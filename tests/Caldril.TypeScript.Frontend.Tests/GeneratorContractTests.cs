using Caldril.Hosting;

namespace Caldril.TypeScript.Frontend.Tests;

// A whole generator product in TypeScript: a contract library with an interface over the host's
// types and its provision token, a library that re-exports both, two libraries of generators, and
// a program that a host asks to run one generator by its key, in an isolate of its own.
public sealed class GeneratorContractTests
{
    private const string Contract = """
        /** @library cad.kernel
         * @grants model
         * @namespace Cad */
        export interface IDocument { title(): string; }
        /** @library cad.kernel
         * @grants model
         * @namespace Cad */
        export declare const IDocument: { create(title: string): IDocument; };

        export type GeneratorArgument = number | string | boolean;
        /** @library cad.kernel
         * @grants model
         * @namespace Cad */
        export interface GeneratorArguments { readonly [name: string]: GeneratorArgument | undefined; }

        export interface GeneratorInput {
            readonly name: string;
            readonly label?: string;
            readonly value?: GeneratorArgument;
        }

        export interface IGenerator {
            readonly inputs?: readonly GeneratorInput[];
            build(args?: GeneratorArguments): IDocument | Promise<IDocument>;
        }
        export const Parts: Provision<IGenerator> = Symbol("parts");
        """;

    private const string Sdk = """
        export { Parts, IDocument } from "Contract/contract.ts";
        export type { GeneratorArgument, GeneratorArguments, GeneratorInput, IGenerator } from "Contract/contract.ts";
        """;

    private const string Washers = """
        import { IDocument, Parts, type GeneratorArguments, type GeneratorInput, type IGenerator } from "Sdk/index.ts";
        export class Washer implements IGenerator {
            readonly inputs: readonly GeneratorInput[] = [{ name: "size", label: "Size", value: 8 }, { name: "finish" }];
            build(args?: GeneratorArguments): IDocument { return IDocument.create(`washer ${args?.size ?? "standard"}`); }
        }
        // A writable field, and no use of the arguments.
        export class Shim implements IGenerator {
            inputs: readonly GeneratorInput[] = [{ name: "gap", value: 0.5 }];
            build(): IDocument { return IDocument.create("shim"); }
        }
        provide(Parts, Washer);
        provide(Parts, Shim);
        """;

    private const string Bolts = """
        import { IDocument, Parts, type GeneratorArguments, type IGenerator } from "Sdk/index.ts";
        export abstract class Fastener implements IGenerator {
            abstract name(args?: GeneratorArguments): string;
            async build(args?: GeneratorArguments): Promise<IDocument> { await Promise.resolve(); return IDocument.create(this.name(args)); }
        }
        export class Bolt extends Fastener { name(args?: GeneratorArguments): string { return `bolt ${args?.finish ?? "plain"}`; } }
        export class Nut implements IGenerator { async build(): Promise<IDocument> { return IDocument.create("nut"); } }
        export class LockNut extends Nut { override async build(): Promise<IDocument> { return IDocument.create("lock " + (await super.build()).title()); } }
        provide(Parts, Bolt);
        provide(Parts, Nut);
        provide(Parts, LockNut);
        """;

    private const string Program = """
        import { Parts, type GeneratorArguments } from "Sdk/index.ts";
        import "Washers/washer.ts";
        import "Bolts/bolt.ts";

        /** @library cad.job
         * @grants run */
        export interface Job {
            readonly module: string;
            readonly digest: string;
            readonly type: string;
            args(): GeneratorArguments | undefined;
            done(result: string): void;
        }
        /** @library cad.job
         * @grants run */
        export declare const Job: { next(): Job | undefined; current(): Job; };

        function make(moduleName: string, digest: string, type: string): string {
            return runIsolated(async () => {
                const generator = providers(Parts).get(ProviderKey.fromText(moduleName, digest, type)).create();
                const inputs = generator.inputs?.map(input => `${input.name}:${input.label ?? "-"}:${input.value ?? "-"}`).join(",") ?? "none";
                const document = await generator.build(Job.current().args());
                return `${document.title()} [${inputs}]`;
            }, { grants: ["cad.kernel", "cad.job"] });
        }
        function missing(digest: string): string {
            try {
                providers(Parts).get(ProviderKey.fromText("Washers", digest, "washer.ts/Washer"));
                return "found";
            } catch (error) {
                return error instanceof Error ? "caught: " + error.message : "?";
            }
        }
        for (let job = Job.next(); job !== undefined; job = Job.next()) {
            try {
                job.done(make(job.module, job.digest, job.type));
            } catch (error) {
                job.done(error instanceof Error ? "error: " + error.message : "?");
                job.done(missing(job.digest));
            }
        }
        """;

    // spec: CMP-TOKEN-003(1), CMP-TOKEN-003(4), CONTRACT-HOST-011
    [Fact]
    public async Task AHostRunsAGeneratorByItsKeyInAnIsolate()
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Contract", [], ("contract.ts", Contract));
        var sdk = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sdk", [contract], ("index.ts", Sdk));
        var washers = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Washers", [contract, sdk], ("washer.ts", Washers));
        var bolts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Bolts", [contract, sdk], ("bolt.ts", Bolts));
        TypeScriptLibrary[] libraries = [contract, sdk, washers, bolts];
        var host = new Host();
        using var program = await PrepareAsync(libraries, Program, host);

        // The host names the token by the module and file that declare it. The re-exporting one has no token.
        var providers = program.Providers("Contract", "contract.ts/Parts");
        Assert.All(providers, provider => Assert.Equal(
            libraries.Single(library => library.Name == provider.Module).Module.Digest,
            provider.Digest, ignoreCase: true));
        Assert.Equal(["Bolts bolt.ts/Bolt", "Bolts bolt.ts/LockNut", "Bolts bolt.ts/Nut", "Washers washer.ts/Shim", "Washers washer.ts/Washer"],
            providers.Select(static provider => $"{provider.Module} {provider.Type}").Order(StringComparer.Ordinal));
        Assert.Throws<RillException>(() => program.Providers("Sdk", "index.ts/Parts"));

        var stale = new RillProvider("Washers", new string('0', 64), "washer.ts/Washer");
        host.Queue = [.. providers.OrderBy(static provider => provider.Type, StringComparer.Ordinal), stale, stale with { Type = "washer.ts/Gone" }];
        Run(program);
        var missing = $"no provider Washers@{stale.Digest}:washer.ts/Washer for Contract:contract.ts/Parts";
        Assert.Equal([
            "bolt zinc [none]",
            "lock nut [none]",
            "nut [none]",
            "shim [gap:-:0.5]",
            "washer 12 [size:Size:8,finish:-:-]",
            "error: " + missing,
            "caught: " + missing,
            "error: " + missing.Replace("/Washer", "/Gone", StringComparison.Ordinal),
            "caught: " + missing,
        ], host.Results);
    }

    // The consumer's whole shape: one namespace for a contract file with natives of two host
    // libraries, a record, the root handle and a provision; a library that re-exports the token; and
    // a project whose two parts each take the root handle where their file starts.
    [Fact]
    public async Task AProjectOfTwoPartsRunsEachInAnIsolate()
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@cad", [], ("contract.ts", """
            /** @namespace Cad */

            export interface Size { width: number; depth?: number; }
            /** @library cad.kernel
             * @grants model */
            export interface IDocument { readonly title: string; }
            /** @library cad.kernel
             * @grants model */
            export declare const IDocument: { box(name: string, size: Size): IDocument; };
            /** @library cad.run
             * @grants run */
            export interface IRun { note(text: string): void; }
            export interface IPart { build(): IDocument | Promise<IDocument>; }
            export const Parts: Provision<IPart> = Symbol("parts");
            export { create };
            """));
        var sdk = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "@cad/sdk", [contract], ("index.ts", """
            export { Parts, IDocument, create, type IPart, type IRun, type Size } from "@cad/contract";
            """));
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "CadParts", [contract, sdk],
            ("lid.ts", """
                import { create, IDocument, Parts, type IPart, type IRun, type Size } from "@cad/sdk/index";
                const run = create<IRun>();
                const size: Size = { width: 4 };
                export class Lid implements IPart { build(): IDocument { run.note("making a lid"); return IDocument.box("lid", size); } }
                provide(Parts, Lid);
                """),
            ("tray.ts", """
                import { create, IDocument, Parts, type IPart, type IRun } from "@cad/sdk/index";
                const run = create<IRun>();
                export class Tray implements IPart {
                    async build(): Promise<IDocument> { await Promise.resolve(); run.note("making a tray"); return IDocument.box("tray", { width: 9, depth: 2 }); }
                }
                provide(Parts, Tray);
                """));
        TypeScriptLibrary[] libraries = [contract, sdk, parts];
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [.. libraries.Select(static library => library.Module)],
            ("app.ts", """
                import { create, Parts, type IRun } from "@cad/sdk/index";
                import "CadParts/lid";
                import "CadParts/tray";
                const run = create<IRun>();
                for (const part of providers(Parts)) {
                    const key = part.key();
                    const [module, digest, type] = [key.moduleName(), key.digest(), key.typeName()];
                    run.note(runIsolated(async () => (await providers(Parts).get(ProviderKey.fromText(module, digest, type)).create().build()).title,
                        { grants: ["cad.kernel", "cad.run"] }));
                }
                """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));

        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        using var machine = RillMachine.Create();
        Assert.Empty(compiled.Image!.References);
        machine.LoadModule(Caldril.Modules.ModuleContentDigest.Serialize(compiled.Image!));
        List<string> titles = [], notes = [];
        var kernel = new RillNativeLibrary("cad.kernel", 1, "model")
        {
            Bind = static types => types.Find(RillTypeKind.Native, "Cad.IDocument") != RillType.None && types.Find(RillTypeKind.Record, "Cad.Size") != RillType.None
                ? null : "the contract's types have other names",
        };
        kernel.Interface("IDocument", requiredRights: 1)
            .Method("IDocument.box", call =>
            {
                titles.Add($"{call.ReadString(call.Argument(0))} {NativeCrossingTests.Show(call, call.Argument(1), call.ArgumentType(1))}");
                call.Return(call.NewHost(call.ResultType, (ulong)titles.Count));
            })
            .Method("IDocument.title", call => call.Return(call.NewString(titles[(int)call.HostId(call.Argument(0)) - 1])));
        var runs = new RillNativeLibrary("cad.run", 1, "run");
        runs.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.note", call => notes.Add(call.ReadString(call.Argument(1))!));
        machine.RegisterNatives(kernel, 1);
        machine.RegisterNatives(runs, 1);
        machine.GrantRoot(5, 16);
        machine.SelectEntry();
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["making a lid", "lid Cad.Size{width=4, depth=null}", "making a tray", "tray Cad.Size{width=9, depth=2}"], notes);
    }

    // spec: section 5, Async. Every caller of `build(): T | Promise<T>` takes its result this way.
    [Fact]
    public async Task AValueOrAPromiseOfItIsAwaited()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Part { constructor(readonly name: string) {} }
            const later = async (name: string): Promise<Part> => { await Promise.resolve(); return new Part(name); };
            let made = 0;
            const make = (name: string, wait: boolean): Part | Promise<Part> => { made++; return wait ? later(name) : new Part(name); };
            console.log((await Promise.resolve(make("now", false))).name, (await Promise.resolve(make("later", true))).name);
            console.log((await make("now", false)).name, (await make("later", true)).name, made);
            const given: number | Promise<number> = [4, Promise.resolve(5)][1]!;
            console.log(await Promise.resolve(given), Promise.resolve(given) === given);
            const fail = (): number | Promise<number> => Promise.reject<number>(new Error("no"));
            try { await Promise.resolve(fail()); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
            try { await fail(); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
            let order = "";
            const turn = async () => { const value: number | Promise<number> = [1, Promise.resolve(2)][0]!; await value; order += "then its turn"; };
            const turned = turn();
            order += "plain, ";
            await turned;
            console.log(order);
            """);
        Assert.Equal("now later\nnow later 4\n5 true\nno\nno\nplain, then its turn\n", run.StandardOutput);
    }

    // The interface in one project, with no provision: seen by its callers and written by its classes.
    [Theory]
    [InlineData("build(args?: ID): ID { return args ?? ID.make(); }")]
    [InlineData("async build(args?: ID): Promise<ID> { return args ?? ID.make(); }")]
    [InlineData("build(args?: ID): ID | Promise<ID> { return args ?? Promise.resolve(ID.make()); }")]
    public async Task AnInterfaceMethodReturnsAHandleOrAPromiseOfOne(string build)
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "P", null, [], ("a.ts", $$"""
            /** @library k */
            export interface ID { text(): string; }
            /** @library k */
            export declare const ID: { make(): ID; };
            export interface G { readonly inputs?: readonly string[]; build(args?: ID): ID | Promise<ID>; }
            export class C implements G { readonly inputs?: readonly string[]; {{build}} }
            export async function run(g: G): Promise<string> { const made = await g.build(); return made.text(); }
            export const viewed: G = new C();
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
    }

    // spec: CMP-HIL-006(16). A class view that omits a member
    // cannot promise what a subclass stores under that name.
    [Fact]
    public async Task OptionalInputsRequireAKnownElementView()
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "P", null, [], ("a.ts", """
            export interface G { readonly inputs?: readonly string[]; build(): number }
            export class C implements G { build(): number { return 1; } }
            export class Hidden extends C { readonly inputs = [1]; }
            export function view(value: C): G { return value; }
            """));
        Assert.False(compilation.Succeeded);
        var problem = Assert.Single(compilation.Diagnostics.Items, d => d.IsError);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, problem.Refusal);
        Assert.Contains("is not in Caldril at level 3", problem.Message, StringComparison.Ordinal);
        Assert.Contains("inputs", problem.Message, StringComparison.Ordinal);
    }

    private const string Plates = """
        import { IDocument, Parts, type GeneratorInput, type IGenerator } from "Sdk/index.ts";
        export class PlateNumbers { inputs(): readonly GeneratorInput[] { return [{ name: "width", value: 40 }]; } }
        const SHARED: readonly GeneratorInput[] = [{ name: "shared", label: "Shared" }];
        export abstract class Base implements IGenerator {
            abstract readonly inputs: readonly GeneratorInput[];
            build(): IDocument { return IDocument.create("plate"); }
        }
        export class Plain { build(): IDocument { return IDocument.create("plain"); } }
        """;

    // An `inputs` with no written type has the type of its initializer.
    [Fact]
    public async Task AnInputsFieldMayTakeItsTypeFromItsInitializer()
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Contract", [], ("contract.ts", Contract));
        var sdk = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sdk", [contract], ("index.ts", Sdk));
        var plates = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Plates", [contract, sdk], ("plate.ts", Plates + "\n" + """
            export class Called implements IGenerator { readonly inputs = new PlateNumbers().inputs(); build(): IDocument { return IDocument.create("a"); } }
            export class Named implements IGenerator { readonly inputs = SHARED; build(): IDocument { return IDocument.create("b"); } }
            export class CalledBase extends Base { readonly inputs = new PlateNumbers().inputs(); }
            export class NamedBase extends Base { readonly inputs = SHARED; }
            export class NamedPlain extends Plain implements IGenerator { readonly inputs = SHARED; }
            provide(Parts, Called);
            provide(Parts, Named);
            provide(Parts, CalledBase);
            provide(Parts, NamedBase);
            provide(Parts, NamedPlain);
            """));
        var host = new Host();
        using var program = await PrepareAsync([contract, sdk, plates], Program.Replace("""
            import "Washers/washer.ts";
            import "Bolts/bolt.ts";
            """, "import \"Plates/plate.ts\";", StringComparison.Ordinal), host);
        host.Queue = [.. program.Providers("Contract", "contract.ts/Parts").OrderBy(static provider => provider.Type, StringComparer.Ordinal)];
        Run(program);
        Assert.Equal([
            "a [width:-:40]",       // Called
            "plate [width:-:40]",   // CalledBase
            "b [shared:Shared:-]",  // Named
            "plate [shared:Shared:-]",  // NamedBase
            "plain [shared:Shared:-]",  // NamedPlain
        ], host.Results.Where(static result => result != "found"));
    }

    [Theory]
    [InlineData("[{ name: \"gap\", value: 0.5 }]")]
    [InlineData("[] as const")]
    public async Task AnUntypedArrayLiteralIsAnInputsField(string value)
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Contract", [], ("contract.ts", Contract));
        var sdk = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sdk", [contract], ("index.ts", Sdk));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Plates", null, [contract.Module, sdk.Module], ("plate.ts", Plates + "\n" +
            $"export class Literal implements IGenerator {{ readonly inputs = {value}; build(): IDocument {{ return IDocument.create(\"a\"); }} }}\nprovide(Parts, Literal);"));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
    }

    private static async Task<RillProgram> PrepareAsync(TypeScriptLibrary[] libraries, string text, Host host)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [.. libraries.Select(static library => library.Module)], ("app.ts", text));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));

        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        var program = RillProgram.Create();
        Assert.Empty(compiled.Image!.References);
        program.LoadModule(Caldril.Modules.ModuleContentDigest.Serialize(compiled.Image!));
        program.RegisterNatives(host.Kernel);
        program.RegisterNatives(host.Jobs);
        program.Prepare();
        return program;
    }

    private static void Run(RillProgram program)
    {
        using var machine = program.CreateMachine();
        machine.GrantNatives("cad.kernel", 1);
        machine.GrantNatives("cad.job", 1);
        machine.GrantRoot(5, 16);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
    }

    private sealed class Host
    {
        public RillProvider[] Queue { get; set; } = [];
        public List<string> Results { get; } = [];
        public RillNativeLibrary Kernel { get; } = new("cad.kernel", 1, "model");
        public RillNativeLibrary Jobs { get; } = new("cad.job", 1, "run");

        public Host()
        {
            List<string> titles = [];
            var next = 0;
            Kernel.Interface("IDocument", requiredRights: 1)
                .Method("IDocument.create", call => { titles.Add(call.ReadString(call.Argument(0))!); call.Return(call.NewHost(call.ResultType, (ulong)titles.Count)); })
                .Method("IDocument.title", call => call.Return(call.NewString(titles[(int)call.HostId(call.Argument(0)) - 1])));
            Kernel.Interface("GeneratorArguments", requiredRights: 1).Method("GeneratorArguments.get", call => call.Return(call.ReadString(call.Argument(1)) switch
            {
                "size" => call.Box(call.Types.Items(call.ResultType).Single(item => call.Types.Kind(item) == RillTypeKind.F64), RillValue.FromDouble(12)),
                "finish" => call.NewString("zinc"),
                _ => RillValue.FromInt32(0),
            }));
            Jobs.Interface("Job", requiredRights: 1)
                .Method("Job.next", call => call.Return(next < Queue.Length ? call.NewHost(call.ResultType, (ulong)++next) : RillValue.FromInt32(0)))
                .Method("Job.current", call => call.Return(call.NewHost(call.ResultType, (ulong)next)))
                .Method("Job.module", call => call.Return(call.NewString(Of(call).Module)))
                .Method("Job.digest", call => call.Return(call.NewString(Of(call).Digest)))
                .Method("Job.type", call => call.Return(call.NewString(Of(call).Type)))
                .Method("Job.args", call => call.Return(call.NewHostIn(call.ResultType, 0, 1000)))
                .Method("Job.done", call => Results.Add(call.ReadString(call.Argument(1))!));
        }

        private RillProvider Of(RillNativeCall call) => Queue[(int)call.HostId(call.Argument(0)) - 1];
    }
}
