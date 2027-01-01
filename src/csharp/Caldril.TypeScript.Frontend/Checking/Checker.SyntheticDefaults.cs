// Ported from microsoft/TypeScript (502a981), tsc/internal/checker/checker.go:
// canHaveSyntheticDefault, resolveESModuleSymbol, getTypeWithSyntheticDefaultImportType,
// createDefaultPropertyWrapperForModule, cloneTypeAsModuleType, isOnlyImportableAsDefault,
// getTypeWithSyntheticDefaultOnly, hasTypeJsonImportAttribute, checkImportDeclaration and utilities.go:
// isSyntacticDefault, isShorthandAmbientModuleSymbol.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: the analysis host has no project-reference redirects. Explicit
// extensions and optional package metadata supply the implied file format.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public string? Module { get; init; }
}

internal sealed partial class Checker
{
    // The program owns package lookup. A host without manifests can still
    // provide explicit .mts and .cts formats through the source paths.
    internal Func<SourceFile, string?>? PackageJsonType { get; init; }

    private readonly Dictionary<Type, Type> syntheticImportTypes = [];
    private readonly Dictionary<Type, Type> defaultOnlyImportTypes = [];

    // Node ESM exposes only the default export of a resolved JSON module.
    // The spelling of the specifier alone cannot identify the target.
    private bool IsOnlyImportableAsDefault(Node specifier, Symbol? module) =>
        IsNodeModuleKind && UsesEsmSyntax(specifier) &&
        module?.Declarations?.OfType<SourceFile>().FirstOrDefault() is { } file &&
        ((file.Flags & NodeFlags.JsonFile) != 0 || file.FileName.EndsWith(".d.json.ts", StringComparison.Ordinal));

    private void CheckJsonImportAttributes(Node declaration)
    {
        if (compilerOptions.GetEmitModuleKind() is not (>= ModuleKind.Node18 and <= ModuleKind.NodeNext) ||
            declaration.ImportClauseSlot?.IsTypeOnly != false || declaration.ModuleSpecifierSlot is not { } specifier ||
            !IsOnlyImportableAsDefault(specifier, ResolveImportModule(specifier, reportErrors: false)))
            return;
        if (declaration.ModuleAttributesSlot?.Children.Any(static a =>
            a.Name()?.Text == "type" && a.Expression() is { Text: "json" } value && IsStringLiteralLike(value)) != true)
            Error(specifier, Diagnostic.MissingJsonImportAttribute, compilerOptions.GetEmitModuleKind().ToString());
    }

    private static bool IsShorthandAmbientModuleSymbol(Symbol? symbol) =>
        symbol?.ValueDeclaration is { Kind: Kind.ModuleDeclaration } declaration && declaration.Body() is null;

    private static bool IsSyntacticDefault(Node declaration) =>
        declaration is { Kind: Kind.ExportAssignment, IsExportEquals: false } or
            { Kind: Kind.ExportSpecifier or Kind.NamespaceExport } || HasSyntacticModifier(declaration, ModifierFlags.Default);

    // Interop is unconditional in this pin. The legacy esModuleInterop and
    // allowSyntheticDefaultImports switches do not gate the checker's decision.
    private bool CanHaveSyntheticDefault(Symbol module, Node usage, bool dontResolveAlias)
    {
        var file = module.Declarations?.OfType<SourceFile>().FirstOrDefault();
        if (file is not null && UsesEsmSyntax(usage))
        {
            var target = ImpliedEsmFormat(file);
            if (target == false && IsNodeModuleKind)
                return true;
            if (target == true)
                return false;
        }
        if (file is null || file.IsDeclarationFile)
        {
            var declaredDefault = ResolveExportByName(module, InternalSymbolName.Default, dontResolveAlias: true);
            return declaredDefault?.Declarations?.Any(IsSyntacticDefault) != true &&
                ResolveExportByName(module, "__esModule", dontResolveAlias) is null;
        }
        if (Path.GetExtension(file.FileName) is ".js" or ".jsx" or ".mjs" or ".cjs")
            return (file.ExternalModuleIndicator is null || file.ExternalModuleIndicator == file) &&
                ResolveExportByName(module, "__esModule", dontResolveAlias) is null;
        return module.Exports?.Get(InternalSymbolName.ExportEquals) is not null;
    }

