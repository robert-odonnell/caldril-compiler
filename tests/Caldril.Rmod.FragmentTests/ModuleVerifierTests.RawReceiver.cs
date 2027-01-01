using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Interface calls on a raw receiver: CALL_IFACE flags 0 or 1,
// and a flags-1 site's evidence names an interface.
public sealed partial class ModuleVerifierTests
{
    private static readonly ModuleIdentity RawReceiverModule = new("fragment.raw.receiver");

    private static ModuleTypeReference.Closed ClosedNonNull(ModuleTypeIdentity identity) =>
        new ModuleTypeReference.Closed(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));

    private static ModuleTypeIdentity.Nominal LocalNominal(string name) =>
        new(RawReceiverModule, new ModuleNamespace(["Api"]), name, 0);

    // main: CALL_IFACE_WINDOW r1, r0, flags, 0 with Interface evidence naming dispatchType; class C
    // (a heap layout) lists interface I with one slot () -> i32; K is a local nominal nothing
    // makes a class.
    private static ModuleImage RawReceiverCall(ushort flags, ModuleTypeIdentity dispatchType)
    {
        var builder = new ModuleBuilder(RawReceiverModule);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var i32 = ClosedNonNull(i32Identity);
        builder.InternType(i32Identity);
        builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object));
        var c = builder.InternType(LocalNominal("C"));
        var i = builder.InternType(LocalNominal("I"));
        builder.InternType(LocalNominal("K"));
        builder.InternType(dispatchType);
        var signature = new FunctionSignature([], i32);
        var objectSlot = new ValueSlotDescriptor(CompilerValueKind.Reference,
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), ModuleNullability.Nullable)),
            ValueSlotRole.Ordinary);
        var i32Slot = new ValueSlotDescriptor(CompilerValueKind.I32, i32, ValueSlotRole.Ordinary);
        byte[] code =
        [
            (byte)OpCode.CallInterfaceWindow, 1, 0, 0, 0, (byte)flags, (byte)(flags >> 8), 0, 0, 0, 0,
            (byte)OpCode.Return, 0, 0,
        ];
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(RawReceiverModule, new ModuleNamespace(["Api"])), "main",
                SymbolDeclarationKind.FreeFunction, 0),
            signature,
            new FunctionBodyImage(
                new FunctionFrame(2, 0, 0, 0, 0, [i32Slot, objectSlot], [], [], []),
                ImmutableArray.Create(code), [], [], [], [], [])
            {
                IndirectCalls = [new IndirectCallEvidence(new InstructionOffset(0), IndirectCallDispatchKind.Interface,
                    ClosedNonNull(dispatchType), 0, signature)],
            }));
        var run = builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(new SymbolOwnerIdentity.Type(LocalNominal("C")), "run", SymbolDeclarationKind.InstanceMethod, 0),
            signature,
            new FunctionBodyImage(
                new FunctionFrame(1, 1, 1, 0, 0, [i32Slot], [objectSlot], [new LocalStorage(LocalStorageKind.Slot, 0, 0, new TableRange(0, 0))], []),
                ImmutableArray.Create<byte>((byte)OpCode.I32Const, 0, 0, 42, 0, 0, 0, (byte)OpCode.Return, 0, 0), [], [], [], [], [])));
        builder.AddTypeLayout(c, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 4, 4, [], []));
        builder.AddDispatchTable(new ModuleClassDispatchTable(c, null, [], [],
            [new ModuleInterfaceDispatch(i, [signature], [new ModuleDispatchTarget.Local(run)])]));
        return builder.Build();
    }

    // spec: VM-VER-008(3)
    [Theory]
    [InlineData((ushort)0, true)]
    [InlineData((ushort)1, true)]
    [InlineData((ushort)2, false)]
    [InlineData((ushort)0x8001, false)]
    public void RmodV6RuleCallInterfaceFlagsAreZeroOrOne(ushort flags, bool accepted)
    {
        var verification = ModuleVerifier.Verify(RawReceiverCall(flags, LocalNominal("I")));

        Assert.Equal(!accepted, verification.Errors.Any(static error => error.Contains("flags must be 0 or 1", StringComparison.Ordinal)));
        if (accepted)
            Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    // spec: VM-VER-008(3)
    [Theory]
    [InlineData("I", true)]          // listed by a local itable
    [InlineData("K", true)]          // a local nominal nothing makes a class (runtime kind Reference)
    [InlineData("C", false)]         // a class with a layout and a dispatch table
    [InlineData("object", false)]    // a built-in
    public void RmodV6RuleARawReceiverSiteNamesAnInterface(string dispatch, bool accepted)
    {
        ModuleTypeIdentity type = dispatch == "object"
            ? new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object)
            : LocalNominal(dispatch);
        var raw = ModuleVerifier.Verify(RawReceiverCall(1, type));
        var boxed = ModuleVerifier.Verify(RawReceiverCall(0, type));

        const string refusal = "raw-receiver interface call does not name an interface";
        Assert.Equal(!accepted, raw.Errors.Any(static error => error.Contains(refusal, StringComparison.Ordinal)));
        // A boxed (flags 0) site keeps today's rules.
        Assert.DoesNotContain(boxed.Errors, static error => error.Contains(refusal, StringComparison.Ordinal));
    }

    // spec: VM-VER-008(3)
    [Fact]
    public void RmodV6RuleARawReceiverCallRoundTripsThroughTheSerializer()
    {
        var image = RawReceiverCall(1, LocalNominal("I"));
        var bytes = ModuleContentDigest.Serialize(image);
        var decoded = ModuleReader.Read(bytes);

        Assert.Equal(image.Functions[0].Body.Code, decoded.Functions[0].Body.Code);
        var evidence = Assert.Single(decoded.Functions[0].Body.IndirectCalls);
        Assert.Equal(IndirectCallDispatchKind.Interface, evidence.Kind);
        Assert.Equal(ClosedNonNull(LocalNominal("I")), evidence.DispatchType);
        Assert.Equal(bytes, ModuleContentDigest.Serialize(decoded));
    }
}
