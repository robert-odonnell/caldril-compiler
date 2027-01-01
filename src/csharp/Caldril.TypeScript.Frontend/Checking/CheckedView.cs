using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

// Read-only access to the language checker for declaration publication and
// source inspection. Default export expressions have their own value symbols.
internal sealed class CheckedView(Checker checker, Func<Node, Symbol>? defaultExport = null)
{
    private readonly DefaultExports defaultExports = new(checker, defaultExport);
    internal object? GetEnumMemberValueOf(Node member) => checker.GetEnumMemberValueOf(member);
    internal Symbol? GetSymbolAtLocationOf(Node node) => checker.GetSymbolAtLocationOf(node);
    internal Symbol? ResolveAliasOf(Symbol alias, SymbolFlags meaning = SymbolFlags.Value) => defaultExports.ResolveAliasOf(alias, meaning);
    internal SymbolTable GetExportsOfModuleOf(Symbol moduleSymbol) => checker.GetExportsOfModuleOf(moduleSymbol);

    // The symbol of an `export default <expression>` statement (Profile/DefaultExportValues.cs).
    internal Symbol? DefaultExportOf(Node assignment) => defaultExports.DefaultExportOf(assignment);
    internal Type GetTypeAtLocation(Node node) => checker.GetTypeAtLocation(node);

    internal Type GetTypeFromTypeNode(Node node) => checker.GetTypeFromTypeNode(node);
    internal Type GetTypeOfSymbol(Symbol symbol) => checker.GetTypeOfSymbol(symbol);
    internal Type GetNonMissingTypeOfSymbol(Symbol symbol) => checker.GetNonMissingTypeOfSymbol(symbol);
    internal Type GetDeclaredTypeOfSymbol(Symbol symbol) => checker.GetDeclaredTypeOfSymbol(symbol);

    // spec: CMP-HIL-004(4). Use the same body evidence for local and published signatures.
    internal bool ShowsPredicate(Node declaration) => checker.ShowsPredicate(declaration);
    internal bool GivesAsMuch(Node overload) => checker.GivesAsMuch(overload);
    internal bool KeepsArrays(Symbol binder) => checker.KeepsArrays(binder);
    internal Signature GetSignatureFromDeclarationOf(Node declaration) => checker.GetSignatureFromDeclarationOf(declaration);
    internal Type GetReturnTypeOfSignature(Signature signature) => checker.GetReturnTypeOfSignature(signature);
    internal IReadOnlyList<Type> GetBaseTypesOf(Type type) => checker.GetBaseTypesOf(type);
    internal IReadOnlyList<Symbol> GetPropertiesOf(Type type) => checker.GetPropertiesOf(type);
    internal bool IsErrorType(Type type) => checker.IsErrorType(type);
    internal bool WidensAsLiteral(Type type) => checker.WidensAsLiteral(type);
    internal bool IsTypeIdenticalTo(Type source, Type target) => checker.IsTypeIdenticalTo(source, target);
    internal bool IsDeclarationTypeIdenticalTo(Type source, Type target) => checker.IsDeclarationTypeIdenticalTo(source, target);

    // The annotation that writes the type at the destination, or the reason there is none.
    internal (string Text, string? Refusal) AnnotationText(Type type, Node destination, Func<Symbol, SymbolFlags, string?>? publish = null) =>
        checker.AnnotationText(type, destination, publish);
    internal bool TryKnownRegex(Node expression, out string flags) => checker.TryKnownRegex(expression, out flags);
}