    private bool IsNodeModuleKind => compilerOptions.Module?.ToLowerInvariant() is "node16" or "node18" or "node20" or "nodenext";

    // ast.GetImpliedNodeFormatForEmitWorker. A null format means the
    // declaration file alone does not establish an ESM or CommonJS target.
    private bool? ImpliedEsmFormat(SourceFile file) => Path.GetExtension(file.FileName) switch
    {
        ".mts" or ".mjs" => true,
        ".cts" or ".cjs" => false,
        ".json" => null,
        _ => PackageJsonType?.Invoke(file) switch
        {
            "module" => true,
            "commonjs" => false,
            _ => IsNodeModuleKind ? false : null,
        },
    };

    private bool UsesEsmSyntax(Node usage)
    {
        if (usage.Parent is { } parent && IsImportCall(parent) &&
            (IsNodeModuleKind || string.Equals(compilerOptions.Module, "preserve", StringComparison.OrdinalIgnoreCase)))
            return true;
        return ImpliedEsmFormat(GetSourceFileOfNode(usage)) ??
            !string.Equals(compilerOptions.Module, "commonjs", StringComparison.OrdinalIgnoreCase);
    }

    private Type GetTypeWithSyntheticDefaultImportType(Type type, Symbol symbol, Symbol module, Node specifier)
    {
        var defaultOnly = IsOnlyImportableAsDefault(specifier, module);
        if (IsErrorType(type) || !defaultOnly && !CanHaveSyntheticDefault(module, specifier, dontResolveAlias: false))
            return type;
        var cache = defaultOnly ? defaultOnlyImportTypes : syntheticImportTypes;
        if (cache.TryGetValue(type, out var cached))
            return cached;
        var anonymous = defaultOnly ? NewSymbol(SymbolFlags.ObjectLiteral, InternalSymbolName.Object)
            : NewSymbol(SymbolFlags.TypeLiteral, InternalSymbolName.Type);
        anonymous.Declarations = module.Declarations;
        var member = NewSymbol(SymbolFlags.Alias, InternalSymbolName.Default);
        member.Parent = module;
        ValueSymbolLinksOf(member).NameType = GetStringLiteralType(InternalSymbolName.Default);
        AliasSymbolLinksOf(member).AliasTarget = ResolveSymbol(symbol);
        var members = new SymbolTable();
        members.Set(InternalSymbolName.Default, member);
        var wrapper = NewAnonymousType(anonymous, members, null, null, null);
        ValueSymbolLinksOf(anonymous).ResolvedType = wrapper;
        var result = !defaultOnly && IsValidSpreadType(type) ? GetSpreadType(type, wrapper, anonymous, ObjectFlags.None, false) : wrapper;
        cache[type] = result;
        return result;
    }

    private Symbol ResolveNamespaceImport(Symbol symbol, Symbol module, Node specifier)
    {
        var type = GetTypeOfSymbol(symbol);
        var target = module.Declarations?.OfType<SourceFile>().FirstOrDefault();
        var esmToCommonJs = target is not null && UsesEsmSyntax(specifier) && ImpliedEsmFormat(target) == false;
        if (!esmToCommonJs && !IsOnlyImportableAsDefault(specifier, module) && GetSignaturesOfStructuredType(type, SignatureKind.Call).Count == 0 &&
            GetSignaturesOfStructuredType(type, SignatureKind.Construct).Count == 0 &&
            GetPropertyOfTypeEx(type, InternalSymbolName.Default, true, false) is null)
            return symbol;

        // Namespace objects expose members and index signatures, never the
        // call signatures of a function assigned to module.exports.
        var moduleType = GetTypeWithSyntheticDefaultImportType(type, symbol, module, specifier);
        if ((moduleType.Flags & TypeFlags.StructuredType) == 0)
            return symbol;
        var resolved = ResolveStructuredTypeMembers(moduleType);
        var result = NewSymbol(symbol.Flags, symbol.Name);
        result.Declarations = symbol.Declarations is null ? null : [.. symbol.Declarations];
        result.ValueDeclaration = symbol.ValueDeclaration;
        result.Members = Clone(symbol.Members);
        result.Exports = Clone(symbol.Exports);
        result.Parent = symbol.Parent;
        ValueSymbolLinksOf(result).ResolvedType = NewAnonymousType(result, resolved.Members, null, null, resolved.IndexInfos);
        return result;
    }
}
