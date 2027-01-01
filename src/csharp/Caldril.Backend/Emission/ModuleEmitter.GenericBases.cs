using System.Collections.Immutable;
using System.Text;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// A linked class cannot satisfy the layout or callable contract the source frontend needs.
public sealed class ImportedClassContractException(string message) : NotSupportedException(message);

// Generic class bases (VM-GEN-010; phase-3/17-lowering-generics.md, "Generic
// bases"). A generic class over a generic base is a class type template whose base is the
// base class constructed at IrClass.BaseArguments: closed (`extends Node<number>`, an
// instantiation root) or over the template's parameters (`extends Node<T>`). The VM stamps
// the base first and gives the derived class its layout, its field table and its slots.
// The emitter writes:
// - the constructed base reference, and the derived class's own fields after the base's,
//   whose slots the base's layout recipe fixes in every instantiation (a type-parameter
//   field and a number each take two, VM-GEN-008(4), RMOD-SECTIONS-005);
// - an Inherited recipe for a slot the class inherits unchanged, at the base slot's
//   signature substituted at the base's arguments: the VM binds the stamped base's
//   implementation, and refuses an override whose slot signature differs (VM-GEN-010(5),
//   (6)). A slot inherited from a closed base keeps its Closed recipe, so modules without
//   generic bases are byte-identical.
internal sealed partial class ModuleEmitterContext
{
    // Field operations use the IR layout's offsets and storage kinds. Refuse an imported
    // definition whose contract differs, even when the toolchain supplied a stale library.
    public void CheckImportedLayouts()
    {
        foreach (var layout in program.Classes)
        {
            if (layout.ImportedDefinition is not { } imported)
                continue;
            var prefix = layout.Base is { } parent ? program.Classes[parent].Fields.Length : 0;
            var fields = imported.Descriptor.Fields;
            var matchesBase = layout.Base is { } baseIndex
                ? imported.Descriptor.BaseType is { } parentType && (IsGenericClass(baseIndex) ? SameReference(parentType, GenericBaseReference(layout))
                    : parentType is ModuleTypeReference.Closed closed && closed.Type.Identity == classIdentities[baseIndex])
                : imported.Descriptor.BaseType is null;
            if (!matchesBase || fields.Length != layout.Fields.Length - prefix)
                throw new ImportedClassContractException($"The imported class '{imported.Type.Name}' has a different base or field count.");
            for (var i = 0; i < fields.Length; i++)
            {
                var field = layout.Fields[prefix + i];
                var expected = field.NativeContractType ?? (layout.TypeParameterCount > 0 ? FieldReference(field.Type) : Reference(field.Type));
                var storage = layout.TypeParameterCount > 0 ? FieldStorage(field.Type) : BareSlot(field.Type).Kind;
                if (field.Name != fields[i].Name || storage != fields[i].Storage || !SameReference(SlotStorage(expected), SlotStorage(fields[i].Type)))
                    throw new ImportedClassContractException($"The imported field '{imported.Type.Name}.{field.Name}' differs from its required layout.");
            }
        }
    }

    private static bool SameReference(ModuleTypeReference left, ModuleTypeReference right)
    {
        var a = new StringBuilder();
        var b = new StringBuilder();
        AppendKey(a, left);
        AppendKey(b, right);
        return a.Equals(b);
    }

    // The base of a generic class over a generic base, in the class's own parameters.
    private ModuleTypeReference GenericBaseReference(IrClass @class)
    {
        var baseIndex = @class.Base!.Value;
        var baseClass = program.Classes[baseIndex];
        if (@class.BaseArguments.Length != baseClass.TypeParameterCount)
            throw new NotSupportedException(
                $"Class '{@class.Name}' passes {@class.BaseArguments.Length} type arguments to its base '{baseClass.Name}', " +
                $"which has {baseClass.TypeParameterCount} type parameters.");
        if (@class.BaseArguments.Any(argument => MentionsFunctionParameter(argument)))
            throw new NotSupportedException($"The base of '{@class.Name}' names a function's type parameter.");
        var arguments = BaseArgumentReferences(@class);
        var nominal = classIdentities[baseIndex];
        return arguments.All(static argument => argument is ModuleTypeReference.Closed)
            ? ClosedConstructed(nominal, arguments, ModuleNullability.NonNullable)
            : new ModuleTypeReference.Constructed(nominal, arguments, ModuleNullability.NonNullable);
    }

    private ImmutableArray<ModuleTypeReference> BaseArgumentReferences(IrClass @class) =>
        [.. @class.BaseArguments.Select(TypeArgument)];

    private bool MentionsFunctionParameter(IrType type) => type.Kind switch
    {
        IrTypeKind.FunctionTypeParameter => true,
        IrTypeKind.Constructed => program.ConstructedTypes[type.Index].Arguments.Any(MentionsFunctionParameter),
        IrTypeKind.Function => program.FunctionTypes[type.Index].Parameters.Any(MentionsFunctionParameter) ||
            MentionsFunctionParameter(program.FunctionTypes[type.Index].Result),
        _ => false,
    };

