using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Rmod.FragmentTests;

// What each instruction may name, as one table that the assembler's verifier and the VM must both
// keep. Every module here is a valid one in which only an instruction's bytes are changed, so a
// refusal can have no other cause and the VM sees bytes the assembler would never write.
public sealed partial class ModuleVerifierTests
{
    private static ModuleTypeIdentity OperandBase => MovesNominal("Base");
    private static ModuleTypeIdentity OperandService => MovesNominal("Service");

    private static ImmutableArray<(string Name, ValueSlotDescriptor Slot)> OperandKinds()
    {
        static ModuleTypeIdentity BuiltIn(ModuleBuiltInType type) => new ModuleTypeIdentity.BuiltIn(type);
        return
        [
            ("i32", MoveSlot(CompilerValueKind.I32, MoveI32)),
            ("bool", MoveSlot(CompilerValueKind.Bool, BuiltIn(ModuleBuiltInType.Boolean))),
            ("u8", MoveSlot(CompilerValueKind.U8, BuiltIn(ModuleBuiltInType.UInt8))),
            ("f32", MoveSlot(CompilerValueKind.F32, BuiltIn(ModuleBuiltInType.Float32))),
            ("f64", MoveSlot(CompilerValueKind.F64, MoveF64)),
            ("i64", MoveSlot(CompilerValueKind.I64, BuiltIn(ModuleBuiltInType.Int64))),
            ("string", MoveSlot(CompilerValueKind.Reference, MoveString)),
            ("object", MoveSlot(CompilerValueKind.Reference, MoveObject)),
            ("Base", MoveSlot(CompilerValueKind.Reference, OperandBase)),
            ("i32[]", MoveSlot(CompilerValueKind.Reference, MoveArray(MoveI32))),
            ("string[]", MoveSlot(CompilerValueKind.Reference, MoveArray(MoveString))),
            ("handle", MoveSlot(CompilerValueKind.Handle, MoveHandle)),
            ("closure", MoveSlot(CompilerValueKind.Handle, FlowFunction(BuiltIn(ModuleBuiltInType.Void)))),
            ("typeid", MoveSlot(CompilerValueKind.TypeWitness, BuiltIn(ModuleBuiltInType.RuntimeTypeId))),
            ("cap", MoveSlot(CompilerValueKind.Capability, BuiltIn(ModuleBuiltInType.Settlement))),
            ("transport", MoveSlot(CompilerValueKind.Handle, MoveHandle, ValueSlotRole.Transport)),
            ("cell of f64", MoveSlot(CompilerValueKind.Handle, MoveF64, ValueSlotRole.GenericAbi)),
            ("cell of string", MoveSlot(CompilerValueKind.Handle, MoveString, ValueSlotRole.GenericAbi)),
        ];
    }

    // Groups of the names above. A Transport slot is untyped and a cell is held to its exact type.
    private const string Bits = "i32,bool,u8,f32";
    private const string BitsOut = Bits + ",transport,cell of f64";
    private const string BitsIn = BitsOut + ",cell of string";
    private const string References = "string,object,Base,i32[],string[],handle,closure";
    private const string Tested = References + ",cell of string";
    private const string Compared = Bits + "," + References + ",transport,cell of f64,cell of string";

    // An instruction, the rule its operands are held to, registers with which it is valid, and for
    // each of those registers every kind the rule lets stand there. No rule restricts an operand
    // whose kinds are "", so only its index is checked. A row takes no register out of the frame.
    private sealed record OperandRow(OpCode Op, string Rule, string Valid, params string[] Allowed)
    {
        public string[] ValidKinds => Valid.Split(',');
        public ushort Field { get; init; }
        public string? VmAlsoTakes { get; init; }
    }

