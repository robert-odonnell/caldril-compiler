using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Why a type with an index signature is not a dictionary of the profile.
internal enum DictionaryFault { None, Key, Behavior, ReadonlyName, NarrowName, NarrowPattern, MixedReadonly, NameForm }

// Dictionary types (TypeScript profile, TS-RECORD-001). A dictionary is one table of strings, so it holds all its values as
// one type, also where its named properties and its key patterns have types of their own. A read of such a key gives the
// key's own type. That is right only while nothing writes another value there, so:
// - in a dictionary that is written, two keys that one write can reach have one type;
// - a dictionary under a readonly type does not become one that is written.
internal sealed partial class Checker
{
    // The dictionary that a type is: its index signature, at the type that all its values are held as. An interface of the
    // host is none: the host holds its entries (Relater.Profile.cs, HoldsEntries).
    internal IndexInfo? GetDictionaryIndex(Type type)
    {
        if (IndexOfTextNames(type) is { } named)
            return named;   // MappedDictionaries.cs
        if (IsNativeInterfaceType(type) || !HasDeclaredIndexSignature(type) && !IsMappedDictionary(type) && !IsProgramMapOfDictionary(type) && !IsRenamedDictionary(type) || DictionaryFaultOf(type).Fault != DictionaryFault.None)
            return null;
        var infos = GetIndexInfosOf(type);
        return infos is [var only] && only.KeyType == StringType ? only
            : new IndexInfo(StringType, DictionaryStorage(type, infos), infos[0].IsReadonly, infos[0].Declaration);
    }

    // TypeScript makes sure that a `string` signature takes the types of all other keys.
    private Type DictionaryStorage(Type type, IReadOnlyList<IndexInfo> infos) =>
        infos.FirstOrDefault(info => info.KeyType == StringType)?.ValueType ??
        GetUnionType([.. infos.Select(static info => info.ValueType), .. GetPropertiesOf(type).Select(GetNonMissingTypeOfSymbol)]);

    // `Record<string, T>` and ``Record<`id-${string}`, T>``, Readonly of a dictionary, which is the same one and not written, and
    // Partial of one, whose values can be undefined.
    private bool IsMappedDictionary(Type type) =>
        (type.ObjectFlags & ObjectFlags.Mapped) != 0 && type.AsMappedType().Declaration is { } declaration &&
        declaration.Parent?.Symbol() is { } alias && alias == GetGlobalSymbol(alias.Name, SymbolFlags.TypeAlias) &&
        (declaration.Parent?.Name()?.Text == "Record" || declaration.Parent?.Name()?.Text is "Readonly" or "Partial" && GetDictionaryIndex(GetModifiersTypeFromMappedType(type)) is not null) &&
        GetIndexInfosOf(type).Count != 0;

    // Each language program binds its own library. Match that program's
    // ReadonlyMap, including aliases, never a user declaration of its name.
    internal bool IsReadonlyMap(Type type) =>
        (type.ObjectFlags & ObjectFlags.Reference) != 0 && type.Target()?.Symbol is { Name: "ReadonlyMap" } symbol &&
        symbol == GetGlobalSymbol(symbol.Name, SymbolFlags.Interface);

    // What is wrong, and the name of the property or the text of the key pattern that it is about.
    internal (DictionaryFault Fault, string At) DictionaryFaultOf(Type type)
    {
        var infos = GetIndexInfosOf(type);
        if (infos.Any(info => info.KeyType != StringType && (info.KeyType.Flags & (TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) == 0))
            return (DictionaryFault.Key, "");
        var properties = GetPropertiesOf(type);
        if (properties.Any(static property => (property.Flags & SymbolFlags.Method) != 0) ||
            GetSignaturesOfType(type, SignatureKind.Call).Count != 0 || GetSignaturesOfType(type, SignatureKind.Construct).Count != 0)
            return (DictionaryFault.Behavior, "");
        if ((type.ObjectFlags & ObjectFlags.Mapped) == 0 && properties.FirstOrDefault(static property =>
            property.ValueDeclaration is not { Kind: Kind.PropertySignature or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } declaration || declaration.Name()?.Kind is not (Kind.Identifier or Kind.StringLiteral)) is { } odd)
            return (DictionaryFault.NameForm, odd.Name);
        if (infos.Any(static info => info.IsReadonly))
            return infos.FirstOrDefault(static info => !info.IsReadonly) is { } written ? (DictionaryFault.MixedReadonly, TypeToString(written.KeyType)) : default;
        foreach (var property in properties)
        {
            var reached = infos.Where(info => IsApplicableIndexType(GetStringLiteralType(property.Name), info.KeyType)).ToList();
            if (reached.Count != 0 && IsReadonlySymbol(property))
                return (DictionaryFault.ReadonlyName, property.Name);
            if (reached.Any(info => !IsTypeIdenticalTo(GetNonMissingTypeOfSymbol(property), info.ValueType)))
                return (DictionaryFault.NarrowName, property.Name);
        }
        for (var first = 0; first < infos.Count; first++)
            for (var second = first + 1; second < infos.Count; second++)
                if (MayShareKey(infos[first].KeyType, infos[second].KeyType) && !IsTypeIdenticalTo(infos[first].ValueType, infos[second].ValueType))
                    return (DictionaryFault.NarrowPattern, TypeToString(infos[first].KeyType == StringType ? infos[second].KeyType : infos[first].KeyType));
        return default;
    }

    // Whether one string can be a key of both. Two patterns are known to be apart where their texts start or end differently.
    private static bool MayShareKey(Type left, Type right) =>
        left is not TemplateLiteralType { Texts: var a } || right is not TemplateLiteralType { Texts: var b } ||
        (a[0].StartsWith(b[0], StringComparison.Ordinal) || b[0].StartsWith(a[0], StringComparison.Ordinal)) &&
        (a[^1].EndsWith(b[^1], StringComparison.Ordinal) || b[^1].EndsWith(a[^1], StringComparison.Ordinal));

    // spec: TS-RECORD-001. In an object literal TypeScript can discard an
    // index signature from a spread or miss a collision between a computed
    // key and a named entry. Only the last write to each key survives.
    internal Node? IncompatibleDictionaryEntry(Node literal)
    {
        if (literal.PropertiesList is not { } entries ||
            !entries.Exists(static entry => entry.Kind == Kind.SpreadAssignment || entry.NameSlot?.Kind == Kind.ComputedPropertyName) ||
            GetContextualTypeOf(literal) is not { } context) return null;
        var target = GetNonNullableType(context);
        if (GetDictionaryIndex(target) == null) return null;
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.Kind == Kind.SpreadAssignment)
            {
                foreach (var source in GetTypeAtLocation(entry.ExpressionSlot!).Distributed())
                    foreach (var index in GetIndexInfosOf(source))
                        if (!Fits(index.KeyType, index.ValueType, source)) return entry;
            }
            else if (entry.NameSlot is { Kind: Kind.ComputedPropertyName, ExpressionSlot: { } key } && entry.InitializerSlot is { } value)
            {
                var name = GetTypeAtLocation(key);
                if (!Fits(name, GetTypeAtLocation(value), null)) return entry;
                if ((name.Flags & TypeFlags.StringLiteral) != 0) replaced.Add(GetStringLiteralValue(name));
            }
            else if (entry.NameSlot is { } known) replaced.Add(known.Text);
        }
        return null;

