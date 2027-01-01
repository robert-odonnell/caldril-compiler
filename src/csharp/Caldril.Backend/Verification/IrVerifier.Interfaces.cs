using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Verification;

// Nominal interfaces (CMP-IR, nominal interfaces; Ir/Interfaces.cs).
internal sealed partial class ProgramVerifier
{
    // (1) An interface's slots have distinct names, and each slot's parameters and result are types a
    // function's may be.
    private void CheckInterfaces()
    {
        foreach (var @interface in program.Interfaces)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in @interface.Slots)
            {
                foreach (var parameter in slot.Parameters)
                    CheckType(parameter, null, $"a parameter of slot '{slot.Name}' of interface '{@interface.Name}'", TypeScope.Open);
                if (slot.Result.Kind != IrTypeKind.Void)
                    CheckType(slot.Result, null, $"the result of slot '{slot.Name}' of interface '{@interface.Name}'", TypeScope.Open);
                if (!names.Add(slot.Name))
                    errors.Add(IrRules.NominalInterfaces, 1, null, $"Interface '{@interface.Name}' has two slots named '{slot.Name}'.");
            }
        }
    }

    // (2) A class implements a nominal interface, a local one or a linked module's, at most once,
    // with one function per slot of a local interface, in slot order: a method of the class or of a
    // base, of no type parameter, whose parameters, their mutability and its result are the slot's. A class implements every interface its base implements.
    private void CheckImplementations(int index)
    {
        var @class = program.Classes[index];
        if (@class.Implementations.IsEmpty)
        {
            CheckRepeatsBase(index);
            return;
        }
        if (@class.IsCell || @class.ClosureBody is not null)
            errors.Add(IrRules.NominalInterfaces, 2, null, $"Class '{@class.Name}' implements an interface, but is a capture cell or a closure environment.");
        var seen = new HashSet<IrType>();
        foreach (var implementation in @class.Implementations)
        {
            var type = implementation.Interface;
            if (type.IsNullable || !(type.IsInterface && (uint)type.Index < (uint)program.Interfaces.Length ||
                    type.IsForeign && (uint)type.Index < (uint)program.ForeignTypes.Length && program.ForeignTypes[type.Index].IsInterface))
            {
                errors.Add(IrRules.NominalInterfaces, 2, null, $"Class '{@class.Name}' implements {Describe(type)}, which is not a nominal interface of the program.");
                continue;
            }
            if (!seen.Add(type))
                errors.Add(IrRules.NominalInterfaces, 2, null, $"Class '{@class.Name}' implements {Describe(type)} twice.");
            if (implementation.ClosedSlots.Any(slot => (uint)slot >= (uint)implementation.Slots.Length))
                errors.Add(IrRules.NominalInterfaces, 2, null, $"Class '{@class.Name}' names a closed binding outside its interface slots.");
            IrFunction? ImplementationMethod(int ordinal)
            {
                var methods = @class.TypeParameterCount == 0 || implementation.ClosedSlots.Contains(ordinal)
                    ? program.Functions : program.Templates;
                var slot = implementation.Slots[ordinal];
                return (uint)slot < (uint)methods.Length ? methods[slot] : null;
            }
            for (var ordinal = 0; ordinal < implementation.Slots.Length; ordinal++)
            {
                var function = ImplementationMethod(ordinal);
                if (function is null || function.Kind != IrFunctionKind.Method || function.Owner is not { } owner ||
                    !Derives(index, owner) || function.TypeParameterCount != 0)
                    errors.Add(IrRules.NominalInterfaces, 2, null,
                        $"Slot {ordinal} of {Describe(type)} on class '{@class.Name}' requires a method of the class or a base with no function type parameters.");
            }
            if (!type.IsInterface)
                continue;   // a linked module's: checked against its contract by the emitter
            var @interface = program.Interfaces[type.Index];
            if (implementation.Slots.Length != @interface.Slots.Length)
            {
                errors.Add(IrRules.NominalInterfaces, 2, null,
                    $"Class '{@class.Name}' gives {implementation.Slots.Length} functions for the {@interface.Slots.Length} slots of interface '{@interface.Name}'.");
                continue;
            }
            for (var ordinal = 0; ordinal < @interface.Slots.Length; ordinal++)
            {
                var signature = @interface.Slots[ordinal];
                if (ImplementationMethod(ordinal) is not { } function)
                    continue;
                var parameters = function.Parameters.ToImmutableArray();
                if (function.ReturnType != signature.Result || !parameters.Select(static parameter => parameter.Type).SequenceEqual(signature.Parameters))
                    errors.Add(IrRules.NominalInterfaces, 2, null,
                        $"Function '{function.Name}' implements slot '{@interface.Slots[ordinal].Name}' of interface '{@interface.Name}' on class '{@class.Name}' with another signature than the slot's.");
            }
        }
        CheckRepeatsBase(index);
    }

    private void CheckRepeatsBase(int index)
    {
        var @class = program.Classes[index];
        if (@class.Base is not { } @base || (uint)@base >= (uint)program.Classes.Length)
            return;
        foreach (var inherited in program.Classes[@base].Implementations)
            if (!@class.Implementations.Any(implementation => implementation.Interface == inherited.Interface))
                errors.Add(IrRules.NominalInterfaces, 2, null,
                    $"Class '{@class.Name}' does not implement {Describe(inherited.Interface)}, which its base implements.");
    }

    private bool Derives(int @class, int @base)
    {
        var seen = new HashSet<int>();
        for (int? current = @class; current is { } index && (uint)index < (uint)program.Classes.Length && seen.Add(index); current = program.Classes[index].Base)
            if (index == @base)
                return true;
        return false;
    }
}

