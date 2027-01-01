using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // Profile section 5. The checker flattens boolean to its two regular
    // literals. Compare both recursive edges by identity, without expanding
    // the union or using assignability (which permits extra properties).
    internal bool IsProfileJsonValue(Type type)
    {
        if (ReferenceEquals(type.Alias?.Symbol, RuntimeSymbols.Instance.JsonValue))
            return true;
        if (type is not UnionType || type.Alias is not { TypeArguments: null or { Count: 0 } })
            return false;
        var members = type.Types();
        if (members.Count != 7 || !members.Contains(NullType) || !members.Contains(NumberType) ||
            !members.Contains(StringType) || !members.Contains(regularTrueType) || !members.Contains(regularFalseType))
            return false;
        var array = false;
        var dictionary = false;
        foreach (var member in members)
        {
            if (IsArrayType(member))
                array = !IsReadonlyArrayType(member) && GetTypeArguments(member) is [var element] && element == type;
            else if ((member.Flags & TypeFlags.Object) != 0 && GetPropertiesOf(member).Count == 0 && GetIndexInfosOf(member) is [{ KeyType: var key }] && key == StringType &&
                GetDictionaryIndex(member) is { IsReadonly: false } index && (index.ValueType == type || AddsOnlyUndefined(index.ValueType, type)))
                dictionary = true;
        }
        return array && dictionary;
    }

    // A program's own JSON type and JsonValue, or two such types. Their objects declare their members with
    // or without undefined, but no JSON object holds one: storing undefined removes the member. So
    // they have the same values, and what is written through one is read through the other.
    private bool AreProfileJsonValues(Type source, Type target) => IsProfileJsonValue(source) && IsProfileJsonValue(target);

    private bool AddsOnlyUndefined(Type type, Type value) =>
        (type.Flags & TypeFlags.Union) != 0 && type.Types() is var members && members.Count == value.Types().Count + 1 &&
        members.Contains(UndefinedType) && value.Types().All(members.Contains);

    // The value type of a JSON object's members: JsonValue, or JsonValue | undefined, which a
    // missing member reads as. Undefined is not a JsonValue, so an array has no such element.
    internal bool IsProfileJsonMember(Type type) => IsProfileJsonValue(type) ||
        (type.Flags & TypeFlags.Union) != 0 && type.Types().FirstOrDefault(IsArrayType) is { } array &&
        GetTypeArguments(array) is [var value] && IsProfileJsonValue(value) && AddsOnlyUndefined(type, value);
}
