using System.Collections.Immutable;
using System.Text;
using Caldril.Modules;

namespace Caldril.Rmod;

public sealed record RmodV6ModuleReference(uint Ordinal, uint IdentityStringIndex);

public readonly record struct RmodV6ClosedTypeUse(
    uint TypeIndex,
    ModuleNullability Nullability);

public sealed record RmodV6ParameterType(
    RmodV6ClosedTypeUse Type,
    ModulePassStyle Passing,
    ModuleMutability Mutability);

public abstract record RmodV6TypeRecord
{
    private RmodV6TypeRecord()
    {
    }

    public sealed record BuiltIn(ModuleBuiltInType Kind) : RmodV6TypeRecord;

    public sealed record Nominal(
        uint ModuleIdentityStringIndex,
        ImmutableArray<uint> NamespaceStringIndexes,
        uint NameStringIndex,
        uint GenericArity) : RmodV6TypeRecord;

    public sealed record Constructed(
        uint DefinitionTypeIndex,
        ImmutableArray<RmodV6ClosedTypeUse> Arguments) : RmodV6TypeRecord;

    public sealed record Array(RmodV6ClosedTypeUse Element) : RmodV6TypeRecord;

    public sealed record Function(
        RmodV6ClosedTypeUse ReturnType,
        ImmutableArray<RmodV6ParameterType> Parameters) : RmodV6TypeRecord;

    // TYPES schema 2 contract identities.
    public sealed record Union(ImmutableArray<RmodV6ClosedTypeUse> Members) : RmodV6TypeRecord;

    public sealed record StringChoice(ImmutableArray<uint> ValueStringIndexes) : RmodV6TypeRecord;

    public sealed record Tuple(ImmutableArray<RmodV6ClosedTypeUse> Elements) : RmodV6TypeRecord;

    // A structural object type: members in strictly
    // ascending UTF-8 order of their names.
    public sealed record Shape(ImmutableArray<RmodV6ShapeMember> Members) : RmodV6TypeRecord;

    // A shape back-reference: the shape `Depth` levels out.
    public sealed record ShapeRecursion(uint Depth) : RmodV6TypeRecord;
}

public sealed record RmodV6ShapeMember(
    uint NameStringIndex,
    ShapeMemberKind Kind,
    ShapeMemberFlags Flags,
    RmodV6ClosedTypeUse Type,
    ImmutableArray<RmodV6ClosedTypeUse> Parameters,
    MemberKeyKind KeyKind = MemberKeyKind.String)
{
    internal string KeyText(ImmutableArray<string> strings) =>
        KeyKind == MemberKeyKind.WellKnownSymbol ? WellKnownSymbols.Name(NameStringIndex)! : strings[checked((int)NameStringIndex)];
}

public sealed record RmodV6Runtime(
    uint ModuleIdentityStringIndex,
    uint? Int32TypeIndex);

public sealed record RmodV6IdentityImage(
    ImmutableArray<string> Strings,
    ImmutableArray<RmodV6ModuleReference> References,
    ImmutableArray<RmodV6TypeRecord> Types,
    RmodV6Runtime Runtime);

/// <summary>
/// Strictly decodes the versioned structural identity sections.
/// </summary>
public static class RmodV6IdentityDecoder
{
    private const ushort IdentitySchemaVersion = 1;
    private const ushort ContractIdentitySchemaVersion = 2;
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    public static RmodV6IdentityImage Decode(ReadOnlySpan<byte> file)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(file);
        var strings = DecodeStrings(RequiredSection(file, envelope, RmodSectionKind.Strings));
        var references = DecodeReferences(
            RequiredSection(file, envelope, RmodSectionKind.ModuleReferences));
        var types = DecodeTypes(RequiredSection(file, envelope, RmodSectionKind.Types));
        var runtime = DecodeRuntime(RequiredSection(file, envelope, RmodSectionKind.Runtime));

