using System.Buffers;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// MODULE_INIT in the assembler: the writer and reader agree
// byte for byte, the verifiers refuse what the VM refuses, and the pinned VM runs the initializer
// before the entry. The modules this suite runs are kept in RILL_TS_KEEP_DIR when it is set, with
// their native output beside them, so the WebAssembly VM can be held to the same output.
public sealed class ModuleInitializationTests
{
    private static readonly ModuleIdentity Identity = new("fragment.init");
    private static readonly ModuleTypeIdentity I32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
    private static readonly ModuleTypeIdentity Void = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void);
    private static readonly ModuleTypeIdentity Handle = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Handle);
    private static readonly ModuleTypeIdentity Witness = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.RuntimeTypeId);
    private static readonly ModuleTypeIdentity.Nominal State = new(Identity, new ModuleNamespace(["Api"]), "State", 0);

    private static ModuleTypeReference.Closed Closed(ModuleTypeIdentity type) =>
        new(new ClosedModuleTypeUse(type, ModuleNullability.NonNullable));

    private static ValueSlotDescriptor Slot(CompilerValueKind kind, ModuleTypeIdentity type, ValueSlotRole role = ValueSlotRole.Ordinary) =>
        new(kind, Closed(type), role);

    // r0 r1 handles in the Transport window, r2 a type witness, r3 the State, r4 r5 i32s.
    private static readonly ImmutableArray<ValueSlotDescriptor> Registers =
    [
        Slot(CompilerValueKind.Handle, Handle, ValueSlotRole.Transport),
        Slot(CompilerValueKind.Handle, Handle, ValueSlotRole.Transport),
        Slot(CompilerValueKind.TypeWitness, Witness),
        Slot(CompilerValueKind.Reference, State),
        Slot(CompilerValueKind.I32, I32),
        Slot(CompilerValueKind.I32, I32),
    ];

    private static CompiledFunction Function(string name, BytecodeAssembler code, ModuleTypeIdentity result, ImmutableArray<BodyPatchSite> patches) =>
        Function(name, code.Assemble(), result, patches);

    private static CompiledFunction Function(string name, AssembledBytecode bytecode, ModuleTypeIdentity result, ImmutableArray<BodyPatchSite> patches) =>
        new(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(Identity, new ModuleNamespace([])), name, SymbolDeclarationKind.FreeFunction, 0),
            new FunctionSignature([], Closed(result)),
            new FunctionBodyImage(
                new FunctionFrame((uint)Registers.Length, 0, 0, 0, 0, Registers, [], [], []),
                bytecode.Code, [], [], [], patches, []));

    // init(): publishes State { value = 41 }, then runs `extra`; main(): returns state.value + 1.
    internal static ModuleImage Build(
        Action<ModuleBuilder, BytecodeAssembler>? extra = null,
        Func<ModuleInitialization, ModuleInitialization>? tamper = null,
        Action<ModuleBuilder>? more = null)
    {
        var builder = new ModuleBuilder(Identity);
        foreach (var type in new[] { I32, Void, Handle, Witness })
            builder.InternType(type);
        var state = builder.InternType(State);
        builder.AddTypeLayout(state, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 8, 4,
            [new ModuleFieldLayout(4, 4, 4, false, Type: builder.InternType(I32))], []));
        builder.AddDispatchTable(new ModuleClassDispatchTable(state, null, [], [], []));

        var init = new BytecodeAssembler();
        var allocation = init.EmitNewObject(new Register(3));
        init.EmitI32Const(new Register(4), 41);
        init.EmitStoreField(new Register(3), 0, new Register(4));
        init.EmitMove(new Register(1), new Register(3));
        init.EmitCallIntrinsic(IntrinsicId.ModuleStatePublish, new CallFrameOperands(new Register(1), 1));
        extra?.Invoke(builder, init);
        init.EmitReturn(new Register(0));
        var initCode = init.Assemble();
        var initializer = builder.AddFunction(Function("init", initCode, Void,
            [new BodyPatchSite.ConstTid(new OperandLocation(initCode.OffsetOf(allocation), RmodV6Catalog.TypeOperandOrdinal(OpCode.NewObject)),
                Closed(State), RuntimeTypeIdPurpose.ExactType)]));

        var main = new BytecodeAssembler();
        main.EmitCallIntrinsic(IntrinsicId.ModuleState, new CallFrameOperands(new Register(1), 0));
        main.EmitMove(new Register(3), new Register(0));
        main.EmitLoadField(new Register(4), new Register(3), 0);
        main.EmitI32Const(new Register(5), 1);
        main.EmitI32Add(new Register(4), new Register(4), new Register(5));
        main.EmitReturn(new Register(4));
        builder.AddFunction(Function("main", main, I32, []));
        more?.Invoke(builder);

        var initialization = new ModuleInitialization(initializer, state, ModuleInitializationEffect.Effectful,
            "fragment.init: init.ts:1:1: the call log()", []);
        builder.Initialization = tamper is null ? initialization : tamper(initialization);
        return builder.Build();
    }

    private static byte[] Write(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenSpan.ToArray();
    }

    // spec: RMOD-SECTIONS-008(1), RMOD-SECTIONS-008(2)
    [Fact]
    public void ModuleInitRoundTripsByteForByte()
    {
        var image = Build();
        var bytes = Write(image);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.ModuleInit, out _));
        var decoded = ModuleReader.Read(bytes);
        var init = Assert.IsType<ModuleInitialization>(decoded.Initialization);
        Assert.Equal(new FunctionIndex(0), init.Initializer);
        Assert.Equal(State, decoded.Types[init.StateType]);
        Assert.Equal(ModuleInitializationEffect.Effectful, init.Effect);
        Assert.Equal("fragment.init: init.ts:1:1: the call log()", init.Reason);
        Assert.Empty(init.Dependencies);
        Assert.Equal(bytes, Write(decoded));
    }

    // spec: RMOD-SECTIONS-008(1)
    [Fact]
    public void AModuleWithoutModuleStateWritesNoSection()
    {
        var bytes = Write(FragmentModuleFactory.CreateArithmetic());
        Assert.False(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.ModuleInit, out _));
        Assert.Null(ModuleReader.Read(bytes).Initialization);
    }

    // spec: RMOD-SECTIONS-008(2), VM-LOAD-018(1), VM-VER-018(1), VM-VER-018(2)
    [Fact]
    public void TheVerifierRefusesWhatTheVmRefuses()
    {
        var other = new ModuleIdentity("fragment.other");
        var cases = new (string Expected, ModuleImage Image)[]
        {
            ("initializer returns a value", Build(tamper: init => init with { Initializer = new FunctionIndex(1) })),
            ("initializer 7 is out of range", Build(tamper: init => init with { Initializer = new FunctionIndex(7) })),
            ("state type is not a non-generic class of this module", Build(tamper: init => init with { StateType = new ModuleTypeId(1) })),
            ("gives a reason exactly when the module is effectful", Build(tamper: init => init with { Effect = ModuleInitializationEffect.Inert })),
            ("gives a reason exactly when the module is effectful", Build(tamper: init => init with { Reason = "" })),
            ("names its own module as a dependency", Build(
                tamper: init => init with { Dependencies = [new ModuleOrdinal(0)] },
                more: builder => builder.AddReference(new ModuleReference(new ModuleOrdinal(0), Identity)))),
            ("dependency ordinals are not strictly ascending", Build(
                tamper: init => init with { Dependencies = [new ModuleOrdinal(1), new ModuleOrdinal(0)] },
                more: builder =>
                {
                    builder.AddReference(new ModuleReference(new ModuleOrdinal(0), other));
                    builder.AddReference(new ModuleReference(new ModuleOrdinal(1), new ModuleIdentity("fragment.third")));
                })),
            ("dependency 3 names no module reference", Build(tamper: init => init with { Dependencies = [new ModuleOrdinal(3)] })),
            ("calls its module's initializer", Build(extra: (_, code) => code.EmitCall(new FunctionIndex(0)))),
        };
        foreach (var (expected, image) in cases)
        {
            var result = ModuleVerifier.Verify(image);
            Assert.False(result.IsValid, expected);
            Assert.Contains(result.Errors, error => error.Contains(expected, StringComparison.Ordinal));
        }
        var valid = ModuleVerifier.Verify(Build());
        Assert.True(valid.IsValid, string.Join("; ", valid.Errors));

        var plain = FragmentModuleFactory.CreateArithmetic();
        var reads = new BytecodeAssembler();
        reads.EmitCallIntrinsic(IntrinsicId.ModuleState, new CallFrameOperands(new Register(1), 0));
        reads.EmitI32Const(new Register(4), 0);
        reads.EmitReturn(new Register(4));
        var builder = new ModuleBuilder(Identity);
        foreach (var type in new[] { I32, Void, Handle, Witness })
            builder.InternType(type);
        builder.InternType(State);
        builder.AddFunction(Function("main", reads, I32, []));
        var withoutInit = ModuleVerifier.Verify(builder.Build());
        Assert.Contains(withoutInit.Errors, error => error.Contains("module state intrinsic in a module without MODULE_INIT", StringComparison.Ordinal));
        Assert.True(ModuleVerifier.Verify(plain).IsValid);
    }

    // spec: VM-EXEC-016(1), VM-EXEC-016(4), VM-EXEC-016(5)
    [Fact]
    public async Task ThePinnedVmRunsTheInitializerBeforeTheEntry()
    {
        var ran = await RunAsync("module-init-runs", Build());
        Assert.True(ran.IsSuccess, ran.StandardError);
        Assert.Equal(42, ran.ExitCode);
    }

    // spec: VM-EXEC-016(3)
    [Fact]
    public async Task AnExceptionAnInitializerDoesNotHandleEndsTheRun()
    {
        var ran = await RunAsync("module-init-throws", Build(extra: (_, code) => code.EmitThrow(TrapCode.AssertFail)));
        Assert.True(ran.IsTrap, ran.StandardError);
        Assert.Contains("AssertFail", ran.StandardError, StringComparison.Ordinal);
    }

    // spec: VM-EXEC-016(5)
    [Fact]
    public async Task StateIsPublishedOncePerIsolate()
    {
        var ran = await RunAsync("module-init-twice", Build(extra: (_, code) =>
            code.EmitCallIntrinsic(IntrinsicId.ModuleStatePublish, new CallFrameOperands(new Register(1), 1))));
        Assert.True(ran.IsTrap, ran.StandardError);
        Assert.Contains("module state is already published", ran.StandardError, StringComparison.Ordinal);
    }

    private static async Task<VmRunResult> RunAsync(string name, ModuleImage image)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-rmod-init-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var bytes = Write(image);
            var path = Path.Combine(directory, $"{image.Identity.Value}.rmod");
            await File.WriteAllBytesAsync(path, bytes);
            var result = await VmRunner.RunAsync(path);
            if (Environment.GetEnvironmentVariable("RILL_TS_KEEP_DIR") is { Length: > 0 } keep)
            {
                Directory.CreateDirectory(keep);
                await File.WriteAllBytesAsync(Path.Combine(keep, $"{name}.rmod"), bytes);
                await File.WriteAllTextAsync(Path.Combine(keep, $"{name}.native.txt"), result.StandardOutput);
            }
            return result;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
