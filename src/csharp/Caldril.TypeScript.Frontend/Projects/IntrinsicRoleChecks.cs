using Caldril.TypeScript.Frontend.Findings;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Projects;

// Profile section 8.6, "Roles"; VM-LOAD-009(6). An exported class or interface states a role with
// the documentation tag `@intrinsic role(Name)`, the spelling Caldril source has for it. A TypeScript
// class can have the shape of the byte buffer and view roles, of Map and of Providers, and an
// interface that of Capability.
internal static class IntrinsicRoleChecks
{
    internal static ExportedIntrinsicTypeRole Role(Node declaration) =>
        MarkerTags.DeclaredRole(declaration) is { } name && Enum.TryParse<ExportedIntrinsicTypeRole>(name, out var role) &&
        role.ToString() == name && (declaration.Kind == Kind.InterfaceDeclaration
            ? role == ExportedIntrinsicTypeRole.Capability
            : IntrinsicRoleShapes.IsByteStorage(role) || role is ExportedIntrinsicTypeRole.Map or ExportedIntrinsicTypeRole.Providers)
            ? role : ExportedIntrinsicTypeRole.Ordinary;

    internal static void Check(ProjectLayout layout, Checker types, SourceSpans spans, DiagnosticBag diagnostics,
        Action<string, string, ExportedIntrinsicTypeRole>? record = null)
    {
        var declared = new Dictionary<ExportedIntrinsicTypeRole, string>();
        foreach (var file in layout.Files)
        foreach (var statement in file.File.Statements())
        {
            if (statement.Kind is not (Kind.ClassDeclaration or Kind.InterfaceDeclaration) || MarkerTags.DeclaredRole(statement) is not { } name)
                continue;
            void Refuse(string message) => spans.Error(diagnostics, statement, message, Refusals.DeclaredIntrinsicRole);
            var isInterface = statement.Kind == Kind.InterfaceDeclaration;
            var role = Role(statement);
            if (role == ExportedIntrinsicTypeRole.Ordinary)
            {
                Refuse(isInterface
                    ? $"'{name}' is not a role a TypeScript interface can declare: name Capability, as in '@intrinsic role(Capability)'."
                    : $"'{name}' is not a role a TypeScript class can declare: name Map, Providers, or a byte buffer or view, as in '@intrinsic role(Uint8Array)'.");
                continue;
            }
            if (!HasSyntacticModifier(statement, ModifierFlags.Export))
                Refuse($"The role {role} is for an exported declaration, which other modules find it by.");
            else if (isInterface && (statement.TypeParameters().Count != 1 || statement.Members().Count != 0 || statement.HeritageClausesList is { Count: > 0 } ||
                statement.Symbol() is not { Declarations.Count: 1 }))
                Refuse($"The role {role} requires an interface with one type parameter, no members and no base, declared once.");
            else if (IntrinsicRoleShapes.IsByteStorage(role) &&
                (statement.TypeParameters().Count != 0 || statement.Members().Count != 0 || statement.HeritageClausesList is { Count: > 0 } ||
                HasSyntacticModifier(statement, ModifierFlags.Abstract)))
                Refuse($"The role {role} requires a class with no members, type parameters, base or interfaces.");
            else if (role == ExportedIntrinsicTypeRole.Map && !IsMap(statement, types))
                Refuse("The role Map requires a class of two type parameters K and V and no base, with the fields entries: (E<K, V> | undefined)[], hashes: number[], order: number[], " +
                    "live: boolean[], slots: number[], used: number, size: number and next: number, where E is a class with the fields key: K and value: V.");
            else if (role == ExportedIntrinsicTypeRole.Providers && !IsProviders(statement, types))
                Refuse("The role Providers requires a class of one type parameter T and no base, with the methods count(): number and at(index: number): P<T>, where P is a generic class.");
            else if (!declared.TryAdd(role, statement.Name()?.Text ?? ""))
                Refuse($"'{declared[role]}' already has the role {role}, which a module gives to one type.");
            else if (ProjectExports.PublishedName(statement) is { } published)
                record?.Invoke(file.File.FileName, published, role);
            else
                Refuse($"The role {role} requires a named declaration.");
        }
    }

    // TS-ROLE-002(5). What IntrinsicRoleShapes.Problem asks of the module's type, which a program
    // that no module imports does not have.
    private static bool IsMap(Node @class, Checker types)
    {
        return IsRoot(@class, 2) &&
            Element("entries") is UnionType nullable && types.GetNonNullableType(nullable) is TypeReference entry &&
            AreParametersOf(@class, types.GetTypeArguments(entry)) && entry.Symbol?.ValueDeclaration is { Kind: Kind.ClassDeclaration } written &&
            Field(written, "key") is TypeParameter key && Field(written, "value") is TypeParameter value &&
            AreParametersOf(written, [key, value]) &&
            Element("hashes") == types.NumberType && Element("order") == types.NumberType && Element("slots") == types.NumberType &&
            Element("live") == types.BooleanType &&
            IsNumber("used") && IsNumber("size") && IsNumber("next");

        bool IsNumber(string name) => Field(@class, name) == types.NumberType;

        Type? Element(string name) => Field(@class, name) is { } array && types.IsMutableArrayOrTuple(array)
            ? types.GetElementTypeOfArrayType(array) : null;

        Type? Field(Node declaration, string name) =>
            declaration.Symbol()?.Members?.Get(name) is { ValueDeclaration.Kind: Kind.PropertyDeclaration or Kind.Parameter } field ? types.GetTypeOfSymbol(field) : null;
    }

    private static bool IsProviders(Node @class, Checker types)
    {
        return IsRoot(@class, 1) &&
            Method("count") is { Parameters: [] } count && types.GetReturnTypeOfSignature(count) == types.NumberType &&
            Method("at") is { Parameters: [var index] } at && types.GetTypeOfSymbol(index) == types.NumberType &&
            types.GetReturnTypeOfSignature(at) is TypeReference { Symbol.ValueDeclaration.Kind: Kind.ClassDeclaration } given &&
            AreParametersOf(@class, types.GetTypeArguments(given));

        Signature? Method(string name) =>
            @class.Symbol()?.Members?.Get(name) is { ValueDeclaration: { Kind: Kind.MethodDeclaration } method } && method.TypeParameters().Count == 0
                ? types.GetSignatureFromDeclarationOf(method) : null;
    }

    private static bool IsRoot(Node @class, int arity) => @class.TypeParameters().Count == arity && @class.HeritageClausesList?.Any(static clause => clause.OperatorKind == Kind.ExtendsKeyword) != true;

    private static bool AreParametersOf(Node @class, IReadOnlyList<Type> arguments) =>
        @class.TypeParameters().Select(static parameter => parameter.Symbol()).SequenceEqual(arguments.Select(static argument => (argument as TypeParameter)?.Symbol));
}