    private static readonly OperandRow[] OperandRows =
    [
        new(OpCode.I32Const, "VM-VER-015(2)", "i32", Bits + "," + References + ",transport,cell of f64,cell of string"),
        new(OpCode.BoolConst, "VM-VER-015(2)", "bool", BitsOut),
        new(OpCode.StringConst, "VM-VER-015(5)", "string", Tested + ",transport"),
        new(OpCode.F64Const, "VM-VER-012(3)", "f64", "f64"),
        new(OpCode.ConstTid, "VM-VER-006(1)", "typeid", "typeid"),
        .. new[] { OpCode.I32Add, OpCode.I32And, OpCode.I32Or, OpCode.I32Xor, OpCode.I32ShiftLeft, OpCode.I32ShiftRight,
                OpCode.I32LessThan, OpCode.BoolAnd, OpCode.BoolOr }
            .Select(static op => new OperandRow(op, "VM-VER-015(3)", "i32,i32,i32", BitsOut, BitsIn, BitsIn)),
        new(OpCode.BoolNot, "VM-VER-015(3)", "bool,bool", BitsOut, BitsIn),
        .. new[] { OpCode.I32Equal, OpCode.I32NotEqual }.SelectMany(static op => new OperandRow[]
        {
            new(op, "VM-VER-011(1)", "bool,i32,i32", BitsOut, Compared, Compared),
            new(op, "VM-VER-006(2)", "bool,typeid,typeid", BitsOut, "typeid", "typeid"),
        }),
        new(OpCode.StringEqual, "VM-VER-015(3)", "bool,string,string", BitsOut, Compared, Compared),
        .. new[] { OpCode.F64Add, OpCode.F64Subtract, OpCode.F64Multiply, OpCode.F64Divide, OpCode.F64Remainder }
            .Select(static op => new OperandRow(op, "VM-VER-012(1)", "f64,f64,f64", "f64", "f64", "f64")),
        new(OpCode.F64Negate, "VM-VER-012(1)", "f64,f64", "f64", "f64"),
        .. new[] { OpCode.F64Equal, OpCode.F64NotEqual, OpCode.F64LessThan, OpCode.F64LessThanOrEqual, OpCode.F64GreaterThan,
                OpCode.F64GreaterThanOrEqual }
            .Select(static op => new OperandRow(op, "VM-VER-012(1)", "bool,f64,f64", "bool", "f64", "f64")),
        new(OpCode.U8Wrap, "VM-VER-012(2)", "u8,i32", "u8", "i32,u8,i64"),
        new(OpCode.I32ToF64, "VM-VER-012(3)", "f64,i32", "f64", "i32,u8"),
        new(OpCode.I64ToF64, "VM-VER-012(3)", "f64,i64", "f64", "i64"),
        new(OpCode.F64ToI32, "VM-VER-012(3)", "i32,f64", "i32", "f64"),
        new(OpCode.I32ShiftRightUnsigned, "VM-VER-012(6)", "i32,i32,i32", "i32", "i32,u8", "i32,u8"),
        new(OpCode.U32ToF64, "VM-VER-012(6)", "f64,i32", "f64", "i32,u8"),
        new(OpCode.F64ToI32Wrap, "VM-VER-012(6)", "i32,f64", "i32", "f64"),
        new(OpCode.Move, "VM-VER-013(2)", "i32,i32", "i32,transport", "i32,u8,i64,transport"),
        new(OpCode.Move, "VM-VER-011(2)", "cap,cap", "cap,transport", "cap,transport"),
        new(OpCode.LoadLocal, "VM-VER-011(2)", "cap,cap", "cap,transport", "cap"),
        new(OpCode.StoreLocal, "VM-VER-011(2)", "cap,cap", "cap", "cap,transport"),
        new(OpCode.LoadField, "VM-VER-016(2)", "i32,Base", "i32,transport", Compared + ",f64,i64,typeid,cap"),
        new(OpCode.StoreField, "VM-VER-016(2)", "Base,i32", Compared + ",f64,i64,typeid,cap", "i32,u8,transport"),
        new(OpCode.LoadField64, "VM-VER-012(3)", "f64,Base", "f64,i64", "") { Field = 1 },
        new(OpCode.StoreField64, "VM-VER-012(3)", "Base,f64", "", "f64,i64") { Field = 1 },
        new(OpCode.LoadFieldWide, "VM-VER-002(2)", "f64,Base", "", "") { Field = 1 },
        new(OpCode.StoreFieldWide, "VM-VER-002(2)", "Base,f64", "", "") { Field = 1 },
        // The loader also takes an object register, which may hold any class.
        new(OpCode.NewObject, "VM-VER-007(3)", "Base", "Base") { VmAlsoTakes = "object" },
        new(OpCode.MakeInterface, "VM-VER-007(1)", "object,Base,typeid", "object,Base", "object,Base", "typeid"),
        new(OpCode.TypeTest, "VM-VER-007(2)", "bool,object", "bool", Tested),
        new(OpCode.Cast, "VM-VER-007(4)", "Base,object", "Base", Tested),
        new(OpCode.CastNonNull, "VM-VER-007(4)", "Base,object", "Base", Tested),
        new(OpCode.IsAbsent, "VM-VER-007(5)", "bool,object", "bool", Tested),
        new(OpCode.BranchTrue, "VM-VER-010(1)", "bool", Compared + ",f64,i64"),
        new(OpCode.BranchFalse, "VM-VER-010(1)", "bool", Compared + ",f64,i64"),
        new(OpCode.Return, "VM-VER-017(1)", "i32", "i32,transport"),
        new(OpCode.ArrGetI32, "VM-VER-014(7)", "i32,i32[],i32", "i32", "i32[]", "i32"),
        new(OpCode.ArrGetF64, "VM-VER-014(7)", "i32,i32[],f64", "i32", "i32[]", "f64"),
        new(OpCode.ArrSetI32, "VM-VER-014(7)", "i32[],i32,i32", "i32[]", "i32", "i32"),
        new(OpCode.ArrSetF64, "VM-VER-014(7)", "i32[],f64,i32", "i32[]", "f64", "i32"),
        new(OpCode.I32Test, "OPCODE-010(8)", "bool,i32", "bool", "i32"),
        new(OpCode.Guard, "OPCODE-010(2)", "bool", "bool"),
        new(OpCode.TryElem, "OPCODE-010(3)", "string,string[],f64", "string", "string[]", "i32,f64"),
        new(OpCode.ElemAt, "OPCODE-010(3)", "string,string[],f64", "string", "string[]", "i32,f64"),
        new(OpCode.SetOrAppend, "OPCODE-010(5)", "string[],f64,string", "string[]", "i32,f64", "string"),
        new(OpCode.UnitCode, "OPCODE-010(7)", "f64,string,f64", "f64", "string", "f64"),
        new(OpCode.ArrLenF64, "VM-VER-014(8)", "f64,i32[]", "f64", "i32[],string[]"),
        new(OpCode.ProviderCreate, "VM-VER-009(2)", "object,string[],i32", "object", "string[]", "i32"),
        new(OpCode.FiberReact, "VM-FIBER-006(3)", "i32,i32,closure", "i32", "i32", "closure"),
        new(OpCode.FiberClaim, "VM-VER-015(10)", "bool,i32,cap", "bool", "i32", "cap"),
        new(OpCode.FiberForwardFault, "VM-VER-015(11)", "bool,i32,cap", "bool", "i32", "cap"),
        .. new[] { OpCode.FiberPending, OpCode.FiberFulfill, OpCode.FiberReject }
            .Select(static op => new OperandRow(op, "VM-VER-015(10)", "i32,cap", "i32", "cap")),
    ];

