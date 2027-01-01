using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Program-wide shape identities (RMOD-IDENTITY-005): TYPES kind
// 8, their reader and verifier rules, the fingerprint the loader shares, and
// the EXPORTS schema-4 obligation table.
public sealed class ShapeIdentityTests
{
    private static readonly ModuleIdentity Module = new("shape.identities");
    private static readonly ModuleTypeIdentity.BuiltIn I32 = new(ModuleBuiltInType.Int32);
    private static readonly ModuleTypeIdentity.BuiltIn Void = new(ModuleBuiltInType.Void);
    private static readonly ModuleTypeIdentity.BuiltIn Object = new(ModuleBuiltInType.Object);
    private static readonly ModuleTypeIdentity.BuiltIn Float64 = new(ModuleBuiltInType.Float64);
    private static readonly ModuleTypeIdentity.Nominal Circle = new(Module, new ModuleNamespace([]), "Circle", 0);
    private static readonly ModuleTypeIdentity.StringChoice CircleKind = ModuleTypeIdentity.StringChoice.Create(["circle"]);

    private static ClosedModuleTypeUse NonNull(ModuleTypeIdentity identity) => new(identity, ModuleNullability.NonNullable);

    // {readonly kind: "circle"; r: number; area(): number}, the record's example.
    private static readonly ModuleTypeIdentity.Shape Example = ModuleTypeIdentity.Shape.Create([
        ShapeMember.Property("r", NonNull(Float64)),
        ShapeMember.Property("kind", NonNull(CircleKind), ShapeMemberFlags.Readonly),
        ShapeMember.Method("area", [], NonNull(Float64)),
    ]);

    // spec: RMOD-IDENTITY-005(1), RMOD-IDENTITY-005(2)
    [Fact]
    public void ShapesAreKindEightIdentitiesInTypesSchemaTwo()
    {
        Assert.Equal(["area", "kind", "r"], Example.Members.Select(static member => member.Name));
        Assert.Equal("{4:area()f64;4:kind=string;1:r=f64}", Example.RuntimeForm());
        Assert.Equal(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), Example.Erase());

        var file = Write(Example);
        Assert.Equal(2, TypesSchema(file));
        var decoded = ModuleReader.Read(file);
        Assert.Contains(decoded.Types.Values, type => ModuleTypeIdentityComparer.Instance.Equals(type, Example));
        Assert.Equal(file, ModuleContentDigest.Serialize(decoded));

