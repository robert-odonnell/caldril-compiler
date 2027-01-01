using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Caldril.Bytecode;

namespace Caldril.Modules;

/// <summary>
/// Register moves are type-checked (VM-VER-013, VM-VER-014). The managed
/// verifier holds MOV, LD_LOCAL and ST_LOCAL to the native verifier's kind rule, and to the
/// loader's exact-type rule as far as one module shows it: a generic ABI cell's representation
/// where its semantic type is closed, the relation of two classes or two arrays whose classes the
/// module defines, and of two function types or a function type and the module's own closure
///. What needs the linked program (an imported class's
/// chain, a stamped body's types) is left to the loader.
/// </summary>
internal static partial class BytecodeVerifier
{
    private enum MoveRepresentation : byte
    {
        Unknown,
        Scalar,
        Reference,
    }

    /// <summary>The module's own classes, with their bases, found by identity.</summary>
    private sealed class LocalClasses
    {
        public LocalClasses(ModuleImage image)
        {
            for (var index = 0; index < image.Types.Length; index++)
            {
                var id = ModuleTypeId.FromValue(index + 1);
                Ids.TryAdd(image.Types[id], id);
            }
            if (!image.TypeTemplates.IsDefault)
                foreach (var template in image.TypeTemplates.OfType<TypeTemplateDefinition.Class>())
                    Templates.TryAdd(template.Identity, template);
        }

        public Dictionary<ModuleTypeIdentity, TypeTemplateDefinition.Class> Templates { get; } =
            new(ModuleTypeIdentityComparer.Instance);

        public Dictionary<ModuleTypeIdentity, ModuleTypeId> Ids { get; } =
            new(ModuleTypeIdentityComparer.Instance);
    }

    private static readonly ConditionalWeakTable<ModuleImage, LocalClasses> LocalClassCache = [];

    private static void VerifyMoveTypes(
        ModuleImage image,
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var (destination, source, context) = instruction.OpCode switch
        {
            OpCode.Move => (RegisterSlot(function, instruction.Operands[0]),
                RegisterSlot(function, instruction.Operands[1]), "MOV"),
            OpCode.LoadLocal => (RegisterSlot(function, instruction.Operands[0]),
                LocalSlot(function, instruction.Operands[1]), "LD_LOCAL"),
            OpCode.StoreLocal => (LocalSlot(function, instruction.Operands[0]),
                RegisterSlot(function, instruction.Operands[1]), "ST_LOCAL"),
            _ => (null, null, ""),
        };
        if (destination is not { } into || source is not { } from)
            return;
        // A Transport slot is an untyped staging cell; capabilities keep the rule
        // of VerifyCapabilityAgreement.
        if (into.Role == ValueSlotRole.Transport || from.Role == ValueSlotRole.Transport)
            return;
        if (into.Kind == CompilerValueKind.Capability || from.Kind == CompilerValueKind.Capability)
        {
            // spec: VM-VER-014(2) — a cell of a built-in type holds that type and no capability.
            var other = into.Kind == CompilerValueKind.Capability ? from : into;
            if (other is { Role: ValueSlotRole.GenericAbi, SemanticType: ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn } } &&
                !MoveTypesAgree(image, into, from))
            {
                errors.Add(At(prefix, instruction,
                    $"{context} cannot move {Describe(from)} into {Describe(into)} storage"));
            }
            return;
        }

