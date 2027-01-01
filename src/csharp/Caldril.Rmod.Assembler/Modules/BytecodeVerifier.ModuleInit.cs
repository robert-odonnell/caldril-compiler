using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

// Module state (VM-VER-018): the
// module state intrinsics belong to a module that carries MODULE_INIT, and only the VM runs a
// module's initializer.
internal static partial class BytecodeVerifier
{
    // spec: VM-VER-018(1)
    private static void VerifyModuleStateIntrinsic(
        ModuleImage image,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var id = instruction.Operands[0];
        if ((id == (long)IntrinsicId.ModuleState || id == (long)IntrinsicId.ModuleStatePublish) &&
            image.Initialization is null)
        {
            errors.Add(At(prefix, instruction, "module state intrinsic in a module without MODULE_INIT"));
        }
    }

    // spec: VM-VER-018(2)
    private static void VerifyNotModuleInitializerCall(
        ModuleImage image,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (image.Initialization is { } init && instruction.Operands[0] == init.Initializer.Value)
            errors.Add(At(prefix, instruction, "calls its module's initializer"));
    }
}
