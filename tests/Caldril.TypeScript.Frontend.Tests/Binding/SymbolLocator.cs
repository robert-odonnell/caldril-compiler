// Ported in part from microsoft/TypeScript (revision 502a981):
//   tsc/internal/checker/checker.go: getSymbolAtLocation and
//     getSymbolOfNameOrPropertyAccessExpression (their identifier paths),
//     getSymbolOfPartOfRightHandSideOfImportEquals (identifiers), resolveEntityName
//     (identifiers), getSymbol (the lookup the checker gives the name resolver);
//   tsc/internal/checker/utilities.go: isTypeReferenceIdentifier,
//     isInNameOfExpressionWithTypeArgumentsOrHeritageTypeReference;
//   tsc/internal/checker/symbolaccessibility.go: someSymbolTableInScope and the direct-name
//     case of trySymbolTable, isPropertyOrMethodDeclarationSymbol (for symbol display);
//   tsc/internal/testutil/tsbaseline/type_symbol_baseline.go: the walk (forEachASTNode,
//     visitNode) and the Symbol(...) rendering (writeTypeOrSymbol).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#, reduced to what a binder and a lexical name resolver can
// answer. Everything that needs types (property access, members found through types,
// contextual types, binding-pattern properties, alias targets, the lib) is classified as
// NeedsChecker instead of answered. symbolToString is approximated: a qualified name is
// the parent chain up to a symbol accessible by name from the location, which is
// getAccessibleSymbolChain without aliases.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

internal enum LocatorOutcome
{
    // A declaration name: the binder's symbol for the declaration.
    Declared,
    // A reference resolved by the lexical name resolver.
    Resolved,
    // A reference the lexical name resolver did not find (a global from the lib, or unresolved).
    Unresolved,
    // Needs the checker; the reason says why.
    NeedsChecker,
    // Never has a symbol in a baseline (labels).
    NoSymbol,
}

internal sealed record Located(Node Node, LocatorOutcome Outcome, Symbol? Symbol, string Reason);

internal sealed class SymbolLocator
{
    private readonly SourceFile file;
    private readonly Caldril.TypeScript.Frontend.Checking.Checker? checker;
    private readonly NameResolver resolver;
    private readonly SymbolTable globals;
    private readonly int[] lineStarts;

    public SymbolLocator(SourceFile file, Caldril.TypeScript.Frontend.Checking.Checker? checker = null)
    {
        this.file = file;
        this.checker = checker;
        // The checker merges every script's locals into the globals (mergeSymbolTable in
        // initializeTypeChecker); without the lib, a script's own locals are all there is.
        globals = IsExternalOrCommonJSModule(file) ? new SymbolTable() : file.Locals() ?? new SymbolTable();
        resolver = new NameResolver { Globals = globals, Lookup = GetSymbol };
        var starts = new List<int> { 0 };
        for (var index = 0; index < file.SourceText.Length; index++)
        {
            if (file.SourceText[index] == '\n')
                starts.Add(index + 1);
        }
        lineStarts = [.. starts];
    }

    // checker.getSymbol: the symbol if its flags meet the meaning; an alias is accepted for
    // any meaning, as the checker does when the alias target cannot be resolved (one file).
    private static Symbol? GetSymbol(SymbolTable symbols, string name, SymbolFlags meaning)
    {
        if ((meaning & SymbolFlags.All) != 0 && symbols.Get(name) is { } symbol)
        {
            if ((symbol.Flags & meaning) != 0)
                return symbol;
            if ((symbol.Flags & SymbolFlags.Alias) != 0)
                return symbol;
        }
        return null;
    }

    // type_symbol_baseline.go forEachASTNode: preorder over ForEachChild.
    public static IEnumerable<Node> Preorder(Node root)
    {
        var work = new Stack<Node>();
        work.Push(root);
        while (work.Count > 0)
        {
            var node = work.Pop();
            yield return node;
            for (var index = node.Children.Count - 1; index >= 0; index--)
                work.Push(node.Children[index]);
        }
    }