        bool Fits(Type key, Type value, Type? spread)
        {
            foreach (var index in GetIndexInfosOf(target))
                if (((key.Flags & TypeFlags.StringLiteral) != 0 ? IsApplicableIndexType(key, index.KeyType) : MayShareKey(key, index.KeyType)) &&
                    !IsTypeAssignableTo(value, index.ValueType)) return false;
            foreach (var property in GetPropertiesOf(target))
            {
                if (replaced.Contains(property.Name) || !IsTypeAssignableTo(GetStringLiteralType(property.Name), key)) continue;
                var actual = spread != null && GetPropertyOfType(spread, property.Name) is { } own ? GetTypeOfSymbol(own) : value;
                if (!IsTypeAssignableTo(actual, GetTypeOfSymbol(property))) return false;
            }
            return true;
        }
    }

    // Whether every string is a key of the dictionary, and has one type.
    internal bool HasOneEntryType(Type dictionary) => GetDictionaryIndex(dictionary) is { } index && GetIndexInfosOf(dictionary) is var infos &&
        infos.Any(info => info.KeyType == StringType) && infos.All(info => IsTypeIdenticalTo(info.ValueType, index.ValueType)) &&
        GetPropertiesOf(dictionary).All(property => IsTypeIdenticalTo(GetNonMissingTypeOfSymbol(property), index.ValueType));

    // The profile's relation of two dictionaries, beside TypeScript's.
    private Ternary DictionaryRelatedTo(Relater relater, Type source, Type target)
    {
        if (source == target || GetDictionaryIndex(target) is not { } wanted || GetDictionaryIndex(source) is not { } held)
            return Ternary.True;
        // A literal is made as the dictionary of its place. The type of a variable that holds one is widened.
        if ((source.ObjectFlags & ObjectFlags.ObjectLiteral) != 0 && IsLiteralDictionary(source) && HasOneEntryType(target))
            return Ternary.True;
        // What is written through the target would be read through the source.
        if (!wanted.IsReadonly)
            return !held.IsReadonly && (HasOneEntryType(source) && HasOneEntryType(target) || HasSameEntries(source, target)) ? Ternary.True : Ternary.False;
        var result = Ternary.True;
        // A key that the source does not name can be there all the same, with any value that the source takes for it.
        foreach (var property in GetPropertiesOf(target))
            if (GetPropertiesOf(source).All(own => own.Name != property.Name) && !IsTypeIdenticalTo(GetNonMissingTypeOfSymbol(property), wanted.ValueType))
                result &= GetApplicableIndexInfo(source, GetStringLiteralType(property.Name)) is { } any
                    ? relater.IsRelatedTo(any.ValueType, GetTypeOfSymbol(property), RecursionFlags.Both, false) : Ternary.False;
        foreach (var info in GetIndexInfosOf(target))
            if (!IsTypeIdenticalTo(info.ValueType, wanted.ValueType))
            {
                if (GetApplicableIndexInfo(source, info.KeyType) is not { } any)
                    return Ternary.False;
                result &= relater.IsRelatedTo(any.ValueType, info.ValueType, RecursionFlags.Both, false);
                foreach (var own in GetPropertiesOf(source))
                    if (IsApplicableIndexType(GetStringLiteralType(own.Name), info.KeyType))
                        result &= relater.IsRelatedTo(GetNonMissingTypeOfSymbol(own), info.ValueType, RecursionFlags.Both, false);
            }
        return result;
    }

    private bool HasSameEntries(Type source, Type target)
    {
        var (own, wanted) = (GetPropertiesOf(source), GetPropertiesOf(target));
        var (signatures, others) = (GetIndexInfosOf(source), GetIndexInfosOf(target));
        return own.Count == wanted.Count && signatures.Count == others.Count &&
            own.All(property => wanted.FirstOrDefault(other => other.Name == property.Name) is { } same && IsTypeIdenticalTo(GetTypeOfSymbol(property), GetTypeOfSymbol(same))) &&
            signatures.All(info => others.Any(other => IsTypeIdenticalTo(info.KeyType, other.KeyType) && IsTypeIdenticalTo(info.ValueType, other.ValueType)));
    }
}