internal sealed partial class BodyVerifier
{
    // (3) An interface box is made from a reference, as a nominal interface of the program; a class of
    // the module that does not implement the interface is refused here rather than trapped.
    private void MakeInterface(IrExpression.MakeInterface make)
    {
        var target = make.Interface;
        if (!(target.IsInterface && (uint)target.Index < (uint)program.Interfaces.Length ||
              target.IsForeign && (uint)target.Index < (uint)program.ForeignTypes.Length && program.ForeignTypes[target.Index].IsInterface &&
              !program.ForeignTypes[target.Index].IsNativeInterface))
        {
            Error(IrRules.NominalInterfaces, 3, $"An interface box is made as {Describe(target)}, which is not a nominal interface of the program.");
            return;
        }
        var source = make.Value.Type;
        if (!source.IsReference)
            Error(IrRules.NominalInterfaces, 3, $"An interface box is made from {Describe(source)}, which is not a reference.");
        else if (source.IsNullable && !target.IsNullable)
            Error(IrRules.NominalInterfaces, 3, $"An interface box of a nullable {Describe(source)} is not nullable.");
        else if (source.Kind == IrTypeKind.Class && (uint)source.Class < (uint)program.Classes.Length &&
                 !program.Classes[source.Class].Implementations.Any(implementation => implementation.Interface == target.NonNull()))
            Error(IrRules.NominalInterfaces, 3, $"Class '{program.Classes[source.Class].Name}' does not implement {Describe(target.NonNull())}.");
    }

    // (4) A call through a slot of a local interface: the slot exists, the receiver is a box of the
    // interface, and the arguments are passed as the slot passes them.
    private void InterfaceCall(IrExpression.Call call, IrCallee.LocalInterface callee)
    {
        if ((uint)callee.Index >= (uint)program.Interfaces.Length ||
            (uint)callee.Slot >= (uint)program.Interfaces[callee.Index].Slots.Length)
        {
            Error(IrRules.NominalInterfaces, 4, $"An interface call names slot {callee.Slot} of interface {callee.Index}, which does not exist.");
            return;
        }
        var @interface = program.Interfaces[callee.Index];
        var slot = @interface.Slots[callee.Slot];
        Arity(call.Arguments.Length, slot.Parameters.Length + 1, $"An interface call of '{@interface.Name}.{slot.Name}'");
        if (call.Arguments.Length > 0 && call.Arguments[0].Type != IrType.InterfaceOf(callee.Index))
            Error(IrRules.NominalInterfaces, 4, $"The receiver of an interface call of '{@interface.Name}.{slot.Name}' is {Describe(call.Arguments[0].Type)}, not a box of the interface.");
        for (var index = 1; index < Math.Min(call.Arguments.Length, slot.Parameters.Length + 1); index++)
            Fits(call.Arguments[index].Type, slot.Parameters[index - 1], $"Argument {index} of an interface call of '{@interface.Name}.{slot.Name}'");
        Fits(slot.Result, call.Type, $"The result of an interface call of '{@interface.Name}.{slot.Name}'");
    }
}
