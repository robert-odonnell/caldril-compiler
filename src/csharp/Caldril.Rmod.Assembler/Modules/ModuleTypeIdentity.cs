using System.Collections.Immutable;

namespace Caldril.Modules;

public enum ModuleBuiltInType : byte
{
    Void,
    Boolean,
    Int32,
    String,
    Object,
    Handle,
    RuntimeTypeId,
    Never,
    UInt8,
    Float32,
    Int64,
    Float64,
    Settlement,
    BigInt
}

public readonly struct ModuleNamespace : IEquatable<ModuleNamespace>
{
    private readonly ImmutableArray<string> segments;

    public ModuleNamespace(ImmutableArray<string> segments) =>
        this.segments = segments.IsDefault ? [] : segments;

    public ImmutableArray<string> Segments => segments.IsDefault ? [] : segments;

    public bool Equals(ModuleNamespace other) =>
        Segments.AsSpan().SequenceEqual(other.Segments.AsSpan());

    public override bool Equals(object? obj) => obj is ModuleNamespace other && Equals(other);

    public static bool operator ==(ModuleNamespace left, ModuleNamespace right) => left.Equals(right);

    public static bool operator !=(ModuleNamespace left, ModuleNamespace right) => !left.Equals(right);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var segment in Segments)
            hash.Add(segment, StringComparer.Ordinal);
        return hash.ToHashCode();
    }
}

public enum ModuleNullability : byte
{
    Oblivious,
    NonNullable,
    Nullable
}

public enum ModulePassStyle : byte
{
    Value,
    Ref,
    RefMut
}

public enum ModuleMutability : byte
{
    Immutable,
    Mutable
}

public enum GenericParameterOwnerKind : byte
{
    Type,
    Function
}

public readonly record struct ClosedModuleTypeUse(
    ModuleTypeIdentity Identity,
    ModuleNullability Nullability);

public sealed record ClosedModuleParameterType(
    ClosedModuleTypeUse Type,
    ModulePassStyle Passing,
    ModuleMutability Mutability);

public abstract record ModuleTypeIdentity
{
    private ModuleTypeIdentity()
    {
    }

    public sealed record BuiltIn(ModuleBuiltInType Kind) : ModuleTypeIdentity;

    public sealed record Nominal(
        ModuleIdentity Module,
        ModuleNamespace Namespace,
        string Name,
        uint GenericArity) : ModuleTypeIdentity;

    public sealed record Constructed(
        ModuleTypeIdentity Definition,
        ImmutableArray<ClosedModuleTypeUse> Arguments) : ModuleTypeIdentity;

    public sealed record Array(ClosedModuleTypeUse Element) : ModuleTypeIdentity;

    public sealed record Function(
        ClosedModuleTypeUse ReturnType,
        ImmutableArray<ClosedModuleParameterType> Parameters) : ModuleTypeIdentity;

    // Contract identities. A union's runtime form is `object`
    // and a string choice's is `string`; build them through Create so that
    // their members and values are in the one canonical order.
    public sealed record Union(ImmutableArray<ClosedModuleTypeUse> Members) : ModuleTypeIdentity
    {
        // Members are oblivious to nullability, distinct, and in ascending
        // ordinal order of their fingerprint encodings.
        public static Union Create(IEnumerable<ModuleTypeIdentity> members) =>
            new(members
                .Select(static member => new ClosedModuleTypeUse(member, ModuleNullability.Oblivious))
                .Select(static use => (Use: use, Key: TypeContractFingerprintBuilder.EncodeClosedUse(use)))
                .DistinctBy(static member => member.Key, StringComparer.Ordinal)
                .OrderBy(static member => member.Key, StringComparer.Ordinal)
                .Select(static member => member.Use)
                .ToImmutableArray());
    }

    // A fixed tuple: its elements in order. Every
    // module spells `[string, f64]` the same way, so it is one runtime type.
    public sealed record Tuple(ImmutableArray<ClosedModuleTypeUse> Elements) : ModuleTypeIdentity;

    public sealed record StringChoice(ImmutableArray<string> Values) : ModuleTypeIdentity
    {
        // Values are distinct and in ascending ordinal order.
        public static StringChoice Create(IEnumerable<string> values) =>
            new(values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray());
    }

    // A structural object type (RMOD-IDENTITY-005): members by
    // name with exact types and flags, unowned and interned program-wide by
    // its runtime form (ShapeRuntimeForm). Contracts name it; at run time it
    // is an interface, and inside another identity it is `object`. Build it
    // through Create, which puts members in the one canonical order.
    // A back-reference inside a shape's member types (RMOD-IDENTITY-006): the
    // shape `Depth` levels out, 0 the innermost enclosing one, TYPES kind 9. A contract identity
    // only: at run time it is `object`, as a shape inside another identity is.
    public sealed record ShapeRecursion(uint Depth) : ModuleTypeIdentity;

