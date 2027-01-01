using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

// Profile §8.3. The symbol a module's default export is: `DefaultExportSymbol(assignment)`.
// The TypeScript binder classifies `export default a.b` and `export default undefined` as
// aliases of what they name. In Caldril the property read (possibly a getter) runs once, when the
// module is initialized, and its result is one of the module's fields; undefined is a value. Such
// an export has a symbol of its own, which stands for the field. `export default size` of a variable
// that may be assigned later is one too: the default export keeps the value it had at that statement
// (TS-MODULE-010(2)). Any other is the binder's, and so is a class named through a namespace: a class
// is code, not a field.
//
// The checker's own resolution never sees the field's symbol, so TypeScript's types and errors
// are those of the alias.
internal sealed class DefaultExportSymbol(Checker checker)
{
    private readonly Dictionary<Node, Symbol> symbols = new(ReferenceEqualityComparer.Instance);

    internal Symbol Of(Node assignment)
    {
        if (symbols.TryGetValue(assignment, out var known)) return known;
        var alias = checker.GetSymbolOfDeclaration(assignment)!;
        return symbols[assignment] = IsValue(alias) && IsStored(assignment.Expression()!, checker.ResolveAlias(alias))
            ? new Symbol(SymbolFlags.Property, alias.Name)
            {
                Declarations = [assignment],
                ValueDeclaration = assignment,
                Parent = alias.Parent,
            }
            : alias;
    }

    private static bool IsStored(Node expression, Symbol target) =>
        expression is { Kind: Kind.Identifier, Text: not "undefined" }
            ? (target.Flags & SymbolFlags.Variable) != 0 && !Checker.IsConstantVariable(target)
            : (target.Flags & SymbolFlags.Class) == 0;

    // Whether the export may be a field although the binder made it an alias.
    internal static bool IsValue(Symbol symbol) =>
        symbol is { Flags: SymbolFlags.Alias, Declarations: [{ Kind: Kind.ExportAssignment } assignment] } &&
        assignment.Expression() is { Kind: Kind.PropertyAccessExpression or Kind.Identifier };
}

// The questions about aliases whose answer is a field where a default export is one. `value` gives
// the symbol of an `export default <expression>` statement; without it an alias is an alias, as it
// always is to the checker itself.
internal sealed class DefaultExports(Checker checker, Func<Node, Symbol>? value)
{
    internal Symbol? DefaultExportOf(Node assignment) =>
        checker.GetSymbolOfDeclaration(assignment) is { } symbol ? ValueOf(symbol) ?? symbol : null;

    // As Checker.ResolveAliasOf; the first field that the alias leads to stands for a value.
    internal Symbol? ResolveAliasOf(Symbol alias, SymbolFlags meaning) =>
        value is not null && (alias.Flags & meaning) == 0 && (meaning is SymbolFlags.None or SymbolFlags.Value) && ValueThrough(alias) is { } field
            ? field : checker.ResolveAliasOf(alias, meaning);

    // The field an exported alias stands for, or null where it is an alias.
    private Symbol? ValueOf(Symbol alias) =>
        value is not null && DefaultExportSymbol.IsValue(alias) && value(alias.Declarations![0]) is var symbol && symbol != alias ? symbol : null;

    private Symbol? ValueThrough(Symbol alias)
    {
        HashSet<Symbol> visited = [];
        for (var next = alias; next is not null && (next.Flags & SymbolFlags.Alias) != 0 && visited.Add(next); next = checker.GetMergedSymbol(checker.GetImmediateAliasedSymbolOf(next)))
        {
            if (ValueOf(next) is { } field)
                return field;
        }
        return null;
    }
}
