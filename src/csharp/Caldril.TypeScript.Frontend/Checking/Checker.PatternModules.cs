// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// mergePatternAmbientModules, tryResolvePatternAmbientModule, isInlineImportAttributes,
// getImportAttributesTypeForModuleSpecifier and checkImportAttributesExpression.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Collect the supplied ambient declarations lazily for
// analysis. An augmentation applies to the selected pattern for its exact specifier.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed record ModulePattern(Pattern Pattern, Type Attributes, Symbol Symbol);
    private List<ModulePattern>? modulePatterns;

    private List<ModulePattern> GetModulePatterns()
    {
        if (modulePatterns is not null)
            return modulePatterns;
        modulePatterns = [];
        // The binder gives each attributed pattern a distinct symbol. Merge
        // once the checker can compare the property types independent of order.
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var source in files)
        {
            foreach (var (pattern, declaration) in source.PatternAmbientModules)
            {
                ThrowIfCancellationRequested();
                var symbol = GetMergedSymbol(declaration)!;
                var node = declaration.Declarations?.FirstOrDefault(IsModuleWithStringLiteralName)?.ModuleAttributesSlot;
                var attributes = node is null ? emptyObjectType : GetTypeFromTypeNode(node);
                if (!groups.TryGetValue(pattern.Text, out var indices))
                    groups[pattern.Text] = indices = [];
                var index = indices.FirstOrDefault(i => IsTypeIdenticalTo(modulePatterns[i].Attributes, attributes), -1);
                if (index == -1)
                {
                    indices.Add(modulePatterns.Count);
                    modulePatterns.Add(new ModulePattern(pattern, attributes, symbol));
                }
                else if (modulePatterns[index] is var group && group.Symbol != symbol)
                    modulePatterns[index] = group with { Symbol = MergeSymbol(group.Symbol, symbol, false) };
            }
        }
        return modulePatterns;
    }

    private Symbol? TryResolvePatternAmbientModule(Node specifier, Symbol? resolved)
    {
        var patterns = GetModulePatterns();
        if (patterns.Count == 0)
            return resolved;
        var attributes = GetImportAttributesTypeForModuleSpecifier(specifier);
        if (resolved is not null && IsEmptyObjectType(attributes))
            return resolved;
        var name = specifier.Text;
        var candidates = new List<ModulePattern>();
        foreach (var candidate in patterns)
        {
            ThrowIfCancellationRequested();
            var (text, star) = candidate.Pattern;
            if (name.Length >= text.Length - 1 &&
                name.AsSpan().StartsWith(text.AsSpan(0, star), StringComparison.Ordinal) &&
                name.AsSpan().EndsWith(text.AsSpan(star + 1), StringComparison.Ordinal) &&
                IsTypeAssignableTo(attributes, candidate.Attributes))
                candidates.Add(candidate);
        }

        // Attribute specificity wins before the longest literal path prefix.
        ModulePattern? best = null;
        foreach (var candidate in candidates)
        {
            ThrowIfCancellationRequested();
            if (best is not null && best.Pattern.StarIndex >= candidate.Pattern.StarIndex)
                continue;
            if (!candidates.Any(other => other != candidate &&
                IsTypeStrictSubtypeOf(other.Attributes, candidate.Attributes) &&
                !IsTypeIdenticalTo(other.Attributes, candidate.Attributes)))
                best = candidate;
        }
        if (best is null)
            return resolved;
        var matched = GetMergedSymbol(best.Symbol);
        return patternAugmentations.TryGetValue(name, out var augmentation) && augmentation.Target == matched
            ? GetMergedSymbol(augmentation.Augmented)
            : matched;
    }

    private static bool IsInlineImportAttributes(Node node)
    {
        if (node.Kind != Kind.ObjectLiteralExpression ||
            node.Parent is not { Kind: Kind.PropertyAssignment, NameSlot: { Text: "with" } name,
                Parent: { Kind: Kind.ObjectLiteralExpression } options } property ||
            property.Initializer() != node || !(IsIdentifier(name) || IsStringLiteralLike(name)))
            return false;
        return FindAncestor(options, IsImportCall)?.ArgumentsList is [_, var argument, ..] &&
            SkipParentheses(argument) == options;
    }

    private Type GetImportAttributesTypeForModuleSpecifier(Node specifier)
    {
        var parent = specifier.Parent!;
        if (IsImportCall(parent) && parent.ArgumentsList is [_, var options, ..])
            return GetTypeOfPropertyOfType(CheckExpressionCached(options), "with") ?? emptyObjectType;
        if (parent.Kind == Kind.LiteralType)
            parent = parent.Parent!;
        if (parent.ModuleAttributesSlot is not { Kind: Kind.ImportAttributes } attributes)
            return emptyObjectType;
        return CheckImportAttributesExpression(attributes);
    }

    private Type CheckImportAttributesExpression(Node attributes)
    {
        var links = TypeNodeLinksOf(attributes);
        if (links.ResolvedType is not null)
            return links.ResolvedType;
        // An invalid attribute can itself refer to the import being resolved.
        links.ResolvedType = emptyObjectType;
        var members = new SymbolTable();
        foreach (var attribute in attributes.Children)
        {
            var name = attribute.Name()!.Text;
            var value = GetRegularTypeOfLiteralType(CheckExpressionCached(attribute.Expression()!));
            members.Set(name, NewProperty(name, value));
        }
        var symbol = NewSymbol(SymbolFlags.ObjectLiteral, InternalSymbolName.ImportAttributes);
        var type = NewAnonymousType(symbol, members, null, null, null);
        type.ObjectFlags |= ObjectFlags.ObjectLiteral | ObjectFlags.NonInferrableType;
        return links.ResolvedType = type;
    }
}