    public sealed record Shape(ImmutableArray<ShapeMember> Members) : ModuleTypeIdentity
    {
        // Distinct tagged keys in RMOD-IDENTITY-005(1) order.
        public static Shape Create(IEnumerable<ShapeMember> members)
        {
            var sorted = members.ToImmutableArray().Sort(static (left, right) => ShapeMember.CompareKeys(left, right));
            for (var index = 1; index < sorted.Length; index++)
            {
                if (ShapeMember.CompareKeys(sorted[index - 1], sorted[index]) == 0)
                    throw new ArgumentException($"A shape has two members named '{sorted[index].Name}'.", nameof(members));
            }
            return new Shape(sorted);
        }

        // The runtime-form encoding: names (length-
        // prefixed in UTF-8 bytes), kinds, optional-method flags and carriers,
        // as the loader's shapeRuntimeForm spells it. Shapes with one runtime
        // form are one runtime interface.
        public string RuntimeForm()
        {
            var form = new System.Text.StringBuilder("{");
            for (var index = 0; index < Members.Length; index++)
            {
                var member = Members[index];
                if (index != 0)
                    form.Append(';');
                if (member.KeyKind == MemberKeyKind.SymbolDeclaration)
                    form.Append('S');
                else if (member.KeyKind == MemberKeyKind.WellKnownSymbol)
                    form.Append('W');
                form.Append(System.Text.Encoding.UTF8.GetByteCount(member.Name)).Append(':').Append(member.Name);
                if (member.Kind == ShapeMemberKind.Property)
                {
                    form.Append('=').Append(member.Flags.HasFlag(ShapeMemberFlags.Optional) ? "object?" : CarrierText(member.Type));
                    continue;
                }
                if (member.Flags.HasFlag(ShapeMemberFlags.Optional))
                    form.Append('?');
                form.Append('(').Append(string.Join(",", member.Parameters.Select(CarrierText))).Append(')').Append(CarrierText(member.Type));
            }
            return form.Append('}').ToString();
        }

        // A use's carrier: a non-nullable built-in scalar or string (or a
        // string choice) is its own; `void` is `void`; anything else `object?`.
        public static string CarrierText(ClosedModuleTypeUse use) => use.Identity switch
        {
            BuiltIn { Kind: ModuleBuiltInType.Void } => "void",
            StringChoice when use.Nullability != ModuleNullability.Nullable => "string",
            BuiltIn builtIn when use.Nullability != ModuleNullability.Nullable => builtIn.Kind switch
            {
                ModuleBuiltInType.Boolean => "bool",
                ModuleBuiltInType.Int32 => "i32",
                ModuleBuiltInType.UInt8 => "u8",
                ModuleBuiltInType.Float32 => "f32",
                ModuleBuiltInType.Int64 => "i64",
                ModuleBuiltInType.Settlement => "settlement",
                ModuleBuiltInType.Float64 => "f64",
                ModuleBuiltInType.String => "string",
                _ => "object?",
            },
            _ => "object?",
        };
    }

    // The runtime form: a union is `object`, a string choice is `string`, and
    // a structural identity has its components' runtime forms.
    public ModuleTypeIdentity Erase() => this switch
    {
        Union or Shape or ShapeRecursion => new BuiltIn(ModuleBuiltInType.Object),
        StringChoice => new BuiltIn(ModuleBuiltInType.String),
        Constructed constructed => constructed with
        {
            Arguments = constructed.Arguments.Select(static argument => argument.Erase()).ToImmutableArray()
        },
        Array array => new Array(array.Element.Erase()),
        Function function => new Function(
            function.ReturnType.Erase(),
            function.Parameters.Select(static parameter => parameter with { Type = parameter.Type.Erase() }).ToImmutableArray()),
        Tuple tuple => new Tuple(tuple.Elements.Select(static element => element.Erase()).ToImmutableArray()),
        _ => this
    };
}

// RMOD-IDENTITY-005(1). The high two bits of the key word select the key domain.
public enum MemberKeyKind : byte
{
    String = 0,
    SymbolDeclaration = 1,
    WellKnownSymbol = 2
}

// RMOD-IDENTITY-005(1).
public enum WellKnownSymbolId : uint
{
    Iterator = 1,
    AsyncIterator = 2,
    Dispose = 3,
    AsyncDispose = 4
}

public static class WellKnownSymbols
{
    public static string? Name(uint id) => (WellKnownSymbolId)id switch
    {
        WellKnownSymbolId.Iterator => "iterator",
        WellKnownSymbolId.AsyncIterator => "asyncIterator",
        WellKnownSymbolId.Dispose => "dispose",
        WellKnownSymbolId.AsyncDispose => "asyncDispose",
        _ => null
    };

    public static WellKnownSymbolId? Id(string name) => name switch
    {
        "iterator" => WellKnownSymbolId.Iterator,
        "asyncIterator" => WellKnownSymbolId.AsyncIterator,
        "dispose" => WellKnownSymbolId.Dispose,
        "asyncDispose" => WellKnownSymbolId.AsyncDispose,
        _ => null
    };
}

