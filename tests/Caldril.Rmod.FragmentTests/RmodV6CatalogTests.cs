using Caldril.Bytecode;

namespace Caldril.Rmod.FragmentTests;

public sealed class RmodV6CatalogTests
{
    // spec: RMOD-ENVELOPE-001(1)
    [Fact]
    public void RmodV6RuleHeaderConstantsArePinned()
    {
        Assert.Equal(0x444F4D52u, RmodV6Catalog.Magic);
        Assert.Equal((ushort)10, RmodV6Catalog.Version);
        Assert.Equal((ushort)1, RmodV6Catalog.LittleEndianFlag);
        Assert.Equal((ushort)2, RmodV6Catalog.StructuredFormatFlag);
        Assert.Equal((ushort)3, RmodV6Catalog.RequiredFlags);
        Assert.Equal((ushort)3, RmodV6Catalog.KnownFlags);
    }

    // spec: OPCODE-001(2), OPCODE-002(1), RMOD-SECTIONS-004, RMOD-SECTIONS-006(1), OPCODE-008(1), OPCODE-008(2)
    [Fact]
    public void RmodV6RuleOpcodeOrdinalsAreAssignedAndDescribed()
    {
        var opCodes = Enum.GetValues<OpCode>();

        Assert.Equal(
            Enumerable.Range(0, 256).Select(value => (byte)value).Where(value => RmodV6Catalog.TryDescribe((OpCode)value, out _)),
            opCodes.Select(value => (byte)value));
        foreach (var opCode in opCodes)
        {
            var descriptor = RmodV6Catalog.Describe(opCode);
            Assert.Equal(opCode, descriptor.OpCode);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Mnemonic));
        }

        Assert.Equal(96, opCodes.Length);
        Assert.Equal((byte)188, (byte)OpCode.I32Test);
        Assert.Equal((byte)178, (byte)OpCode.TaskStart);
        Assert.Equal((byte)179, (byte)OpCode.TaskView);
        Assert.Equal((byte)180, (byte)OpCode.TaskId);
        Assert.Equal((byte)181, (byte)OpCode.Await);
        Assert.Equal((byte)177, (byte)OpCode.ArrayView);
        Assert.Equal((byte)171, (byte)OpCode.Guard);
        Assert.Equal((byte)172, (byte)OpCode.TryElem);
        Assert.Equal((byte)173, (byte)OpCode.ElemAt);
        Assert.Equal((byte)174, (byte)OpCode.TryUnit);
        Assert.Equal((byte)175, (byte)OpCode.SetOrAppend);
        Assert.Equal((byte)182, (byte)OpCode.CallAdapted);
        Assert.Equal((byte)183, (byte)OpCode.BranchTable);
        Assert.Equal((byte)187, (byte)OpCode.UnitCode);
        Assert.Equal((byte)170, (byte)OpCode.IsAbsent);
        Assert.Equal((byte)61, (byte)OpCode.RethrowHandler);
        Assert.Equal((byte)62, (byte)OpCode.IsolateSpawn);
        Assert.Equal((byte)77, (byte)OpCode.U8Wrap);
        Assert.Equal((byte)123, (byte)OpCode.StoreField64);
        Assert.Equal((byte)125, (byte)OpCode.StoreFieldWide);
        Assert.Equal((byte)162, (byte)OpCode.Providers);
        Assert.Equal((byte)164, (byte)OpCode.FiberReact);
        Assert.Equal((byte)163, (byte)OpCode.ProviderCreate);
        Assert.Equal([OperandRole.Register, OperandRole.TokenIndex], RmodV6Catalog.Describe(OpCode.Providers).Operands);
        Assert.Equal(OperandLayout.U16U16U16, RmodV6Catalog.Describe(OpCode.ProviderCreate).Layout);
        Assert.Equal(
            [OperandRole.BranchDisplacement],
            RmodV6Catalog.Describe(OpCode.RethrowHandler).Operands);
        Assert.Equal(OperandLayout.U16U16U16, RmodV6Catalog.Describe(OpCode.MakeInterface).Layout);
        Assert.Equal(
            [OperandRole.Register, OperandRole.Register, OperandRole.Register],
            RmodV6Catalog.Describe(OpCode.MakeInterface).Operands);
    }

    [Fact]
    public void RmodV6RuleSectionTagsMatchThePinnedVmDirectory()
    {
        var sections = Enum.GetValues<RmodSectionKind>();

        // CUSTOM_SECTIONS is reserved; ERROR_CODES
        // (28) holds module-defined error codes, GENERIC_DISPATCH
        // (29) classes' generic slots, MODULE_INIT, the next
        // tag, a module's initializer and state. DECLARATIONS holds source-language
        // declarations, and PROVISIONS holds verified provider rows.
        Assert.Equal((int)RmodSectionKind.Origins, sections.Length);
        Assert.Equal(
            Enumerable.Range(1, (int)RmodSectionKind.Origins).Select(value => (uint)value),
            sections.Select(value => (uint)value));
        Assert.Equal((uint)RmodSectionKind.GenericDispatch + 1, (uint)RmodSectionKind.ModuleInit);
        Assert.Equal((uint)RmodSectionKind.ModuleInit + 1, (uint)RmodSectionKind.Declarations);
        Assert.Equal((uint)RmodSectionKind.Declarations + 1, (uint)RmodSectionKind.Provisions);
        Assert.Equal((uint)33, (uint)RmodSectionKind.Sites);
        Assert.Equal((uint)34, (uint)RmodSectionKind.Origins);
        Assert.Equal((uint)28, (uint)RmodSectionKind.ErrorCodes);
        Assert.Equal((uint)29, (uint)RmodSectionKind.GenericDispatch);
        Assert.Equal((uint)10, (uint)RmodSectionKind.Instantiations);
        Assert.Equal((uint)15, (uint)RmodSectionKind.Imports);
        Assert.Equal((uint)21, (uint)RmodSectionKind.ModuleInterface);
        Assert.Equal((uint)22, (uint)RmodSectionKind.NativeTypes);
        Assert.Equal((uint)23, (uint)RmodSectionKind.DependencyDigests);
        Assert.Equal((uint)24, (uint)RmodSectionKind.ExportConformance);
        Assert.Equal((uint)25, (uint)RmodSectionKind.CustomSections);
    }

    // spec: OPCODE-002(1)
    [Fact]
    public void RmodV6RulePatchableOperandsMatchTheirInstructionDescriptors()
    {
        AssertPatch(RmodV6Catalog.ConstTidTypeOperand);
        AssertPatch(RmodV6Catalog.CallTemplateTargetOperand);
        AssertPatch(RmodV6Catalog.ProviderTokenOperand);
    }

    private static void AssertPatch(PatchableOperand patch)
    {
        var descriptor = RmodV6Catalog.Describe(patch.OpCode);
        Assert.InRange(patch.OperandOrdinal, (byte)0, checked((byte)(descriptor.Operands.Count - 1)));
        Assert.Equal(patch.Role, descriptor.Operands[patch.OperandOrdinal]);
    }
}