    public Located Locate(Node node)
    {
        var parent = node.Parent!;
        if (IsLabel(node))
            return new(node, LocatorOutcome.NoSymbol, null, "label");
        if (node.Kind is not (Kind.Identifier or Kind.PrivateIdentifier))
        {
            // A literal declaration name, or a literal in a computed declaration name
            // (IsLiteralComputedPropertyDeclarationName): the declaration's symbol.
            if (parent.Kind == Kind.ComputedPropertyName)
                return new(node, LocatorOutcome.Declared, parent.Parent!.Symbol(), "literal computed declaration name");
            return new(node, LocatorOutcome.Declared, parent.Symbol(), "literal declaration name");
        }
        if (node.Text == "this" && IsPartOfTypeQuery(node))
            return new(node, LocatorOutcome.NeedsChecker, null, "this in a type query (this type)");
        if (IsDeclarationNameOrImportPropertyName(node))
        {
            if (IsImportOrExportSpecifier(parent) && parent.PropertyName() == node)
                return new(node, LocatorOutcome.NeedsChecker, null, "import/export property name (alias target)");
            return new(node, LocatorOutcome.Declared, parent.Symbol(), "declaration name");
        }
        if (IsPrivateIdentifier(node))
            return new(node, LocatorOutcome.NeedsChecker, null, "private name reference");
        if (IsBindingElement(parent) && IsObjectBindingPattern(parent.Parent) && parent.PropertyName() == node)
            return new(node, LocatorOutcome.NeedsChecker, null, "binding pattern property (type of the pattern)");
        if (IsRightSideOfQualifiedNameOrPropertyAccess(node))
            return new(node, LocatorOutcome.NeedsChecker, null, "member name (property access or qualified name)");
        if (parent.Kind == Kind.ExportAssignment)
            return new(node, LocatorOutcome.NeedsChecker, null, "export assignment (alias resolution)");

        // getSymbolOfNameOrPropertyAccessExpression
        if (IsInNameOfExpressionWithTypeArgumentsOrHeritageTypeReference(node))
        {
            SymbolFlags meaning;
            if (parent.Kind is Kind.ExpressionWithTypeArguments or Kind.TypeReference)
            {
                // A heritage element name may appear in type space, value space, or both;
                // ensure the meaning matches its context.
                meaning = IsPartOfTypeNode(node) ? SymbolFlags.Type : SymbolFlags.Value;
                // In a class 'extends' clause we are also looking for a value.
                if (IsExpressionWithTypeArgumentsInClassExtendsClause(parent))
                    meaning |= SymbolFlags.Value;
            }
            else
            {
                meaning = SymbolFlags.Namespace;
            }
            meaning |= SymbolFlags.Alias;
            if (IsEntityNameExpression(node) && Resolve(node, meaning) is { } heritageSymbol)
                return new(node, LocatorOutcome.Resolved, heritageSymbol, "heritage name");
        }
        if (IsExpressionNode(node))
        {
            return Resolve(node, SymbolFlags.Value) is { } valueSymbol
                ? new(node, LocatorOutcome.Resolved, valueSymbol, "value reference")
                : new(node, LocatorOutcome.Unresolved, null, "value reference");
        }
        if (IsTypeReferenceIdentifier(node))
        {
            var meaning = parent.Kind == Kind.TypeReference ? SymbolFlags.Type : SymbolFlags.Namespace;
            return Resolve(node, meaning) is { } typeSymbol
                ? new(node, LocatorOutcome.Resolved, typeSymbol, "type reference")
                : new(node, LocatorOutcome.Unresolved, null, "type reference");
        }
        if (parent.Kind == Kind.TypePredicate)
        {
            return Resolve(node, SymbolFlags.FunctionScopedVariable) is { } parameter
                ? new(node, LocatorOutcome.Resolved, parameter, "type predicate parameter")
                : new(node, LocatorOutcome.Unresolved, null, "type predicate parameter");
        }
        if (IsInRightSideOfImportEquals(node))
        {
            // getSymbolOfPartOfRightHandSideOfImportEquals: an identifier (the whole reference
            // or its leftmost name) is resolved as a namespace.
            return Resolve(node, SymbolFlags.Namespace) is { } namespaceSymbol
                ? new(node, LocatorOutcome.Resolved, namespaceSymbol, "import alias reference")
                : new(node, LocatorOutcome.Unresolved, null, "import alias reference");
        }
        return new(node, LocatorOutcome.NeedsChecker, null, "other identifier position (" + parent.Kind + ")");
    }

