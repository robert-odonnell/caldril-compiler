using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Native interfaces: a tagged TypeScript interface is the host's, and a call
// of one of its methods is the native import a Caldril module would make.
public sealed partial class NativeInterfaceTests
{
    // Two libraries with their own grants, and a handle of one returned by the other.
    private const string Kernel = """
        /** A document of the kernel.
         * @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample
         */
        export interface IDocument {
            title(): string;
            area(width: number, height: number): number;
            holds(name: string): boolean;
            rename(name: string): void;
            same(other: IDocument): IDocument;
        }

        /**
         * @library sample.run
         * @grants run log
         * @namespace Sample
         */
        export interface IRun {
            document(): IDocument;
            note(text: string, value: number, flag: boolean): void;
        }

        """;

    private const string Open = "function open(): IRun { return create<IRun>(); }\n";

    private const string Program = Kernel + """
        function describe(doc: IDocument): string { return `${doc.title()}!`; }
        const run = create<IRun>();
        const doc = run.document();
        run.note(describe(doc), doc.area(3, 2.5), doc.holds("lid"));
        doc.rename("box");
        const kept: IDocument[] = [doc, run.document()];
        const maybe: IDocument | undefined = kept[1];
        run.note("again", kept.length, maybe === doc);
        const erased: unknown = doc;
        run.note(typeof erased, 0, true);
        run.note("same", 0, doc.same(doc) === doc);
        if (maybe) run.note(maybe.title(), 1, doc !== maybe);
        run.note(maybe?.title() ?? "none", 2, false);
        """;

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4), CMP-NATIVE-002(1), CMP-NATIVE-002(2)
    [Fact]
    public async Task ItsImportsAreTheOnesARillModuleMakes()
    {
        var compiled = await Toolchain.CompileAsync(Kernel + """
            export function use(run: IRun): void {
                const doc = run.document();
                doc.rename(doc.title());
                run.note("", doc.area(1, 2), doc.holds(""));
                doc.same(doc);
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var expected = Natives(CaldrilPrograms.Read("NativeKernel"));
        Assert.Equal(7, expected.Length);
        Assert.Equal(expected, Natives(compiled.Image!));
    }

    [Fact]
    public async Task ATypeScriptProgramCallsTheHost()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Program, lines, run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["plate! 7.5 True", "again 2 True", "object 0 True", "same 0 True", "box 1 False", "box 2 False"], lines);
    }

    // spec: VM-NATIVE-001(2), VM-NATIVE-001(3)
    [Fact]
    public async Task AMissingGrantRefusesTheProgramBeforeItRuns()
    {
        var lines = new List<string>();
        var refused = await Assert.ThrowsAsync<RillException>(() => LoadAsync(Program, lines, run: 1));
        Assert.Contains("grant sample.run:log is not given", refused.Message, StringComparison.Ordinal);
        Assert.Empty(lines);
    }

    [Fact]
    public async Task AMethodThatReturnsNoHandleTraps()
    {
        using var machine = await LoadAsync(Kernel + "create<IRun>().document();", [], run: 3, document: 0);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal((RillExitStatus.Trapped, "NullDeref"), (exit.Status, exit.TrapName));
        Assert.Contains("The native method 'IRun.document' returned no value.", exit.Report, StringComparison.Ordinal);
    }

    // The interface of another file, imported by name, is the same native interface.
    [Fact]
    public async Task AProjectsFilesShareItsNativeInterfaces()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("kernel.ts", Kernel), ("app.ts", """
            import type { IDocument, IRun } from "./kernel.ts";
            function first(run: IRun): IDocument { return run.document(); }
            export function title(run: IRun): string { return first(run).title(); }
            """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(["IDocument.title", "IRun.document"], compiled.Image!.Imports.OfType<ModuleImport.Native>().Select(static n => n.Symbol).Order());
        Assert.All(compiled.Image.Imports.OfType<ModuleImport.Native>(), static native => Assert.Equal(["Sample"], Owner(native).Namespace.Segments));
    }

    // Without '@namespace' the interface is named by its file, as every other type of a project is.
    [Fact]
    public async Task TheDefaultsAreVersionOneNoGrantsAndTheFilesNamespace()
    {
        var compiled = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", """
            /** @library plain */
            export interface Plain { ping(): void; }
            export function ping(plain: Plain): void { plain.ping(); }
            """));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var native = Assert.Single(compiled.Image!.Imports.OfType<ModuleImport.Native>());
        Assert.Equal(("plain", 1u, "Plain", "Plain.ping"), (native.Library, native.Version, native.Interface, native.Symbol));
        Assert.Empty(native.Rights);
        Assert.Equal(["app.ts"], Owner(native).Namespace.Segments);
    }

    [Fact]
    public async Task AnUntaggedInterfaceStaysOrdinary()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            /** Looks native; @library is only prose here.
             * @version 3
             * @grants model */
            export interface IDocument { title(): string; }
            const doc: IDocument = { title() { return "plain"; } };
            console.log(doc.title());
            """);
        Assert.Equal(("", "plain\n"), (run.StandardError, run.StandardOutput));
    }

    private const string Family = """
        /** @library sample.kernel
         * @version 2
         * @namespace Sample */
        export interface INode { title(): string; }
        /** @library sample.kernel
         * @version 2
         * @namespace Sample */
        export interface IOwner { owner(): INode; }
        /** @library sample.kernel
         * @version 2
         * @namespace Sample */
        export interface IBody extends INode, IOwner { volume(): number; twin(): IBody; }
        /** @library sample.kernel
         * @version 2
         * @namespace Sample */
        export interface ISheet extends IBody {}

        """;

    // spec: CMP-NATIVE-002(2), CMP-NATIVE-004(1), CMP-NATIVE-004(2)
    [Fact]
    public async Task ABaseInterfacesAreTheOnesARillModuleWrites()
    {
        var compiled = await Toolchain.CompileAsync(Family + """
            export function use(sheet: ISheet): string {
                sheet.owner();
                sheet.volume();
                return sheet.title();
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var caldril = CaldrilPrograms.Read("NativeFamily");
        Assert.Equal(Natives(caldril), Natives(compiled.Image!));
        Assert.Equal(["Sample.IBody: Sample.INode, Sample.IOwner", "Sample.ISheet: Sample.IBody"], Bases(compiled.Image!));
        Assert.Equal(Bases(caldril), Bases(compiled.Image!));
        Assert.Contains(Natives(compiled.Image!), static native => native.Contains("INode INode.title", StringComparison.Ordinal));
    }

    // A handle of a derived interface is one of its base: passed, stored, joined and compared.
    [Fact]
    public async Task ADerivedHandleIsOneOfItsBase()
    {
        var compiled = await Toolchain.CompileAsync(Family + """
            function name(node: INode): string { return node.title(); }
            export function use(body: IBody, node: INode, pick: boolean): boolean {
                const kept: INode[] = [body, node];
                const maybe: INode | undefined = pick ? body : undefined;
                const either = pick ? body : node;
                const up = body as INode;
                name(body); name(either); name(up);
                return maybe === body && kept[0] === up;
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        await Refused(Family + "function f(node: INode): IBody { return node; }", "is missing the following properties from type 'IBody'");
        await Refused(Family + "function f(node: INode): IBody { return node as IBody; }", "cannot be asserted");
        await Refused(Family + "function f(bodies: IBody[]): INode[] { return bodies; }", null);
    }

    private const string Pair = """
        /** @library a */ export interface A { get(): number; }
        /** @library a */ export interface B { get(): number; }
        interface Shape { get(): number; }

        """;

    [Theory]
    // Its values come from the host only, and become nothing else.
    [InlineData("const a: A = { get() { return 1; } };", "Only the host makes a value of a native interface")]
    [InlineData("class C { get(): number { return 1; } }\nconst a: A = new C();", "Only the host makes a value of a native interface")]
    [InlineData("class C implements A { get(): number { return 1; } }", "a class cannot implement it")]
    [InlineData("interface D extends A { more(): void; }", "an ordinary interface cannot extend it")]
    [InlineData("function f(b: B): A { return b; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(a: A): Shape { return a; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(a: A[]): readonly Shape[] { return a; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(c: boolean, a: A, b: B) { return c ? a : b; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(a: A, b: B) { return [a, b]; }", "Only the host makes a value of a native interface")]
    [InlineData("function g<T extends Shape>(t: T): number { return t.get(); }\nfunction f(a: A): number { return g(a); }", "Only the host makes a value of a native interface")]
    [InlineData("function f(a: A): Pick<A, 'get'> { return a; }", "Only the host makes a value of a native interface")]
    [InlineData("function f(s: Shape): A { return s as A; }", "cannot be asserted")]
    [InlineData("function f(u: unknown): A { return u as A; }", "cannot be asserted")]
    [InlineData("function f(a: A): B { return a as B; }", "cannot be asserted")]
    [InlineData("function f(u: unknown): u is A { return true; }", "a type predicate that names the native interface 'A'")]
    [InlineData("function f(a: A, b: B): boolean { return a === b; }", "compares the identities of two handles of one native interface")]
    [InlineData("function f(a: A, s: Shape): boolean { return a !== s; }", "compares the identities of two handles of one native interface")]
    // A handle has its methods' calls and its identity.
    [InlineData("function f(a: A): () => number { return a.get; }", "can only be called")]
    [InlineData("function f(a: A): number { return a['get'](); }", "is read by its name")]
    [InlineData("function f(a: A): number { const { get } = a; return get(); }", "its methods can only be called")]
    [InlineData("function f({ get }: A): number { return get(); }", "its methods can only be called")]
    [InlineData("function f(a: A) { return { ...a }; }", "no fields to spread")]
    [InlineData("function f(a: A): boolean { return 'get' in a; }", "no fields to test for")]
    [InlineData("function f(a: A): string { return `${a}`; }", "Implicitly converting an object to text or a number is not in Caldril at level 4.")]
    [InlineData("function f(a: A): string { return JSON.stringify(a); }", null)]
    [InlineData("function f(a: A): string { return a.toString(); }", null)]
    [InlineData("function f(a: A): boolean { return a instanceof Error; }", "is an instance of no class")]
    [InlineData("function f(a: A & { more: number }): number { return a.more; }", null)]
    // A union keeps only what a test of the program can tell from the handle.
    [InlineData("function f(a: A | B): void {}", "a member the program cannot tell from it")]
    [InlineData("function f(a: A | {}): void {}", null)]
    [InlineData("function f(a: A | Record<string, number>): void {}", "a member the program cannot tell from it")]
    [InlineData("function f(a: A | Map<string, number>): void {}", "a member the program cannot tell from it")]
    [InlineData("function f<T>(a: A | T): void {}", "a member the program cannot tell from it")]
    [InlineData("function f(a: A | string): boolean { return a === 1; }", null)]
    [InlineData("function f(a: A | string, b: B): boolean { return a === b; }", null)]
    [InlineData("function f(a: A | string): string { return `${a}`; }", "Implicitly converting an object to text or a number is not in Caldril at level 4.")]
    [InlineData("class C { get(): number { return 1; } }\nfunction f(a: A | C): number { return a.get(); }", "Narrow the value to one member first")]
    [InlineData("const seen = new WeakSet<A>();", "The key of a WeakMap, and what a WeakSet holds, is an object")]
    public async Task AHandleIsNominalAndOpaque(string source, string? message) => await Refused(Pair + source, message);

    [Theory]
    [InlineData("/** @library */ export interface A { f(): void; }", "'@library' takes one library name")]
    [InlineData("/** @library two words */ export interface A { f(): void; }", "'@library' takes one library name")]
    [InlineData("/** @library a\n * @library b */ export interface A { f(): void; }", "'@library' is written more than once")]
    [InlineData("/** @library a\n * @version 1.6 */ export interface A { f(): void; }", "'@version' takes one whole number")]
    [InlineData("/** @library a\n * @grants */ export interface A { f(): void; }", "'@grants' takes the names")]
    [InlineData("/** @library a\n * @grants x, y */ export interface A { f(): void; }", "'@grants' takes the names")]
    [InlineData("/** @library a\n * @namespace my file */ export interface A { f(): void; }", "'@namespace' takes one dotted name")]
    [InlineData("/** @library a */ interface A { f(): void; }", "must be declared with 'export'")]
    [InlineData("/** @library a */ export interface A { f(): void; }\nexport interface A { g(): void; }", "must have one declaration")]
    [InlineData("/** @library a */ export interface A<T> { f(): void; }", "cannot have type parameters")]
    [InlineData("/** @library a */ export interface A { f(): void; f(x: number): void; }", "more than one signature")]
    [InlineData("/** @library a */ export interface A { f?(): void; }", "cannot be optional")]
    [InlineData("/** @library a */ export interface A { f<T>(): void; }", "cannot have type parameters")]
    [InlineData("/** @library a */ export interface A { (): void; }", "must be a method or a property with an ordinary name")]
    [InlineData("interface S { f(): void; }\n/** @library a */ export interface A extends S { g(): void; }", "can extend only another native interface")]
    [InlineData("/** @library a */ export interface A { f(): void; }\n/** @library a */ export interface B extends A { f(): void; }", "inherits 'f' from 'A'")]
    [InlineData("/** @library a */ export interface A { f(): void; }\n/** @library a */ export interface B { f(): void; }\n/** @library a */ export interface C extends A, B {}", "inherits 'f' from both 'A' and 'B'")]
    public async Task AMalformedOrUnbuiltDeclarationIsRefused(string source, string message) => await Refused(source, message);

    [Fact]
    public async Task ANamespaceHoldsOneInterfaceOfAName()
    {
        const string source = "/** @library a\n * @namespace N */ export interface A { f(): void; }";
        var compiled = await Toolchain.CompileProjectAsync("b.ts", ("a.ts", source), ("b.ts", source));
        Assert.Contains(compiled.Diagnostics.Items, static d => d.Message.Contains("already named 'N.A'", StringComparison.Ordinal));
    }

    private const string Untagged = """
        export interface Size { w: number; }
        /** @namespace Other.Place */
        export interface Spot { x: number; }
        /** @library a */
        export type Sizes = ReadonlyMap<string, Size>;
        /** @library a */
        export interface A { f(size: Size, spot: Spot, by: { n: number }): Sizes; }
        /** @library a
         * @namespace Mine */
        export interface B { g(): A; }
        /** @library a */
        export declare const A: { make(): A; };
        export function use(b: B, size: Size): number { const a = b.g(); A.make(); return a.f(size, { x: 1 }, { n: 2 }).size; }
        """;

    // The file's own comment gives its namespace to each declaration that states none.
    [Theory]
    [InlineData("/** @namespace Sample.Kernel */\n\n")]
    [InlineData("// A licence.\n/* Another. */\n/** The contract.\n * @namespace Sample.Kernel\n */\n\n")]
    [InlineData("/** @namespace Sample.Kernel */\n/** A size. */\n")]
    [InlineData("/** @namespace Sample.Kernel */\r\n\r\n")]
    [InlineData("/** @namespace Sample.Kernel */\nimport type { Other } from './other.ts';\nexport type Used = Other;\n")]
    public async Task AFileStatesTheNamespaceOfItsDeclarations(string comment)
    {
        var compiled = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", comment + Untagged), ("other.ts", "export interface Other { x: number; }"));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(["Mine.B", "Other.Place.Spot", "Sample.Kernel.A", "Sample.Kernel.A_f_by", "Sample.Kernel.Size", "Sample.Kernel.Sizes"], HostNames(compiled.Image!));
    }

    // A declaration's own comment is not the file's, and only the first comment can be.
    [Theory]
    [InlineData("/** @namespace Sample */\n", "Sample.Size")]
    [InlineData("/** A file. */\n/** @namespace Sample */\n\n", "Sample.Size")]
    [InlineData("const first = 1;\n/** @namespace Sample */\n\n/** A size. */\n", "main.ts.Size")]
    public async Task ADeclarationsCommentIsNotTheFiles(string comment, string size)
    {
        var compiled = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", comment + Untagged));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(new[] { "Mine.B", "Other.Place.Spot", "main.ts.A", "main.ts.A_f_by", size, "main.ts.Sizes" }.Order(StringComparer.Ordinal), HostNames(compiled.Image!));
    }

    [Theory]
    [InlineData("@namespace my file", "'@namespace' takes one dotted name, not 'my file'")]
    [InlineData("@namespace A\n * @namespace B", "'@namespace' is written more than once")]
    [InlineData("@namespace A\n * @library a", "'@library' is written on each native interface")]
    [InlineData("@grants x\n * @namespace A", "'@grants' is written on each native interface")]
    public async Task AMalformedCommentOfAFileIsRefused(string tags, string message) =>
        await Refused($"/** {tags} */\n\n/** A size. */\n{Untagged}", "The tags of this file's own comment are malformed: " + message);

    // A file the host is told nothing of can say what it likes.
    [Fact]
    public async Task AnOrdinaryFilesCommentIsProse()
    {
        var compiled = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", Untagged),
            ("other.ts", "/** @namespace my file\n * @version 1.6 */\n\nexport interface Other { x: number; }"));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
    }

    // The interfaces a module's natives name, and the records it tells the host of.
    private static string[] HostNames(ModuleImage image)
    {
        var owners = image.Imports.OfType<ModuleImport.Native>().SelectMany(static native => native.ExpectedSignature.Parameters.Select(static parameter => parameter.Type).Append(native.ExpectedSignature.ReturnType))
            .OfType<ModuleTypeReference.Closed>().Select(static type => type.Type.Identity).Concat(image.NativeTypes.Select(witness => image.Types[witness.Type]))
            .OfType<ModuleTypeIdentity.Nominal>().Concat(image.Imports.OfType<ModuleImport.Native>().Select(static native => native.InterfaceType).OfType<ModuleTypeReference.Closed>()
                .Select(static type => type.Type.Identity).OfType<ModuleTypeIdentity.Nominal>());
        return [.. owners.Select(static type => string.Join('.', type.Namespace.Segments.Append(type.Name))).Distinct().Order(StringComparer.Ordinal)];
    }

    internal static async Task Refused(string source, string? message)
    {
        var compiled = await Toolchain.CompileAsync(source);
        Assert.False(compiled.Succeeded);
        Assert.DoesNotContain(compiled.Diagnostics.Items, static d => d.Message.Contains("nternal", StringComparison.Ordinal));
        if (message is not null)
            Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    private static Task<RillMachine> LoadAsync(string source, List<string> lines, uint run, ulong document = 7) =>
        LoadAsync(source, Libraries(lines, document), run);

    private static Task<RillMachine> LoadAsync(string source, (RillNativeLibrary Kernel, RillNativeLibrary Run) libraries, uint run) =>
        LoadAsync(source, (libraries.Kernel, 1), (libraries.Run, run));

    // The compiled program in a machine with the libraries registered, each with the rights given.
    internal static async Task<RillMachine> LoadAsync(string source, params (RillNativeLibrary Library, uint Rights)[] libraries)
    {
        var compiled = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        var machine = RillMachine.Create();
        try
        {
            machine.LoadModule(ModuleContentDigest.Serialize(compiled.Image!));
            foreach (var (library, rights) in libraries)
                machine.RegisterNatives(library, rights);
            machine.SelectEntry();
            return machine;
        }
        catch
        {
            machine.Dispose();
            throw;
        }
    }

    private static (RillNativeLibrary Kernel, RillNativeLibrary Run) Libraries(List<string> lines, ulong document)
    {
        var title = "plate";
        var kernel = new RillNativeLibrary("sample.kernel", 2, "model");
        kernel.Interface("IDocument", requiredRights: 1)
            .Method("IDocument.title", call => call.Return(call.NewString(title)), slots: "s:o", requiredRights: 1)
            .Method("IDocument.area", call => call.Return(RillValue.FromDouble(call.Argument(1).AsDouble() * call.Argument(2).AsDouble())), slots: "d:odd")
            .Method("IDocument.holds", call => call.Return(RillValue.FromBoolean(call.ReadString(call.Argument(1)) == "lid")))
            .Method("IDocument.rename", call => title = call.ReadString(call.Argument(1))!)
            .Method("IDocument.same", call => call.Return(call.Argument(1)), slots: "o:oo");
        var run = new RillNativeLibrary("sample.run", 1, "run", "log");
        // The document belongs to the kernel, the first library the machine registers.
        run.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.document", call => call.Return(document == 0 ? RillValue.FromInt32(0) : call.NewHostIn(call.ResultType, 0, document)), slots: "o:o")
            .Method("IRun.note", call => lines.Add(FormattableString.Invariant(
                $"{call.ReadString(call.Argument(1))} {call.Argument(2).AsDouble()} {call.Argument(3).AsBoolean()}")), requiredRights: 2);
        return (kernel, run);
    }

    private static ModuleTypeIdentity.Nominal Owner(ModuleImport.Native native) =>
        (ModuleTypeIdentity.Nominal)((ModuleTypeReference.Closed)native.InterfaceType).Type.Identity;

    // Every part of each native import, as text a difference can be read from.
    internal static string[] Natives(ModuleImage image)
    {
        return [.. image.Imports.OfType<ModuleImport.Native>().Select(native =>
            $"{native.Library} {native.Version} {native.Interface} {native.Symbol} {native.IsCreate} {native.IsStatic} [{string.Join(",", native.Rights)}] " +
            $"{Text(native.InterfaceType)} ({string.Join(", ", native.ExpectedSignature.Parameters.Select(p => $"{Text(p.Type)} {p.Passing} {p.Mutability}"))}) -> {Text(native.ExpectedSignature.ReturnType)}").Order(StringComparer.Ordinal)];

    }

    // A structure's parts are spelled too: an immutable array prints as its type's name.
    internal static string Text(ModuleTypeReference reference) => reference is ModuleTypeReference.Closed { Type: var use } ? Text(use) : reference.ToString();

    private static string Text(ClosedModuleTypeUse use) => use.Identity switch
    {
        ModuleTypeIdentity.Nominal n => $"{string.Join(".", n.Namespace.Segments)}.{n.Name}",
        ModuleTypeIdentity.Array array => $"array<{Text(array.Element)}>",
        ModuleTypeIdentity.Tuple tuple => $"[{string.Join(", ", tuple.Elements.Select(Text))}]",
        ModuleTypeIdentity.Union union => $"({string.Join(" | ", union.Members.Select(Text))})",
        ModuleTypeIdentity.StringChoice choice => string.Join("|", choice.Values.Select(static value => $"'{value}'")),
        var other => other.ToString(),
    } + " " + use.Nullability;

    private static string[] Bases(ModuleImage image)
    {
        return [.. image.NativeInterfaceBases.Select(entry => $"{Name(entry.Interface)}: {string.Join(", ", entry.Bases.Select(Name))}").Order(StringComparer.Ordinal)];

        string Name(ModuleTypeId id) => (ModuleTypeIdentity.Nominal)image.Types[id] is var nominal ? string.Join(".", nominal.Namespace.Segments.Append(nominal.Name)) : "";
    }
}
