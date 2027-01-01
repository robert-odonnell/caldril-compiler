using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed partial class ProvisionTests
{
    private static readonly Lazy<Task<TypeScriptLibrary>> Contract = new(CompileContract);
    private const string Imports = """
        import { type Generator, type Other } from "ProvisionContract/contract.ts";

        """;
    private const string Token = """export const Parts: Provision<Generator> = Symbol("parts");""";
    // spec: CMP-TOKEN-004(2). Merely finding providers uses the
    // module that declares the token's service interface.
    [Fact]
    public async Task DiscoveryUsesTheContractModule()
    {
        var contract = await Contract.Value;
        var tokens = await Library("Tokens", [contract.Module], Imports + Token);
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts",
            [contract.Module, tokens], ("app.ts", """
            import { Parts } from "Tokens/api.ts";
            console.log(providers(Parts).count());
            """));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        Assert.Equal(contract.Module.Digest, tokens.Header.Dependencies[contract.Name]);
        Assert.Empty(program.Image!.References);
        Assert.Contains(program.Image.Tokens.Values, token => token.Identity.Name == "Parts");
    }

    private const string Provider = """export class Plate implements Generator { get(): number { return 7; } }""";

    // spec: CMP-TOKEN-004(2), RMOD-PROVISIONS-001(1), RMOD-PROVISIONS-001(2), CMP-OWNERSHIP-002(3)
    [Fact]
    public async Task TwoProvidersRoundTripAndUseTheTokenContractAcrossProjects()
    {
        var contract = await Contract.Value;
        var tokens = await Library("ProvisionTokens", [contract.Module],
            Imports + Token + "\n" + """export const Service = Symbol("service");""");
        var providers = await Compile("ProviderProject", [contract.Module, tokens], Imports + """
            import { Parts, Service } from "ProvisionTokens/api.ts";
            export function sameService(): boolean { return Service === Service; }
            export class Plate implements Generator { get(): number { return 7; } }
            export class Gear implements Generator {
                constructor(readonly size = 1) {}
                get(): number { return this.size; }
            }
            provide(Parts, Plate);
            provide(Parts, Gear);
            """);
        Assert.Empty(providers.References);
        Assert.Equal(TokenKind.Provision, providers.Tokens.Values.Single(token => token.Identity.Name == "Parts").Kind);
        Assert.Equal(2, providers.Provisions.Length);
        Assert.Single(providers.Provisions.Select(row => row.TokenReference).Distinct());
        var classes = providers.Provisions.Select(row =>
            providers.Contract.Types[(int)providers.InterfaceConformances[(int)row.WitnessRow].Export].Type.Name);
        Assert.Equal(["Gear", "Plate"], classes.Order(StringComparer.Ordinal));
        var bytes = ModuleContentDigest.Serialize(providers);
        var roundTrip = ModuleReader.Read(bytes);
        Assert.Equal(providers.Provisions.ToArray(), roundTrip.Provisions.ToArray());
        Assert.Equal(bytes, ModuleContentDigest.Serialize(roundTrip));
    }

    // The runtime library's own providers list: the program and its providers link no Std.
    // spec: CMP-TOKEN-003(1), CMP-TOKEN-003(2), CMP-TOKEN-003(3)
    [Fact]
    public async Task ProvidersAreFoundAndCreatedWithoutStd()
    {
        var contract = await Contract.Value;
        var provider = await Provisioned("PlateParts", contract, Provider + "\nprovide(Parts, Plate);\n");
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [contract.Module, provider.Tokens, provider.Module], ("app.ts", Imports + """
            import { Parts } from "PartTokens/api.ts";
            import { plates } from "PlateParts/api.ts";
            const found = providers(Parts);
            console.log(plates, found.count());
            for (const one of found) console.log(one.key().typeName(), one.create().get());
            const first = found.at(0);
            console.log(found.get(first.key()).key().equals(first.key()), first.key().moduleName());
            try { found.at(1); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
            """));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        var image = program.Image!;
        Assert.Empty(image.References);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 1\napi.ts/Plate 7\ntrue PlateParts\nThere is no provider 1: there are 1.\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    private static async Task<(ObjectLibrary Module, ObjectLibrary Tokens)> Provisioned(string name, TypeScriptLibrary contract, string code)
    {
        var tokens = await Library("PartTokens", [contract.Module], Imports + Token);
        var module = await Library(name, [contract.Module, tokens],
            Imports + "import { Parts } from \"PartTokens/api.ts\";\nexport const plates = 1;\n" + code);
        return (module, tokens);
    }

    // spec: CMP-TOKEN-003(1)
    [Theory]
    [InlineData("42")]
    [InlineData("Service")]
    [InlineData("Parts as Provision<Generator>")]
    public async Task DiscoveryRefusesExpressionsInPlaceOfAProvisionDeclaration(string expression)
    {
        var contract = await Contract.Value;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "DiscoveryRefusal", null, [contract.Module],
            ("api.ts", Imports + Token + $$"""

                const Service = Symbol("service");
                export function count(): number { return providers({{expression}}).count(); }
                """));
        Assert.False(compilation.Succeeded);
        if (expression == "Parts as Provision<Generator>")
        {
            var error = Assert.Single(compilation.Diagnostics.Items);
            Assert.Equal("providers-argument", error.Rule);
            return;
        }
        Assert.Contains(compilation.Diagnostics.Items, diagnostic =>
            diagnostic.Message.Contains("'providers' takes a token by its name", StringComparison.Ordinal) ||
            new[] { diagnostic.Message }.Concat(diagnostic.Notes.Select(note => note.Message)).Any(text =>
                text.Contains("not assignable to parameter of type 'Provision", StringComparison.Ordinal)));
    }

    // spec: CMP-TOKEN-004(2)
    [Fact]
    public async Task ReExportedClassIsNotLocalEvidence()
    {
        var contract = await Contract.Value;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "RefusedProvider", null, [contract.Module],
            ("api.ts", Imports + Token + """

                import { Foreign } from "ProvisionContract/contract.ts";
                export { Foreign };
                provide(Parts, Foreign);
                """));
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Rule == "provide-declaration" &&
            diagnostic.Message.Contains("takes a class that this file declares", StringComparison.Ordinal));
    }

    // spec: CMP-IR-010(5)
    [Fact]
    public async Task FinalizerBuildsTheWitnessBeforeResolvingTheProvider()
    {
        var contract = await Contract.Value;
        var image = await Compile("Provided", [contract.Module], Imports + Token + "\n" + Provider + "\nprovide(Parts, Plate);");
        var token = image.Tokens.Values.Single(item => item.Identity.Name == "Parts");
        var plate = image.Contract.Types.Single(item => item.Type.Name == "Plate").Type;
        var restored = ModuleFinalizer.Finalize(image with { Provisions = [], InterfaceConformances = [] },
            new ModuleFinalization
            {
                Provisions = [new(token, plate)],
                Digests = image.DependencyDigests.ToDictionary(
                    row => image.References.Single(reference => reference.Ordinal == row.Ordinal).Identity.Value,
                    row => row.Sha256.ToArray(), StringComparer.Ordinal),
            });
        Assert.Equal(Assert.Single(image.Provisions), Assert.Single(restored.Provisions));
    }

    // spec: RMOD-PROVISIONS-001(1), RMOD-PROVISIONS-001(2)
    [Fact]
    public async Task VerifierRefusesInvalidProvisionRows()
    {
        var contract = await Contract.Value;
        var image = await Compile("ProviderRows", [contract.Module], Imports + Token + "\n" + Provider + """

            export const Wrong: Provision<Other> = Symbol("wrong");
            export class Gear implements Generator { get(): number { return 12; } }
            provide(Parts, Plate);
            provide(Parts, Gear);
            """);
        var first = image.Provisions[0];
        var second = image.Provisions[1];
        // Linked tokens include those of the contract. Their ordinals
        // need not be those of this library in isolation.
        var tokens = image.Tokens.Values;
        var wrong = Assert.Single(Enumerable.Range(0, tokens.Length), i => tokens[i].Identity.Name == "Wrong");
        Invalid(image with { Provisions = [first with { TokenReference = (uint)wrong }] });
        var symbol = tokens[(int)first.TokenReference] with
        {
            Kind = TokenKind.SymbolDeclaration,
            ServiceType = new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), ModuleNullability.Oblivious),
        };
        var symbols = new ModuleBuilder(image.Identity);
        foreach (var token in tokens.SetItem((int)first.TokenReference, symbol)) symbols.AddToken(token);
        Invalid(image with { Tokens = symbols.Build().Tokens });
        Invalid(image with { Provisions = [first with { TokenReference = uint.MaxValue }] });
        Invalid(image with { Provisions = [first with { WitnessRow = uint.MaxValue }] });
        Invalid(image with { Provisions = [first, first] });
        Invalid(image with { Provisions = [second, first] });
        var witness = image.InterfaceConformances[(int)first.WitnessRow];
        var foreign = image.InterfaceConformances[(int)second.WitnessRow].Class;
        Invalid(image with { InterfaceConformances = image.InterfaceConformances.SetItem((int)first.WitnessRow,
            witness with { Class = foreign }) });

        static void Invalid(ModuleImage invalid) =>
            Assert.Contains(ModuleVerifier.Verify(invalid).Errors, error => error.Contains("provision-invalid", StringComparison.Ordinal));
    }

    // spec: CMP-TOKEN-002(1), CMP-TOKEN-002(2), CMP-TOKEN-004(1), CMP-TOKEN-004(2), CMP-TOKEN-004(3)
    [Theory]
    [InlineData("const Bad: Provision<string> = Symbol('bad');", "The type of a token is an interface with at least one member and without type parameters")]
    [InlineData("interface Structural {} const Bad: Provision<Structural> = Symbol('bad');", "The type of a token is an interface with at least one member and without type parameters")]
    [InlineData("function nested(): void { provide(Parts, Plate); }", "at the top level of a file")]
    [InlineData("provide(Parts, Plate); provide(Parts, Plate);", "to the same token twice")]
    [InlineData("const Service = Symbol('service'); provide(Service, Plate);", "takes a token by its name")]
    [InlineData("console.log('effect'); provide(Parts, Plate);", "does nothing else when it is loaded")]
    [InlineData("class Hidden {} provide(Parts, Hidden);", "takes a class that this file exports")]
    [InlineData("export abstract class Abstract { } provide(Parts, Abstract);", "the class is not abstract")]
    [InlineData("export class Private { private constructor() {} } provide(Parts, Private);", "its constructor is public")]
    [InlineData("export class Required { constructor(value: number) {} } provide(Parts, Required);", "without arguments")]
    [InlineData("export class Unrelated { get(): number { return 7; } } provide(Parts, Unrelated);", "must implement")]
    [InlineData("const service: symbol = Parts;", "Type 'Provision")]
    [InlineData("let find = providers;", "'providers' is a value only as a constant that names it")]
    [InlineData("export abstract class Mine extends ProviderKey {}", "Cannot extend a class 'ProviderKey'. Class constructor is marked as private.", "TS2675")]
    [InlineData("export abstract class Mine implements Provider<Generator> {}", "Class 'Mine' incorrectly implements interface 'Provider<Generator>'.", "TS2420")]
    public async Task InvalidDeclarationsAreRefused(string source, string message, string? code = null)
    {
        var contract = await Contract.Value;
        // Keep the class's nominal heritage checked where the test does not exercise it.
        const string ordinary = "export class Plate { get(): number { return 7; } }";
        var selected = source.Contains("provide(Parts, Plate)", StringComparison.Ordinal) ? Provider : ordinary;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "RefusedProvider", null, [contract.Module],
            ("api.ts", Imports + Token + "\n" + selected + "\n" + source));
        Assert.False(compilation.Succeeded);
        if (code != null)
        {
            var error = Assert.Single(compilation.Diagnostics.Items);
            Assert.Equal(code, error.ExternalCode);
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
            return;
        }
        Assert.Contains(compilation.Diagnostics.Items, diagnostic =>
            (diagnostic.Rule != null || message == "Type 'Provision") && diagnostic.Says(message));
    }

    private static async Task<ObjectLibrary> Library(string module, ObjectLibrary[] references, string code)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, module, null, references, ("api.ts", code));
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        Assert.Null(result.Image);
        return ObjectLibrary.Read(result.Library!.Bytes);
    }

    private static async Task<ModuleImage> Compile(string module, ObjectLibrary[] references, string code)
    {
        var providers = await Library(module, references, code);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [.. references, providers],
            ("app.ts", $"import '{module}/api.ts';"));
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        return result.Image!;
    }

    private static Task<TypeScriptLibrary> CompileContract() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "ProvisionContract", [], ("contract.ts", """
        export interface Generator { get(): number; }
        export interface Other { get(): number; }
        export class Foreign { constructor() {} }
        export const Generators: Provision<Generator> = Symbol("generators");
        export const Others: Provision<Other> = Symbol("others");
        """));
}