        Validate(strings, references, types, runtime);
        return new RmodV6IdentityImage(strings, references, types, runtime);
    }

    private static ImmutableArray<string> DecodeStrings(ReadOnlySpan<byte> payload)
    {
        var cursor = new RmodV6SectionCursor(payload, "STRINGS");
        var count = cursor.ReadCount("string count", minimumItemSize: 1);
        var result = ImmutableArray.CreateBuilder<string>(count);
        for (var index = 0; index < count; index++)
        {
            var length = cursor.ReadLength($"string {index} byte length");
            var bytes = cursor.ReadBytes(length, $"string {index}");
            try
            {
                result.Add(StrictUtf8.GetString(bytes));
            }
            catch (DecoderFallbackException error)
            {
                throw Malformed($"STRINGS entry {index} is not valid UTF-8.", error);
            }
        }
        cursor.RequireEnd();
        return result.MoveToImmutable();
    }

    private static ImmutableArray<RmodV6ModuleReference> DecodeReferences(
        ReadOnlySpan<byte> payload)
    {
        var cursor = VersionedCursor(payload, "MODULE_REFERENCES");
        var count = cursor.ReadCount("module reference count", minimumItemSize: 8);
        var result = ImmutableArray.CreateBuilder<RmodV6ModuleReference>(count);
        for (var index = 0; index < count; index++)
        {
            result.Add(new RmodV6ModuleReference(
                cursor.ReadUInt32($"module reference {index} ordinal"),
                cursor.ReadUInt32($"module reference {index} identity")));
        }
        cursor.RequireEnd();
        return result.MoveToImmutable();
    }

    private static ImmutableArray<RmodV6TypeRecord> DecodeTypes(ReadOnlySpan<byte> payload)
    {
        var cursor = new RmodV6SectionCursor(payload, "TYPES");
        var version = cursor.ReadUInt16("payload schema version");
        if (version != IdentitySchemaVersion && version != ContractIdentitySchemaVersion)
            throw Malformed($"TYPES payload schema version {version} is unsupported.");
        var contractIdentities = version == ContractIdentitySchemaVersion;
        var count = cursor.ReadCount("type count", minimumItemSize: 2);
        var result = ImmutableArray.CreateBuilder<RmodV6TypeRecord>(count);
        for (var index = 0; index < count; index++)
        {
            result.Add(cursor.ReadByte($"type {index} kind") switch
            {
                0 => DecodeBuiltIn(ref cursor, index),
                1 => DecodeNominal(ref cursor, index),
                2 => DecodeConstructed(ref cursor, index),
                3 => new RmodV6TypeRecord.Array(
                    DecodeClosedUse(ref cursor, $"type {index} element")),
                4 => DecodeFunction(ref cursor, index),
                5 when contractIdentities => DecodeUnion(ref cursor, index),
                6 when contractIdentities => DecodeStringChoice(ref cursor, index),
                7 when contractIdentities => DecodeTuple(ref cursor, index),
                8 when contractIdentities => DecodeShape(ref cursor, index),
                9 when contractIdentities => DecodeShapeRecursion(ref cursor, index),
                var kind => throw Malformed($"TYPES entry {index} has unknown kind {kind}.")
            });
        }
        cursor.RequireEnd();
        return result.MoveToImmutable();
    }

    private static RmodV6TypeRecord.BuiltIn DecodeBuiltIn(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var value = cursor.ReadByte($"type {index} built-in kind");
        if (value > (byte)ModuleBuiltInType.BigInt)
            throw Malformed($"TYPES entry {index} has invalid built-in kind {value}.");
        return new RmodV6TypeRecord.BuiltIn((ModuleBuiltInType)value);
    }

    private static RmodV6TypeRecord.Nominal DecodeNominal(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var module = cursor.ReadUInt32($"type {index} nominal module identity");
        var namespaceCount = cursor.ReadCount(
            $"type {index} namespace segment count",
            minimumItemSize: sizeof(uint));
        var segments = ImmutableArray.CreateBuilder<uint>(namespaceCount);
        for (var segmentIndex = 0; segmentIndex < namespaceCount; segmentIndex++)
            segments.Add(cursor.ReadUInt32($"type {index} namespace segment {segmentIndex}"));
        return new RmodV6TypeRecord.Nominal(
            module,
            segments.MoveToImmutable(),
            cursor.ReadUInt32($"type {index} nominal name"),
            cursor.ReadUInt32($"type {index} generic arity"));
    }

    private static RmodV6TypeRecord.Constructed DecodeConstructed(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var definition = cursor.ReadUInt32($"type {index} definition");
        var count = cursor.ReadCount($"type {index} argument count", minimumItemSize: 5);
        var arguments = ImmutableArray.CreateBuilder<RmodV6ClosedTypeUse>(count);
        for (var argumentIndex = 0; argumentIndex < count; argumentIndex++)
        {
            arguments.Add(DecodeClosedUse(
                ref cursor,
                $"type {index} argument {argumentIndex}"));
        }
        return new RmodV6TypeRecord.Constructed(definition, arguments.MoveToImmutable());
    }

    private static RmodV6TypeRecord.Function DecodeFunction(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var returnType = DecodeClosedUse(ref cursor, $"type {index} return type");
        var count = cursor.ReadCount($"type {index} parameter count", minimumItemSize: 7);
        var parameters = ImmutableArray.CreateBuilder<RmodV6ParameterType>(count);
        for (var parameterIndex = 0; parameterIndex < count; parameterIndex++)
        {
            var type = DecodeClosedUse(ref cursor, $"type {index} parameter {parameterIndex}");
            var passing = cursor.ReadByte($"type {index} parameter {parameterIndex} pass style");
            if (passing > (byte)ModulePassStyle.RefMut)
                throw Malformed($"TYPES entry {index} has invalid parameter pass style {passing}.");
            var mutability = cursor.ReadByte($"type {index} parameter {parameterIndex} mutability");
            if (mutability > (byte)ModuleMutability.Mutable)
                throw Malformed($"TYPES entry {index} has invalid parameter mutability {mutability}.");
            parameters.Add(new RmodV6ParameterType(
                type,
                (ModulePassStyle)passing,
                (ModuleMutability)mutability));
        }
        return new RmodV6TypeRecord.Function(returnType, parameters.MoveToImmutable());
    }

    private static RmodV6TypeRecord.Union DecodeUnion(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var count = cursor.ReadCount($"type {index} member count", minimumItemSize: 5);
        var members = ImmutableArray.CreateBuilder<RmodV6ClosedTypeUse>(count);
        for (var memberIndex = 0; memberIndex < count; memberIndex++)
            members.Add(DecodeClosedUse(ref cursor, $"type {index} member {memberIndex}"));
        return new RmodV6TypeRecord.Union(members.MoveToImmutable());
    }

    private static RmodV6TypeRecord.Tuple DecodeTuple(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var count = cursor.ReadCount($"type {index} element count", minimumItemSize: 5);
        var elements = ImmutableArray.CreateBuilder<RmodV6ClosedTypeUse>(count);
        for (var elementIndex = 0; elementIndex < count; elementIndex++)
            elements.Add(DecodeClosedUse(ref cursor, $"type {index} element {elementIndex}"));
        return new RmodV6TypeRecord.Tuple(elements.MoveToImmutable());
    }

    private static RmodV6TypeRecord.ShapeRecursion DecodeShapeRecursion(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var depth = cursor.ReadVarUInt($"type {index} shape back-reference depth");
        if (depth > RmodV6ContractSchema.ShapeRecursionDepthLimit)
            throw Malformed($"TYPES entry {index} is a shape back-reference deeper than {RmodV6ContractSchema.ShapeRecursionDepthLimit}.");
        return new RmodV6TypeRecord.ShapeRecursion((uint)depth);
    }

    private static RmodV6TypeRecord.Shape DecodeShape(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var count = cursor.ReadCount($"type {index} shape member count", minimumItemSize: 11);
        var members = ImmutableArray.CreateBuilder<RmodV6ShapeMember>(count);
        for (var memberIndex = 0; memberIndex < count; memberIndex++)
        {
            var name = cursor.ReadUInt32($"type {index} shape member {memberIndex} name");
            var kind = cursor.ReadByte($"type {index} shape member {memberIndex} kind");
            var keyKind = (MemberKeyKind)(name >> 30);
            name &= 0x3fffffff;
            if (keyKind > MemberKeyKind.WellKnownSymbol ||
                keyKind == MemberKeyKind.WellKnownSymbol && WellKnownSymbols.Name(name) is null)
                throw Malformed($"TYPES entry {index} shape member {memberIndex} has an unknown key kind.");
            if (kind > (byte)ShapeMemberKind.Method)
                throw Malformed($"TYPES entry {index} shape member {memberIndex} has invalid kind {kind}.");
            var flags = cursor.ReadByte($"type {index} shape member {memberIndex} flags");
            var parameters = ImmutableArray<RmodV6ClosedTypeUse>.Empty;
            if (kind == (byte)ShapeMemberKind.Method)
            {
                var parameterCount = cursor.ReadCount($"type {index} shape member {memberIndex} parameter count", minimumItemSize: 5);
                var builder = ImmutableArray.CreateBuilder<RmodV6ClosedTypeUse>(parameterCount);
                for (var parameter = 0; parameter < parameterCount; parameter++)
                    builder.Add(DecodeClosedUse(ref cursor, $"type {index} shape member {memberIndex} parameter {parameter}"));
                parameters = builder.MoveToImmutable();
            }
            var type = DecodeClosedUse(ref cursor, $"type {index} shape member {memberIndex} type");
            members.Add(new RmodV6ShapeMember(name, (ShapeMemberKind)kind, (ShapeMemberFlags)flags, type, parameters, keyKind));
        }
        return new RmodV6TypeRecord.Shape(members.MoveToImmutable());
    }

    private static RmodV6TypeRecord.StringChoice DecodeStringChoice(
        ref RmodV6SectionCursor cursor,
        int index)
    {
        var count = cursor.ReadCount($"type {index} value count", minimumItemSize: sizeof(uint));
        var values = ImmutableArray.CreateBuilder<uint>(count);
        for (var valueIndex = 0; valueIndex < count; valueIndex++)
            values.Add(cursor.ReadUInt32($"type {index} value {valueIndex}"));
        return new RmodV6TypeRecord.StringChoice(values.MoveToImmutable());
    }

    private static RmodV6ClosedTypeUse DecodeClosedUse(
        ref RmodV6SectionCursor cursor,
        WireLabel context)
    {
        var typeIndex = cursor.ReadUInt32($"{context} index");
        var nullability = cursor.ReadByte($"{context} nullability");
        if (nullability > (byte)ModuleNullability.Nullable)
            throw Malformed($"{context} has invalid nullability {nullability}.");
        return new RmodV6ClosedTypeUse(typeIndex, (ModuleNullability)nullability);
    }

    private static RmodV6Runtime DecodeRuntime(ReadOnlySpan<byte> payload)
    {
        var cursor = VersionedCursor(payload, "RUNTIME");
        var moduleIdentity = cursor.ReadUInt32("runtime module identity");
        var hasInt32 = cursor.ReadByte("runtime Int32 presence");
        uint? int32Type = hasInt32 switch
        {
            0 => null,
            1 => cursor.ReadUInt32("runtime Int32 type index"),
            _ => throw Malformed($"RUNTIME has invalid Int32 presence value {hasInt32}.")
        };
        cursor.RequireEnd();
        return new RmodV6Runtime(moduleIdentity, int32Type);
    }

    private static void Validate(
        ImmutableArray<string> strings,
        ImmutableArray<RmodV6ModuleReference> references,
        ImmutableArray<RmodV6TypeRecord> types,
        RmodV6Runtime runtime)
    {
        RequireIdentityString(strings, runtime.ModuleIdentityStringIndex, "RUNTIME module identity");

        for (var index = 0; index < references.Length; index++)
        {
            var reference = references[index];
            if (reference.Ordinal != (uint)index)
            {
                throw Malformed(
                    $"MODULE_REFERENCES entry {index} has ordinal {reference.Ordinal}; expected {index}.");
            }
            RequireIdentityString(
                strings,
                reference.IdentityStringIndex,
                $"MODULE_REFERENCES entry {index} identity");
        }

        for (var index = 0; index < types.Length; index++)
        {
            switch (types[index])
            {
                case RmodV6TypeRecord.BuiltIn:
                    break;
                case RmodV6TypeRecord.Nominal nominal:
                    RequireIdentityString(strings, nominal.ModuleIdentityStringIndex, $"TYPES entry {index} module");
                    RequireIdentityString(strings, nominal.NameStringIndex, $"TYPES entry {index} name");
                    foreach (var segment in nominal.NamespaceStringIndexes)
                        RequireString(strings, segment, $"TYPES entry {index} namespace segment");
                    break;
                case RmodV6TypeRecord.Constructed constructed:
                    RequireType(types, constructed.DefinitionTypeIndex, $"TYPES entry {index} definition");
                    foreach (var argument in constructed.Arguments)
                        RequireType(types, argument.TypeIndex, $"TYPES entry {index} argument");
                    break;
                case RmodV6TypeRecord.Array array:
                    RequireType(types, array.Element.TypeIndex, $"TYPES entry {index} element");
                    break;
                case RmodV6TypeRecord.Function function:
                    RequireType(types, function.ReturnType.TypeIndex, $"TYPES entry {index} return type");
                    foreach (var parameter in function.Parameters)
                        RequireType(types, parameter.Type.TypeIndex, $"TYPES entry {index} parameter");
                    break;
                case RmodV6TypeRecord.Union union:
                    ValidateUnion(types, union, index);
                    break;
                case RmodV6TypeRecord.Tuple tuple:
                    ValidateTuple(types, tuple, index);
                    break;
                case RmodV6TypeRecord.Shape shape:
                    ValidateShape(strings, types, shape, index);
                    break;
                case RmodV6TypeRecord.ShapeRecursion:
                    break;
                case RmodV6TypeRecord.StringChoice choice:
                    if (choice.ValueStringIndexes.IsEmpty)
                        throw Malformed($"TYPES entry {index} is a string choice with no values.");
                    for (var valueIndex = 0; valueIndex < choice.ValueStringIndexes.Length; valueIndex++)
                    {
                        RequireString(strings, choice.ValueStringIndexes[valueIndex], $"TYPES entry {index} value");
                        if (valueIndex != 0 && string.CompareOrdinal(
                                strings[checked((int)choice.ValueStringIndexes[valueIndex - 1])],
                                strings[checked((int)choice.ValueStringIndexes[valueIndex])]) >= 0)
                        {
                            throw Malformed($"TYPES entry {index} string choice values are not distinct and ordered.");
                        }
                    }
                    break;
            }
        }

        ValidateAcyclicAndUnique(strings, types);
        if (runtime.Int32TypeIndex is { } int32TypeIndex)
        {
            RequireType(types, int32TypeIndex, "RUNTIME Int32 type");
            if (types[checked((int)int32TypeIndex)] is not
                RmodV6TypeRecord.BuiltIn { Kind: ModuleBuiltInType.Int32 })
            {
                throw Malformed("RUNTIME Int32 type index does not name structural built-in Int32.");
            }
        }
    }

    // A union's members are at least two oblivious, distinct uses, none a
    // union and at most one a string choice, and each with a checked union
    // representation. Their order is checked once the
    // identities are materialized.
    private static void ValidateUnion(
        ImmutableArray<RmodV6TypeRecord> types,
        RmodV6TypeRecord.Union union,
        int index)
    {
        if (union.Members.Length < 2)
            throw Malformed($"TYPES entry {index} is a union with fewer than two members.");
        var choices = 0;
        foreach (var member in union.Members)
        {
            RequireType(types, member.TypeIndex, $"TYPES entry {index} member");
            if (member.Nullability != ModuleNullability.Oblivious)
                throw Malformed($"TYPES entry {index} union member carries its own nullability.");
            switch (types[checked((int)member.TypeIndex)])
            {
                case RmodV6TypeRecord.Union:
                    throw Malformed($"TYPES entry {index} union member is itself a union.");
                case RmodV6TypeRecord.StringChoice when ++choices > 1:
                    throw Malformed($"TYPES entry {index} union holds more than one string choice.");
                case RmodV6TypeRecord.BuiltIn
                {
                    Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never or ModuleBuiltInType.Object or
                    ModuleBuiltInType.Handle or ModuleBuiltInType.RuntimeTypeId
                }:
                    throw Malformed($"TYPES entry {index} union member has no checked union representation.");
            }
        }
    }

    // A tuple has at least one element, and each holds a storable value.
    private static void ValidateTuple(
        ImmutableArray<RmodV6TypeRecord> types,
        RmodV6TypeRecord.Tuple tuple,
        int index)
    {
        if (tuple.Elements.IsEmpty)
            throw Malformed($"TYPES entry {index} is a tuple with no elements.");
        foreach (var element in tuple.Elements)
        {
            RequireType(types, element.TypeIndex, $"TYPES entry {index} element");
            if (types[checked((int)element.TypeIndex)] is RmodV6TypeRecord.BuiltIn
                {
                    Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never
                })
            {
                throw Malformed($"TYPES entry {index} tuple element holds no value.");
            }
        }
    }

    // A shape: at least one member; names non-empty, distinct and
    // strictly ascending in UTF-8 byte order; no reserved flag bits, readonly
    // only on a property, no parameters on a property; no member type that
    // holds no value (`never`, `handle`, a runtime type id, or `void` except
    // as a method's result); at most 65535 derived slots; and the built-ins
    // the derived contract's carriers need (`object`, `void`, `bool`).
    private static void ValidateShape(
        ImmutableArray<string> strings,
        ImmutableArray<RmodV6TypeRecord> types,
        RmodV6TypeRecord.Shape shape,
        int index)
    {
        if (shape.Members.IsEmpty)
            throw Malformed($"TYPES entry {index} is a shape with no members.");
        long slots = 0;
        bool needsObject = false, needsVoid = false, needsBool = false;
        string? previous = null;
        var previousKind = MemberKeyKind.String;
        foreach (var member in shape.Members)
        {
            if (member.KeyKind != MemberKeyKind.WellKnownSymbol)
                RequireIdentityString(strings, member.NameStringIndex, $"TYPES entry {index} shape member name");
            var name = member.KeyText(strings);
            if (previous is not null && ShapeMember.CompareKeys(previousKind, previous, member.KeyKind, name) >= 0)
                throw Malformed($"TYPES entry {index} shape members are not distinct and ordered.");
            previous = name;
            previousKind = member.KeyKind;
            if ((member.Flags & ~(ShapeMemberFlags.Optional | ShapeMemberFlags.Readonly)) != 0)
                throw Malformed($"TYPES entry {index} shape member flags are invalid.");
            var isMethod = member.Kind == ShapeMemberKind.Method;
            var optional = member.Flags.HasFlag(ShapeMemberFlags.Optional);
            if (isMethod && member.Flags.HasFlag(ShapeMemberFlags.Readonly))
                throw Malformed($"TYPES entry {index} shape method cannot be readonly.");
            RequireShapeUse(types, member.Type, isMethod, index);
            foreach (var parameter in member.Parameters)
            {
                RequireShapeUse(types, parameter, false, index);
                needsObject |= NeedsObjectCarrier(types, parameter);
            }
            if (isMethod)
            {
                needsObject |= NeedsObjectCarrier(types, member.Type);
                needsBool |= optional;
                slots += optional ? 2 : 1;
            }
            else
            {
                needsObject |= optional || NeedsObjectCarrier(types, member.Type);
                needsVoid = true;
                slots += 2;
            }
        }
        if (slots > ushort.MaxValue)
            throw Malformed($"TYPES entry {index} shape has more slots than an interface table holds.");
        bool Lists(ModuleBuiltInType kind) => types.Any(type => type is RmodV6TypeRecord.BuiltIn builtIn && builtIn.Kind == kind);
        if (needsObject && !Lists(ModuleBuiltInType.Object) || needsVoid && !Lists(ModuleBuiltInType.Void) ||
            needsBool && !Lists(ModuleBuiltInType.Boolean))
            throw Malformed($"TYPES entry {index} shape needs a carrier that TYPES does not list.");
    }

    private static void RequireShapeUse(ImmutableArray<RmodV6TypeRecord> types, RmodV6ClosedTypeUse use, bool isResult, int index)
    {
        RequireType(types, use.TypeIndex, $"TYPES entry {index} shape member type");
        if (types[checked((int)use.TypeIndex)] is RmodV6TypeRecord.BuiltIn builtIn &&
            (builtIn.Kind is ModuleBuiltInType.Never or ModuleBuiltInType.Handle or ModuleBuiltInType.RuntimeTypeId ||
             builtIn.Kind == ModuleBuiltInType.Void && !isResult))
            throw Malformed($"TYPES entry {index} shape member type holds no value.");
    }

    // A non-nullable built-in scalar, string or void, and a non-nullable
    // string choice, are their own carriers; everything else is `object?`.
    private static bool NeedsObjectCarrier(ImmutableArray<RmodV6TypeRecord> types, RmodV6ClosedTypeUse use) =>
        types[checked((int)use.TypeIndex)] switch
        {
            RmodV6TypeRecord.BuiltIn { Kind: ModuleBuiltInType.Void } => false,
            RmodV6TypeRecord.BuiltIn builtIn => use.Nullability == ModuleNullability.Nullable || builtIn.Kind is not
                (ModuleBuiltInType.Boolean or ModuleBuiltInType.Int32 or ModuleBuiltInType.UInt8 or ModuleBuiltInType.Float32 or
                 ModuleBuiltInType.Int64 or ModuleBuiltInType.Float64 or ModuleBuiltInType.String),
            RmodV6TypeRecord.StringChoice => use.Nullability == ModuleNullability.Nullable,
            _ => true
        };

    private static void ValidateAcyclicAndUnique(
        ImmutableArray<string> strings,
        ImmutableArray<RmodV6TypeRecord> types)
    {
        var incoming = new int[types.Length];
        for (var index = 0; index < types.Length; index++)
        {
            foreach (var dependency in Dependencies(types[index]))
                incoming[checked((int)dependency)] = checked(incoming[checked((int)dependency)] + 1);
        }

        var ready = new Queue<int>();
        for (var index = 0; index < incoming.Length; index++)
        {
            if (incoming[index] == 0)
                ready.Enqueue(index);
        }

        var topologicalOrder = new List<int>(types.Length);
        while (ready.TryDequeue(out var index))
        {
            topologicalOrder.Add(index);
            foreach (var dependency in Dependencies(types[index]))
            {
                var dependencyIndex = checked((int)dependency);
                incoming[dependencyIndex]--;
                if (incoming[dependencyIndex] == 0)
                    ready.Enqueue(dependencyIndex);
            }
        }

        if (topologicalOrder.Count != types.Length)
            throw Malformed("TYPES contains a cyclic structural identity graph.");

        topologicalOrder.Reverse();
        var sizes = new int[types.Length];
        var depths = new int[types.Length];
        var textCosts = new long[types.Length];
        long textWork = 0;
        long work = 0;
        foreach (var index in topologicalOrder)
        {
            var size = 1;
            var depth = 1;
            long textCost = types[index] switch
            {
                RmodV6TypeRecord.Nominal nominal => strings[(int)nominal.ModuleIdentityStringIndex].Length +
                    (long)strings[(int)nominal.NameStringIndex].Length + nominal.NamespaceStringIndexes.Sum(i => (long)strings[(int)i].Length),
                RmodV6TypeRecord.StringChoice choice => choice.ValueStringIndexes.Sum(i => (long)strings[(int)i].Length),
                RmodV6TypeRecord.Shape shape => shape.Members.Sum(member => (long)member.KeyText(strings).Length),
                _ => 0
            };
            foreach (var dependency in Dependencies(types[index]))
            {
                size += sizes[(int)dependency];
                textCost += textCosts[(int)dependency];
                depth = Math.Max(depth, depths[(int)dependency] + 1);
                if (size > 4096) throw Malformed("TYPES expanded type size exceeds the limit of 4096 nodes.");
            }
            if (depth > 128) throw Malformed("TYPES structural nesting exceeds the limit of 128.");
            textCosts[index] = textCost;
            textWork += textCost;
            if (textCost > 65536 || textWork > 4_000_000) throw Malformed("TYPES expanded text work budget exceeded.");
            sizes[index] = size;
            depths[index] = depth;
            work += size;
            if (work > 1_000_000) throw Malformed("TYPES expanded work exceeds the limit of 1000000 nodes.");
        }
        var equivalenceClass = new int[types.Length];
        var classes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var index in topologicalOrder)
        {
            var key = BuildStructuralKey(strings, types[index], equivalenceClass);
            if (!classes.TryAdd(key, classes.Count))
                throw Malformed("TYPES contains duplicate structural identities.");
            equivalenceClass[index] = classes[key];
        }
    }

    private static string BuildStructuralKey(
        ImmutableArray<string> strings,
        RmodV6TypeRecord type,
        int[] equivalenceClass)
    {
        var key = new StringBuilder();
        switch (type)
        {
            case RmodV6TypeRecord.BuiltIn builtIn:
                key.Append("B:").Append((byte)builtIn.Kind).Append(':');
                break;
            case RmodV6TypeRecord.Nominal nominal:
                key.Append("N:");
                AppendKeyText(key, strings[checked((int)nominal.ModuleIdentityStringIndex)]);
                key.Append(nominal.NamespaceStringIndexes.Length).Append(':');
                foreach (var segment in nominal.NamespaceStringIndexes)
                    AppendKeyText(key, strings[checked((int)segment)]);
                AppendKeyText(key, strings[checked((int)nominal.NameStringIndex)]);
                key.Append(nominal.GenericArity).Append(':');
                break;
            case RmodV6TypeRecord.Constructed constructed:
                key.Append("C:")
                    .Append(equivalenceClass[checked((int)constructed.DefinitionTypeIndex)])
                    .Append(':')
                    .Append(constructed.Arguments.Length)
                    .Append(':');
                foreach (var argument in constructed.Arguments)
                {
                    key.Append(equivalenceClass[checked((int)argument.TypeIndex)])
                        .Append(':')
                        .Append((byte)argument.Nullability)
                        .Append(':');
                }
                break;
            case RmodV6TypeRecord.Array array:
                key.Append("A:")
                    .Append(equivalenceClass[checked((int)array.Element.TypeIndex)])
                    .Append(':')
                    .Append((byte)array.Element.Nullability)
                    .Append(':');
                break;
            case RmodV6TypeRecord.Function function:
                key.Append("F:")
                    .Append(equivalenceClass[checked((int)function.ReturnType.TypeIndex)])
                    .Append(':')
                    .Append((byte)function.ReturnType.Nullability)
                    .Append(':')
                    .Append(function.Parameters.Length)
                    .Append(':');
                foreach (var parameter in function.Parameters)
                {
                    key.Append(equivalenceClass[checked((int)parameter.Type.TypeIndex)])
                        .Append(':')
                        .Append((byte)parameter.Type.Nullability)
                        .Append(':')
                        .Append((byte)parameter.Passing)
                        .Append(':')
                        .Append((byte)parameter.Mutability)
                        .Append(':');
                }
                break;
            case RmodV6TypeRecord.Union union:
                key.Append("U:").Append(union.Members.Length).Append(':');
                foreach (var member in union.Members)
                {
                    key.Append(equivalenceClass[checked((int)member.TypeIndex)])
                        .Append(':')
                        .Append((byte)member.Nullability)
                        .Append(':');
                }
                break;
            case RmodV6TypeRecord.Tuple tuple:
                key.Append("T:").Append(tuple.Elements.Length).Append(':');
                foreach (var element in tuple.Elements)
                {
                    key.Append(equivalenceClass[checked((int)element.TypeIndex)])
                        .Append(':')
                        .Append((byte)element.Nullability)
                        .Append(':');
                }
                break;
            case RmodV6TypeRecord.StringChoice choice:
                key.Append("S:").Append(choice.ValueStringIndexes.Length).Append(':');
                foreach (var value in choice.ValueStringIndexes)
                    AppendKeyText(key, strings[checked((int)value)]);
                break;
            case RmodV6TypeRecord.ShapeRecursion recursion:
                key.Append("R:").Append(recursion.Depth).Append(':');
                break;
            case RmodV6TypeRecord.Shape shape:
                key.Append("H:").Append(shape.Members.Length).Append(':');
                foreach (var member in shape.Members)
                {
                    key.Append((byte)member.KeyKind).Append(':');
                    AppendKeyText(key, member.KeyText(strings));
                    key.Append((byte)member.Kind).Append(':').Append((byte)member.Flags).Append(':')
                        .Append(equivalenceClass[checked((int)member.Type.TypeIndex)]).Append(':')
                        .Append((byte)member.Type.Nullability).Append(':').Append(member.Parameters.Length).Append(':');
                    foreach (var parameter in member.Parameters)
                    {
                        key.Append(equivalenceClass[checked((int)parameter.TypeIndex)]).Append(':')
                            .Append((byte)parameter.Nullability).Append(':');
                    }
                }
                break;
        }
        return key.ToString();
    }

    private static void AppendKeyText(StringBuilder key, string value) =>
        key.Append(value.Length).Append(':').Append(value).Append(':');

    private static IEnumerable<uint> Dependencies(RmodV6TypeRecord type) => type switch
    {
        RmodV6TypeRecord.Constructed constructed =>
            [constructed.DefinitionTypeIndex, .. constructed.Arguments.Select(static value => value.TypeIndex)],
        RmodV6TypeRecord.Array array => [array.Element.TypeIndex],
        RmodV6TypeRecord.Function function =>
            [function.ReturnType.TypeIndex, .. function.Parameters.Select(static value => value.Type.TypeIndex)],
        RmodV6TypeRecord.Union union => union.Members.Select(static value => value.TypeIndex),
        RmodV6TypeRecord.Tuple tuple => tuple.Elements.Select(static value => value.TypeIndex),
        RmodV6TypeRecord.Shape shape => shape.Members.SelectMany(static member =>
            member.Parameters.Select(static parameter => parameter.TypeIndex).Append(member.Type.TypeIndex)),
        _ => []
    };

    private static void RequireIdentityString(
        ImmutableArray<string> strings,
        uint index,
        WireLabel context)
    {
        RequireString(strings, index, context);
        if (string.IsNullOrWhiteSpace(strings[checked((int)index)]))
            throw Malformed($"{context} must name a non-empty identity string.");
    }

    private static void RequireString(
        ImmutableArray<string> strings,
        uint index,
        WireLabel context)
    {
        if (index >= (uint)strings.Length)
            throw Malformed($"{context} string index {index} is out of range.");
    }

    private static void RequireType(
        ImmutableArray<RmodV6TypeRecord> types,
        uint index,
        WireLabel context)
    {
        if (index >= (uint)types.Length)
            throw Malformed($"{context} index {index} is out of range.");
    }

    private static RmodV6SectionCursor VersionedCursor(ReadOnlySpan<byte> payload, string name)
    {
        var cursor = new RmodV6SectionCursor(payload, name);
        var version = cursor.ReadUInt16("payload schema version");
        if (version != IdentitySchemaVersion)
            throw Malformed($"{name} payload schema version {version} is unsupported.");
        return cursor;
    }

    private static ReadOnlySpan<byte> RequiredSection(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        RmodSectionKind kind)
    {
        if (!envelope.TryGetSection(kind, out var section))
            throw Malformed($"RMOD requires the {kind.ToString().ToUpperInvariant()} section.");
        return file.Slice(checked((int)section.Offset), checked((int)section.Size));
    }

    private static InvalidDataException Malformed(string message, Exception? inner = null) =>
        new(message, inner);

}
