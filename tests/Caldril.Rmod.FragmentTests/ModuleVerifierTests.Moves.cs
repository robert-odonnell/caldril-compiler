using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Register moves are type-checked: the managed verifier holds MOV, LD_LOCAL and
// ST_LOCAL to the native kind rule, and to the loader's exact-type rule as far as one module
// shows it.
public sealed partial class ModuleVerifierTests
{
    private static readonly ModuleIdentity MovesModule = new("fragment.moves");

    private static ModuleTypeIdentity.Nominal MovesNominal(string name) =>
        new(MovesModule, new ModuleNamespace(["Api"]), name, 0);

    private static ValueSlotDescriptor MoveSlot(
        CompilerValueKind kind,
        ModuleTypeIdentity type,
        ValueSlotRole role = ValueSlotRole.Ordinary,
        ModuleNullability nullability = ModuleNullability.NonNullable) =>
        new(kind, new ModuleTypeReference.Closed(new ClosedModuleTypeUse(type, nullability)), role);

    private static readonly ModuleTypeIdentity MoveI32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
    private static readonly ModuleTypeIdentity MoveF64 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64);
    private static readonly ModuleTypeIdentity MoveHandle = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Handle);
    private static readonly ModuleTypeIdentity MoveObject = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
    private static readonly ModuleTypeIdentity MoveString = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);

    private static ModuleTypeIdentity.Array MoveArray(ModuleTypeIdentity element) =>
        new ModuleTypeIdentity.Array(new ClosedModuleTypeUse(element, ModuleNullability.NonNullable));

    // main: MOV r1, r2 (op 0), LD_LOCAL r1, l0 (op 1) or ST_LOCAL l0, r1 (op 2), then return
    // r0. Classes Base, Derived (based on Base) and Other are the module's own.
    private static ModuleImage MoveModule(int op, ValueSlotDescriptor destination, ValueSlotDescriptor source)
    {
        var builder = new ModuleBuilder(MovesModule);
        foreach (var type in new[] { MoveI32, MoveF64, MoveHandle, MoveObject, MoveString })
            builder.InternType(type);
        var baseType = builder.InternType(MovesNominal("Base"));
        var derived = builder.InternType(MovesNominal("Derived"));
        var other = builder.InternType(MovesNominal("Other"));
        foreach (var element in new[] { MoveI32, MoveString, MovesNominal("Base"), MovesNominal("Derived") })
            builder.InternType(MoveArray(element));
        foreach (var (type, baseOf) in new[] { (baseType, (ModuleTypeId?)null), (derived, baseType), (other, null) })
        {
            builder.AddTypeLayout(type, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 4, 4, [], []));
            builder.AddDispatchTable(new ModuleClassDispatchTable(type, baseOf, [], [], []));
        }

        var i32 = MoveSlot(CompilerValueKind.I32, MoveI32);
        byte[] code = op switch
        {
            0 => [(byte)OpCode.Move, 1, 0, 2, 0],
            1 => [(byte)OpCode.LoadLocal, 1, 0, 0, 0],
            _ => [(byte)OpCode.StoreLocal, 0, 0, 1, 0],
        };
        code = [.. code, (byte)OpCode.Return, 0, 0];
        var registers = ImmutableArray.Create(i32, op == 2 ? source : destination, op == 0 ? source : i32);
        var local = op == 1 ? source : op == 2 ? destination : i32;
        var signature = new FunctionSignature([], new ModuleTypeReference.Closed(
            new ClosedModuleTypeUse(MoveI32, ModuleNullability.NonNullable)));
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(MovesModule, new ModuleNamespace(["Api"])), "main",
                SymbolDeclarationKind.FreeFunction, 0),
            signature,
            new FunctionBodyImage(
                new FunctionFrame(3, 1, 0, 0, 0, registers, [local],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, new TableRange(0, 0))], []),
                ImmutableArray.Create(code), [], [], [], [], [])));
        return builder.Build();
    }

    private static IEnumerable<string> MoveErrors(ModuleImage image) =>
        ModuleVerifier.Verify(image).Errors.Where(static error => error.Contains(" cannot move ", StringComparison.Ordinal));

    // spec: VM-VER-013(1), VM-VER-013(2)
    [Theory]
    [InlineData(CompilerValueKind.Reference, CompilerValueKind.F64, false)]
    [InlineData(CompilerValueKind.Handle, CompilerValueKind.I32, false)]
    [InlineData(CompilerValueKind.I32, CompilerValueKind.Reference, false)]
    [InlineData(CompilerValueKind.F64, CompilerValueKind.I64, false)]
    [InlineData(CompilerValueKind.I64, CompilerValueKind.F64, false)]
    [InlineData(CompilerValueKind.F32, CompilerValueKind.I32, false)]
    [InlineData(CompilerValueKind.Bool, CompilerValueKind.I32, false)]
    [InlineData(CompilerValueKind.U8, CompilerValueKind.I32, false)]
    [InlineData(CompilerValueKind.Handle, CompilerValueKind.TypeWitness, false)]
    [InlineData(CompilerValueKind.I32, CompilerValueKind.TypeWitness, false)]
    [InlineData(CompilerValueKind.Reference, CompilerValueKind.Handle, true)]
    [InlineData(CompilerValueKind.Handle, CompilerValueKind.Reference, true)]
    [InlineData(CompilerValueKind.I32, CompilerValueKind.U8, true)]
    [InlineData(CompilerValueKind.I32, CompilerValueKind.I64, true)]
    [InlineData(CompilerValueKind.F64, CompilerValueKind.F64, true)]
    public void RmodV6RuleAnOrdinaryMoveKeepsItsValueKind(CompilerValueKind destination, CompilerValueKind source, bool accepted)
    {
        static ValueSlotDescriptor Slot(CompilerValueKind kind) => kind switch
        {
            CompilerValueKind.Reference => MoveSlot(kind, MoveObject),
            CompilerValueKind.Handle => MoveSlot(kind, MoveHandle),
            CompilerValueKind.F64 => MoveSlot(kind, MoveF64),
            _ => MoveSlot(kind, MoveI32),
        };
        for (var op = 0; op != 3; op++)
        {
            var errors = MoveErrors(MoveModule(op, Slot(destination), Slot(source))).ToArray();
            Assert.True(accepted == (errors.Length == 0), $"op {op}: {string.Join(Environment.NewLine, errors)}");
            if (!accepted)
                Assert.Contains($"cannot move {source} into {destination} storage", errors[0], StringComparison.Ordinal);
        }
    }

    // spec: VM-VER-013(3), VM-VER-005(1)
    [Fact]
    public void RmodV6RuleATransportRegisterStaysAnUntypedStagingCell()
    {
        var transport = MoveSlot(CompilerValueKind.Handle, MoveHandle, ValueSlotRole.Transport);
        foreach (var other in new[] { MoveSlot(CompilerValueKind.F64, MoveF64), MoveSlot(CompilerValueKind.Reference, MovesNominal("Other")) })
        {
            Assert.Empty(MoveErrors(MoveModule(0, transport, other)));
            Assert.Empty(MoveErrors(MoveModule(0, other, transport)));
        }
    }

    // spec: VM-VER-014(3), VM-VER-014(6)
    [Theory]
    [InlineData("Base", "Derived", true)]
    [InlineData("Derived", "Base", true)]
    [InlineData("Base", "Other", false)]
    [InlineData("Other", "Derived", false)]
    [InlineData("Other", null, true)]
    [InlineData(null, "Other", true)]
    public void RmodV6RuleTheModulesOwnClassesMoveOnlyAlongTheirChain(string? destination, string? source, bool accepted)
    {
        static ValueSlotDescriptor Slot(string? name) =>
            MoveSlot(CompilerValueKind.Reference, name is null ? MoveObject : MovesNominal(name));
        for (var op = 0; op != 3; op++)
        {
            var errors = MoveErrors(MoveModule(op, Slot(destination), Slot(source))).ToArray();
            Assert.True(accepted == (errors.Length == 0), $"op {op}: {string.Join(Environment.NewLine, errors)}");
        }
    }

    // spec: VM-VER-014(4), VM-VER-014(6)
    [Fact]
    public void RmodV6RuleArraysMoveOnlyBetweenElementsThatCanHoldTheSameValues()
    {
        static ValueSlotDescriptor Slot(ModuleTypeIdentity element) =>
            MoveSlot(CompilerValueKind.Reference, MoveArray(element));
        Assert.Empty(MoveErrors(MoveModule(0, Slot(MovesNominal("Base")), Slot(MovesNominal("Derived")))));
        Assert.NotEmpty(MoveErrors(MoveModule(0, Slot(MoveI32), Slot(MoveString))));
        Assert.NotEmpty(MoveErrors(MoveModule(0, Slot(MovesNominal("Other")), Slot(MovesNominal("Base")))));
    }

    // spec: VM-VER-014(2), VM-VER-014(6)
    [Fact]
    public void RmodV6RuleAGenericAbiCellMovesOnlyToItsOwnRepresentation()
    {
        var genericF64 = MoveSlot(CompilerValueKind.Handle, MoveF64, ValueSlotRole.GenericAbi);
        var genericI32 = MoveSlot(CompilerValueKind.Handle, MoveI32, ValueSlotRole.GenericAbi);
        var genericNullableF64 = MoveSlot(CompilerValueKind.Handle, MoveF64, ValueSlotRole.GenericAbi, ModuleNullability.Nullable);
        var handle = MoveSlot(CompilerValueKind.Handle, MoveHandle, nullability: ModuleNullability.Nullable);

        Assert.Empty(MoveErrors(MoveModule(0, MoveSlot(CompilerValueKind.I32, MoveI32), genericI32)));
        Assert.Empty(MoveErrors(MoveModule(0, genericF64, MoveSlot(CompilerValueKind.F64, MoveF64))));
        Assert.Empty(MoveErrors(MoveModule(0, handle, genericNullableF64)));
        Assert.Contains(MoveErrors(MoveModule(0, MoveSlot(CompilerValueKind.F64, MoveF64), genericI32)),
            static error => error.Contains("Int32 (generic ABI)", StringComparison.Ordinal));
        Assert.NotEmpty(MoveErrors(MoveModule(0, handle, genericF64)));
        Assert.NotEmpty(MoveErrors(MoveModule(0, MoveSlot(CompilerValueKind.Reference, MoveArray(MoveI32)), genericF64)));
    }
}
