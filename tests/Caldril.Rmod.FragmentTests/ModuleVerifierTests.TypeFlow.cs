using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// What writes a typed register keeps its type: the managed
// verifier holds constants, the i32 and bool families, string constants, construction, indirect
// and one-slot field access and a closure call's result to the native kind rule, and generic ABI
// cells, field access, returns, call results and function types to the loader's rule as far as
// one module shows it.
public sealed partial class ModuleVerifierTests
{
    private static readonly ModuleTypeIdentity FlowVoid = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void);
    private static readonly ModuleTypeIdentity FlowBoolean = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean);
    private static readonly ModuleTypeIdentity FlowSettlement = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Settlement);

    private static ModuleTypeIdentity.Function FlowFunction(ModuleTypeIdentity result, params ModuleTypeIdentity[] parameters) =>
        new(new ClosedModuleTypeUse(result, ModuleNullability.NonNullable),
            [.. parameters.Select(static parameter => new ClosedModuleParameterType(
                new ClosedModuleTypeUse(parameter, ModuleNullability.NonNullable), ModulePassStyle.Value, ModuleMutability.Immutable))]);

    private static ModuleTypeReference.Closed FlowReference(ModuleTypeIdentity type) =>
        new ModuleTypeReference.Closed(new ClosedModuleTypeUse(type, ModuleNullability.NonNullable));

    private static SymbolIdentity FlowSymbol(string name) =>
        new(new SymbolOwnerIdentity.Namespace(MovesModule, new ModuleNamespace(["Api"])), name,
            SymbolDeclarationKind.FreeFunction, 0);

    private static ValueSlotDescriptor FlowSlot(ModuleTypeIdentity type, ValueSlotRole role = ValueSlotRole.Ordinary)
    {
        if (role != ValueSlotRole.Ordinary || type is ModuleTypeIdentity.Function ||
            type is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Handle })
        {
            return MoveSlot(CompilerValueKind.Handle, type, role);
        }
        return type switch
        {
            ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int32 } => MoveSlot(CompilerValueKind.I32, type),
            ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 } => MoveSlot(CompilerValueKind.F64, type),
            _ => MoveSlot(CompilerValueKind.Reference, type),
        };
    }

    // Classes Base (field slot 0 an i32, slot 1 a Base), Derived (based on Base) and Other; a
    // closure whose environment is Env and whose body, function 1, has type (i32) -> f64; and
    // function 2, `callee`, which returns an f64. Function 0, `main`, runs `code` over `registers`
    // and declares `result`.
    private static ModuleImage FlowModule(ImmutableArray<ValueSlotDescriptor> registers, byte[] code, ModuleTypeIdentity? result = null,
        ImmutableArray<IndirectCallEvidence> mainEvidence = default)
    {
        var builder = new ModuleBuilder(MovesModule);
        foreach (var type in new[] { MoveI32, MoveF64, MoveHandle, MoveObject, MoveString, FlowVoid, FlowBoolean, FlowSettlement })
            builder.InternType(type);
        var i32 = builder.InternType(MoveI32);
        var baseType = builder.InternType(MovesNominal("Base"));
        var derived = builder.InternType(MovesNominal("Derived"));
        var other = builder.InternType(MovesNominal("Other"));
        var environment = builder.InternType(MovesNominal("Env"));
        foreach (var function in new[]
                 {
                     FlowFunction(MoveF64, MoveI32), FlowFunction(MovesNominal("Base"), MoveI32),
                     FlowFunction(MoveObject, MoveI32), FlowFunction(MoveF64, MoveF64), FlowFunction(MoveF64),
                     FlowFunction(FlowVoid, MoveI32), FlowFunction(MovesNominal("Base")), FlowFunction(FlowVoid, MoveI32, MoveI32),
                 })
        {
            builder.InternType(function);
        }
        ImmutableArray<ModuleFieldLayout> baseFields =
            [new(4, 4, 4, false, false, i32), new(8, 4, 4, true, false, baseType)];
        foreach (var (type, baseOf, fields) in new[]
                 {
                     (baseType, (ModuleTypeId?)null, baseFields), (derived, baseType, baseFields),
                     (other, null, [new(4, 4, 4, true, false, other)]), (environment, null, ImmutableArray<ModuleFieldLayout>.Empty),
                 })
        {
            builder.AddTypeLayout(type, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 4 + 4 * (uint)fields.Length, 4,
                fields, [.. fields.Where(static field => field.IsReference).Select(static field => field.Offset)]));
            builder.AddDispatchTable(new ModuleClassDispatchTable(type, baseOf, [], [], []));
        }

        FunctionBodyImage Body(ImmutableArray<ValueSlotDescriptor> slots, ImmutableArray<ValueSlotDescriptor> locals, uint arguments, byte[] bytes) =>
            new(new FunctionFrame((uint)slots.Length, (uint)locals.Length, arguments, 0, 0, slots, locals,
                    [.. locals.Select(static _ => new LocalStorage(LocalStorageKind.Slot, 0, 0, new TableRange(0, 0)))], []),
                ImmutableArray.Create(bytes), [], [], [], [], []);
        var i32Local = FlowSlot(MoveI32);
        builder.AddFunction(new CompiledFunction(FlowSymbol("main"),
            new FunctionSignature([], FlowReference(result ?? MoveI32)),
            Body(registers, [i32Local], 0, code) with { IndirectCalls = mainEvidence.IsDefault ? [] : mainEvidence }));
        // The closure body: (Env, i32) -> f64, returning +0.
        byte[] zero = [(byte)OpCode.F64Const, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0];
        builder.AddFunction(new CompiledFunction(FlowSymbol("closure"),
            new FunctionSignature(
                [new ModuleParameterType(FlowReference(MovesNominal("Env")), ModulePassStyle.Value, ModuleMutability.Immutable),
                 new ModuleParameterType(FlowReference(MoveI32), ModulePassStyle.Value, ModuleMutability.Immutable)],
                FlowReference(MoveF64)),
            Body([FlowSlot(MoveF64)], [FlowSlot(MovesNominal("Env")), i32Local], 2, zero)));
        builder.AddFunction(new CompiledFunction(FlowSymbol("callee"), new FunctionSignature([], FlowReference(MoveF64)),
            Body([FlowSlot(MoveF64)], [], 0, zero)));
        builder.AddClosure(new ClosureDefinition(environment, new FunctionIndex(1)));
        return builder.Build();
    }

    private static string[] FlowErrors(ModuleImage image, string fragment) =>
        [.. ModuleVerifier.Verify(image).Errors.Where(error => error.Contains(fragment, StringComparison.Ordinal))];

    private static byte[] Reg(int register) => [(byte)register, 0];

    private static readonly byte[] ReturnZero = [(byte)OpCode.I32Const, .. Reg(0), 0, 0, 0, 0, (byte)OpCode.Return, .. Reg(0)];

    // spec: VM-VER-008(4), VM-VER-017(2)
    [Theory]
    [InlineData(1, 1, 1, true)]    // f64 result cannot overwrite an Env register
    [InlineData(1, 1, 3, false)]   // arguments start at r1, result goes to r3
    [InlineData(1, 2, 3, true)]    // mismatched argument descriptors
    [InlineData(1, 3, 3, true)]    // argument window runs off the frame
    [InlineData(2, 4, 3, false)]   // no arguments, one-past-the-end base
    [InlineData(2, 5, 3, true)]
    [InlineData(2, 1, 65535, true)] // cannot discard a value result
    [InlineData(0, 4, 4, true)]    // result outside frame
    public void ExplicitCallWindowChecksBoundsAndDescriptors(int target, int first, int result, bool invalid)
    {
        byte[] code = [(byte)OpCode.CallWindow, .. Reg(target), .. Reg(first), (byte)result, (byte)(result >> 8), .. ReturnZero];
        var registers = ImmutableArray.Create(FlowSlot(MoveI32), FlowSlot(MovesNominal("Env")),
            FlowSlot(MoveI32), FlowSlot(MoveF64));
        Assert.Equal(invalid, !ModuleVerifier.Verify(FlowModule(registers, code)).Errors.IsEmpty);
    }

    // spec: VM-VER-007(3), VM-VER-007(4)
    [Theory]
    // spec: VM-VER-014(10)
    [InlineData(OpCode.ArrayView, 1, 2, 2, uint.MaxValue, "array view requires an array target")]
    [InlineData(OpCode.ArrayView, 1, 2, -1, uint.MaxValue, "requires an exact-type patch")]
    [InlineData(OpCode.ArrayView, 1, 2, 1, uint.MaxValue, "type operand")]
    [InlineData(OpCode.ArrayView, 1, 2, 2, 17u, "unresolved type operand")]
    [InlineData(OpCode.ArrayView, 1, 0, 2, uint.MaxValue, "typed reference source")]
    [InlineData(OpCode.ArrayView, 2, 2, 2, uint.MaxValue, "disagrees with exact target")]
    [InlineData(OpCode.Cast, 1, 2, 2, uint.MaxValue, null)]
    [InlineData(OpCode.Cast, 1, 2, -1, uint.MaxValue, "requires an exact-type patch")]
    [InlineData(OpCode.Cast, 1, 2, 1, uint.MaxValue, "type operand")]
    [InlineData(OpCode.Cast, 1, 2, 2, 17u, "unresolved type operand")]
    [InlineData(OpCode.Cast, 1, 0, 2, uint.MaxValue, "typed reference source")]
    [InlineData(OpCode.Cast, 2, 2, 2, uint.MaxValue, "disagrees with exact target")]
    [InlineData(OpCode.TypeTest, 1, 2, 2, uint.MaxValue, "boolean destination")]
    [InlineData(OpCode.CastNonNull, 1, 2, 2, uint.MaxValue, "string index")]
    public void ImmediateTypeOperationsCheckWitnessAndOperandTypes(
        OpCode op, int dest, int source, int ordinal, uint immediate, string? expected)
    {
        byte[] message = op == OpCode.CastNonNull ? [255, 255, 255, 255] : [];
        var image = FlowModule([FlowSlot(MoveI32), FlowSlot(MoveF64), FlowSlot(MoveObject)],
            [(byte)op, .. Reg(dest), .. Reg(source), .. BitConverter.GetBytes(immediate), .. message, .. ReturnZero]);
        var main = image.Functions[0];
        var patches = ordinal < 0 ? ImmutableArray<BodyPatchSite>.Empty :
            [new BodyPatchSite.ConstTid(new(new(0), (byte)ordinal), FlowReference(MoveF64), RuntimeTypeIdPurpose.ExactType)];
        image = image with { Functions = image.Functions.SetItem(0, main with { Body = main.Body with { Patches = patches } }) };
        var errors = ModuleVerifier.Verify(image).Errors;
        if (expected is null)
            Assert.Empty(errors);
        else
            Assert.Contains(errors, error => error.Contains(expected, StringComparison.Ordinal));
    }

    // spec: VM-VER-017(6)
    [Theory]
    [InlineData(OpCode.Await, 1, 0)]
    [InlineData(OpCode.TaskId, 0, 1)]
    [InlineData(OpCode.TaskView, 1, 2)]
    [InlineData(OpCode.Await, 0, 0)]
    [InlineData(OpCode.Await, 1, 2)]
    [InlineData(OpCode.Await, 1, 255)]
    [InlineData(OpCode.TaskStart, 0, 2)]
    [InlineData(OpCode.TaskStart, 1, 0)]
    [InlineData(OpCode.TaskView, 0, 1)]
    [InlineData(OpCode.TaskView, 1, 0)]
    [InlineData(OpCode.TaskView, 1, 1)]
    [InlineData(OpCode.TaskId, 1, 2)]
    [InlineData(OpCode.TaskId, 0, 0)]
    public void TaskOperationsRequireTypedOperands(OpCode op, int first, int second)
    {
        byte[] last = op == OpCode.Await ? [(byte)second] : [.. Reg(second)];
        var image = FlowModule([FlowSlot(MoveI32), FlowSlot(MovesNominal("Base")), FlowSlot(MovesNominal("Base"))],
            [(byte)op, .. Reg(first), .. last, .. ReturnZero]);
        Assert.Contains(ModuleVerifier.Verify(image).Errors, error => error.Contains("invalid task operand", StringComparison.Ordinal));
    }

    // spec: VM-VER-007(3), VM-VER-015(4)
    [Theory]
    [InlineData(2, 1, uint.MaxValue, null)]
    [InlineData(2, -1, uint.MaxValue, "requires an exact-type patch")]
    [InlineData(2, -1, 0u, "requires an exact-type patch")]
    [InlineData(2, 2, uint.MaxValue, "type operand")]
    [InlineData(2, 1, 0u, "unresolved type operand")]
    [InlineData(1, 1, uint.MaxValue, "cannot be written into")]
    [InlineData(3, 1, uint.MaxValue, "cannot be written into")]
    public void AnAllocationNeedsAPatchToTheTypeItsRegisterHolds(int dest, int ordinal, uint immediate, string? expected)
    {
        var image = FlowModule([FlowSlot(MoveI32), FlowSlot(MoveF64), FlowSlot(MovesNominal("Env")), FlowSlot(MovesNominal("Base"))],
            [(byte)OpCode.NewObject, .. Reg(dest), .. BitConverter.GetBytes(immediate), .. ReturnZero]);
        var main = image.Functions[0];
        var patches = ordinal < 0 ? ImmutableArray<BodyPatchSite>.Empty :
            [new BodyPatchSite.ConstTid(new(new(0), (byte)ordinal), FlowReference(MovesNominal("Env")), RuntimeTypeIdPurpose.ExactType)];
        image = image with { Functions = image.Functions.SetItem(0, main with { Body = main.Body with { Patches = patches } }) };
        var errors = ModuleVerifier.Verify(image).Errors;
        if (expected is null)
            Assert.Empty(errors);
        else
            Assert.Contains(errors, error => error.Contains(expected, StringComparison.Ordinal));
    }

    // spec: VM-VER-007(5)
    [Fact]
    public void AnAbsentTestReadsATypedReferenceAndWritesABoolean()
    {
        ImmutableArray<ValueSlotDescriptor> registers =
        [
            FlowSlot(MoveI32), MoveSlot(CompilerValueKind.Bool, FlowBoolean), FlowSlot(MovesNominal("Base")), FlowSlot(MoveHandle),
            FlowSlot(MoveF64), FlowSlot(MoveF64, ValueSlotRole.GenericAbi), FlowSlot(MoveHandle, ValueSlotRole.Transport),
        ];
        ImmutableArray<string> Errors(int destination, int source) => ModuleVerifier.Verify(FlowModule(registers,
            [(byte)OpCode.IsAbsent, .. Reg(destination), .. Reg(source), .. ReturnZero])).Errors;
        Assert.Empty(Errors(1, 2));
        Assert.Empty(Errors(1, 3));
        foreach (var source in new[] { 0, 1, 4, 5, 6 })
            Assert.Contains(Errors(1, source), static error => error.Contains("requires a typed reference source", StringComparison.Ordinal));
        foreach (var destination in new[] { 0, 2, 4, 6 })
            Assert.Contains(Errors(destination, 2), static error => error.Contains("requires a boolean destination", StringComparison.Ordinal));
    }

    // spec: VM-VER-012(6)
    [Fact]
    public void UnsignedNumericInstructionsCheckSourceWidthAndComparisonResultKind()
    {
        var registers = ImmutableArray.Create(FlowSlot(MoveI32), FlowSlot(MoveF64), FlowSlot(MovesNominal("Base")));
        Assert.Single(FlowErrors(FlowModule(registers,
            [(byte)OpCode.F64ToI32Wrap, .. Reg(0), .. Reg(2), .. ReturnZero]), "operand r2 must have F64 storage"));
        Assert.Single(FlowErrors(FlowModule(registers,
            [(byte)OpCode.I32ShiftRightUnsigned, .. Reg(0), .. Reg(0), .. Reg(1), .. ReturnZero]), "right operand r1 must have I32 storage"));
    }

    // spec: VM-VER-015(1), VM-VER-015(2), VM-VER-015(3), VM-VER-015(9)
    [Fact]
    public void RmodV6RuleAConstantOrIntegerResultWritesAReferenceRegisterOnlyAsAnAbsentReference()
    {
        var registers = ImmutableArray.Create(FlowSlot(MoveI32), FlowSlot(MovesNominal("Base")), FlowSlot(MoveI32));
        byte[] Const(int value) => [(byte)OpCode.I32Const, .. Reg(1), .. BitConverter.GetBytes(value), .. ReturnZero];
        Assert.Empty(FlowErrors(FlowModule(registers, Const(RmodV6Catalog.UndefinedHandle)), "I32_CONST"));
        Assert.Empty(FlowErrors(FlowModule(registers, Const(RmodV6Catalog.NullHandle)), "I32_CONST"));
        foreach (var value in new[] { 5, 8 })
            Assert.Single(FlowErrors(FlowModule(registers, Const(value)), "I32_CONST writes only 0 (undefined) or 4 (null) into Reference storage"));
        // A capability takes neither absent reference.
        foreach (var value in new[] { RmodV6Catalog.UndefinedHandle, RmodV6Catalog.NullHandle })
        {
            var capability = FlowModule([FlowSlot(MoveI32),
                MoveSlot(CompilerValueKind.Capability, FlowSettlement)], Const(value));
            Assert.Contains(ModuleVerifier.Verify(capability).Errors, static error => error.Contains("I32Const does not accept Capability", StringComparison.Ordinal));
        }
        Assert.Single(FlowErrors(FlowModule(registers, [(byte)OpCode.BoolConst, .. Reg(1), 1, .. ReturnZero]),
            "BOOL_CONST cannot write Reference storage"));
        Assert.Single(FlowErrors(FlowModule(registers, [(byte)OpCode.I32Add, .. Reg(1), .. Reg(2), .. Reg(2), .. ReturnZero]),
            "I32_ADD cannot write Reference storage"));
        Assert.Single(FlowErrors(FlowModule(registers, [(byte)OpCode.I32Add, .. Reg(2), .. Reg(1), .. Reg(2), .. ReturnZero]),
            "I32_ADD cannot read Reference storage"));
        Assert.Empty(FlowErrors(FlowModule(registers, [(byte)OpCode.I32Equal, .. Reg(2), .. Reg(1), .. Reg(1), .. ReturnZero]),
            "I32_EQ"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveF64)], [(byte)OpCode.I32Const, .. Reg(1), 0, 0, 0, 0, .. ReturnZero]),
            "I32_CONST cannot write F64 storage"));
        Assert.Single(FlowErrors(FlowModule(registers, [(byte)OpCode.StringConst, .. Reg(2), 0, 0, 0, 0, .. ReturnZero]),
            "STRING_CONST cannot write I32 storage"));
        // A Transport register stays an untyped staging cell.
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveHandle, ValueSlotRole.Transport)], Const(5)), "I32_CONST"));
    }

    // spec: VM-VER-015(6), VM-VER-015(7), VM-VER-015(9), VM-LOAD-015(1)
    [Fact]
    public void RmodV6RuleFieldAndClosureCallRegistersKeepTheirKinds()
    {
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveF64), FlowSlot(MovesNominal("Base"))],
            [(byte)OpCode.LoadField, .. Reg(1), .. Reg(2), 0, 0, .. ReturnZero]), "LD_FIELD cannot write F64 storage"));
        // A closure call's r0 is held to its site signature (ModuleVerifierTests.StricterChecks.cs),
        // which every closure call names: one with none is refused whatever its r0.
        byte[] call = [(byte)OpCode.CallClosureWindow, .. Reg(1), .. Reg(0), .. ReturnZero];
        var closure = FlowSlot(MoveHandle, ValueSlotRole.Transport);
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveHandle, ValueSlotRole.Transport), closure], call),
            "closure call has no Closure evidence naming its site signature"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), closure], call),
            "closure call has no Closure evidence naming its site signature"));
    }

    // spec: VM-VER-015(8), VM-VER-015(9)
    [Fact]
    public void RmodV6RuleAGenericAbiCellTakesOnlyBitsOfItsOwnRepresentation()
    {
        var genericBase = FlowSlot(MovesNominal("Base"), ValueSlotRole.GenericAbi);
        var genericI32 = FlowSlot(MoveI32, ValueSlotRole.GenericAbi);
        byte[] Const(int value) => [(byte)OpCode.I32Const, .. Reg(1), .. BitConverter.GetBytes(value), .. ReturnZero];
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), genericBase], Const(0)), "(generic ABI) storage"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), genericBase], Const(5)), "(generic ABI) storage"));
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), genericI32], Const(5)), "(generic ABI) storage"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), genericI32], [(byte)OpCode.StringConst, .. Reg(1), 0, 0, 0, 0, .. ReturnZero]),
            "STRING_CONST cannot write Int32 (generic ABI) storage"));
    }

    // spec: VM-VER-016(1), VM-VER-016(2), VM-VER-016(3), VM-VER-016(5)
    [Theory]
    [InlineData("Base", 0, "i32", true)]
    [InlineData("Base", 1, "Base", true)]
    [InlineData("Base", 1, "Derived", true)]
    [InlineData("Derived", 1, "Base", true)]
    [InlineData("Base", 1, "Other", false)]
    [InlineData("Base", 1, "i32", false)]
    [InlineData("Base", 0, "Base", false)]
    [InlineData("Base", 5, "i32", false)]
    [InlineData(null, 1, "i32", true)]
    public void RmodV6RuleAFieldAccessKeepsItsFieldsStorageAndType(string? baseClass, int field, string value, bool accepted)
    {
        var valueSlot = value == "i32" ? FlowSlot(MoveI32) : FlowSlot(MovesNominal(value));
        var baseSlot = baseClass is null ? FlowSlot(MoveObject) : FlowSlot(MovesNominal(baseClass));
        foreach (var load in new[] { true, false })
        {
            byte[] code = load
                ? [(byte)OpCode.LoadField, .. Reg(1), .. Reg(2), (byte)field, 0, .. ReturnZero]
                : [(byte)OpCode.StoreField, .. Reg(2), (byte)field, 0, .. Reg(1), .. ReturnZero];
            var errors = FlowErrors(FlowModule([FlowSlot(MoveI32), valueSlot, baseSlot], code), "FIELD");
            Assert.True(accepted == (errors.Length == 0), $"{(load ? "load" : "store")}: {string.Join(Environment.NewLine, errors)}");
        }
    }

    // spec: VM-VER-017(1), VM-VER-017(2), VM-VER-017(5)
    [Fact]
    public void RmodV6RuleAReturnAndATypedCallResultAreTheDeclaredType()
    {
        byte[] returnOne = [(byte)OpCode.Return, .. Reg(1)];
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MovesNominal("Derived"))], returnOne, MovesNominal("Base")), "RET"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MovesNominal("Other"))], returnOne, MovesNominal("Base")),
            "RET cannot return"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveI32)], returnOne, MoveString), "RET cannot return"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveI32)], returnOne, MoveF64), "RET cannot return"));
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MovesNominal("Other"))], returnOne, FlowVoid), "RET"));
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveI32), FlowSlot(MoveHandle, ValueSlotRole.Transport)], returnOne, MovesNominal("Base")), "RET"));

        byte[] call = [(byte)OpCode.Call, 2, 0, (byte)OpCode.I32Const, .. Reg(1), 0, 0, 0, 0, (byte)OpCode.Return, .. Reg(1)];
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveF64), FlowSlot(MoveI32)], call), "CALL"));
        Assert.Single(FlowErrors(FlowModule([FlowSlot(MovesNominal("Base")), FlowSlot(MoveI32)], call), "CALL cannot write its callee's Float64"));
        Assert.Empty(FlowErrors(FlowModule([FlowSlot(MoveHandle, ValueSlotRole.Transport), FlowSlot(MoveI32)], call), "CALL"));
    }

    // spec: VM-VER-017(3), VM-VER-017(5)
    [Fact]
    public void RmodV6RuleAFunctionTypedRegisterHoldsOnlyClosuresItsTypeCanCall()
    {
        string[] Move(ModuleTypeIdentity destination, ModuleTypeIdentity source) => FlowErrors(
            FlowModule([FlowSlot(MoveI32), FlowSlot(destination), FlowSlot(source)], [(byte)OpCode.Move, .. Reg(1), .. Reg(2), .. ReturnZero]),
            "MOV cannot move");
        Assert.Empty(Move(FlowFunction(MoveObject, MoveI32), FlowFunction(MovesNominal("Base"), MoveI32)));
        Assert.NotEmpty(Move(FlowFunction(MovesNominal("Base"), MoveI32), FlowFunction(MoveF64, MoveI32)));
        Assert.NotEmpty(Move(FlowFunction(MoveF64, MoveF64), FlowFunction(MoveF64, MoveI32)));
        // A closure of () -> f64 is callable through (i32) -> f64: the widening, and the narrowing
        // the compiler proved, both agree; () -> Base and (i32) -> f64 share no closure.
        Assert.Empty(Move(FlowFunction(MoveF64, MoveI32), FlowFunction(MoveF64)));
        Assert.Empty(Move(FlowFunction(MoveF64), FlowFunction(MoveF64, MoveI32)));
        Assert.NotEmpty(Move(FlowFunction(MovesNominal("Base")), FlowFunction(MoveF64, MoveI32)));
        Assert.Empty(Move(FlowFunction(FlowVoid, MoveI32), FlowFunction(MoveF64, MoveI32)));
        // spec: VM-VER-017(3). Check both callable directions
        // with a result that only the shorter signature discards.
        ModuleTypeIdentity.Function Optional(ModulePassStyle passing) => new(
            new ClosedModuleTypeUse(MoveF64, ModuleNullability.NonNullable),
            [new ClosedModuleParameterType(new ClosedModuleTypeUse(MoveObject, ModuleNullability.Nullable),
                passing, ModuleMutability.Immutable)]);
        Assert.Empty(Move(FlowFunction(FlowVoid), Optional(ModulePassStyle.Value)));
        Assert.NotEmpty(Move(FlowFunction(FlowVoid), FlowFunction(MoveF64, MoveObject)));
        Assert.NotEmpty(Move(FlowFunction(FlowVoid), Optional(ModulePassStyle.Ref)));
        Assert.NotEmpty(Move(FlowFunction(FlowVoid), Optional(ModulePassStyle.RefMut)));
        Assert.Empty(Move(FlowFunction(MoveF64, MoveI32), MovesNominal("Env")));
        Assert.NotEmpty(Move(MovesNominal("Env"), FlowFunction(MoveObject, MoveI32)));
        // The closure's class holds only closures of (i32) -> f64, callable through a type that passes
        // more arguments or wants no result, and through no type that passes fewer.
        Assert.Empty(Move(FlowFunction(FlowVoid, MoveI32, MoveI32), MovesNominal("Env")));
        Assert.NotEmpty(Move(FlowFunction(MoveF64), MovesNominal("Env")));
        Assert.NotEmpty(Move(FlowFunction(MovesNominal("Base"), MoveI32), MovesNominal("Env")));
        Assert.NotEmpty(Move(FlowFunction(MoveF64, MoveI32), MovesNominal("Other")));
        Assert.Empty(Move(FlowFunction(MoveF64, MoveI32), MoveObject));
    }
}
