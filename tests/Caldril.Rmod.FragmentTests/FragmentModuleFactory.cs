using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

internal static class FragmentModuleFactory
{
    private static readonly ModuleTypeIdentity I32Identity =
        new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
    private static readonly ModuleTypeIdentity BoolIdentity =
        new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean);
    private static readonly ModuleTypeIdentity StringIdentity =
        new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
    private static readonly ModuleTypeReference I32Type = new ModuleTypeReference.Closed(
        new ClosedModuleTypeUse(
            I32Identity,
            ModuleNullability.NonNullable));
    private static readonly ModuleTypeReference BoolType = new ModuleTypeReference.Closed(
        new ClosedModuleTypeUse(
            BoolIdentity,
            ModuleNullability.NonNullable));
    private static readonly ModuleTypeReference StringType = new ModuleTypeReference.Closed(
        new ClosedModuleTypeUse(
            StringIdentity,
            ModuleNullability.NonNullable));

    internal static ModuleImage CreateHello()
    {
        var identity = new ModuleIdentity("fragment.hello");
        var builder = new ModuleBuilder(identity);
        builder.InternType(I32Identity);
        builder.InternType(StringIdentity);
        var message = builder.InternString("hello");
        var code = new BytecodeAssembler();
        code.EmitStringConst(new Register(1), message);
        code.EmitCallIntrinsic(
            IntrinsicId.StringByteLength,
            new CallFrameOperands(new Register(1), ArgumentCount: 1));
        code.EmitI32Const(new Register(0), 0);
        code.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "main",
                code.Assemble(),
                [I32Slot(), StringSlot()]));
        return builder.Build();
    }

    internal static ModuleImage CreateArithmetic()
    {
        var identity = new ModuleIdentity("fragment.arithmetic");
        var builder = new ModuleBuilder(identity);
        builder.InternType(I32Identity);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(1), 35);
        code.EmitI32Const(new Register(2), 7);
        code.EmitI32Add(new Register(0), new Register(1), new Register(2));
        code.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "main",
                code.Assemble(),
                [I32Slot(), I32Slot(), I32Slot()]));
        return builder.Build();
    }

    internal static ModuleImage CreateBranch()
    {
        var identity = new ModuleIdentity("fragment.branch");
        var builder = new ModuleBuilder(identity);
        builder.InternType(I32Identity);
        builder.InternType(BoolIdentity);
        var code = new BytecodeAssembler();
        var falseBranch = code.CreateLabel();
        code.EmitI32Const(new Register(1), 2);
        code.EmitI32Const(new Register(2), 3);
        code.EmitI32LessThan(new Register(3), new Register(1), new Register(2));
        code.EmitBranchFalse(new Register(3), falseBranch);
        code.EmitI32Const(new Register(0), 7);
        code.EmitReturn(new Register(0));
        code.MarkLabel(falseBranch);
        code.EmitI32Const(new Register(0), 9);
        code.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "main",
                code.Assemble(),
                [I32Slot(), I32Slot(), I32Slot(), BoolSlot()]));
        return builder.Build();
    }

    internal static ModuleImage CreateLoop()
    {
        var identity = new ModuleIdentity("fragment.loop");
        var builder = new ModuleBuilder(identity);
        builder.InternType(I32Identity);
        builder.InternType(BoolIdentity);
        var code = new BytecodeAssembler();
        var loop = code.CreateLabel();
        var done = code.CreateLabel();
        code.EmitI32Const(new Register(0), 0);
        code.EmitI32Const(new Register(1), 1);
        code.EmitI32Const(new Register(2), 6);
        code.EmitI32Const(new Register(3), 1);
        code.MarkLabel(loop);
        code.EmitI32LessThan(new Register(4), new Register(1), new Register(2));
        code.EmitBranchFalse(new Register(4), done);
        code.EmitI32Add(new Register(0), new Register(0), new Register(1));
        code.EmitI32Add(new Register(1), new Register(1), new Register(3));
        code.EmitBranch(loop);
        code.MarkLabel(done);
        code.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "main",
                code.Assemble(),
                [I32Slot(), I32Slot(), I32Slot(), I32Slot(), BoolSlot()]));
        return builder.Build();
    }

    internal static ModuleImage CreateDirectCall()
    {
        var identity = new ModuleIdentity("fragment.call");
        var builder = new ModuleBuilder(identity);
        builder.InternType(I32Identity);

        var mainCode = new BytecodeAssembler();
        mainCode.EmitI32Const(new Register(1), 20);
        mainCode.EmitI32Const(new Register(2), 22);
        mainCode.EmitCall(
            new FunctionIndex(1),
            new CallFrameOperands(new Register(1), ArgumentCount: 2));
        mainCode.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "main",
                mainCode.Assemble(),
                [I32Slot(), I32Slot(), I32Slot()]));

        var addCode = new BytecodeAssembler();
        addCode.EmitLoadLocal(new Register(1), new LocalSlot(0));
        addCode.EmitLoadLocal(new Register(2), new LocalSlot(1));
        addCode.EmitI32Add(new Register(0), new Register(1), new Register(2));
        addCode.EmitReturn(new Register(0));
        builder.AddFunction(
            CreateFunction(
                identity,
                "add",
                addCode.Assemble(),
                [I32Slot(), I32Slot(), I32Slot()],
                argumentCount: 2));

        return builder.Build();
    }

    private static CompiledFunction CreateFunction(
        ModuleIdentity module,
        string name,
        AssembledBytecode bytecode,
        ImmutableArray<ValueSlotDescriptor> registers,
        uint argumentCount = 0)
    {
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(checked((int)argumentCount));
        var locals = ImmutableArray.CreateBuilder<ValueSlotDescriptor>(checked((int)argumentCount));
        var localStorage = ImmutableArray.CreateBuilder<LocalStorage>(checked((int)argumentCount));
        for (uint i = 0; i < argumentCount; i++)
        {
            parameters.Add(new ModuleParameterType(I32Type, ModulePassStyle.Value, ModuleMutability.Immutable));
            locals.Add(I32Slot());
            localStorage.Add(new LocalStorage(LocalStorageKind.Slot, 0, 0, default));
        }

        return new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                name,
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature(parameters.MoveToImmutable(), I32Type),
            new FunctionBodyImage(
                new FunctionFrame(
                    checked((uint)registers.Length),
                    argumentCount,
                    argumentCount,
                    0,
                    0,
                    registers,
                    locals.MoveToImmutable(),
                    localStorage.MoveToImmutable(),
                    []),
                bytecode.Code,
                [],
                [],
                [],
                [],
                []));
    }

    private static ValueSlotDescriptor I32Slot() =>
        new(CompilerValueKind.I32, I32Type, ValueSlotRole.Ordinary);

    private static ValueSlotDescriptor BoolSlot() =>
        new(CompilerValueKind.Bool, BoolType, ValueSlotRole.Ordinary);

    private static ValueSlotDescriptor StringSlot() =>
        new(CompilerValueKind.Reference, StringType, ValueSlotRole.Ordinary);
}