    private static bool IsInRightSideOfImportEquals(Node node)
    {
        while (node.Parent!.Kind == Kind.QualifiedName)
            node = node.Parent;
        return node.Parent.Kind == Kind.ImportEqualsDeclaration && node.Parent.ModuleSpecifierSlot == node;
    }

    private Symbol? Resolve(Node name, SymbolFlags meaning) => resolver.Resolve(name, name.Text, meaning, isUse: true, excludeGlobals: false);

    private static bool IsLabel(Node node) =>
        node.Parent is { } parent &&
        (parent.Kind == Kind.LabeledStatement && parent.LabelSlot == node ||
         parent.Kind is Kind.BreakStatement or Kind.ContinueStatement && parent.LabelSlot == node);

    private static bool IsTypeReferenceIdentifier(Node node)
    {
        while (node.Parent!.Kind == Kind.QualifiedName)
            node = node.Parent;
        return IsTypeReferenceNode(node.Parent);
    }

    private static bool IsInNameOfExpressionWithTypeArgumentsOrHeritageTypeReference(Node node)
    {
        while (node.Parent!.Kind is Kind.PropertyAccessExpression or Kind.QualifiedName)
            node = node.Parent;
        return node.Parent.Kind == Kind.ExpressionWithTypeArguments;   // IsNameOfHeritageClauseTypeReference: JSDoc only
    }

    // ---- rendering: Symbol(Qualified.name, Decl(file, line, col), ...) ----------------

    public string Render(Symbol symbol, Node location)
    {
        var text = new System.Text.StringBuilder("Symbol(");
        text.Append(InternalSymbolName.EscapeAll(SymbolToString(symbol, location.Parent!)));
        var count = 0;
        foreach (var declaration in symbol.Declarations ?? [])
        {
            if (count >= 5)
            {
                text.Append(" ... and ").Append(symbol.Declarations!.Count - count).Append(" more");
                break;
            }
            count++;
            var source = Utilities.GetSourceFileOfNode(declaration);
            if (source != file)
            {
                text.Append(", Decl(").Append(source.FileName).Append(", --, --)");
                continue;
            }
            var (line, character) = LineAndCharacter(declaration.Pos);
            text.Append(", Decl(").Append(file.FileName).Append(", ").Append(line).Append(", ").Append(character).Append(')');
        }
        return text.Append(')').ToString();
    }

    public (int Line, int Character) LineAndCharacter(int position)
    {
        var index = Array.BinarySearch(lineStarts, position);
        if (index < 0)
            index = ~index - 1;
        return (index, position - lineStarts[index]);
    }

    public int LineOf(int position) => LineAndCharacter(position).Line;

    // The chain written as an entity name: `.name` for an identifier, `[name]` otherwise
    // (a computed name keeps its own brackets).
    private string SymbolToString(Symbol symbol, Node enclosing)
    {
        var chain = SymbolChain(symbol, enclosing);
        var text = new System.Text.StringBuilder(NameOfSymbolAsWritten(chain[0]));
        foreach (var part in chain.Skip(1))
        {
            var name = NameOfSymbolAsWritten(part);
            if (name.StartsWith('['))
                text.Append(name);
            else if (IsIdentifierText(name))
                text.Append('.').Append(name);
            else
                text.Append('[').Append(name).Append(']');
        }
        return text.ToString();
    }

    private static bool IsIdentifierText(string name) =>
        name.Length > 0 && (char.IsLetter(name[0]) || name[0] is '_' or '$' or '#') &&
        name.Skip(1).All(static c => char.IsLetterOrDigit(c) || c is '_' or '$');

    // The literal declaration names the baseline walker visits (IsDeclarationName, or a
    // literal in a computed declaration name).
    public static bool IsLiteralDeclarationName(Node node) =>
        node.Kind is Kind.StringLiteral or Kind.NumericLiteral or Kind.NoSubstitutionTemplateLiteral &&
        node.Parent is { } parent &&
        (IsDeclarationName(node) || parent.Kind == Kind.ComputedPropertyName && parent.Parent is { } owner && IsDeclaration(owner));

