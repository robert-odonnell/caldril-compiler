using System.Collections.Immutable;

namespace Caldril.TypeScript.Frontend.Projects;

// A module-relative type index cannot cross a HIL boundary. The path includes
// the library identity and distinguishes equal spellings in different scopes.
internal readonly record struct NativeName(string File, string Name);
internal sealed record NativeDeclaration(NativeName Id, NativeInterface Contract, ImmutableArray<NativeName> Bases)
{
    internal Dictionary<string, NativeOperation> Members { get; } = new(StringComparer.Ordinal);
    internal bool IsInterface => Members.GetValueOrDefault("")?.Kind == NativeMemberKind.Factory;
    internal bool IsMap => Members.GetValueOrDefault("get")?.Kind == NativeMemberKind.Map;

    // A map alias has a fixed host protocol. Build the same operations
    // when publishing the alias and when checking a decoded object.
    internal ImmutableArray<NativeOperation> MapOperations(NativeValue key, NativeValue value)
    {
        var parameter = new NativeParameter("key", key);
        var entries = NativeValue.Of(NativeKind.Array, new(NativeKind.Tuple) { Parts = [key, value] });
        return [
            Method("get", [parameter], NativeValue.Of(NativeKind.Optional, value)),
            Method("has", [parameter], new(NativeKind.Boolean)),
            Method("keys", [], NativeValue.Of(NativeKind.Array, key)),
            Method("values", [], NativeValue.Of(NativeKind.Array, value)),
            Method("size", [], new(NativeKind.Number)),
            Method("fromEntries", [new("entries", entries)], NativeValue.Handle(Id), true),
        ];

        NativeOperation Method(string name, ImmutableArray<NativeParameter> parameters, NativeValue result, bool isStatic = false) =>
            new(Id, name, isStatic, false, parameters.Length, parameters, result) { Kind = NativeMemberKind.Map };
    }
}

// An operation is addressed by its declaring interface and the host's name.
// The empty name is the interface factory. An indexer has get and set entries.
internal enum NativeMemberKind { Method, Factory, Getter, Setter, IndexRead, IndexWrite, Map }

internal sealed record NativeOperation(NativeName Owner, string Name, bool IsStatic, bool Rest,
    int Required, ImmutableArray<NativeParameter> Parameters, NativeValue Result)
{
    internal NativeMemberKind Kind { get; init; }
    internal bool IsFactory => Kind == NativeMemberKind.Factory;
    internal bool HasReceiver => !IsFactory && !IsStatic;
    internal string Symbol => IsFactory ? "" : Owner.Name + "." + Name;
    internal bool Matches(NativeOperation other) =>
        (Owner, Name, Kind, IsStatic, Rest, Required) == (other.Owner, other.Name, other.Kind, other.IsStatic, other.Rest, other.Required) &&
        NativeParameter.Match(Parameters, other.Parameters) && Result.Matches(other.Result);
}

internal sealed record NativeParameter(string Name, NativeValue Value)
{
    internal static bool Match(ImmutableArray<NativeParameter> first, ImmutableArray<NativeParameter> second) =>
        first.Length == second.Length && first.Zip(second).All(pair =>
            pair.First.Name == pair.Second.Name && pair.First.Value.Matches(pair.Second.Value));
}
internal sealed record NativeRecordType(NativeName Id, string? Namespace, ImmutableArray<NativeParameter> Fields);

// A record references its declaration by name. This also closes the graph
// for a recursive type, without retaining a checker, a syntax tree or IR.
internal enum NativeKind
{
    Void, Number, String, Boolean, Object, Handle, Record, Array, Tuple, Dictionary, Union, Optional, Nullable, Map,
}

internal sealed record NativeValue(NativeKind Kind)
{
    internal NativeName Id { get; init; }
    internal ImmutableArray<object> Literals { get; init; } = [];
    internal ImmutableArray<NativeValue> Parts { get; init; } = [];
    internal bool Absent => Kind is NativeKind.Optional or NativeKind.Nullable;
    internal bool Scalar => Kind is NativeKind.Number or NativeKind.String or NativeKind.Boolean;
    internal bool Matches(NativeValue other) => Kind == other.Kind && Id == other.Id &&
        Literals.SequenceEqual(other.Literals) && Parts.Length == other.Parts.Length &&
        Parts.Zip(other.Parts).All(pair => pair.First.Matches(pair.Second));
    internal NativeValue Element => Parts[0];
    internal static readonly NativeValue Void = new(NativeKind.Void);
    internal static NativeValue Handle(NativeName id) => new(NativeKind.Handle) { Id = id };
    internal static NativeValue Of(NativeKind kind, NativeValue element) => new(kind) { Parts = [element] };
}