public enum ShapeMemberKind : byte
{
    Property,
    Method
}

[Flags]
public enum ShapeMemberFlags : byte
{
    None = 0,
    Optional = 1,
    // Valid only on a property.
    Readonly = 2
}

// One member of a shape: a property's declared type, or a
// method's parameters and result.
public sealed record ShapeMember(
    string Name,
    ShapeMemberKind Kind,
    ShapeMemberFlags Flags,
    ClosedModuleTypeUse Type,
    ImmutableArray<ClosedModuleTypeUse> Parameters)
{
    // RMOD-IDENTITY-005(1). Lengths count UTF-8 bytes, including for namespace segments.
    public static string SymbolName(SymbolIdentity declaration)
    {
        var owner = (SymbolOwnerIdentity.Namespace)declaration.Owner;
        var text = new System.Text.StringBuilder();
        void Atom(string value) => text.Append(System.Text.Encoding.UTF8.GetByteCount(value)
            .ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(value);
        Atom(owner.Module.Value);
        foreach (var segment in owner.Path.Segments)
            Atom(segment);
        Atom(declaration.Name);
        return text.ToString();
    }

    // The text that a member with a string key is recorded under: its name, or for an empty or blank name, which an identity
    // cannot hold (RMOD-IDENTITY-005), its code units. No program declares a member whose name starts with '<>'.
    public static string TextName(string name) => !string.IsNullOrWhiteSpace(name) ? name :
        "<>blank" + string.Concat(name.Select(static unit => "." + ((int)unit).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));

    public MemberKeyKind KeyKind { get; init; }

    public static int CompareKeys(ShapeMember left, ShapeMember right) =>
        CompareKeys(left.KeyKind, left.Name, right.KeyKind, right.Name);

    // RMOD-IDENTITY-005(1). Within kind 2 slot order follows the unsigned id.
    public static int CompareKeys(MemberKeyKind left, string leftName, MemberKeyKind right, string rightName) =>
        left != right ? left.CompareTo(right) : left == MemberKeyKind.WellKnownSymbol
            ? Nullable.Compare(WellKnownSymbols.Id(leftName), WellKnownSymbols.Id(rightName))
            : CompareNames(leftName, rightName);

    public static ShapeMember Property(string name, ClosedModuleTypeUse type, ShapeMemberFlags flags = ShapeMemberFlags.None) =>
        new(name, ShapeMemberKind.Property, flags, type, []);

    public static ShapeMember Method(string name, ImmutableArray<ClosedModuleTypeUse> parameters, ClosedModuleTypeUse result,
        ShapeMemberFlags flags = ShapeMemberFlags.None) =>
        new(name, ShapeMemberKind.Method, flags, result, parameters);

    // Names order by their UTF-8 bytes, as RMOD requires.
    public static int CompareNames(string left, string right) =>
        System.Text.Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(System.Text.Encoding.UTF8.GetBytes(right));
}

public static class ClosedModuleTypeUseExtensions
{
    public static ClosedModuleTypeUse Erase(this ClosedModuleTypeUse use) =>
        use with { Identity = use.Identity.Erase() };
}

public sealed record ModuleParameterType(
    ModuleTypeReference Type,
    ModulePassStyle Passing,
    ModuleMutability Mutability);

public abstract record ModuleTypeReference
{
    private ModuleTypeReference()
    {
    }

    public sealed record Closed(ClosedModuleTypeUse Type) : ModuleTypeReference;

    public sealed record GenericParameter(
        GenericParameterOwnerKind OwnerKind,
        uint Ordinal,
        ModuleNullability Nullability) : ModuleTypeReference;

    public sealed record Constructed(
        ModuleTypeIdentity Definition,
        ImmutableArray<ModuleTypeReference> Arguments,
        ModuleNullability Nullability) : ModuleTypeReference;

    public sealed record Array(
        ModuleTypeReference Element,
        ModuleNullability Nullability) : ModuleTypeReference;

    public sealed record Function(
        ModuleTypeReference ReturnType,
        ImmutableArray<ModuleParameterType> Parameters,
        ModuleNullability Nullability) : ModuleTypeReference;

    // The runtime form of this contract reference.
    public ModuleTypeReference Erase() {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return this switch
    {
        Closed closed => new Closed(closed.Type.Erase()),
        Constructed constructed => constructed with
        {
            Arguments = constructed.Arguments.Select(static argument => argument.Erase()).ToImmutableArray()
        },
        Array array => array with { Element = array.Element.Erase() },
        Function function => function with
        {
            ReturnType = function.ReturnType.Erase(),
            Parameters = function.Parameters.Select(static parameter => parameter with { Type = parameter.Type.Erase() }).ToImmutableArray()
        },
        _ => this
    };
    }
}