    // getSymbolChain: the accessible chain, else the parent's chain plus the symbol. A type
    // or object literal parent and a source file's module symbol are never written.
    private List<Symbol> SymbolChain(Symbol symbol, Node enclosing)
    {
        if (!IsPropertyOrMethodDeclarationSymbol(symbol) && IsAccessibleByName(symbol, enclosing))
            return [symbol];
        var parent = symbol.Parent;
        if (parent is null || (parent.Flags & (SymbolFlags.TypeLiteral | SymbolFlags.ObjectLiteral)) != 0 ||
            parent.Declarations is [SourceFile, ..])
            return [symbol];
        var chain = SymbolChain(parent, enclosing);
        chain.Add(symbol);
        return chain;
    }

    private static bool IsPropertyOrMethodDeclarationSymbol(Symbol symbol) =>
        symbol.Declarations is { Count: > 0 } declarations &&
        declarations.All(static declaration => declaration.Kind is Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor);

    // someSymbolTableInScope with the direct-name case of trySymbolTable.
    private bool IsAccessibleByName(Symbol symbol, Node enclosing)
    {
        for (Node? location = enclosing; location is not null; location = location.Parent)
        {
            if (location.Locals() is { } locals && !IsGlobalSourceFile(location) && Matches(locals, symbol))
                return true;
            switch (location.Kind)
            {
                case Kind.SourceFile:
                    if (location is SourceFile sourceFile && IsExternalOrCommonJSModule(sourceFile) && location.Symbol()?.Exports is { } exports && Matches(exports, symbol))
                        return true;
                    break;
                case Kind.ModuleDeclaration:
                    if (location.Symbol()?.Exports is { } moduleExports && Matches(moduleExports, symbol))
                        return true;
                    break;
                case Kind.ClassDeclaration:
                case Kind.ClassExpression:
                case Kind.InterfaceDeclaration:
                    if (location.Symbol()?.Members is { } members && members.Get(symbol.Name) is { } member &&
                        (member.Flags & SymbolFlags.Type) != 0 && SameSymbol(member, symbol))
                        return true;
                    if (IsClassExpression(location) && location.Name() is { } className && className.Text == symbol.Name && SameSymbol(location.Symbol(), symbol))
                        return true;
                    break;
            }
        }
        return Matches(globals, symbol);
    }

    private bool Matches(SymbolTable table, Symbol symbol) =>
        table.Get(symbol.Name) is { } found && (SameSymbol(found, symbol) || SameSymbol(found.ExportSymbol, symbol));

    // symbolaccessibility.go compares merged identities. The original table
    // still holds the individual declaration, e.g. T in an augmented Array<T>.
    private bool SameSymbol(Symbol? found, Symbol symbol) =>
        found == symbol || checker is not null && checker.GetMergedSymbol(found) == checker.GetMergedSymbol(symbol);

    // nodebuilderimpl.go getNameOfSymbolAsWritten, without name types (the checker's).
    private static string NameOfSymbolAsWritten(Symbol symbol)
    {
        if (symbol.Declarations is { Count: > 0 } declarations)
        {
            if (declarations.Select(GetNameOfDeclaration).FirstOrDefault(static name => name is not null) is { } name)
                return DeclarationNameToString(name);
            var declaration = declarations[0];
            if (declaration.Parent is { Kind: Kind.VariableDeclaration } variable && variable.Name() is { } variableName)
                return DeclarationNameToString(variableName);
            switch (declaration.Kind)
            {
                case Kind.ClassExpression:
                    return "(Anonymous class)";
                case Kind.FunctionExpression:
                case Kind.ArrowFunction:
                    return "(Anonymous function)";
            }
        }
        // EscapeInternalSymbolName
        return symbol.Name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal) ? "__" + symbol.Name[1..] : symbol.Name;
    }

    // scanner.DeclarationNameToString: the name's source text.
    private static string DeclarationNameToString(Node name)
    {
        var text = GetSourceFileOfNode(name).SourceText;
        var start = name.Pos;
        while (start < name.End && char.IsWhiteSpace(text[start]))
            start++;
        // Skip comments between the previous token and the name.
        while (start + 1 < name.End && text[start] == '/' && text[start + 1] is '/' or '*')
        {
            start = text[start + 1] == '/' ? text.IndexOf('\n', start) + 1 : text.IndexOf("*/", start + 2, StringComparison.Ordinal) + 2;
            while (start < name.End && char.IsWhiteSpace(text[start]))
                start++;
        }
        return text[start..name.End];
    }
}