    // The signature of a class's dispatch slot, in the class's own type parameters: its own
    // method's, or, for a slot it inherits, its base's at the base's arguments.
    public FunctionSignature SlotSignature(int index, int slot)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var @class = program.Classes[index];
        if ((uint)slot >= (uint)@class.VTable.Length)
            throw new NotSupportedException($"Class '{@class.Name}' has no dispatch slot {slot}.");
        if (@class.ImportedDefinition?.Descriptor.Methods.FirstOrDefault(method => method.VirtualSlot == (uint)slot) is { } imported)
            return SlotStorage(imported.Signature);
        var entry = @class.VTable[slot];
        if (@class.TypeParameterCount == 0 && entry != IrClass.InheritedSlot)
            return Signature(program.Functions[entry]);
        if (entry != IrClass.InheritedSlot)
            return Signature(program.Templates[entry]);
        if (@class.Base is not { } baseIndex)
            throw new NotSupportedException($"Slot {slot} of '{@class.Name}' inherits from a base it does not have.");
        return IsGenericClass(baseIndex)
            ? Substitute(SlotSignature(baseIndex, slot), BaseArgumentReferences(@class))
            : SlotSignature(baseIndex, slot);
    }

    // The class that declares a field (a derived class lists its bases' fields first), and
    // the field as that class declares it: its layout is the declaring class's in every
    // class derived from it.
    public IrField DeclaredField(int index, int field)
    {
        var current = index;
        for (var depth = 0; depth <= program.Classes.Length; depth++)
        {
            var @class = program.Classes[current];
            if (@class.Base is { } baseIndex && (uint)field < (uint)program.Classes[baseIndex].Fields.Length)
            {
                current = baseIndex;
                continue;
            }
            if ((uint)field >= (uint)@class.Fields.Length)
                throw new NotSupportedException($"Class '{@class.Name}' has no field {field}.");
            return @class.Fields[field];
        }
        throw new NotSupportedException($"The bases of '{program.Classes[index].Name}' form a cycle.");
    }

    // Whether two signatures have one encoding, compared as instantiation keys are.
    private static bool SameSignature(FunctionSignature left, FunctionSignature right)
    {
        if (left.Parameters.Length != right.Parameters.Length)
            return false;
        var leftKey = new StringBuilder();
        var rightKey = new StringBuilder();
        AppendKey(leftKey, left.ReturnType);
        AppendKey(rightKey, right.ReturnType);
        for (var index = 0; index < left.Parameters.Length; index++)
        {
            AppendKey(leftKey.Append('|').Append((int)left.Parameters[index].Passing).Append((int)left.Parameters[index].Mutability),
                left.Parameters[index].Type);
            AppendKey(rightKey.Append('|').Append((int)right.Parameters[index].Passing).Append((int)right.Parameters[index].Mutability),
                right.Parameters[index].Type);
        }
        return leftKey.ToString() == rightKey.ToString();
    }

    // A generic class's dispatch entry for a slot it inherits from its generic base: the
    // base's implementation, at the base slot's signature (VM-GEN-010(5)).
    private TypeTemplateVTableEntry InheritedFromGenericBase(int index, int slot)
    {
        var signature = SlotSignature(index, slot);
        TypeTable.Intern(Builder, signature);
        return new TypeTemplateVTableEntry((uint)slot, signature, CallableBindingRecipe.Inherited.Instance);
    }

    // An override keeps the base slot's signature exactly: the VM refuses one that does not
    // (VM-GEN-010(6)), so the emitter refuses it first.
    private void RequireBaseSlotSignature(int index, IrClass @class, int slot, FunctionSignature signature)
    {
        if (@class.Base is not { } baseIndex || slot >= program.Classes[baseIndex].VTable.Length)
            return;
        var expected = IsGenericClass(baseIndex)
            ? Substitute(SlotSignature(baseIndex, slot), BaseArgumentReferences(@class))
            : SlotSignature(baseIndex, slot);
        if (!SameSignature(expected, signature))
            throw new NotSupportedException(
                $"Slot {slot} of '{@class.Name}' overrides its base's at another signature: a dispatch slot has one signature " +
                "in every class that inherits it (VM-GEN-010(6)).");
    }

    // A constructed type's class (or a class's own index).
    public int ClassOf(IrType type) => type.Kind == IrTypeKind.Constructed ? program.ConstructedTypes[type.Index].Class : type.Class;

    // Whether every instance of the class or constructed type `type` is an instance of
    // `ancestor` (a class, or an instantiation of a generic class): its base chain, with the
    // base arguments substituted, reaches `ancestor`.
    public bool InstanceDerivesFrom(IrType type, IrType ancestor)
    {
        if (type.Kind is not (IrTypeKind.Class or IrTypeKind.Constructed) || ancestor.Kind is not (IrTypeKind.Class or IrTypeKind.Constructed))
            return false;
        var target = Reference(ancestor.NonNull());
        var key = new StringBuilder();
        AppendKey(key, target);
        var wanted = key.ToString();
        var classIndex = ClassOf(type);
        var reference = Reference(type.NonNull());
        for (var depth = 0; depth <= program.Classes.Length; depth++)
        {
            key.Clear();
            AppendKey(key, reference);
            if (key.ToString() == wanted)
                return true;
            var @class = program.Classes[classIndex];
            if (@class.Base is not { } baseIndex)
                return false;
            if (!IsGenericClass(baseIndex))
            {
                reference = ClassReference(baseIndex);
            }
            else
            {
                var arguments = reference switch
                {
                    ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed constructed } =>
                        constructed.Arguments.Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument)).ToImmutableArray(),
                    ModuleTypeReference.Constructed open => open.Arguments,
                    _ => [],
                };
                reference = Substitute(GenericBaseReference(@class), arguments);
            }
            classIndex = baseIndex;
        }
        return false;
    }

    // The witness a checked narrowing to a class or instantiation tests (CAST).
    public ModuleTypeReference ClassWitness(IrType target)
    {
        var reference = Reference(target.NonNull());
        TypeTable.Intern(Builder, reference);
        return reference;
    }
}