        // spec: VM-VER-017(3). A function signature proves no environment class.
        if (from.SemanticType is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Function } &&
            into.SemanticType is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal })
        {
            errors.Add(At(prefix, instruction, $"{context} cannot move {Describe(from)} into {Describe(into)} storage"));
            return;
        }
        if (into.Role == ValueSlotRole.Ordinary && from.Role == ValueSlotRole.Ordinary)
        {
            // spec: VM-VER-013(1), VM-VER-013(2)
            if (!KindsMove(into.Kind, from.Kind))
            {
                errors.Add(At(prefix, instruction,
                    $"{context} cannot move {from.Kind} into {into.Kind} storage"));
                return;
            }
            if (IsReferenceKind(into.Kind) && IsReferenceKind(from.Kind) &&
                !ReferencesOverlap(image, into.SemanticType, from.SemanticType))
            {
                errors.Add(At(prefix, instruction,
                    $"{context} cannot move {Describe(from)} into {Describe(into)} storage"));
            }
            return;
        }

        // spec: VM-VER-014(2) — a generic ABI cell carries its exact type's representation.
        if (!MoveTypesAgree(image, into, from))
        {
            errors.Add(At(prefix, instruction,
                $"{context} cannot move {Describe(from)} into {Describe(into)} storage"));
        }
    }

    // The exact-type rule for a value moving from `from` into `into`, neither a Transport slot,
    // their kinds already agreeing: two Ordinary references must overlap, and a GenericAbi cell
    // must agree with the other side's representation (VM-VER-014(2) to (5)).
    private static bool MoveTypesAgree(ModuleImage image, ValueSlotDescriptor into, ValueSlotDescriptor from)
    {
        if (into.Role == ValueSlotRole.Transport || from.Role == ValueSlotRole.Transport)
            return true;
        if (into.Role == ValueSlotRole.Ordinary && from.Role == ValueSlotRole.Ordinary)
        {
            return !IsReferenceKind(into.Kind) || !IsReferenceKind(from.Kind) ||
                ReferencesOverlap(image, into.SemanticType, from.SemanticType);
        }
        var intoRepresentation = Representation(image, into);
        var fromRepresentation = Representation(image, from);
        if (intoRepresentation == MoveRepresentation.Unknown || fromRepresentation == MoveRepresentation.Unknown)
            return true;
        return intoRepresentation == fromRepresentation &&
            (intoRepresentation == MoveRepresentation.Scalar
                ? SameClosedType(into.SemanticType, from.SemanticType)
                : ReferencesOverlap(image, into.SemanticType, from.SemanticType));
    }

    private static bool IsReferenceKind(CompilerValueKind kind) =>
        kind is CompilerValueKind.Reference or CompilerValueKind.Handle;

    // spec: VM-VER-013(2) — references move among the reference kinds; an i32 slot takes a u8
    // or an i64's low half.
    private static bool KindsMove(CompilerValueKind destination, CompilerValueKind source) =>
        destination == source ||
        (IsReferenceKind(destination) && IsReferenceKind(source)) ||
        (destination == CompilerValueKind.I32 && source is CompilerValueKind.U8 or CompilerValueKind.I64);

    private static string Describe(ValueSlotDescriptor slot)
    {
        var text = slot.SemanticType is ModuleTypeReference.Closed closed
            ? Display(closed.Type.Identity) + (closed.Type.Nullability == ModuleNullability.Nullable ? "?" : "")
            : slot.Kind.ToString();
        return slot.Role == ValueSlotRole.GenericAbi ? text + " (generic ABI)" : text;
    }

    private static string Display(ModuleTypeIdentity identity) => identity switch
    {
        ModuleTypeIdentity.BuiltIn builtIn => builtIn.Kind.ToString(),
        ModuleTypeIdentity.Nominal nominal => nominal.Name,
        ModuleTypeIdentity.Array array => Display(array.Element.Identity) + "[]",
        ModuleTypeIdentity.Constructed constructed => Display(constructed.Definition) + "<...>",
        _ => identity.GetType().Name,
    };

    private static MoveRepresentation Representation(ModuleImage image, ValueSlotDescriptor slot)
    {
        if (slot.Role != ValueSlotRole.GenericAbi)
        {
            return slot.Kind switch
            {
                CompilerValueKind.Reference or CompilerValueKind.Handle => MoveRepresentation.Reference,
                _ => MoveRepresentation.Scalar,
            };
        }
        return slot.SemanticType is ModuleTypeReference.Closed { Type: var use }
            ? CellRepresentation(image, use)
            : MoveRepresentation.Unknown;
    }

    // What a generic ABI cell of a closed type holds.
    private static MoveRepresentation CellRepresentation(ModuleImage image, ClosedModuleTypeUse use)
    {
        // A nullable scalar and an aggregate travel in a generic ABI cell as a box.
        if (use.Nullability == ModuleNullability.Nullable)
            return MoveRepresentation.Reference;
        return use.Identity switch
        {
            ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String or ModuleBuiltInType.BigInt or ModuleBuiltInType.Object or ModuleBuiltInType.Handle } =>
                MoveRepresentation.Reference,
            ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never } =>
                MoveRepresentation.Unknown,
            ModuleTypeIdentity.BuiltIn => MoveRepresentation.Scalar,
            ModuleTypeIdentity.Nominal or ModuleTypeIdentity.Constructed => LocalLayoutKind(image, use.Identity) switch
            {
                ModuleLayoutKind.Enum => MoveRepresentation.Scalar,
                ModuleLayoutKind.HeapObject or ModuleLayoutKind.Struct => MoveRepresentation.Reference,
                _ => MoveRepresentation.Unknown,
            },
            ModuleTypeIdentity.Shape => MoveRepresentation.Unknown,
            _ => MoveRepresentation.Reference,
        };
    }

    private static ModuleLayoutKind? LocalLayoutKind(ModuleImage image, ModuleTypeIdentity identity) =>
        LocalClassCache.GetValue(image, static image => new LocalClasses(image)).Ids.TryGetValue(identity, out var id) &&
        image.TypeLayouts.TryGetValue(id, out var layout)
            ? layout.Kind
            : null;

    private static bool SameClosedType(ModuleTypeReference first, ModuleTypeReference second) =>
        first is not ModuleTypeReference.Closed left || second is not ModuleTypeReference.Closed right ||
        ModuleTypeIdentityComparer.Instance.Equals(left.Type.Identity, right.Type.Identity);

    // spec: VM-VER-014(3), VM-VER-014(4) — classes the module defines must be one the other's
    // ancestor; arrays must have elements that can hold the same values.
    private static bool ReferencesOverlap(ModuleImage image, ModuleTypeReference first, ModuleTypeReference second) =>
        first is not ModuleTypeReference.Closed left || second is not ModuleTypeReference.Closed right ||
        IdentitiesOverlap(image, left.Type.Identity, right.Type.Identity, 0);

    private static bool IdentitiesOverlap(ModuleImage image, ModuleTypeIdentity first, ModuleTypeIdentity second, int depth)
    {
        if (depth > 64 || ModuleTypeIdentityComparer.Instance.Equals(first, second))
            return true;
        if (first is ModuleTypeIdentity.Array firstArray && second is ModuleTypeIdentity.Array secondArray)
        {
            var firstElement = firstArray.Element.Identity;
            var secondElement = secondArray.Element.Identity;
            if (ModuleTypeIdentityComparer.Instance.Equals(firstElement, secondElement))
                return true;
            if (IsScalarBuiltIn(firstElement) || IsScalarBuiltIn(secondElement))
                return false;
            return IdentitiesOverlap(image, firstElement, secondElement, depth + 1);
        }
        // spec: VM-VER-017(3) — function types and closures.
        if (first is ModuleTypeIdentity.Function firstFunction && second is ModuleTypeIdentity.Function secondFunction)
            return FunctionsOverlap(image, firstFunction, secondFunction, depth);
        if (first is ModuleTypeIdentity.Function function && second is not ModuleTypeIdentity.Function)
            return ClassHoldsFunction(image, second, function, depth);
        if (second is ModuleTypeIdentity.Function other && first is not ModuleTypeIdentity.Function)
            return ClassHoldsFunction(image, first, other, depth);
        var classes = LocalClassCache.GetValue(image, static image => new LocalClasses(image));
        if (!classes.Ids.TryGetValue(first, out var firstId) || !classes.Ids.TryGetValue(second, out var secondId) ||
            !image.DispatchTables.ContainsKey(firstId) || !image.DispatchTables.ContainsKey(secondId))
        {
            return true;
        }
        // Both classes are the module's own, so their chains are known: an imported class never
        // derives from a class of the module that imports it.
        return DerivesFrom(image, firstId, secondId) || DerivesFrom(image, secondId, firstId);
    }

    // Whether two cells of closed types can hold the same value: the same representation, and for
    // scalars the same type.
    private static bool CellsAgree(ModuleImage image, ClosedModuleTypeUse first, ClosedModuleTypeUse second, int depth)
    {
        var firstRepresentation = CellRepresentation(image, first);
        var secondRepresentation = CellRepresentation(image, second);
        if (firstRepresentation == MoveRepresentation.Unknown || secondRepresentation == MoveRepresentation.Unknown)
            return true;
        if (firstRepresentation != secondRepresentation)
            return false;
        return firstRepresentation == MoveRepresentation.Scalar
            ? ModuleTypeIdentityComparer.Instance.Equals(first.Identity, second.Identity)
            : IdentitiesOverlap(image, first.Identity, second.Identity, depth + 1);
    }

    // Two function types can hold the same closure when a closure of one is callable through the
    // other, in either direction: a widening, or a narrowing the compiler proved.
    private static bool FunctionsOverlap(
        ModuleImage image, ModuleTypeIdentity.Function first, ModuleTypeIdentity.Function second, int depth) =>
        CallableThrough(image, first, second, depth) || CallableThrough(image, second, first, depth);

    // spec: VM-VER-017(3) — whether a closure of function type `exposed` may be called through
    // function type `through`: a missing trailing value parameter receives undefined,
    // each it takes agrees with the one at its position as two GenericAbi cells would, and its
    // result agrees with `through`'s likewise, unless that is void or never, which takes any (the
    // call discards it). A void or never result agrees only with a void or never one.
    // spec: VM-VER-017(3). The site and exposed type fix both
    // directions. There is no conversion selected by the module.
    private static bool ConvertsAtCall(ClosedModuleTypeUse value, ClosedModuleTypeUse target) =>
        value.Nullability != ModuleNullability.Nullable &&
        value.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 or ModuleBuiltInType.Boolean } &&
        target.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object } ||
        target.Nullability != ModuleNullability.Nullable &&
        target.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 or ModuleBuiltInType.Boolean } &&
        value.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object };

    private static bool CallableThrough(
        ModuleImage image, ModuleTypeIdentity.Function exposed, ModuleTypeIdentity.Function through, int depth)
    {
        for (var index = 0; index < exposed.Parameters.Length; index++)
        {
            var actual = exposed.Parameters[index];
            if (index >= through.Parameters.Length)
            {
                // spec: VM-VER-017(3). No address or required value
                // can be supplied by an omitted argument.
                if (actual.Passing != ModulePassStyle.Value || actual.Type.Nullability != ModuleNullability.Nullable)
                    return false;
                continue;
            }
            var expected = through.Parameters[index];
            if (expected.Passing != actual.Passing ||
                (expected.Passing != ModulePassStyle.Value &&
                 !ModuleTypeIdentityComparer.Instance.Equals(expected.Type.Identity, actual.Type.Identity)) ||
                (!CellsAgree(image, expected.Type, actual.Type, depth) &&
                 !(actual.Passing == ModulePassStyle.Value && ConvertsAtCall(expected.Type, actual.Type))))
                return false;
        }
        static bool Void(ClosedModuleTypeUse use) =>
            use.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never };
        if (Void(through.ReturnType))
            return true;
        return !Void(exposed.ReturnType) && (CellsAgree(image, exposed.ReturnType, through.ReturnType, depth) ||
            ConvertsAtCall(exposed.ReturnType, through.ReturnType));
    }

    // A class the module defines holds a function value only as a closure, of the function type
    // its body exposes (VM-LAYOUT-010(3)), which must be callable through the function type; any
    // other type is left to the loader.
    private static bool ClassHoldsFunction(
        ModuleImage image, ModuleTypeIdentity type, ModuleTypeIdentity.Function function, int depth)
    {
        var classes = LocalClassCache.GetValue(image, static image => new LocalClasses(image));
        if (type is not ModuleTypeIdentity.Nominal || !classes.Ids.TryGetValue(type, out var id) ||
            !image.DispatchTables.ContainsKey(id))
        {
            return true;
        }
        foreach (var closure in image.Closures)
        {
            if (closure.EnvironmentType != id || closure.Body.Value >= (uint)image.Functions.Length)
                continue;
            var signature = image.Functions[(int)closure.Body.Value].Signature;
            if (signature.Parameters.IsDefaultOrEmpty ||
                signature.ReturnType is not ModuleTypeReference.Closed { Type: var result } ||
                signature.Parameters.Skip(1).Any(static parameter => parameter.Type is not ModuleTypeReference.Closed))
            {
                return true;
            }
            var exposed = new ModuleTypeIdentity.Function(result, [.. signature.Parameters.Skip(1).Select(
                static parameter => new ClosedModuleParameterType(
                    ((ModuleTypeReference.Closed)parameter.Type).Type, parameter.Passing, parameter.Mutability))]);
            return CallableThrough(image, exposed, function, depth + 1);
        }
        return false;
    }

    private static bool IsScalarBuiltIn(ModuleTypeIdentity identity) =>
        identity is ModuleTypeIdentity.BuiltIn
        {
            Kind: ModuleBuiltInType.Boolean or ModuleBuiltInType.Int32 or ModuleBuiltInType.UInt8 or
            ModuleBuiltInType.Float32 or ModuleBuiltInType.Int64 or ModuleBuiltInType.Float64 or
            ModuleBuiltInType.RuntimeTypeId
        };

    private static bool DerivesFrom(ModuleImage image, ModuleTypeId type, ModuleTypeId ancestor)
    {
        var classes = LocalClassCache.GetValue(image, static image => new LocalClasses(image));
        var current = image.Types[type];
        var target = image.Types[ancestor];
        for (var depth = 0; depth <= image.DispatchTables.Count + classes.Templates.Count; depth++)
        {
            if (ModuleTypeIdentityComparer.Instance.Equals(current, target))
                return true;
            if (classes.Ids.TryGetValue(current, out var id) && image.DispatchTables.TryGetValue(id, out var table))
            {
                if (table.BaseType is not { } parent || !parent.IsValid || parent.Value > image.Types.Length)
                    return false;
                current = image.Types[parent];
                continue;
            }
            // A constructed base acquires its dispatch table when the linker stamps its template.
            if (current is not ModuleTypeIdentity.Constructed application ||
                !classes.Templates.TryGetValue(application.Definition, out var template) ||
                template.BaseType is null || application.Arguments.IsDefault ||
                !ModuleVerifier.TrySubstituteTypeParameters(template.BaseType,
                    [.. application.Arguments.Select(static a => (ModuleTypeReference)new ModuleTypeReference.Closed(a))],
                    0, out var baseType) || baseType is not ModuleTypeReference.Closed closed)
                return false;
            current = closed.Type.Identity;
        }
        return false;
    }
}