    private static readonly byte[] OperandMark = [(byte)OpCode.I32Const, 0, 0, 0xEF, 0xBE, 0xAD, 0x5E];

    // main returns 0; subject, which nothing calls, holds a register and a local of every kind and
    // the mark, then `code`. Class Base has an i32 field and an f64 field after it.
    private static ModuleImage OperandModule(byte[] code, ImmutableArray<BodyPatchSite> patches = default,
        ImmutableArray<ExceptionHandler> handlers = default, bool missFrame = false)
    {
        var kinds = OperandKinds();
        if (missFrame)
            kinds = kinds.SetItem(6, ("other", MoveSlot(CompilerValueKind.Reference, MoveObject)))
                .SetItem(8, ("task", MoveSlot(CompilerValueKind.Reference, OperandService)))
                .SetItem(9, ("object[]", MoveSlot(CompilerValueKind.Reference, MoveArray(MoveObject))));
        var builder = new ModuleBuilder(MovesModule);
        builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void));
        foreach (var (_, slot) in kinds)
            builder.InternType(((ModuleTypeReference.Closed)slot.SemanticType).Type.Identity);
        var i32 = builder.InternType(MoveI32);
        var f64 = builder.InternType(MoveF64);
        var baseType = builder.InternType(OperandBase);
        var service = builder.InternType(OperandService);
        builder.AddTypeLayout(baseType, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 16, 4,
            [new ModuleFieldLayout(4, 4, 4, false, false, i32), new ModuleFieldLayout(8, 8, 4, false, false, f64)], []));
        builder.AddTypeLayout(service, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 4, 4, [], []));
        builder.AddDispatchTable(new ModuleClassDispatchTable(baseType, null, [], [], []));
        builder.AddDispatchTable(new ModuleClassDispatchTable(service, null, [], [], []));
        var text = (uint)builder.InternString("text").Value - 1;
        builder.AddSite(new(text, 1, 1, 1, 1, text, TrapCode.InvalidArray));
        builder.AddToken(new TokenDefinition(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(MovesModule, new ModuleNamespace(["Api"])), "service",
                SymbolDeclarationKind.Token, 0),
            new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), ModuleNullability.Oblivious), TokenKind.SymbolDeclaration));

        static FunctionBodyImage Body(ImmutableArray<ValueSlotDescriptor> registers, ImmutableArray<ValueSlotDescriptor> locals, byte[] code) =>
            new(new FunctionFrame((uint)registers.Length, (uint)locals.Length, 0, 0, 0, registers, locals,
                    [.. locals.Select(static _ => new LocalStorage(LocalStorageKind.Slot, 0, 0, new TableRange(0, 0)))], []),
                [.. code], [], [], [], [], []);
        ImmutableArray<ValueSlotDescriptor> slots = [.. kinds.Select(static kind => kind.Slot)];
        var signature = new FunctionSignature([], FlowReference(MoveI32));
        builder.AddFunction(new CompiledFunction(FlowSymbol("main"), signature, Body([slots[0]], [], ReturnZero)));
        builder.AddFunction(new CompiledFunction(FlowSymbol("subject"), signature,
            // A local cannot be a Transport slot, so an ordinary handle stands at that index.
            Body(slots, [.. slots.Select(static slot => slot.Role == ValueSlotRole.Transport ? MoveSlot(CompilerValueKind.Handle, MoveHandle) : slot)],
                [.. OperandMark, .. code, .. ReturnZero]) with
            {
                Patches = patches.IsDefault ? [] : patches,
                Handlers = handlers.IsDefault ? [] : handlers,
            }));
        if (!missFrame) return builder.Build();
        // VM-VER-010(6). Supply a local task type for AWAIT in the miss tests.
        builder.Contract = new ModuleContract(
            [new ExportedType(new SymbolIdentity(new SymbolOwnerIdentity.Namespace(MovesModule, new ModuleNamespace(["Api"])),
                "Service", SymbolDeclarationKind.Type, 0), MovesNominal("Service"), new ExportedTypeBody.Closed(service),
                new ExportedTypeDescriptor(ExportedTypeKind.Class, null, [], [], [], null), default, ExportedIntrinsicTypeRole.Task)], [], []);
        return TypeContractFingerprintBuilder.Stamp(builder.Build());
    }

    private static ModuleImage WithOperandCode(ModuleImage image, byte[] code)
    {
        var subject = image.Functions[1];
        return image with
        {
            Functions = image.Functions.SetItem(1, subject with { Body = subject.Body with { Code = [.. OperandMark, .. code, .. ReturnZero] } })
        };
    }

    private static (byte[] Code, ImmutableArray<BodyPatchSite> Patches) OperandCode(OperandRow row, IReadOnlyList<int> registers)
    {
        var descriptor = RmodV6Catalog.Describe(row.Op);
        List<byte> code = [(byte)row.Op];
        ImmutableArray<BodyPatchSite> patches = [];
        var next = 0;
        for (var operand = 0; operand < descriptor.Operands.Count; operand++)
        {
            switch (descriptor.Operands[operand])
            {
                case OperandRole.Register or OperandRole.Local:
                    code.AddRange(Reg(registers[next++]));
                    break;
                case OperandRole.FieldIndex:
                    code.AddRange(Reg(row.Field));
                    break;
                case OperandRole.TypeId:
                    patches = [new BodyPatchSite.ConstTid(new(new((uint)OperandMark.Length), (byte)operand), FlowReference(OperandBase),
                        RuntimeTypeIdPurpose.ExactType)];
                    code.AddRange(BitConverter.GetBytes(uint.MaxValue));
                    break;
                case OperandRole.UnsignedImmediate8:
                    code.Add(0);
                    break;
                case OperandRole.SignedImmediate64:
                    code.AddRange(new byte[8]);
                    break;
                case OperandRole.UnsignedImmediate32 when row.Op == OpCode.FiberForwardFault:
                    code.AddRange(BitConverter.GetBytes(1));
                    break;
                default:
                    code.AddRange(new byte[4]);
                    break;
            }
        }
        return ([.. code], patches);
    }

    // The module's bytes with its subject's code replaced by code of the same length.
    private static byte[] ReplaceOperandCode(byte[] module, byte[] valid, byte[] code)
    {
        Assert.Equal(valid.Length, code.Length);
        byte[] marked = [.. OperandMark, .. valid];
        var at = module.AsSpan().IndexOf(marked);
        Assert.True(at >= 0 && module.AsSpan(at + 1).IndexOf(marked) < 0);
        var bytes = module.ToArray();
        code.CopyTo(bytes, at + OperandMark.Length);
        return bytes;
    }

    private static string WrongRows(ConcurrentBag<string> wrong) => string.Join('\n', wrong.Order(StringComparer.Ordinal));

    // spec: VM-VER-002(2), VM-VER-006(1), VM-VER-006(2), VM-VER-007(1), VM-VER-007(2), VM-VER-007(4), VM-VER-007(5)
    // spec: VM-VER-010(1), VM-VER-011(1), VM-VER-011(2), VM-VER-012(1), VM-VER-012(2), VM-VER-012(3), VM-VER-012(4), VM-VER-012(6)
    // spec: VM-VER-013(2), VM-VER-014(7), VM-VER-014(8), VM-VER-015(2), VM-VER-015(3), VM-VER-015(5), VM-VER-015(10), VM-VER-015(11)
    [Fact]
    public async Task EveryRegisterOperandTakesOnlyTheKindsItsRuleNames()
    {
        var names = OperandKinds().Select(static kind => kind.Name).ToList();
        var wrong = new ConcurrentBag<string>();
        var modules = new List<(string, byte[], bool)>();
        foreach (var row in OperandRows)
        {
            var valid = row.ValidKinds.Select(name => names.IndexOf(name)).ToArray();
            var (validCode, patches) = OperandCode(row, valid);
            var image = OperandModule(validCode, patches);
            var module = ModuleContentDigest.Serialize(image);
            for (var operand = 0; operand < row.Allowed.Length; operand++)
            {
                var restricted = row.Allowed[operand].Length != 0;
                var allowed = restricted ? row.Allowed[operand].Split(',') : [];
                Assert.Empty(allowed.Except(names));
                for (var kind = restricted ? 0 : names.Count; kind <= names.Count; kind++)
                {
                    var kindName = kind == names.Count ? "no register" : names[kind];
                    var (code, _) = OperandCode(row, valid.ToImmutableArray().SetItem(operand, kind));
                    var name = $"{row.Rule} {row.Op}({row.Valid}) with {kindName} as operand {operand}";
                    var loads = allowed.Contains(kindName);
                    var errors = ModuleVerifier.Verify(WithOperandCode(image, code)).Errors;
                    if (errors.IsEmpty != loads)
                        wrong.Add($"{name}: the assembler {(loads ? "refuses" : "accepts")} it: {string.Join("; ", errors)}");
                    modules.Add((name, ReplaceOperandCode(module, validCode, code), loads || row.VmAlsoTakes == kindName));
                }
            }
        }
        await VmRefusals.CheckAsync(modules, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }

    // A valid instruction, and others of the same length that must each be refused.
    // For each kind that a function takes or returns, the kinds of the register that holds it at the call: its own
    // representation, and among references those of VM-VER-014.
    private static readonly (string Declared, string Held)[] WindowRows =
    [
        ("i32", "i32"), ("bool", "bool"), ("u8", "u8"), ("f32", "f32"), ("i64", "i64"), ("typeid", "typeid"), ("cap", "cap"),
        ("f64", "f64,cell of f64"),
        ("string", Tested), ("object", Tested), ("handle", Tested),
        ("Base", "string,object,Base,i32[],string[],handle,cell of string"),
        ("closure", "string,object,i32[],string[],handle,closure,cell of string"),
        ("i32[]", "string,object,Base,i32[],handle,closure,cell of string"),
        ("string[]", "string,object,Base,string[],handle,closure,cell of string"),
    ];

    // spec: VM-VER-008(4), VM-VER-017(2)
    [Fact]
    public async Task EveryCallWindowHoldsWhatItsCalleeDeclares()
    {
        var kinds = OperandKinds();
        var declared = WindowRows.Select(row => kinds.Single(kind => kind.Name == row.Declared)).ToList();
        Assert.Empty(kinds.Where(static kind => kind.Slot.Role == ValueSlotRole.Ordinary).Except(declared).Select(static kind => kind.Name));
        // Function 2n + 2 takes the nth kind and gives an i32; the one after it takes nothing and gives that kind.
        var code = Window(2, 0, 0);
        var image = OperandModule(code);
        var frame = image.Functions[1].Body;
        image = image with
        {
            Functions = [.. image.Functions, .. declared.SelectMany((kind, index) => new CompiledFunction[]
            {
                new(FlowSymbol("take" + index), new FunctionSignature([new ModuleParameterType(kind.Slot.SemanticType, ModulePassStyle.Value, ModuleMutability.Immutable)], FlowReference(MoveI32)),
                    frame with { Code = [.. ReturnZero], Frame = frame.Frame with { Locals = [kind.Slot], LocalCount = 1, ArgumentCount = 1, LocalStorage = frame.Frame.LocalStorage[..1] } }),
                new(FlowSymbol("give" + index), new FunctionSignature([], kind.Slot.SemanticType),
                    frame with { Code = [(byte)OpCode.Branch, .. BitConverter.GetBytes(-5)] }),
            })]
        };
        var module = ModuleContentDigest.Serialize(image);
        var wrong = new ConcurrentBag<string>();
        var modules = new List<(string, byte[], bool)>();
        for (var index = 0; index < declared.Count; index++)
        {
            var held = WindowRows[index].Held.Split(',');
            for (var kind = 0; kind <= kinds.Length; kind++)
            {
                var name = kind == kinds.Length ? "no register" : kinds[kind].Name;
                Check($"a function that takes {declared[index].Name}, given {name}", Window(2 * index + 2, kind, 0), held.Contains(name));
                Check($"a function that returns {declared[index].Name}, into {name}", Window(2 * index + 3, 0, kind), held.Contains(name));
            }
            Check($"a function that returns {declared[index].Name}, into nothing", Window(2 * index + 3, 0, ushort.MaxValue), false);
        }
        await VmRefusals.CheckAsync(modules, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));

        void Check(string name, byte[] changed, bool loads)
        {
            var errors = ModuleVerifier.Verify(WithOperandCode(image, changed)).Errors;
            if (errors.IsEmpty != loads)
                wrong.Add($"{name}: the assembler {(loads ? "refuses" : "accepts")} it: {string.Join("; ", errors)}");
            modules.Add((name, ReplaceOperandCode(module, code, changed), loads));
        }

        static byte[] Window(int function, int argument, int result) =>
            [(byte)OpCode.CallWindow, .. Reg(function), .. Reg(argument), .. Reg(result)];
    }

    private sealed record TargetRow(string Rule, string Name, byte[] Valid, params byte[][] Refused);

    // spec: VM-VER-001(2), VM-VER-005(2), VM-VER-008(1), VM-VER-008(4), VM-VER-010(1), VM-VER-010(2), VM-VER-010(3), VM-VER-010(4)
    [Fact]
    public async Task EveryIndexTargetAndOpcodeByteNamesSomethingThatExists()
    {
        static byte[] I32(int value) => BitConverter.GetBytes(value);
        static byte[] U32(uint value) => BitConverter.GetBytes(value);
        // The instruction starts at 7. A jump of five bytes is followed by RET at 12, and the code
        // ends at 15; one of seven bytes, by RET at 14 and the end at 17.
        byte[][] Jumps(byte[] start, int next) =>
        [
            [.. start, .. I32(3)], [.. start, .. I32(-next - 1)], [.. start, .. I32(int.MaxValue)], [.. start, .. I32(int.MinValue)],
            [.. start, .. I32(1)], [.. start, .. I32(-next + 1)], [.. start, .. I32(-1)],
        ];
        byte[] Window(OpCode op, int target, int window, int result) => [(byte)op, .. Reg(target), .. Reg(window), .. Reg(result)];
        byte[] nothing = [(byte)OpCode.EndFinally];
        var bytes = Enumerable.Range(0, 256).Select(static value => (byte)value);
        TargetRow[] rows =
        [
            new("VM-VER-010(1)", "BR", [(byte)OpCode.Branch, .. I32(0)], Jumps([(byte)OpCode.Branch], 12)),
            new("VM-VER-010(1)", "BR_TRUE", [(byte)OpCode.BranchTrue, .. Reg(1), .. I32(0)], Jumps([(byte)OpCode.BranchTrue, .. Reg(1)], 14)),
            new("VM-VER-010(1)", "BR_FALSE", [(byte)OpCode.BranchFalse, .. Reg(1), .. I32(0)], Jumps([(byte)OpCode.BranchFalse, .. Reg(1)], 14)),
            new("VM-VER-010(1)", "ENTER_FINALLY", [(byte)OpCode.EnterFinally, .. I32(0)], Jumps([(byte)OpCode.EnterFinally], 12)),
            // The one catch handler is at 12, so an instruction that is not a handler is refused too.
            new("VM-VER-010(2)", "RETHROW_HANDLER", [(byte)OpCode.RethrowHandler, .. I32(0)],
                [.. Jumps([(byte)OpCode.RethrowHandler], 12), [(byte)OpCode.RethrowHandler, .. I32(-12)]]),
            new("VM-VER-010(3)", "THROW", [(byte)OpCode.Throw, 1, 0],
                [(byte)OpCode.Throw, 0, 0], [(byte)OpCode.Throw, 31, 0], [(byte)OpCode.Throw, 0xff, 0x7f], [(byte)OpCode.Throw, 0, 0x80]),
            new("VM-VER-002(2)", "STRING_CONST", [(byte)OpCode.StringConst, .. Reg(6), .. U32(0)],
                [(byte)OpCode.StringConst, .. Reg(6), .. U32(0xffff)], [(byte)OpCode.StringConst, .. Reg(6), .. U32(uint.MaxValue)]),
            new("VM-VER-010(6)", "TRY_ELEM", [172, .. Reg(6), .. Reg(10), .. Reg(4), .. I32(0)],
                Jumps([172, .. Reg(6), .. Reg(10), .. Reg(4)], 18)),
            new("RMOD-SECTIONS-012(2)", "GUARD", [171, .. Reg(1), .. U32(0)],
                [171, .. Reg(1), .. U32(1)], [171, .. Reg(1), .. U32(uint.MaxValue)]),
            new("VM-VER-010(5)", "BR_TABLE", [183, .. Reg(0), .. U32(1), 45, .. I32(5), 45, .. I32(0)],
                [183, .. Reg(1), .. U32(1), 45, .. I32(5), 45, .. I32(0)],
                [183, .. Reg(0), .. U32(2), 45, .. I32(5), 45, .. I32(0)],
                [183, .. Reg(0), .. U32(1), 45, .. I32(1), 45, .. I32(0)],
                [183, .. Reg(0), .. U32(1), 45, .. I32(5), 45, .. I32(3)],
                [183, .. Reg(0), .. U32(1), 34, .. Reg(0), .. Reg(0), 45, .. I32(0)]),
            // Neither the retired instruction nor a symbol declaration supplies providers.
            new("VM-VER-002(2)", "PROVIDERS", [(byte)OpCode.StringConst, .. Reg(6), .. U32(0)],
                [39, .. Reg(14), .. U32(0)], [39, .. Reg(14), .. U32(1)], [39, .. Reg(14), .. U32(uint.MaxValue)],
                [(byte)OpCode.Providers, .. Reg(10), .. U32(0)], [(byte)OpCode.Providers, .. Reg(10), .. U32(1)]),
            // Function 0 takes nothing and returns an i32; there are two functions and no imports.
            new("VM-VER-008(4)", "CALL_WINDOW", Window(OpCode.CallWindow, 0, 1, 0),
                Window(OpCode.CallWindow, 2, 1, 0), Window(OpCode.CallWindow, 0, 20, 0), Window(OpCode.CallWindow, 0, 1, 19),
                Window(OpCode.CallWindow, 0, 1, 0xffff), Window(OpCode.CallWindow, 0, 1, 6), Window(OpCode.CallImportWindow, 0, 1, 0)),
            new("VM-VER-009(1)", "a call to nothing", [(byte)OpCode.Move, .. Reg(0), .. Reg(0)],
                [(byte)OpCode.CallNative, .. Reg(0), .. Reg(0)], [(byte)OpCode.CallIntrinsic, .. Reg(0xffff), .. Reg(0)]),
            // The frame's first four registers are not the handles ISOLATE_SPAWN reads.
            new("VM-VER-009(2)", "ISOLATE_SPAWN", nothing, [(byte)OpCode.IsolateSpawn]),
            // Retired instructions included: those that made and took addresses are gone.
            new("VM-VER-001(2)", "a byte that is no opcode", nothing,
                [.. bytes.Where(static value => !RmodV6Catalog.TryDescribe((OpCode)value, out _)).Select(static value => new[] { value })]),
            // Its operands run past the end of the code.
            new("VM-VER-001(2)", "a cut instruction", nothing, [(byte)OpCode.F64Const], [(byte)OpCode.I32Const], [(byte)OpCode.Branch]),
        ];
        var wrong = new ConcurrentBag<string>();
        var modules = new List<(string, byte[], bool)>();
        foreach (var row in rows)
        {
            var image = OperandModule(row.Valid, handlers: row.Name == "RETHROW_HANDLER"
                ? [new ExceptionHandler(ExceptionHandlerKind.Catch, new InstructionOffset(12), TrapCode.InvalidArray)] : default);
            var module = ModuleContentDigest.Serialize(image);
            modules.Add(($"{row.Rule} {row.Name}, valid", module, true));
            foreach (var code in row.Refused)
            {
                var name = $"{row.Rule} {row.Name} {Convert.ToHexString(code)}";
                if (ModuleVerifier.Verify(WithOperandCode(image, code)).IsValid)
                    wrong.Add($"{name}: the assembler accepts it");
                modules.Add((name, ReplaceOperandCode(module, row.Valid, code), false));
            }
        }
        await VmRefusals.CheckAsync(modules, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }

    // spec: VM-VER-003(1), VM-VER-003(2), VM-VER-010(4)
    [Fact]
    public async Task EveryHandlerStartsAtAnInstructionOfItsOwn()
    {
        static ImmutableArray<ExceptionHandler> Handlers(ExceptionHandlerKind first, uint at, ExceptionHandlerKind second, uint and) =>
            [Handler(first, at), Handler(second, and)];
        static ExceptionHandler Handler(ExceptionHandlerKind kind, uint at) =>
            new(kind, new InstructionOffset(at), kind == ExceptionHandlerKind.Catch ? TrapCode.InvalidArray : null);
        const ExceptionHandlerKind Catch = ExceptionHandlerKind.Catch, Finally = ExceptionHandlerKind.Finally;

        // The mark at 0, END_FINALLY at 7, RET at 8 and the end at 11.
        byte[] code = [(byte)OpCode.EndFinally];
        var wrong = new ConcurrentBag<string>();
        var modules = new List<(string, byte[], bool)>();
        foreach (var kind in new[] { Catch, Finally })
        {
            // Two valid modules that differ only in the second handler's place show where it is written.
            var module = ModuleContentDigest.Serialize(OperandModule(code, handlers: Handlers(Catch, 8, kind, 7)));
            var other = ModuleContentDigest.Serialize(OperandModule(code, handlers: Handlers(Catch, 8, kind, 0)));
            var place = Enumerable.Range(0, module.Length).Single(index => module[index] != other[index]);
            foreach (var (at, loads) in new (uint, bool)[] { (0, true), (7, true), (8, kind == Finally), (1, false), (9, false), (11, false), (uint.MaxValue, false) })
            {
                var name = $"VM-VER-003(1) a {kind} handler at {at} beside a catch at 8";
                if (ModuleVerifier.Verify(OperandModule(code, handlers: Handlers(Catch, 8, kind, at))).IsValid != loads)
                    wrong.Add($"{name}: the assembler {(loads ? "refuses" : "accepts")} it");
                // RMOD-ENVELOPE-002(2). Replace the one-byte PC and keep the handler payload intact.
                var section = RmodV6EnvelopeDecoder.Decode(module).Sections.Single(s => s.Kind == RmodSectionKind.Functions);
                using var payload = new MemoryStream();
                payload.Write(module, (int)section.Offset, place - (int)section.Offset);
                using (var writer = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true))
                    writer.Write7BitEncodedInt64(at);
                payload.Write(module, place + 1, (int)section.EndOffset - place - 1);
                var bytes = ModuleTestSections.Replace(module, section, payload.ToArray());
                modules.Add((name, bytes, loads));
            }
        }
        await VmRefusals.CheckAsync(modules, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }
}
