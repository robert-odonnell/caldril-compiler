using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Generic operations in a function or template body
// (engineering/typescript-evolution/phase-3/09-generics.html):
// - a call to a template is a CALL whose target the VM patches with the
//   stamped function (BodyPatchSite.CallTemplate, VM-GEN-006(2));
// - a constructed type, or a type parameter, reaches the code through a
//   CONST_TID patch the VM resolves per instantiation (VM-GEN-006(2), -007);
// - a field declared with a type parameter is moved whole by LD_FIELD_WIDE
//   and ST_FIELD_WIDE, whatever the argument (VM-GEN-008(4));
// - `===` on a type parameter's values is the VM's exact-type equality,
//   @equals_builtin (INTRINSIC-CORE-009): numbers by IEEE equality, strings by
//   content, every other reference by identity.
internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, InstantiationRequestId Request)> templateCalls = [];
    private readonly List<(InstructionId Instruction, ModuleTypeReference Receiver, int Slot, FunctionSignature Signature)> genericVirtualCalls = [];

    private IEnumerable<BodyPatchSite> GenericPatches(AssembledBytecode assembled) =>
        templateCalls.Select(call => (BodyPatchSite)new BodyPatchSite.CallTemplate(assembled.OffsetOf(call.Instruction), call.Request))
            .Concat(VirtualTemplatePatches(assembled));   // FunctionEmitter.GenericsCompleteness.cs

    private IEnumerable<IndirectCallEvidence> GenericEvidence(AssembledBytecode assembled) =>
        genericVirtualCalls.Select(call => new IndirectCallEvidence(
            assembled.OffsetOf(call.Instruction), IndirectCallDispatchKind.Virtual, call.Receiver, (uint)call.Slot, call.Signature));

    // The new expression nodes (Ir/Generics.cs).
    private Register? EmitGeneric(IrExpression expression) => expression switch
    {
        IrExpression.NewGeneric @new => EmitNewGeneric(@new),
        IrExpression.GenericClosure closure => EmitGenericClosure(closure),
        IrExpression.InstanceOfGeneric instanceOf => EmitInstanceOfGeneric(instanceOf),
        IrExpression.Reinterpret reinterpret => EmitReinterpret(reinterpret),
        _ => throw new NotSupportedException($"The backend cannot lower {expression.GetType().Name}."),
    };

    private void EmitGenericCall(IrCallee callee, CallFrameOperands frame, ImmutableArray<IrExpression> arguments)
    {
        switch (callee)
        {
            case IrCallee.Generic generic:
            {
                var request = context.CallableRequest(generic.Template, generic.TypeArguments, generic.ContractArguments);
                templateCalls.Add((code.EmitCallTemplate(request, frame), request));
                break;
            }
            case IrCallee.ImportedGeneric imported:
            {
                var request = context.ImportedRequest(imported, arguments);
                templateCalls.Add((code.EmitCallTemplate(request, frame), request));
                break;
            }
            default:
                throw new NotSupportedException($"The backend cannot call through {callee.GetType().Name}.");
        }
    }

    private void EmitGenericVirtualCall(IrCallee.GenericVirtual @virtual, RegisterCallWindow frame, ImmutableArray<IrExpression> arguments)
    {
        var (_, classIndex) = ConstructedClass(@virtual.Receiver);
        if ((uint)@virtual.Method >= (uint)program.Templates.Length)
            throw new NotSupportedException($"A generic virtual call names no template ({@virtual.Method}).");
        var method = program.Templates[@virtual.Method];
        var declaring = program.Classes[classIndex];
        if (method.Kind != IrFunctionKind.Method || method.Owner != classIndex ||
            (uint)@virtual.Slot >= (uint)declaring.VTable.Length || declaring.VTable[@virtual.Slot] != @virtual.Method)
            throw new NotSupportedException(
                $"Slot {@virtual.Slot} of '{declaring.Name}' is not declared by method '{method.Name}'; " +
                "call a slot a closed base declares through IrCallee.Virtual.");
        if (arguments.Length != method.ArgumentCount)
            throw new NotSupportedException($"Method '{method.Name}' takes {method.ArgumentCount} arguments with its receiver.");
        var receiver = context.Reference(@virtual.Receiver);
        TypeTable.Intern(context.Builder, receiver);
        var classArguments = receiver switch
        {
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed constructed } =>
                constructed.Arguments.Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument)).ToImmutableArray(),
            ModuleTypeReference.Constructed open => open.Arguments,
            _ => throw new InvalidOperationException("A constructed receiver did not project as a constructed type."),
        };
        var signature = context.Substitute(context.Signature(method), classArguments);
        TypeTable.Intern(context.Builder, signature);
        genericVirtualCalls.Add((code.EmitCallVirtualWindow(frame, (uint)@virtual.Slot), receiver, @virtual.Slot, signature));
    }

    private (IrClass Class, int Index) ConstructedClass(IrType type)
    {
        if (type.Kind != IrTypeKind.Constructed || (uint)type.Index >= (uint)program.ConstructedTypes.Length)
            throw new NotSupportedException($"{type} is not a constructed type of this program.");
        var index = program.ConstructedTypes[type.Index].Class;
        return (program.Classes[index], index);
    }

    // ---- objects ------------------------------------------------------------

    private Register EmitNewGeneric(IrExpression.NewGeneric @new)
    {
        var (@class, classIndex) = ConstructedClass(@new.Instance);
        if (@class.ClosureBody is not null)
            throw new NotSupportedException($"Closure environment '{@class.Name}' is made by IrExpression.GenericClosure.");
        if (@new.Constructor is not { } constructor)
            return AllocateGeneric(@new.Instance, @new.Arguments, @new.Instance);

        if ((uint)constructor >= (uint)program.Templates.Length ||
            program.Templates[constructor] is not { Kind: IrFunctionKind.Constructor } definition || definition.Owner != classIndex)
            throw new NotSupportedException($"Template {constructor} is not a constructor of generic class '{@class.Name}'.");
        if (@new.Arguments.Length != definition.ParameterCount)
            throw new NotSupportedException($"The constructor of '{@class.Name}' takes {definition.ParameterCount} arguments.");
        var instance = NewObject(@new.Instance, context.Reference(@new.Instance));
        var arguments = @new.Arguments.Select(Value).ToArray();
        code.EmitMove(new Register(1), instance);
        for (var index = 0; index < arguments.Length; index++)
            code.EmitMove(new Register((uint)index + 2), arguments[index]);
        for (var index = arguments.Length - 1; index >= 0; index--)
            Release(arguments[index]);
        var constructed = program.ConstructedTypes[@new.Instance.Index];
        var request = context.CallableRequest(constructor, constructed.Arguments, constructed.ContractArguments);
        templateCalls.Add((code.EmitCallTemplate(request, new CallFrameOperands(new Register(1), (uint)arguments.Length + 1)), request));
        return instance;
    }

    // An instance of a generic class with no constructor, its fields stored
    // from the values in order: a generic closure environment or cell. With
    // no values, a cell can be captured before its binding is initialized,
    // just like a closed cell. Closure environments require all their captures.
    private Register AllocateGeneric(IrType instanceType, ImmutableArray<IrExpression> values, IrType type)
    {
        var (@class, classIndex) = ConstructedClass(instanceType);
        if (values.Length != @class.Fields.Length && !(values.IsEmpty && @class.ClosureBody is null))
            throw new NotSupportedException($"'{@class.Name}' has {@class.Fields.Length} fields, not {values.Length}.");
        var instance = NewObject(instanceType, context.Reference(instanceType));
        for (var index = 0; index < values.Length; index++)
        {
            var value = Value(values[index]);
            StoreGenericField(instance, @class, classIndex, index, value);
            Release(value);
        }
        if (type == instanceType)
            return instance;
        var typed = Acquire(type);
        code.EmitMove(typed, instance);
        Release(instance);
        return typed;
    }

    private Register EmitGenericClosure(IrExpression.GenericClosure closure)
    {
        var (@class, _) = ConstructedClass(closure.Environment);
        if (@class.ClosureBody is null)
            throw new NotSupportedException($"'{@class.Name}' is not a closure environment.");
        return AllocateGeneric(closure.Environment, closure.Captures, closure.Type);
    }

    private Register EmitGenericGetField(IrExpression.GetField getField)
    {
        var (@class, classIndex) = ConstructedClass(getField.Target.Type);
        var slot = context.GenericFieldSlot(classIndex, getField.Field);
        var declared = context.DeclaredField(classIndex, getField.Field).Type;
        var target = Value(getField.Target);
        var value = Acquire(getField.Type);
        if (declared.Kind == IrTypeKind.ClassTypeParameter)
            code.EmitLoadFieldWide(value, target, slot);
        else if (declared.IsWide)
            code.EmitLoadField64(value, target, slot);
        else
            code.EmitLoadField(value, target, slot);
        Release(target);
        return value;
    }

    private void EmitGenericSetField(IrStatement.SetField setField)
    {
        var (@class, classIndex) = ConstructedClass(setField.Target.Type);
        var target = Value(setField.Target);
        var value = Value(setField.Value);
        StoreGenericField(target, @class, classIndex, setField.Field, value);
        Release(value);
        Release(target);
    }

    // A field declared with a type parameter holds a whole cell over two
    // slots in every instantiation; ST_FIELD_WIDE writes both.
    private void StoreGenericField(Register target, IrClass @class, int classIndex, int field, Register value)
    {
        var slot = context.GenericFieldSlot(classIndex, field);
        var declared = context.DeclaredField(classIndex, field).Type;
        if (declared.Kind == IrTypeKind.ClassTypeParameter)
            code.EmitStoreFieldWide(target, slot, value);
        else if (declared.IsWide)
            code.EmitStoreField64(target, slot, value);
        else
            code.EmitStoreField(target, slot, value);
    }

    private Register EmitInstanceOfGeneric(IrExpression.InstanceOfGeneric instanceOf)
    {
        // Any instantiation: the class template's definition is the witness (Ir/GenericsCompleteness.cs).
        if (instanceOf.Instance.Kind == IrTypeKind.Class)
            return EmitTypeTest(instanceOf.Value, context.ClassTemplateDefinition(instanceOf.Instance.Class));
        if (instanceOf.Instance.IsForeign)
            return EmitTypeTest(instanceOf.Value, context.ForeignClassWitness(instanceOf.Instance));
        ConstructedClass(instanceOf.Instance);
        return EmitTypeTest(instanceOf.Value, context.Reference(instanceOf.Instance));
    }

    // A type parameter can hold an unboxed scalar. Box it before the reference test,
    // preserving reference values unchanged and letting a scalar fail a class test.
    private Register EmitTypeTest(IrExpression operand, ModuleTypeReference type)
    {
        var value = Value(operand);
        if (operand.Type.IsTypeParameter)
        {
            var witness = TypeIdOf(context.Reference(operand.Type));
            var boxed = Runtime(IntrinsicId.ToObject, IrType.Object, witness, value);
            Release(witness);
            Release(value);
            value = boxed;
        }
        var result = RuntimeTest(type, value);
        Release(value);
        return result;
    }

    private static int TypeTestWindow(IrExpression operand) =>
        Math.Max(operand.Type.IsTypeParameter ? 2 : 0, WidestCall(operand));

    // ---- values of a type parameter ------------------------------------------

    // A type parameter's value and its constraint's representation share
    // one cell; the move only changes how the frame types it.
    private Register EmitReinterpret(IrExpression.Reinterpret reinterpret)
    {
        var from = reinterpret.Value.Type;
        var to = reinterpret.As;
        if (!from.IsTypeParameter && !to.IsTypeParameter)
            throw new NotSupportedException("Reinterpret moves a value into or out of a type parameter.");
        if (from.IsTypeParameter && to.IsTypeParameter && from != to)
            throw new NotSupportedException("Reinterpret does not convert between two type parameters.");
        var concrete = from.IsTypeParameter ? to : from;
        context.TypeArgument(concrete);
        var value = Value(reinterpret.Value);
        var target = Acquire(to);
        code.EmitMove(target, value);
        Release(value);
        return target;
    }

    private static bool IsGenericComparison(IrExpression.Binary binary) =>
        binary.Left.Type.IsTypeParameter || binary.Right.Type.IsTypeParameter ||
        binary.Left.Type.Kind == IrTypeKind.Constructed || binary.Right.Type.Kind == IrTypeKind.Constructed;

    private Register EmitGenericComparison(IrExpression.Binary binary)
    {
        if (binary.Operator is not (IrBinaryOperator.Equal or IrBinaryOperator.NotEqual))
            throw new NotSupportedException($"{binary.Operator} does not apply to a value of a type parameter or a generic class.");
        var operands = binary.Left.Type;
        if (operands != binary.Right.Type && (operands.IsTypeParameter || binary.Right.Type.IsTypeParameter))
            throw new NotSupportedException(
                "`===` on a type parameter's value compares it with a value of the same type parameter; Reinterpret the other operand first.");
        var left = Value(binary.Left);
        var right = Value(binary.Right);
        Register target;
        if (operands.IsTypeParameter)
        {
            var witness = Acquire(Witness);
            typePatches.Add((code.EmitConstTid(witness), context.Reference(operands)));
            target = Acquire(IrType.Boolean);
            var exact = code.CreateLabel();
            var end = code.CreateLabel();
            // T may be a union's carrier: the values the two carriers hold are compared, since equal scalars can be
            // in two boxes, and a NaN is unequal to itself in one. @to_object<T> gives a carrier back as it is.
            var carrier = TypeIdOf(context.Reference(IrType.Object));
            code.EmitBinary(OpCode.I32Equal, target, witness, carrier);
            Release(carrier);
            code.EmitBranchFalse(target, exact);
            var held = IrType.Object.OrNull();
            var leftHeld = Runtime(IntrinsicId.ToObject, held, witness, left);
            var rightHeld = Runtime(IntrinsicId.ToObject, held, witness, right);
            EmitSame(target, leftHeld, held, rightHeld, held, end);
            Release(rightHeld);
            Release(leftHeld);
            code.EmitBranch(end);
            // Any other T: @equals_builtin<T>, with the exact type in r1 and the two cells in r2, r3.
            code.MarkLabel(exact);
            var equal = Runtime(IntrinsicId.EqualsBuiltin, IrType.Boolean, witness, left, right);
            Release(witness);
            code.EmitMove(target, equal);
            Release(equal);
            code.MarkLabel(end);
        }
        else
        {
            // Instances of generic classes compare by identity.
            target = Acquire(IrType.Boolean);
            code.EmitBinary(OpCode.I32Equal, target, left, right);
        }
        if (binary.Operator == IrBinaryOperator.NotEqual)
            code.EmitUnary(OpCode.BoolNot, target, target);
        Release(right);
        Release(left);
        return target;
    }

    // ---- frame sizing -------------------------------------------------------

    private static int WidestGenericCall(IrExpression expression) => expression switch
    {
        IrExpression.NewGeneric @new => Math.Max(@new.Constructor is null ? 0 : @new.Arguments.Length + 1, @new.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.GenericClosure closure => closure.Captures.Select(WidestCall).DefaultIfEmpty(0).Max(),
        IrExpression.InstanceOfGeneric instanceOf => TypeTestWindow(instanceOf.Value),
        IrExpression.Reinterpret reinterpret => WidestCall(reinterpret.Value),
        IrExpression.Binary binary => Math.Max(3, Math.Max(WidestCall(binary.Left), WidestCall(binary.Right))),
        _ => 0,
    };
}