        // A shape inside another identity, and a function type naming one.
        var nested = ModuleTypeIdentity.Shape.Create([ShapeMember.Property("inner", NonNull(Example))]);
        var decodedNested = ModuleReader.Read(Write(Example, nested));
        Assert.Contains(decodedNested.Types.Values, type => ModuleTypeIdentityComparer.Instance.Equals(type, nested));
        Assert.Throws<ArgumentException>(() => ModuleTypeIdentity.Shape.Create([
            ShapeMember.Property("x", NonNull(I32)), ShapeMember.Property("x", NonNull(Float64))]));
    }

    // spec: RMOD-IDENTITY-005(1)
    [Fact]
    public void ReadersAndTheVerifierRefuseAShapeThatBreaksItsRules()
    {
        ModuleTypeIdentity.Shape Raw(params ShapeMember[] members) => new([.. members]);
        var cases = new (ModuleTypeIdentity.Shape Shape, string Error)[]
        {
            (Raw(ShapeMember.Property("b", NonNull(I32)), ShapeMember.Property("a", NonNull(I32))), "not distinct and ordered"),
            (Raw(), "no members"),
            (Raw(ShapeMember.Property("v", NonNull(Void))), "holds no value"),
            (Raw(ShapeMember.Method("m", [], NonNull(I32), ShapeMemberFlags.Readonly)), "cannot be readonly"),
            (Raw(ShapeMember.Property("x", NonNull(I32), (ShapeMemberFlags)4)), "reserved flags"),
        };
        foreach (var (shape, error) in cases)
        {
            var builder = Builder();
            builder.InternType(shape);
            var verification = ModuleVerifier.Verify(builder.Build());
            Assert.Contains(verification.Errors, message => message.Contains(error, StringComparison.Ordinal));
        }

        // The derived contract's carriers are listed: a property's setter returns void.
        var noVoid = new ModuleBuilder(Module);
        noVoid.InternType(I32);
        noVoid.InternType(ModuleTypeIdentity.Shape.Create([ShapeMember.Property("x", NonNull(I32))]));
        Assert.Contains(ModuleVerifier.Verify(noVoid.Build()).Errors,
            static message => message.Contains("carrier", StringComparison.Ordinal));
    }

    // RMOD-IDENTITY-005(1–2). Well-known keys follow the unsigned id order,
    // including when an untagged method has the same name.
    [Fact]
    public void WellKnownKeysRoundTripInIdOrder()
    {
        var method = ShapeMember.Method("dispose", [], NonNull(Void));
        var dispose = method with { KeyKind = MemberKeyKind.WellKnownSymbol };
        var asyncDispose = dispose with { Name = "asyncDispose" };
        var asyncIterator = dispose with { Name = "asyncIterator" };
        var shape = ModuleTypeIdentity.Shape.Create([asyncDispose, method, dispose, asyncIterator]);
        Assert.Equal([method, asyncIterator, dispose, asyncDispose], shape.Members.ToArray());
        Assert.Equal("{7:dispose()void;W13:asyncIterator()void;W7:dispose()void;W12:asyncDispose()void}", shape.RuntimeForm());
        var file = Write(shape);
        var decoded = ModuleReader.Read(file);
        Assert.Equal(shape.Members.ToArray(), Assert.Single(decoded.Types.Values.OfType<ModuleTypeIdentity.Shape>()).Members.ToArray());
        Assert.Equal(file, ModuleContentDigest.Serialize(decoded));

        foreach (var malformed in new ModuleTypeIdentity.Shape[]
        {
            new([asyncDispose, dispose]), new([dispose, dispose]), new([dispose with { Name = "hasInstance" }])
        })
        {
            var builder = Builder();
            builder.InternType(malformed);
            Assert.False(ModuleVerifier.Verify(builder.Build()).IsValid);
        }
    }

    // spec: VM-LOAD-016(3)
    [Fact]
    public void AShapeIsNotAStorageType()
    {
        var builder = Builder();
        builder.InternType(Example);
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(Module, new ModuleNamespace([])), "main", SymbolDeclarationKind.FreeFunction, 0),
            new FunctionSignature([], new ModuleTypeReference.Closed(NonNull(Example))),
            new FunctionBodyImage(new FunctionFrame(1, 0, 0, 0, 0,
                    [new ValueSlotDescriptor(CompilerValueKind.Reference, new ModuleTypeReference.Closed(NonNull(Object)), ValueSlotRole.Ordinary)], [], [], []),
                [(byte)OpCode.Return, 0, 0], [], [], [], [], [])));
        Assert.Contains(ModuleVerifier.Verify(builder.Build()).Errors,
            static message => message.Contains("A shape is not a storage type", StringComparison.Ordinal));
    }

    // spec: RMOD-IDENTITY-005(3)
    [Fact]
    public void ShapesShareTheLoadersFingerprintVector()
    {
        // shape_identity_tests::the shape fingerprint vector is shared with the managed builder
        var shape = ModuleTypeIdentity.Shape.Create([ShapeMember.Property("n", NonNull(I32))]);
        var builder = new ModuleBuilder(new ModuleIdentity("shape.lib"));
        foreach (var type in new ModuleTypeIdentity[] { I32, new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean), Object, Void, shape })
            builder.InternType(type);
        var fingerprint = TypeContractFingerprintBuilder.Signature(builder.Build(),
            new FunctionSignature([], new ModuleTypeReference.Closed(NonNull(shape))));
        Assert.Equal(new TypeContractFingerprint(10007906453413219071, 7579465443705212882, 9397976952017696519, 10453190256709575956), fingerprint);
        Assert.Equal("HI[1:n:0:0:B2?1]?1",
            TypeContractFingerprintBuilder.EncodeClosedUse(NonNull(shape)));
    }

    // spec: RMOD-IDENTITY-005(4)
    [Fact]
    public void ObligationsRoundTripInExportsSchemaFourInRuntimeFormOrder()
    {
        var small = ModuleTypeIdentity.Shape.Create([ShapeMember.Property("r", NonNull(Float64))]);
        // "{4:area()f64;..." precedes "{1:r=f64}" in UTF-8 bytes ('4' < '1' is false: '1' < '4').
        var ordered = new[] { new ShapeObligation(small, Example), new ShapeObligation(Example, small) }
            .OrderBy(static row => row.Source.RuntimeForm(), StringComparer.Ordinal).ToImmutableArray();
        var image = Build(ordered);
        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("\n", ModuleVerifier.Verify(image).Errors));
        var file = ModuleContentDigest.Serialize(image);
        Assert.Equal(4, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(FindSection(file, RmodSectionKind.Exports).Offset)));
        var decoded = ModuleReader.Read(file);
        Assert.Equal(2, decoded.Contract.ShapeObligations.Length);
        Assert.Equal(file, ModuleContentDigest.Serialize(decoded));

        Assert.Contains(ModuleVerifier.Verify(Build([.. ordered.Reverse()])).Errors,
            static message => message.Contains("not distinct and ordered", StringComparison.Ordinal));
        Assert.Contains(ModuleVerifier.Verify(Build([new ShapeObligation(Example, Example)])).Errors,
            static message => message.Contains("joins one runtime form", StringComparison.Ordinal));

        // A module without obligations writes no obligation table: here, no EXPORTS at all.
        var plain = ModuleContentDigest.Serialize(Build([]));
        Assert.False(RmodV6EnvelopeDecoder.Decode(plain).TryGetSection(RmodSectionKind.Exports, out _));

        ModuleImage Build(ImmutableArray<ShapeObligation> rows)
        {
            var builder = Builder();
            builder.InternType(Example);
            builder.InternType(small);
            builder.Contract = new ModuleContract([], [], []) { ShapeObligations = rows };
            return builder.Build();
        }
    }

    private static ModuleBuilder Builder()
    {
        var builder = new ModuleBuilder(Module);
        foreach (var type in new ModuleTypeIdentity[] { I32, Void, Object, Float64, Circle, CircleKind })
            builder.InternType(type);
        return builder;
    }

    private static byte[] Write(params ModuleTypeIdentity[] types)
    {
        var builder = Builder();
        foreach (var type in types)
            builder.InternType(type);
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        return output.WrittenSpan.ToArray();
    }

    private static int TypesSchema(byte[] file) =>
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(FindSection(file, RmodSectionKind.Types).Offset));

    private static (int Offset, int Size) FindSection(byte[] file, RmodSectionKind kind)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(file);
        Assert.True(envelope.TryGetSection(kind, out var section));
        return (checked((int)section.Offset), checked((int)section.Size));
    }
}
