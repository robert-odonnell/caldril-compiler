using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed partial class ModuleVerifierTests
{
    // spec: CMP-GENERICS-011(2), CMP-GENERICS-014(3)
    [Theory]
    [InlineData("vtable")]
    [InlineData("interface")]
    [InlineData("closure")]
    public void EveryCallableRecipeSiteRejectsATypeInstantiation(string site)
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var recipe = new CallableBindingRecipe.Template(fixture.TypeRootRequest);
        var modified = site switch
        {
            "vtable" => task with { VTable = [new TypeTemplateVTableEntry(0, task.Methods[0].Signature, recipe)] },
            "interface" => task with
            {
                InterfaceDispatch = task.InterfaceDispatch.SetItem(0,
                    task.InterfaceDispatch[0] with { MethodsBySlot = [recipe, task.InterfaceDispatch[0].MethodsBySlot[1]] })
            },
            _ => task with { ClosureBody = recipe }
        };
        var image = fixture.Image with { TypeTemplates = fixture.Image.TypeTemplates.SetItem(fixture.TaskTemplateIndex, modified) };
        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains("template recipe does not target a callable", StringComparison.Ordinal));
    }

    // spec: CMP-GENERICS-011(3)
    [Fact]
    public void CallableAndTypeRequestsAreDistinctAndOnlyRuntimeRootsMustBeClosed()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var image = fixture.Image;
        var verification = ModuleVerifier.Verify(image);
        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
        Assert.IsType<TemplateTargetIdentity.Callable>(image.Instantiations[fixture.IsReadyRequest].Template);
        Assert.IsType<ModuleTypeReference.GenericParameter>(Assert.Single(image.Instantiations[fixture.IsReadyRequest].TypeArguments));
        Assert.IsType<TemplateTargetIdentity.Type>(image.Instantiations[fixture.TypeRootRequest].Template);
        Assert.IsType<ModuleTypeReference.Closed>(Assert.Single(image.Instantiations[fixture.TypeRootRequest].TypeArguments));
        Assert.Equal([fixture.TypeRootRequest], image.InstantiationRoots);
        var invalid = image with { InstantiationRoots = [fixture.IsReadyRequest] };
        Assert.Contains(ModuleVerifier.Verify(invalid).Errors,
            error => error.Contains("is open but the request is a root", StringComparison.Ordinal));
    }

    // spec: CMP-GENERICS-012(2)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentlyAllocatedEqualTypeOrCallableRequestsAreRejected(bool callable)
    {
        var fixture = BuildTaskTypeTemplateModule();
        var original = fixture.Image.Instantiations[callable ? fixture.IsReadyRequest : fixture.TypeRootRequest];
        var duplicate = original with
        {
            TypeArguments = [.. original.TypeArguments.Select(argument => argument switch
            {
                ModuleTypeReference.GenericParameter parameter => (ModuleTypeReference)(parameter with { }),
                ModuleTypeReference.Closed closed => closed with { },
                _ => throw new InvalidOperationException("Unexpected fixture argument")
            })]
        };
        Assert.NotSame(original, duplicate);
        Assert.NotSame(original.TypeArguments[0], duplicate.TypeArguments[0]);
        var image = WithRequests(fixture.Image, [.. fixture.Image.Instantiations.Values, duplicate]);
        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains("structurally duplicates request", StringComparison.Ordinal));
    }

    // spec: CMP-GENERICS-013(1)
    [Theory]
    [InlineData(SymbolDeclarationKind.InstanceMethod, 0)]
    [InlineData(SymbolDeclarationKind.InstanceMethod, 2)]
    [InlineData(SymbolDeclarationKind.Constructor, 0)]
    [InlineData(SymbolDeclarationKind.Constructor, 2)]
    [InlineData(SymbolDeclarationKind.StaticMethod, 0)]
    [InlineData(SymbolDeclarationKind.StaticMethod, 2)]
    public void RequestArityIncludesItsOwningTypeEvenWhenTheMethodHasNoOwnParameters(SymbolDeclarationKind kind, int count)
    {
        var image = BuildReceiverTemplate(kind, kind == SymbolDeclarationKind.StaticMethod ? 0u : 1u);
        var target = image.Templates[0].Identity;
        var argument = image.Templates[0].Signature.ReturnType;
        image = WithRequests(image, [new InstantiationRequest(new TemplateTargetIdentity.Callable(target),
            [.. Enumerable.Repeat(argument, count)])]);
        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains($"has {count} arguments; target arity is 1", StringComparison.Ordinal));
    }

    // spec: CMP-GENERICS-013(1)
    [Fact]
    public void AConcreteCallableCannotBecomeAZeroArgumentInstantiation()
    {
        var image = FragmentModuleFactory.CreateArithmetic();
        image = WithRequests(image, [new InstantiationRequest(new TemplateTargetIdentity.Callable(image.Functions[0].Identity), [])]);
        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains("callable target has zero template arity", StringComparison.Ordinal));
    }

    // spec: CMP-GENERICS-014(1)
    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("generic")]
    [InlineData("unique")]
    public void ClosedRecipesRequireExactlyOneZeroArityCallableDefinition(string defect)
    {
        var fixture = BuildTaskTypeTemplateModule();
        var image = fixture.Image;
        var task = Assert.IsType<TypeTemplateDefinition.Class>(image.TypeTemplates[fixture.TaskTemplateIndex]);
        var function = FragmentModuleFactory.CreateArithmetic().Functions[0];
        function = function with { Identity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(image.Identity, new ModuleNamespace([])), "closed", SymbolDeclarationKind.FreeFunction, 0) };
        var target = defect == "generic" ? task.Methods[0].Identity : function.Identity;
        var changed = task with { VTable = [new TypeTemplateVTableEntry(0, function.Signature, new CallableBindingRecipe.Closed(target))] };
        image = image with
        {
            Functions = defect switch { "missing" or "generic" => [], "duplicate" => [function, function], _ => [function] },
            TypeTemplates = image.TypeTemplates.SetItem(fixture.TaskTemplateIndex, changed)
        };
        image = TypeContractFingerprintBuilder.Stamp(image);
        var verification = ModuleVerifier.Verify(image);
        if (defect == "unique") Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
        else Assert.Contains(verification.Errors, error => error.Contains(defect == "generic"
            ? "closed recipe target has non-zero template arity"
            : "closed recipe must resolve to exactly one callable definition", StringComparison.Ordinal));
    }

    private static ModuleImage WithRequests(ModuleImage image, ImmutableArray<InstantiationRequest> requests)
    {
        var builder = new ModuleBuilder(image.Identity);
        foreach (var request in requests) builder.AddInstantiationRequest(request);
        return image with { Instantiations = builder.Build().Instantiations };
    }
}
