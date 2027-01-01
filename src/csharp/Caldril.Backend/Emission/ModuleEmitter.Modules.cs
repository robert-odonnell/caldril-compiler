using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// MODULE_INIT (Ir/Modules.cs,
// RMOD-SECTIONS-008): the program's initializer and state class, with the
// effect and reason the frontend gives and its dependencies as MODULE_REFERENCES ordinals. A
// program with no module state sets nothing, so its module writes no section.
internal sealed partial class ModuleEmitterContext
{
    public void AddInitialization()
    {
        if (program.Initialization is not { } init)
            return;
        if (init.Initializer < 0 || init.Initializer >= program.Functions.Length)
            throw new NotSupportedException($"The module initializer {init.Initializer} is not a function of the program.");
        var initializer = program.Functions[init.Initializer];
        if (initializer.Kind != IrFunctionKind.Free || initializer.ParameterCount != 0 || initializer.ReturnType != IrType.Void || initializer.IsAsync)
            throw new NotSupportedException("The module initializer must be a free function with no parameters and a void result.");
        if (init.StateClass < 0 || init.StateClass >= program.Classes.Length || IsGenericClass(init.StateClass) ||
            program.Classes[init.StateClass] is { IsCell: true } or { ClosureBody: not null })
            throw new NotSupportedException($"The module state class {init.StateClass} is not a closed class of the program.");
        if (string.IsNullOrEmpty(init.Reason) == init.Effectful)
            throw new NotSupportedException("A module initialization gives a reason exactly when it is effectful.");
        var dependencies = init.Dependencies
            .Select(index => index >= 0 && index < program.References.Length
                ? new ModuleOrdinal((uint)index)
                : throw new NotSupportedException($"The module initialization dependency {index} is not a reference of the program."))
            .Distinct()
            .OrderBy(static ordinal => ordinal.Value)
            .ToImmutableArray();
        Builder.Initialization = new ModuleInitialization(
            new FunctionIndex((uint)init.Initializer),
            classTypes[init.StateClass],
            init.Effectful ? ModuleInitializationEffect.Effectful : ModuleInitializationEffect.Inert,
            init.Effectful ? init.Reason : "",
            dependencies);
    }
}
