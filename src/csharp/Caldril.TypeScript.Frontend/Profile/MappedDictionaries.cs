using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// A mapped type that the program declares over the keys of a dictionary, as `{ [K in keyof E]: E[K][] }` where E is a
// `Record<string, number>`. It has the keys that its values are stored under, so it is a dictionary itself.
internal sealed partial class Checker
{
    // spec: TS-ASSIGN-024(31)
    private bool IsProgramMapOfDictionary(Type type) =>
        (type.ObjectFlags & ObjectFlags.Mapped) != 0 && type.AsMappedType().Declaration is { NameTypeSlot: null } declaration &&
        GetSourceFileOfNode(declaration) != Library.ProfileLibrary.Instance.File && GetIndexInfosOf(type).Count != 0 &&
        (declaration.TypeParameterSlot?.ConstraintSlot is { Kind: Kind.TypeOperator, OperatorKind: Kind.KeyOfKeyword }
            ? IsOneDictionary(GetModifiersTypeFromMappedType(type)) : !IsGenericMappedType(type) && IsOfNamesOfDictionary(declaration));

    // A dictionary, or one beside object types of no members: `Record<string, T> & {}`.
    // spec: TS-ASSIGN-024(71)
    private bool IsOneDictionary(Type type) => (type.Flags & TypeFlags.Intersection) == 0 ? GetDictionaryIndex(type) is not null :
        type.Types().Count(member => GetDictionaryIndex(member) is not null) == 1 &&
        type.Types().All(member => GetDictionaryIndex(member) is not null || (member.Flags & TypeFlags.Object) != 0 && GetPropertiesOf(member).Count == 0 && GetIndexInfosOf(member).Count == 0 &&
            GetSignaturesOfType(member, SignatureKind.Call).Count == 0 && GetSignaturesOfType(member, SignatureKind.Construct).Count == 0);

    // `[K in Exclude<keyof T, N>]`: names that are chosen from those of a type.
    // spec: TS-ASSIGN-024(71)
    private static bool IsOfNamesOfDictionary(Node declaration) =>
        declaration.TypeParameterSlot?.ConstraintSlot is { Kind: Kind.TypeReference } chosen && chosen.TypeArguments() is [{ Kind: Kind.TypeOperator, OperatorKind: Kind.KeyOfKeyword }, ..];

    // Names after 'as' that may be any string of a kind.
    // spec: TS-ASSIGN-025(9)
    private bool IsRenamedDictionary(Type type) =>
        (type.ObjectFlags & ObjectFlags.Mapped) != 0 && type.AsMappedType().Declaration is { NameTypeSlot: not null } declaration &&
        GetSourceFileOfNode(declaration) != Library.ProfileLibrary.Instance.File && !IsGenericMappedType(type) && GetIndexInfosOf(type).Count != 0 &&
        GetPropertiesOf(type).All(static property => !property.Name.StartsWith(InternalSymbolName.Prefix + "@", StringComparison.Ordinal));

    // `{ readonly [K in Names<P>]: string }`, where Names<P> takes the names out of the text P. Code that is generic in P does not
    // know the names, so the object is a dictionary there, and it is the same one where P is known and its members are read by name.
    // What the values are must not depend on the name.
    private readonly Dictionary<Node, bool> namedByText = [];

    // spec: TS-ASSIGN-024(44)
    private IndexInfo? IndexOfTextNames(Type type)
    {
        if ((type.ObjectFlags & ObjectFlags.Mapped) == 0 || type.AsMappedType().Declaration is not { NameTypeSlot: null } declaration)
            return null;
        if (!namedByText.TryGetValue(declaration, out var isNamed))
            namedByText[declaration] = isNamed = GetSourceFileOfNode(declaration) != Library.ProfileLibrary.Instance.File && declaration.Type() is { } value &&
                GetConstraintOfTypeParameter(GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(declaration.TypeParameterSlot!)!)) is { } names && TakesNamesFromText(names) &&
                GetTypeFromTypeNode(value) is var held && InstantiateType(held, new SimpleTypeMapper(GetTypeParameterFromMappedType(type), StringType)) == held;
        if (!isNamed)
            return null;
        return new IndexInfo(StringType, GetTemplateTypeFromMappedType(type), (GetMappedTypeModifiers(type) & MappedTypeModifiers.IncludeReadonly) != 0, declaration);
    }

    private bool TakesNamesFromText(Type names) => names switch
    {
        ConditionalType { CheckType: TypeParameter text } => IsText(text),
        TemplateLiteralType template => template.TypeList.Any(part => part is TypeParameter text && IsText(text)),
        _ => false,
    };

    private bool IsText(TypeParameter parameter) => GetConstraintOfTypeParameter(parameter) is { } bound && (bound.Flags & TypeFlags.StringLike) != 0;
}
