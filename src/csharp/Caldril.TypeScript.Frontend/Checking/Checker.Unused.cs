// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkUnusedRenamedBindingElements, checkUnusedIdentifiers, checkUnusedClassMembers, checkUnusedLocalsAndParameters,
// checkUnusedTypeParameters, checkUnusedInferTypeParameter and markPropertyAsReferenced.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Keep reference state on the checker, not bound syntax.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly Dictionary<Symbol, SymbolFlags> referenceKinds = [];

    private SymbolFlags ReferenceKinds(Symbol? symbol) =>
        symbol is null ? SymbolFlags.None : referenceKinds.GetValueOrDefault(symbol);

    private void SymbolReferenced(Symbol symbol, SymbolFlags meaning) =>
        referenceKinds[symbol] = ReferenceKinds(symbol) | meaning;

    private static bool PrivateMember(Node member) =>
        HasSyntacticModifier(member, ModifierFlags.Private) || member.Name()?.Kind == Kind.PrivateIdentifier;

    private void MarkPropertyAsReferenced(Symbol prop, Node access, Node left, Symbol? parent) =>
        MarkPropertyAsReferenced(prop, access, left.Kind == Kind.ThisKeyword ||
            parent is not null && IsEntityNameExpression(left) && parent == GetResolvedSymbol(GetFirstIdentifier(left)));

    private void MarkPropertyAsReferenced(Symbol prop, Node? access = null, bool self = false)
    {
        if ((prop.Flags & SymbolFlags.ClassMember) == 0 || prop.ValueDeclaration is not { } declaration || !PrivateMember(declaration))
            return;
        if (access is not null && IsWriteOnlyAccess(access) && (prop.Flags & SymbolFlags.SetAccessor) == 0)
            return;
        if (self && FindAncestor(access, IsFunctionLikeDeclaration)?.Symbol() == prop)
            return;
        SymbolReferenced(GetTargetSymbol(prop) ?? prop, SymbolFlags.All);
    }

    private void CheckUnusedRenamedBindingElements(IEnumerable<Node> elements)
    {
        foreach (var node in elements)
        {
            if (ReferenceKinds(GetSymbolOfDeclaration(node)) != 0)
                continue;
            var parameter = GetRootDeclaration(node);
            var property = DeclarationNameToString(node.PropertyName());
            var diagnostic = NewDiagnosticForNode(node.Name()!,
                Diagnostic.X_0_is_an_unused_renaming_of_1_Did_you_intend_to_use_it_as_a_type_annotation,
                DeclarationNameToString(node.Name()), property);
            if (parameter.Type() is null)
                diagnostic.AddRelatedInfo(CheckerDiagnostic.Create(GetSourceFileOfNode(parameter), parameter.End, parameter.End,
                    Diagnostic.We_can_only_write_a_type_for_0_by_adding_a_type_for_the_entire_parameter_here, property));
            AddDiagnostic(diagnostic);
        }
    }

    private void CheckUnusedIdentifiers(IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node.Kind)
            {
                case Kind.ClassDeclaration or Kind.ClassExpression:
                    CheckUnusedClassMembers(node);
                    CheckUnusedTypeParameters(node);
                    break;
                case Kind.SourceFile or Kind.ModuleDeclaration or Kind.Block or Kind.CaseBlock or Kind.ForStatement or
                    Kind.ForInStatement or Kind.ForOfStatement or Kind.ClassStaticBlockDeclaration:
                    CheckUnusedLocalsAndParameters(node);
                    break;
                case Kind.Constructor or Kind.FunctionExpression or Kind.FunctionDeclaration or Kind.ArrowFunction or
                    Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor:
                    // Only report unused parameters on the implementation, not overloads.
                    if (node.Body() is not null)
                        CheckUnusedLocalsAndParameters(node);
                    CheckUnusedTypeParameters(node);
                    break;
                case Kind.MethodSignature or Kind.CallSignature or Kind.ConstructSignature or Kind.FunctionType or
                    Kind.ConstructorType or Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.InterfaceDeclaration:
                    CheckUnusedTypeParameters(node);
                    break;
                case Kind.InferType:
                    if (node.TypeParameterSlot is { } parameter && IsUnreferencedTypeParameter(parameter))
                        ReportUnused(node, true, NewDiagnosticForNode(parameter.Name()!, Diagnostic.X_0_is_declared_but_never_used, parameter.Name()!.Text));
                    break;
            }
        }
    }

    private void ReportUnused(Node location, bool parameter, CheckerDiagnostic diagnostic)
    {
        if ((location.Flags & (NodeFlags.Ambient | NodeFlags.ThisNodeOrAnySubNodesHasError)) == 0)
            AddErrorOrSuggestion((parameter ? compilerOptions.NoUnusedParameters : compilerOptions.NoUnusedLocals) == true, diagnostic);
    }

    private void CheckUnusedClassMembers(Node node)
    {
        foreach (var member in node.Members())
        {
            switch (member.Kind)
            {
                case Kind.MethodDeclaration or Kind.PropertyDeclaration or Kind.GetAccessor or Kind.SetAccessor:
                    var symbol = GetSymbolOfDeclaration(member);
                    if (symbol is null || member.Kind == Kind.SetAccessor && (symbol.Flags & SymbolFlags.GetAccessor) != 0)
                        break;
                    if (ReferenceKinds(symbol) == 0 && PrivateMember(member) && member.Name() is { } name)
                        ReportUnused(member, false, NewDiagnosticForNode(name, Diagnostic.X_0_is_declared_but_its_value_is_never_read, SymbolToString(symbol)));
                    break;
                case Kind.Constructor:
                    foreach (var parameter in member.Parameters())
                    {
                        if (ReferenceKinds(parameter.Symbol()) == 0 && HasSyntacticModifier(parameter, ModifierFlags.Private) && parameter.Name() is { } parameterName)
                            ReportUnused(parameter, false, NewDiagnosticForNode(parameterName, Diagnostic.Property_0_is_declared_but_its_value_is_never_read, parameterName.Text));
                    }
                    break;
            }
        }
    }

    private void CheckUnusedLocalsAndParameters(Node node)
    {
        if (node.Locals() is not { } locals)
            return;
        HashSet<Node> variableParents = [];
        Dictionary<Node, List<Node>> importClauses = [];
        foreach (var (_, local) in locals.All())
        {
            var kinds = ReferenceKinds(local);
            if ((local.Flags & SymbolFlags.TypeParameter) != 0
                ? (local.Flags & SymbolFlags.Variable) == 0 || (kinds & SymbolFlags.Variable) != 0
                : kinds != 0 || local.ExportSymbol is not null || (local.Flags & SymbolFlags.ModuleExports) != 0)
                continue;

            foreach (var declaration in local.Declarations ?? [])
            {
                switch (declaration.Kind)
                {
                    case Kind.VariableDeclaration or Kind.Parameter or Kind.BindingElement:
                        if (GetRootDeclaration(declaration).Parent is { } parent)
                            variableParents.Add(parent);
                        break;
                    case Kind.ImportClause or Kind.ImportSpecifier or Kind.NamespaceImport:
                        if (IsIdentifierThatStartsWithUnderscore(declaration.Name()))
                            break;
                        var clause = declaration.Kind switch
                        {
                            Kind.ImportClause => declaration,
                            Kind.NamespaceImport => declaration.Parent!,
                            _ => declaration.Parent!.Parent!,
                        };
                        if (!importClauses.TryGetValue(clause, out var unused))
                            importClauses[clause] = unused = [];
                        unused.Add(declaration);
                        break;
                    default:
                        if (declaration.Kind != Kind.TypeParameter && !IsAmbientModule(declaration))
                            ReportUnusedLocal(declaration, local.Name);
                        break;
                }
            }
        }

        foreach (var parent in variableParents)
        {
            if (parent.Kind == Kind.VariableDeclarationList)
                ReportUnusedGroup(parent, parent.DeclarationsList ?? [], Diagnostic.All_variables_are_unused);
            else
                ReportUnusedVariableDeclarations(parent.Parameters());
        }
        foreach (var (clause, unused) in importClauses)
        {
            var named = clause.NamedBindingsSlot;
            var count = (clause.Name() is not null ? 1 : 0) + (named?.Kind == Kind.NamespaceImport ? 1 : named?.ElementsList?.Count ?? 0);
            if (count > 1 && count == unused.Count)
                ReportUnused(clause, false, NewDiagnosticForNode(clause.Parent!, Diagnostic.All_imports_in_import_declaration_are_unused));
            else
                foreach (var declaration in unused)
                    ReportUnusedLocal(declaration, declaration.Name()!.Text);
        }
    }

    private void ReportUnusedLocal(Node node, string name)
    {
        var message = IsTypeDeclaration(node) ? Diagnostic.X_0_is_declared_but_never_used : Diagnostic.X_0_is_declared_but_its_value_is_never_read;
        ReportUnused(node, false, NewDiagnosticForNode(node.Name() ?? node, message, name));
    }

    private void ReportUnusedVariable(Node node, Diagnostic message, params object?[] args)
    {
        var location = node;
        while (location.Kind == Kind.BindingElement || IsBindingPattern(location))
            location = location.Parent!;
        ReportUnused(location, location.Kind == Kind.Parameter, NewDiagnosticForNode(node.Name() ?? node, message, args));
    }

    private void ReportUnusedGroup(Node node, List<Node> declarations, Diagnostic message)
    {
        if (declarations.Count > 1 && declarations.All(IsUnreferencedVariableDeclaration))
            ReportUnusedVariable(node, message);
        else
            ReportUnusedVariableDeclarations(declarations);
    }

    private void ReportUnusedVariableDeclarations(IReadOnlyList<Node> declarations)
    {
        foreach (var declaration in declarations)
        {
            if (declaration.Name() is not { } name || IsParameterPropertyDeclaration(declaration, declaration.Parent!) || IsThisParameter(declaration))
                continue;
            if (IsBindingPattern(name))
                ReportUnusedGroup(name, name.ElementsList ?? [], Diagnostic.All_destructured_elements_are_unused);
            else if (IsUnreferencedVariableDeclaration(declaration))
                ReportUnusedVariable(declaration, Diagnostic.X_0_is_declared_but_its_value_is_never_read, name.Text);
        }
    }

    private bool IsUnreferencedVariableDeclaration(Node node)
    {
        if (node.Name() is not { } name)
            return true;
        if (IsBindingPattern(name))
            return name.ElementsList?.All(IsUnreferencedVariableDeclaration) != false;
        if ((ReferenceKinds(GetSymbolOfDeclaration(node)) & SymbolFlags.Variable) != 0)
            return false;
        // In { a, ...b }, a is used because it removes a property from b.
        var objectBinding = node.Kind == Kind.BindingElement && node.Parent?.Kind == Kind.ObjectBindingPattern;
        if (objectBinding && node.Parent!.ElementsList?.LastOrDefault() is { DotDotDotTokenSlot: not null } rest && rest != node)
            return false;
        if (IsIdentifierThatStartsWithUnderscore(name) &&
            (node.Kind == Kind.Parameter ||
             node.Kind == Kind.VariableDeclaration && (IsForInOrOfStatement(node.Parent?.Parent) || (GetCombinedNodeFlags(node) & NodeFlags.Using) != 0) ||
             node.Kind == Kind.BindingElement && !(objectBinding && node.PropertyName() is null)))
            return false;
        return true;
    }

    private static bool IsIdentifierThatStartsWithUnderscore(Node? node) =>
        node is { Kind: Kind.Identifier } && node.Text.StartsWith('_');

    private bool IsUnreferencedTypeParameter(Node parameter) =>
        (ReferenceKinds(GetMergedSymbol(parameter.Symbol())) & SymbolFlags.TypeParameter) == 0 && !IsIdentifierThatStartsWithUnderscore(parameter.Name());

    private void CheckUnusedTypeParameters(Node node)
    {
        var parameters = node.TypeParameters();
        if (parameters.Count == 0)
            return;
        var file = GetSourceFileOfNode(node);
        if (GetSymbolOfDeclaration(node)?.Declarations is { Count: > 1 } declarations && declarations.Any(d => GetSourceFileOfNode(d) != file))
            return;
        if (parameters.Count > 1 && parameters.All(IsUnreferencedTypeParameter))
        {
            var text = file.SourceText;
            var start = Math.Max(0, parameters[0].Pos - 1);
            var end = ErrorRanges.SkipTrivia(text, parameters[^1].End);
            if (end < text.Length && text[end] == ',')
                end = ErrorRanges.SkipTrivia(text, end + 1);
            ReportUnused(node, true, CheckerDiagnostic.Create(file, start, Math.Min(text.Length, end + 1), Diagnostic.All_type_parameters_are_unused));
        }
        else
        {
            foreach (var parameter in parameters)
                if (IsUnreferencedTypeParameter(parameter))
                    ReportUnused(node, true, NewDiagnosticForNode(parameter, Diagnostic.X_0_is_declared_but_never_used, parameter.Name()!.Text));
        }
    }
}
