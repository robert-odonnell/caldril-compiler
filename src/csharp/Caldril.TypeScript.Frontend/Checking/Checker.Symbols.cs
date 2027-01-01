// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go: getSymbol,
// newSymbol, newSymbolEx, newParameter, newProperty, combineSymbolTables, mergeSymbolTable,
// mergeSymbol, getExcludedSymbolFlags, cloneSymbol, getMergedSymbol, getParentOfSymbol,
// recordMergedSymbol, getResolvedTarget, getExportSymbolOfValueSymbolIfExported,
// getSymbolOfDeclaration, getSymbolOfNode, getLateBoundSymbol, resolveSymbol, resolveSymbolEx, resolveIndirectionAlias,
// getTargetOfAliasDeclaration (the export specifier, export assignment and alias-like
// expression cases), getTargetOfExportSpecifier, getTargetOfExportAssignment,
// getTargetOfAliasLikeExpression, resolveEntityName, resolveQualifiedName, tryGetQualifiedNameAsValue, getExportsOfSymbol,
// getResolvedMembersOrExportsOfSymbol, lateBindMember, lateBindIndexSignature,
// addDeclarationToLateBoundSymbol, getMembersOfSymbol, getExportsOfModule, resolveAlias,
// resolveIndirectionAlias, getSymbolFlags, getSymbolFlagsEx, getDeclarationOfAliasSymbol,
// pushTypeResolution, popTypeResolution, findResolutionCycleStartIndex,
// typeResolutionHasProperty, reportCircularityError, hasLateBindableName,
// isLateBindableName, hasLateBindableIndexSignature, isLateBindableIndexSignature,
// isTypeUsableAsIndexSignatureDeclaration, hasBindableName, getFirstDeclaration.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Imports from other modules resolve through the host's module
// resolution (Checker.Modules.cs): without a host (one source) an import alias resolves to
// unknownSymbol, as upstream does for an unresolved module, and getExportsOfModule returns the
// module's own exports; with one (a TypeScript project) `export *` is followed. `export =` is
// not in the profile.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private static readonly SymbolTable EmptySymbols = new();

    internal Symbol? GetSymbol(SymbolTable symbols, string name, SymbolFlags meaning)
    {
        if ((meaning & SymbolFlags.All) != 0)
        {
            var symbol = GetMergedSymbol(symbols.Get(name));
            if (symbol is not null)
            {
                if ((symbol.Flags & meaning) != 0)
                    return symbol;
                if ((symbol.Flags & SymbolFlags.Alias) != 0)
                {
                    var targetFlags = GetSymbolFlags(symbol);
                    // `targetFlags` will be `SymbolFlags.All` if an error occurred in alias resolution; this avoids cascading errors
                    if ((targetFlags & meaning) != 0)
                        return symbol;
                }
            }
        }
        // return nil if we can't find a symbol
        return null;
    }

    internal Symbol NewSymbol(SymbolFlags flags, string name)
    {
        SymbolCount++;
        return new TransientSymbol(flags, name);
    }

    internal Symbol NewSymbolEx(SymbolFlags flags, string name, CheckFlags checkFlags)
    {
        var result = NewSymbol(flags, name);
        if (checkFlags != CheckFlags.None)
            SetCheckFlags(result, checkFlags);
        return result;
    }

    private Symbol NewParameter(string name, Type t)
    {
        var symbol = NewSymbol(SymbolFlags.FunctionScopedVariable, name);
        ValueSymbolLinksOf(symbol).ResolvedType = t;
        return symbol;
    }

    private Symbol NewProperty(string name, Type t)
    {
        var symbol = NewSymbol(SymbolFlags.Property, name);
        ValueSymbolLinksOf(symbol).ResolvedType = t;
        return symbol;
    }

    private SymbolTable? CombineSymbolTables(SymbolTable? first, SymbolTable? second)
    {
        if (first is null || first.Count == 0)
            return second;
        if (second is null || second.Count == 0)
            return first;
        var combined = new SymbolTable();
        MergeSymbolTable(combined, first, false, null);
        MergeSymbolTable(combined, second, false, null);
        return combined;
    }

    private void MergeSymbolTable(SymbolTable target, SymbolTable source, bool unidirectional, Symbol? mergedParent)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var (id, sourceSymbol) in source.All().ToList())
        {
            var targetSymbol = target.Get(id);
            var merged = targetSymbol is not null ? MergeSymbol(targetSymbol, sourceSymbol, unidirectional) : GetMergedSymbol(sourceSymbol)!;
            if (mergedParent is not null && targetSymbol is not null && (merged.Flags & SymbolFlags.Transient) != 0)
                merged.Parent = mergedParent;
            target.Set(id, merged);
        }
    }

    private static bool CanMergeSymbols(Symbol target, Symbol source) =>
        (target.Flags & source.Flags.Exclusions()) == 0 ||
        ((source.Flags | target.Flags) & SymbolFlags.Assignment) != 0;

    // Note: if target is transient, then it is mutable, and mergeSymbol with both mutate and return it.
    // If target is not transient, mergeSymbol will produce a transient clone, mutate that and return it.
    private Symbol MergeSymbol(Symbol target, Symbol source, bool unidirectional)
    {
        if (CanMergeSymbols(target, source))
        {
            if (source == target)
                return target;
            if ((target.Flags & SymbolFlags.Transient) == 0)
            {
                var resolvedTarget = ResolveSymbol(target)!;
                if (resolvedTarget == unknownSymbol)
                    return source;
                if (CanMergeSymbols(resolvedTarget, source))
                {
                    target = CloneSymbol(resolvedTarget);
                }
                else
                {
                    ReportMergeSymbolError(target, source);
                    return source;
                }
            }
            if ((source.Flags & SymbolFlags.ValueModule) != 0 && (target.Flags & SymbolFlags.ValueModule) != 0 &&
                (target.Flags & SymbolFlags.ConstEnumOnlyModule) != 0 && (source.Flags & SymbolFlags.ConstEnumOnlyModule) == 0)
                target.Flags &= ~SymbolFlags.ConstEnumOnlyModule;
            var sourceFlags = source.Flags;
            if ((target.Flags & SymbolFlags.ConstEnumOnlyModule) == 0)
                sourceFlags &= ~SymbolFlags.ConstEnumOnlyModule;
            target.Flags |= sourceFlags;
            if (source.ValueDeclaration is not null)
                SetValueDeclaration(target, source.ValueDeclaration);
            target.Declarations = [.. target.Declarations ?? [], .. source.Declarations ?? []];
            if (source.Members is not null)
                MergeSymbolTable(SymbolTables.GetMembers(target), source.Members, unidirectional, null);
            if (source.Exports is not null)
                MergeSymbolTable(SymbolTables.GetExports(target), source.Exports, unidirectional, target);
            if (!unidirectional)
                RecordMergedSymbol(target, source);
        }
        else
            ReportIncompatibleSymbols(target, source);
        return target;
    }

    private void ReportIncompatibleSymbols(Symbol target, Symbol source)
    {
        if ((target.Flags & SymbolFlags.NamespaceModule) != 0)
        {
            // Do not report an error when merging `var globalThis` with the built-in `globalThis`,
            // as we will already report a "Declaration name conflicts..." error, and this error
            // won't make much sense.
            if (target != globalThisSymbol)
                Error(GetNameOfDeclaration(source.Declarations?.FirstOrDefault()), Diagnostic.Cannot_augment_module_0_with_value_exports_because_it_resolves_to_a_non_module_entity, SymbolToString(target));
        }
        else
        {
            ReportMergeSymbolError(target, source);
        }
    }

    private static void SetValueDeclaration(Symbol symbol, Node node) => Binding.Binder.SetValueDeclaration(symbol, node);

    private Symbol CloneSymbol(Symbol symbol)
    {
        var result = NewSymbol(symbol.Flags, symbol.Name);
        result.Declarations = symbol.Declarations is null ? null : [.. symbol.Declarations];
        result.Parent = symbol.Parent;
        result.ValueDeclaration = symbol.ValueDeclaration;
        result.Members = Clone(symbol.Members);
        result.Exports = Clone(symbol.Exports);
        RecordMergedSymbol(result, symbol);
        return result;
    }

    private static SymbolTable? Clone(SymbolTable? table)
    {
        if (table is null)
            return null;
        var result = new SymbolTable();
        foreach (var (name, symbol) in table.All())
            result.Set(name, symbol);
        return result;
    }

    internal Symbol? GetMergedSymbol(Symbol? symbol)
    {
        if (symbol is not null && mergedSymbols.TryGetValue(symbol, out var merged))
            return merged;
        return symbol;
    }

    internal Symbol? GetParentOfSymbol(Symbol symbol) =>
        symbol.Parent is not null ? GetMergedSymbol(GetLateBoundSymbol(symbol.Parent)) : null;

    private void RecordMergedSymbol(Symbol target, Symbol source) => mergedSymbols[source] = target;

    private Symbol? GetResolvedTarget(Symbol symbol) => GetMergedSymbol(ResolveSymbol(GetMergedSymbol(symbol)));

    internal Symbol? GetExportSymbolOfValueSymbolIfExported(Symbol? symbol)
    {
        if (symbol is not null && (symbol.Flags & SymbolFlags.ExportValue) != 0 && symbol.ExportSymbol is not null)
            symbol = symbol.ExportSymbol;
        return GetMergedSymbol(symbol);
    }

    internal Symbol? GetSymbolOfDeclaration(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var symbol = node.Symbol();
        return symbol is not null ? GetMergedSymbol(GetLateBoundSymbol(symbol)) : null;
    }

    internal Symbol? GetSymbolOfNode(Node node)
    {
        var symbol = node.SymbolSlot;
        return symbol is not null ? GetMergedSymbol(GetLateBoundSymbol(symbol)) : null;
    }

    private Symbol GetLateBoundSymbol(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((symbol.Flags & SymbolFlags.ClassMember) == 0 || symbol.Name != InternalSymbolName.Computed)
            return symbol;
        var links = LateBoundLinksOf(symbol);
        if (links.LateSymbol is null && (symbol.Declarations ?? []).Any(HasLateBindableName))
        {
            var parent = GetMergedSymbol(symbol.Parent)!;
            if ((symbol.Declarations ?? []).Any(HasStaticModifier))
                GetExportsOfSymbol(parent);
            else
                GetMembersOfSymbol(parent);
        }
        links.LateSymbol ??= symbol;
        return links.LateSymbol;
    }

    internal Symbol? ResolveSymbol(Symbol? symbol) => ResolveSymbolEx(symbol, false);

    internal Symbol? ResolveSymbolEx(Symbol? symbol, bool dontResolveAlias)
    {
        if (!dontResolveAlias && symbol is not null && IsNonLocalAlias(symbol, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace))
            return ResolveAlias(symbol);
        return symbol;
    }

    // ast.IsNonLocalAlias
    private static bool IsNonLocalAlias(Symbol? symbol, SymbolFlags excludes) =>
        symbol is not null && (symbol.Flags & (SymbolFlags.Alias | excludes)) == SymbolFlags.Alias;

    // Resolve an alias symbol to the first target symbol in the resolution chain that includes some other
    // meaning.
    internal Symbol ResolveAlias(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((symbol.Flags & SymbolFlags.Alias) == 0)
            throw new InvalidOperationException("Should only get alias here");
        var links = AliasSymbolLinksOf(symbol);
        if (links.AliasTarget is null)
        {
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.AliasTarget))
                return unknownSymbol;
            var node = GetDeclarationOfAliasSymbol(symbol);
            var target = node is null ? null : GetTargetOfAliasDeclaration(node, false);
            if (IsNonLocalAlias(target, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace))
                target = ResolveIndirectionAlias(symbol, target!);
            links.AliasTarget = target ?? unknownSymbol;
            if (!PopTypeResolution())
            {
                if (node is not null)
                    Error(node, Diagnostic.Circular_definition_of_import_alias_0, SymbolToString(symbol));
                links.AliasTarget = unknownSymbol;
            }
        }
        return links.AliasTarget;
    }

    // Keep the first type-only declaration when skipping pure aliases,
    // including an export assignment wrapped by a namespace import.
    private Symbol? ResolveIndirectionAlias(Symbol source, Symbol target)
    {
        var result = GetMergedSymbol(ResolveAlias(target));
        AliasSymbolLinksOf(source).TypeOnlyDeclaration ??= AliasSymbolLinksOf(target).TypeOnlyDeclaration;
        return result;
    }

    private Symbol? GetTargetOfAliasDeclaration(Node node, bool dontRecursivelyResolve)
    {
        MarkSymbolOfAliasDeclarationIfTypeOnly(node);
        switch (node.Kind)
        {
            case Kind.ExportSpecifier:
                return GetTargetOfExportSpecifier(node, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace, true);
            case Kind.ExportAssignment:
                return GetTargetOfAliasLikeExpression(node.Expression()!);
            case Kind.ShorthandPropertyAssignment:
                return ResolveEntityName(node.Name()!, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace, true, true, null);
            case Kind.PropertyAssignment:
                return GetTargetOfAliasLikeExpression(node.Initializer()!);
            // Internal aliases resolve in the symbol table, even without a host.
            case Kind.ImportEqualsDeclaration:
                return GetTargetOfImportEqualsDeclaration(node);
            case Kind.ImportClause:
                return GetTargetOfImportClause(node);
            case Kind.NamespaceImport:
                return GetTargetOfNamespaceImport(node, dontRecursivelyResolve);
            case Kind.NamespaceExport:
                return GetTargetOfNamespaceExport(node, dontRecursivelyResolve);
            case Kind.NamespaceExportDeclaration:
                return ResolveExternalModuleSymbol(node.Parent?.Symbol(), dontResolveAlias: true);
            case Kind.ImportSpecifier:
                return GetTargetOfImportSpecifier(node);
            default:
                return null;
        }
    }

    private Symbol? GetTargetOfExportSpecifier(Node node, SymbolFlags meaning, bool dontResolveAlias)
    {
        var name = node.PropertyName() ?? node.Name()!;
        if (ModuleExportNameIsDefault(name) && GetModuleSpecifierForImportOrExport(node) is { } specifier &&
            ResolveExternalModuleName(node, specifier) is { } moduleSymbol)
            return GetTargetOfModuleDefault(moduleSymbol, node, dontResolveAlias);
        var exportDeclaration = node.Parent!.Parent!;
        if (exportDeclaration.ModuleSpecifierSlot is not null)
            return GetExternalModuleMember(exportDeclaration, node, dontResolveAlias);   // Checker.Modules.cs
        if (IsStringLiteral(name))
            return null;
        return ResolveEntityName(name, meaning, false, dontResolveAlias, null);
    }

    private Symbol? GetTargetOfAliasLikeExpression(Node expression)
    {
        if (IsClassExpression(expression))
            return CheckExpressionCached(expression).Symbol;
        if (!IsEntityName(expression) && !IsEntityNameExpression(expression))
            return null;
        var aliasLike = ResolveEntityName(expression, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace, true, true, null);
        if (aliasLike is not null)
            return aliasLike;
        CheckExpressionCached(expression);
        return GetResolvedSymbolOrNil(expression);
    }

    internal SymbolFlags GetSymbolFlags(Symbol symbol) => GetSymbolFlagsEx(symbol, false, false);

    private SymbolFlags GetSymbolFlagsEx(Symbol symbol, bool excludeTypeOnlyMeanings, bool excludeLocalMeanings)
    {
        HashSet<Symbol>? seenSymbols = null;
        var flags = excludeLocalMeanings ? SymbolFlags.None : symbol.Flags;
        while ((symbol.Flags & SymbolFlags.Alias) != 0)
        {
            if (excludeTypeOnlyMeanings && GetTypeOnlyAliasDeclaration(symbol) is not null)
                break;
            var target = GetExportSymbolOfValueSymbolIfExported(ResolveAlias(symbol))!;
            if (target == unknownSymbol)
                return SymbolFlags.All;
            if ((target.Flags & SymbolFlags.Alias) != 0)
            {
                // Optimization - try to avoid creating or adding to `seenSymbols` if possible
                if (target == symbol || seenSymbols is not null && seenSymbols.Contains(target))
                    break;
                seenSymbols ??= [symbol];
                seenSymbols.Add(target);
            }
            flags |= target.Flags;
            symbol = target;
        }
        return flags;
    }

    private static Node? GetDeclarationOfAliasSymbol(Symbol symbol) =>
        symbol.Declarations?.LastOrDefault(IsAliasSymbolDeclaration);

    // ast.IsAliasSymbolDeclaration
    internal static bool IsAliasSymbolDeclaration(Node node) =>
        node.Kind is Kind.ImportEqualsDeclaration or Kind.NamespaceExportDeclaration or Kind.NamespaceImport or Kind.NamespaceExport or
            Kind.ImportSpecifier or Kind.ExportSpecifier ||
        node.Kind == Kind.ImportClause && node.Name() is not null ||
        node.Kind == Kind.ExportAssignment && ExportAssignmentIsAlias(node);

    private static bool ExportAssignmentIsAlias(Node node) => ExpressionIsAlias(node.Expression()!);

    // Resolves a qualified name and any involved aliases.
    internal Symbol? ResolveEntityName(Node name, SymbolFlags meaning, bool ignoreErrors, bool dontResolveAlias, Node? location)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Symbol? symbol;
        switch (name.Kind)
        {
            case Kind.Identifier:
            {
                var message = ignoreErrors ? null : meaning == SymbolFlags.Namespace || name.Pos < 0 || name.End < 0
                    ? Diagnostic.Cannot_find_namespace_0 : GetCannotFindNameDiagnosticForName(name);
                var resolveLocation = location ?? name;
                if (meaning == SymbolFlags.Namespace)
                {
                    symbol = GetMergedSymbol(ResolveName(resolveLocation, name.Text, meaning, null, true, false));
                    if (symbol is null)
                    {
                        var alias = GetMergedSymbol(ResolveName(resolveLocation, name.Text, SymbolFlags.Alias, null, true, false));
                        if (alias is not null && alias.Name == InternalSymbolName.ExportEquals)
                            symbol = alias.Parent;
                    }
                    if (symbol is null && message is not null)
                        ResolveName(resolveLocation, name.Text, meaning, message, true, false);
                }
                else
                {
                    symbol = GetMergedSymbol(ResolveName(resolveLocation, name.Text, meaning, message, true, false));
                }
                break;
            }
            case Kind.QualifiedName:
                symbol = ResolveQualifiedName(name, name.LeftSlot!, name.RightSlot!, meaning, ignoreErrors, location);
                break;
            case Kind.PropertyAccessExpression:
                symbol = ResolveQualifiedName(name, name.Expression()!, name.Name()!, meaning, ignoreErrors, location);
                break;
            default:
                return null;
        }
        if (symbol is not null && symbol != unknownSymbol)
        {
            while ((symbol.Flags & meaning) == 0 && !dontResolveAlias && (symbol.Flags & SymbolFlags.Alias) != 0)
                symbol = ResolveAlias(symbol);
        }
        return symbol;
    }

    private Symbol? ResolveQualifiedName(Node name, Node left, Node right, SymbolFlags meaning, bool ignoreErrors, Node? location)
    {
        var ns = ResolveEntityName(left, SymbolFlags.Namespace, ignoreErrors, false, location);
        if (ns is null)
            return null;
        if (ns == unknownSymbol)
            return ns;
        var text = right.Text;
        var symbol = GetMergedSymbol(GetSymbol(GetExportsOfSymbol(ns), text, meaning));
        if (symbol is null && (ns.Flags & SymbolFlags.Alias) != 0)
            symbol = GetMergedSymbol(GetSymbol(GetExportsOfSymbol(ResolveAlias(ns)), text, meaning));
        if (symbol is null && !ignoreErrors)
        {
            if (globalObjectType is not null && (meaning & SymbolFlags.Type) != 0 && IsQualifiedName(name))
            {
                while (name.Parent is { Kind: Kind.QualifiedName } parent)
                    name = parent;
                if (!IsTypeOfExpression(name.Parent) && TryGetQualifiedNameAsValue(name) is not null)
                {
                    Error(name, Diagnostic.X_0_refers_to_a_value_but_is_being_used_as_a_type_here_Did_you_mean_typeof_0,
                        EntityNameToString(name));
                    return null;
                }
            }
            Error(right, Diagnostic.Namespace_0_has_no_exported_member_1, SymbolToString(ns), right.Text);
        }
        return symbol;
    }

    private Symbol? TryGetQualifiedNameAsValue(Node name)
    {
        var id = GetFirstIdentifier(name);
        var value = ResolveName(id, id.Text, SymbolFlags.Value, null, true, false);
        for (var n = id.Parent; value is not null && n?.Kind == Kind.QualifiedName; n = n.Parent)
            value = GetPropertyOfType(GetTypeOfSymbol(value), n.RightSlot!.Text);
        return value;
    }

    internal SymbolTable GetExportsOfSymbol(Symbol symbol)
    {
        if ((symbol.Flags & SymbolFlags.LateBindingContainer) != 0)
            return GetResolvedMembersOrExportsOfSymbol(symbol, MembersOrExportsResolutionKind.ResolvedExports);
        if ((symbol.Flags & SymbolFlags.Module) != 0)
            return GetExportsOfModule(symbol);
        return symbol.Exports ?? EmptySymbols;
    }

    private SymbolTable GetResolvedMembersOrExportsOfSymbol(Symbol symbol, MembersOrExportsResolutionKind resolutionKind)
    {
        if (!membersAndExportsLinks.TryGetValue(symbol, out var links))
            membersAndExportsLinks[symbol] = links = new SymbolTable?[2];
        if (links[(int)resolutionKind] is null)
        {
            var isStatic = resolutionKind == MembersOrExportsResolutionKind.ResolvedExports;
            var earlySymbols = isStatic
                ? (symbol.Flags & SymbolFlags.Module) != 0 ? GetExportsOfModuleWorker(symbol) : symbol.Exports
                : symbol.Members;
            earlySymbols ??= EmptySymbols;
            links[(int)resolutionKind] = earlySymbols;
            SymbolTable? lateSymbols = null;
            foreach (var decl in symbol.Declarations ?? [])
            {
                foreach (var member in GetMembersOfDeclaration(decl))
                {
                    if (isStatic == HasStaticModifier(member))
                    {
                        if (HasLateBindableName(member))
                        {
                            lateSymbols ??= new SymbolTable();
                            LateBindMember(symbol, earlySymbols, lateSymbols, member);
                        }
                        else if (HasLateBindableIndexSignature(member))
                        {
                            lateSymbols ??= new SymbolTable();
                            LateBindIndexSignature(earlySymbols, lateSymbols, member);
                        }
                    }
                }
            }
            if (isStatic && symbol.Exports?.Get(InternalSymbolName.AssignmentDeclaration)?.Declarations is { } assignments)
            {
                foreach (var member in assignments)
                {
                    if (HasLateBindableName(member))
                    {
                        lateSymbols ??= new SymbolTable();
                        LateBindMember(symbol, earlySymbols, lateSymbols, member);
                    }
                }
            }
            links[(int)resolutionKind] = CombineSymbolTables(earlySymbols, lateSymbols) ?? EmptySymbols;
        }
        return links[(int)resolutionKind]!;
    }

    // ast.GetMembersOfDeclaration
    private static IReadOnlyList<Node> GetMembersOfDeclaration(Node node) => node.Kind switch
    {
        Kind.InterfaceDeclaration or Kind.ClassDeclaration or Kind.ClassExpression or Kind.TypeLiteral => node.Members(),
        Kind.ObjectLiteralExpression => node.PropertiesList ?? (IReadOnlyList<Node>)[],
        _ => [],
    };

    private Symbol LateBindMember(Symbol parent, SymbolTable earlySymbols, SymbolTable lateSymbols, Node decl)
    {
        var links = SymbolNodeLinksOf(decl);
        if (links.ResolvedSymbol is null)
        {
            links.ResolvedSymbol = decl.Symbol();
            var declName = IsBinaryExpression(decl) ? decl.LeftSlot! : decl.Name()!;
            var t = IsElementAccessExpression(declName)
                ? CheckExpressionCached(declName.ArgumentExpression()!)
                : CheckComputedPropertyName(declName);
            if (IsTypeUsableAsPropertyName(t))
            {
                var memberName = GetPropertyNameFromType(t);
                var symbolFlags = decl.Symbol()!.Flags;
                var lateSymbol = lateSymbols.Get(memberName);
                if (lateSymbol is null)
                {
                    lateSymbol = NewSymbolEx(SymbolFlags.None, memberName, CheckFlags.Late);
                    lateSymbols.Set(memberName, lateSymbol);
                }
                if ((lateSymbol.Flags & symbolFlags.Exclusions()) != 0)
                {
                    // Duplicate identifier diagnostics are wave 2's.
                    if ((lateSymbol.Flags & SymbolFlags.Accessor) != 0 && (lateSymbol.Flags & SymbolFlags.Accessor) != (symbolFlags & SymbolFlags.Accessor))
                        lateSymbol.Flags |= SymbolFlags.Accessor;
                    lateSymbol = NewSymbolEx(SymbolFlags.None, memberName, CheckFlags.Late);
                }
                ValueSymbolLinksOf(lateSymbol).NameType = t;
                AddDeclarationToLateBoundSymbol(lateSymbol, decl, symbolFlags);
                lateSymbol.Parent ??= parent;
                links.ResolvedSymbol = lateSymbol;
            }
        }
        return links.ResolvedSymbol!;
    }

    private void LateBindIndexSignature(SymbolTable earlySymbols, SymbolTable lateSymbols, Node decl)
    {
        var indexSymbol = lateSymbols.Get(InternalSymbolName.Index);
        if (indexSymbol is null)
        {
            var early = earlySymbols.Get(InternalSymbolName.Index);
            if (early is null)
            {
                indexSymbol = NewSymbolEx(SymbolFlags.None, InternalSymbolName.Index, CheckFlags.Late);
            }
            else
            {
                indexSymbol = CloneSymbol(early);
                SetCheckFlags(indexSymbol, GetCheckFlags(indexSymbol) | CheckFlags.Late);
            }
            lateSymbols.Set(InternalSymbolName.Index, indexSymbol);
        }
        if (indexSymbol.Declarations is not { Count: > 0 } || (decl.Symbol()!.Flags & SymbolFlags.ReplaceableByMethod) == 0)
            indexSymbol.Declarations = [.. indexSymbol.Declarations ?? [], decl];
    }

    private void AddDeclarationToLateBoundSymbol(Symbol symbol, Node member, SymbolFlags symbolFlags)
    {
        LateBoundLinksOf(member.Symbol()!).LateSymbol = symbol;
        if (symbol.Declarations is not { Count: > 0 } || (member.Symbol()!.Flags & SymbolFlags.ReplaceableByMethod) == 0)
        {
            symbol.Flags |= symbolFlags;
            symbol.Declarations = [.. symbol.Declarations ?? [], member];
        }
        if ((symbolFlags & SymbolFlags.Value) != 0)
            SetValueDeclaration(symbol, member);
    }

    // Gets a SymbolTable containing both the early- and late-bound members of a symbol.
    internal SymbolTable GetMembersOfSymbol(Symbol symbol)
    {
        if ((symbol.Flags & SymbolFlags.LateBindingContainer) != 0)
            return GetResolvedMembersOrExportsOfSymbol(symbol, MembersOrExportsResolutionKind.ResolvedMembers);
        return symbol.Members ?? EmptySymbols;
    }

    private SymbolTable GetExportsOfModule(Symbol moduleSymbol)
    {
        var links = ModuleSymbolLinksOf(moduleSymbol);
        if (links.ResolvedExports is null)
        {
            if (ModuleResolver is null)
            {
                links.ResolvedExports = GetExportsOfModuleWorker(moduleSymbol);
            }
            else
            {
                var typeOnlyExportStarMap = new Dictionary<string, Node>(StringComparer.Ordinal);
                links.ResolvedExports = GetExportsOfModuleWorkerWithExportStars(moduleSymbol, typeOnlyExportStarMap);   // Checker.Modules.cs
                links.TypeOnlyExportStarMap = typeOnlyExportStarMap;
            }
        }
        return links.ResolvedExports;
    }

    // getExportsOfModuleWorker without a host's module resolution: `export *` names no module.
    private static SymbolTable GetExportsOfModuleWorker(Symbol moduleSymbol) => moduleSymbol.Exports ?? EmptySymbols;

    // ---- late-bindable names -------------------------------------------------------------

    private bool HasLateBindableName(Node node)
    {
        var name = GetNameOfDeclaration(node);
        return name is not null && IsLateBindableName(name);
    }

    private bool HasBindableName(Node node) => !HasDynamicName(node) || HasLateBindableName(node);

    private bool IsLateBindableName(Node node)
    {
        if (!IsComputedPropertyName(node) && !IsElementAccessExpression(node))
            return false;
        var expr = IsComputedPropertyName(node) ? node.Expression()! : node.ArgumentExpression()!;
        return IsEntityNameExpression(expr) && IsTypeUsableAsPropertyName(IsComputedPropertyName(node) ? CheckComputedPropertyName(node) : CheckExpressionCached(expr));
    }

    private bool HasLateBindableIndexSignature(Node node)
    {
        var name = GetNameOfDeclaration(node);
        return name is not null && IsLateBindableIndexSignature(name);
    }

    private bool IsLateBindableIndexSignature(Node node)
    {
        if (!IsComputedPropertyName(node) && !IsElementAccessExpression(node))
            return false;
        var expr = IsComputedPropertyName(node) ? node.Expression()! : node.ArgumentExpression()!;
        return IsEntityNameExpression(expr) && IsTypeUsableAsIndexSignatureDeclaration(IsComputedPropertyName(node) ? CheckComputedPropertyName(node) : CheckExpressionCached(expr));
    }

    private bool IsTypeUsableAsIndexSignatureDeclaration(Type t) => IsTypeAssignableTo(t, stringNumberSymbolType);

    // ---- type resolution stack -------------------------------------------------------------

    internal bool PushTypeResolution(object target, TypeSystemPropertyName propertyName)
    {
        var resolutionCycleStartIndex = FindResolutionCycleStartIndex(target, propertyName);
        if (resolutionCycleStartIndex >= 0)
        {
            // A cycle was found
            for (var i = resolutionCycleStartIndex; i < typeResolutions.Count; i++)
            {
                var resolution = typeResolutions[i];
                resolution.Result = false;
                typeResolutions[i] = resolution;
            }
            return false;
        }
        typeResolutions.Add(new TypeResolution(target, propertyName) { Result = true });
        return true;
    }

    // Pop an entry from the type resolution stack and return its associated result value. The result value will
    // be true if no circularities were detected, or false if a circularity was found.
    internal bool PopTypeResolution()
    {
        var lastIndex = typeResolutions.Count - 1;
        var result = typeResolutions[lastIndex].Result;
        typeResolutions.RemoveAt(lastIndex);
        return result;
    }

    private int FindResolutionCycleStartIndex(object target, TypeSystemPropertyName propertyName)
    {
        for (var i = typeResolutions.Count - 1; i >= resolutionStart; i--)
        {
            var resolution = typeResolutions[i];
            if (TypeResolutionHasProperty(resolution))
                return -1;
            if (resolution.Target == target && resolution.PropertyName == propertyName)
                return i;
        }
        return -1;
    }

    private bool TypeResolutionHasProperty(TypeResolution r) => r.PropertyName switch
    {
        TypeSystemPropertyName.Type => ValueSymbolLinksOf((Symbol)r.Target).ResolvedType is not null,
        TypeSystemPropertyName.DeclaredType => TypeAliasLinksOf((Symbol)r.Target).DeclaredType is not null,
        TypeSystemPropertyName.ResolvedTypeArguments => ((Type)r.Target).AsTypeReference()!.ResolvedTypeArguments is not null,
        TypeSystemPropertyName.ResolvedBaseTypes => ((Type)r.Target).AsInterfaceType()!.BaseTypesResolved,
        TypeSystemPropertyName.ResolvedBaseConstructorType => ((Type)r.Target).AsInterfaceType()!.ResolvedBaseConstructorType is not null,
        TypeSystemPropertyName.ResolvedReturnType => ((Signature)r.Target).ResolvedReturnType is not null,
        TypeSystemPropertyName.ResolvedBaseConstraint => ((Type)r.Target).AsConstrainedType()!.ResolvedBaseConstraint is not null,
        TypeSystemPropertyName.InitializerIsUndefined => (NodeLinksOf((Node)r.Target).Flags & NodeCheckFlags.InitializerIsUndefinedComputed) != 0,
        TypeSystemPropertyName.WriteType => ValueSymbolLinksOf((Symbol)r.Target).WriteType is not null,
        TypeSystemPropertyName.AliasTarget => AliasSymbolLinksOf((Symbol)r.Target).AliasTarget is not null,
        _ => throw new InvalidOperationException("Unhandled case in typeResolutionHasProperty"),
    };

    private Type ReportCircularityError(Symbol symbol)
    {
        var declaration = symbol.ValueDeclaration;
        // Check if variable has type annotation that circularly references the variable itself
        if (declaration is not null)
        {
            if (declaration.Type() is not null)
            {
                RecordCircularTypeFailure(declaration, $"type annotation of '{symbol.Name}'");
                Error(symbol.ValueDeclaration, Diagnostic.X_0_is_referenced_directly_or_indirectly_in_its_own_type_annotation, SymbolToString(symbol));
                return ErrorType;
            }
            // Check if variable has initializer that circularly references the variable itself
            if (noImplicitAny && (!IsParameterDeclaration(declaration) || declaration.Initializer() is not null))
                Error(symbol.ValueDeclaration, Diagnostic.X_0_implicitly_has_type_any_because_it_does_not_have_a_type_annotation_and_is_referenced_directly_or_indirectly_in_its_own_initializer, SymbolToString(symbol));
        }
        // Circularities could also result from parameters in function expressions that end up
        // having themselves as contextual types following type argument inference. In those cases
        // we have already reported an implicit any error so we don't report anything here.
        return AnyType;
    }

    private static Node? GetFirstDeclaration(Symbol? symbol) => symbol?.Declarations is { Count: > 0 } declarations ? declarations[0] : null;
}
