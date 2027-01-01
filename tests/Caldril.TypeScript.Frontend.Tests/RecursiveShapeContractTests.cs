using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

// A recursion form for shapes in TYPES (engineering/typescript-evolution/phase-3/
// 20-structural-types-phase-a.html, section 11): a recursive shape's identity keeps each member's
// exact type, a member that leads back into the shape's own cycle written as a back-reference
// (TYPES kind 9) to the enclosing shape on the path, where it used to be erased to `object`. The
// runtime form is unchanged. Expected output follows Caldril's TypeScript profile.
public sealed class RecursiveShapeContractTests
{
    private const string Program = """
        interface Link { value: number; next?: Link }
        interface Tree { label: string; children?: Forest }
        interface Forest { first: Tree; rest?: Forest }
        interface Walker { step(link: Link): number }
        class Summer implements Walker { step(link: Link): number { return link.value + (link.next === undefined ? 0 : this.step(link.next)); } }
        function count(f: Forest): number { return 1 + (f.rest === undefined ? 0 : count(f.rest)); }
        const chain: Link = { value: 1, next: { value: 2, next: { value: 3 } } };
        const w: Walker = new Summer();
        console.log(w.step(chain));
        const leaf: Tree = { label: "leaf" };
        const forest: Forest = { first: leaf, rest: { first: { label: "other" } } };
        const root: Tree = { label: "root", children: forest };
        console.log(root.label + " " + (root.children === undefined ? 0 : count(root.children)));
        """;

    // A self-recursive shape, a mutually recursive pair, and a method whose parameter is a
    // recursive shape run as before.
    // spec: RMOD-IDENTITY-006(2)
    [Fact]
    public async Task RecursiveShapesRunAsBefore()
    {
        var run = await Toolchain.CompileAndRunAsync(Program);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("6\nroot 2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // `Link`'s `next` is a back-reference to Link itself (depth 0); `Tree`'s `children` is Forest
    // unfolded, whose `first` refers two shapes out (depth 1) and whose `rest` refers to Forest
    // (depth 0). The module verifies and round-trips through RMOD bytes with the kind-9 entries.
    // spec: RMOD-IDENTITY-006(1), RMOD-IDENTITY-006(2)
    [Fact]
    public async Task ARecursiveShapeKeepsItsExactMemberTypesThroughBackReferences()
    {
        var compilation = await Toolchain.CompileAsync(Program);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var image = compilation.Image!;
        var shapes = image.Types.Values.OfType<ModuleTypeIdentity.Shape>().ToArray();
        ModuleTypeIdentity.Shape Root(params string[] names) =>
            shapes.Single(shape => shape.Members.Select(static member => member.Name).SequenceEqual(names) &&
                shape.Members.All(member => member.Type.Identity is not ModuleTypeIdentity.ShapeRecursion { Depth: > 0 }));
        var link = Root("next", "value");
        Assert.Equal(new ModuleTypeIdentity.ShapeRecursion(0), link.Members[0].Type.Identity);
        Assert.True(link.Members[0].Flags.HasFlag(ShapeMemberFlags.Optional));
        Assert.Equal(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64), link.Members[1].Type.Identity);

        // Tree's own identity (inside Forest's, Tree is unfolded too, with `children` a back-reference).
        var tree = shapes.Single(shape => shape.Members.Select(static member => member.Name).SequenceEqual(["children", "label"]) &&
            shape.Members[0].Type.Identity is ModuleTypeIdentity.Shape);
        var forest = Assert.IsType<ModuleTypeIdentity.Shape>(tree.Members[0].Type.Identity);
        Assert.Equal(["first", "rest"], forest.Members.Select(static member => member.Name));
        Assert.Equal(new ModuleTypeIdentity.ShapeRecursion(1), forest.Members[0].Type.Identity);
        Assert.Equal(new ModuleTypeIdentity.ShapeRecursion(0), forest.Members[1].Type.Identity);

        // A method's parameter keeps its exact type too.
        var walker = shapes.Single(shape => shape.Members is [{ Name: "step", Kind: ShapeMemberKind.Method }]);
        Assert.Equal(link, Assert.Single(walker.Members[0].Parameters).Identity);

        // The runtime form is the one the erased identity had.
        Assert.Equal("{4:next=object?;5:value=f64}", link.RuntimeForm());

        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("\n", ModuleVerifier.Verify(image).Errors));
        var bytes = new System.Buffers.ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, bytes);
        var decoded = ModuleReader.Read(bytes.WrittenMemory);
        Assert.Contains(decoded.Types.Values, static type => type is ModuleTypeIdentity.ShapeRecursion { Depth: 1 });
        Assert.Contains(decoded.Types.Values, type => type is ModuleTypeIdentity.Shape decodedShape &&
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(decodedShape, ModuleNullability.NonNullable)) ==
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(link, ModuleNullability.NonNullable)));
    }

    // () -> {n: HR(0)?}: the loader's appendFingerprintTypeIdentity spells the back-reference the
    // same way, and generics_completeness_tests.cpp pins the same words.
    // spec: RMOD-IDENTITY-006(3)
    [Fact]
    public void TheBackReferenceFingerprintIsSharedWithTheLoader()
    {
        var shape = ModuleTypeIdentity.Shape.Create([
            ShapeMember.Property("n", new ClosedModuleTypeUse(new ModuleTypeIdentity.ShapeRecursion(0), ModuleNullability.Nullable)),
        ]);
        var builder = new ModuleBuilder(new ModuleIdentity("shape.recursion"));
        foreach (var type in new ModuleTypeIdentity[]
                 {
                     new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32), new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object),
                     new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), new ModuleTypeIdentity.ShapeRecursion(0), shape,
                 })
            builder.InternType(type);
        var use = new ClosedModuleTypeUse(shape, ModuleNullability.NonNullable);
        Assert.Equal("HI[1:n:0:0:HR(0)?2]?1", TypeContractFingerprintBuilder.EncodeClosedUse(use));
        var fingerprint = TypeContractFingerprintBuilder.Signature(builder.Build(), new FunctionSignature([], new ModuleTypeReference.Closed(use)));
        Assert.Equal(new TypeContractFingerprint(2970156707158048336, 494068885488466439, 1383177616563150513, 11992951588634599273), fingerprint);
    }
}
