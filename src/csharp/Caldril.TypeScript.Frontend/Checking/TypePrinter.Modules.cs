// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/
// nodebuilderimpl.go (serializeTypeName, symbolToTypeNode, getSymbolChain, getSpecifierForModuleSymbol,
// tryGetModuleSpecifierFromDeclarationWorker, moduleSpecifierResultForSymbol,
// createImportAttributesForModuleSpecifier, getNameOfSymbolAsWritten, isDefaultBindingContext),
// modulespecifiers/specifiers.go (computeModuleSpecifiers, processEnding),
// modulespecifiers/util.go (GetNodeModulePathParts, TryGetRealFileNameForNonJSDeclarationFileName)
// and symbolaccessibility.go (getFileSymbolIfFileSymbolExportEqualsContainer,
// hasNonGlobalAugmentationExternalModuleSymbol, getCandidateListForSymbol, trySymbolTable).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: select specifiers from the virtual program's paths and declarations.
// No disk access, package discovery or declaration emission is involved.

using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed partial class NodeBuilder
    {
        private static bool IsModuleRoot(Symbol symbol) =>
            symbol.Declarations?.Any(static d => IsModuleWithStringLiteralName(d) ||
                d is SourceFile file && IsExternalOrCommonJSModule(file)) == true;

        // An annotation copied from a different module may refer to a name
        // available only through that module's imports. Resolve it there and
        // serialize the target in the scope where the type is being shown.
        private string SerializeTypeName(Node name, SymbolFlags meaning) =>
            GetTypeNameTarget(name, meaning) is { } target ? SymbolName(target, meaning) : EntityNameText(name);

        // nodecopy.go's tryVisitTypeQuery retries an inaccessible spelling
        // before falling back to the type of the value. A private constant
        // must still print its literal type outside the declaring module.
        private bool CanSerializeTypeQuery(Node name) =>
            GetTypeNameTarget(name, SymbolFlags.Value) is { } target &&
            IsSymbolAccessible(target, SymbolFlags.Value);

        private Symbol? GetTypeNameTarget(Node name, SymbolFlags meaning)
        {
            // An ambient namespace can also be declared at script scope
            // and exposed by a separate module's export assignment. A simple
            // type name copied out of that namespace may need qualification.
            Func<Node, bool> isScope = meaning == SymbolFlags.Type && name.Kind == Kind.Identifier
                ? static node => node is SourceFile || node.Kind == Kind.ModuleDeclaration
                : static node => node is SourceFile || IsModuleWithStringLiteralName(node);
            if (!forAnnotation && enclosingDeclaration is not null &&
                (flags & TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) == 0 &&
                // Ambient modules may share a declaration file but have
                // independent lexical scopes and distinct import aliases.
                FindAncestor(name, isScope) is { } scope &&
                (scope is not SourceFile file || IsExternalOrCommonJSModule(file)) &&
                scope != FindAncestor(enclosingDeclaration, isScope) &&
                !CanReuseQualifiedTypeName(name, meaning) &&
                c.ResolveEntityName(name, meaning, true, false, name) is { } target)
            {
                if (IsModuleRoot(target))
                    return target;
                var module = c.GetParentOfSymbol(target) ?? ExportedLocalContainer(target);
                if (module is not null && (IsModuleRoot(module) ||
                    IsExportedNamespaceMember(module, target) &&
                    (meaning == SymbolFlags.Type && name.Kind == Kind.Identifier || IsSymbolAccessible(module, SymbolFlags.Namespace))))
                    return target;
            }
            return null;
        }

        // nodecopy.go's trackExistingEntityName tests the leftmost identifier
        // before serializing a new reference. A copied qualification may
        // still resolve via a global UMD alias in the destination module.
        private bool CanReuseQualifiedTypeName(Node name, SymbolFlags meaning)
        {
            if (meaning != SymbolFlags.Type || name.Kind != Kind.QualifiedName)
                return false;
            var first = GetFirstIdentifier(name);
            var original = c.ResolveEntityName(first, SymbolFlags.Namespace, true, true, null);
            var visible = c.ResolveEntityName(first, SymbolFlags.Namespace, true, true, enclosingDeclaration);
            return original is not null && visible is not null && visible != c.unknownSymbol &&
                c.GetSymbolIfSameReference(c.GetExportSymbolOfValueSymbolIfExported(visible)!,
                    c.GetExportSymbolOfValueSymbolIfExported(original)!) is not null;
        }

        private Symbol? ExportEqualsContainer(Symbol symbol)
        {
            if ((symbol.Flags & (SymbolFlags.Namespace | SymbolFlags.Class | SymbolFlags.Function)) == 0)
                return null;
            foreach (var declaration in symbol.Declarations ?? [])
            {
                var container = declaration.Parent?.Kind == Kind.ModuleBlock ? declaration.Parent.Parent : declaration.Parent;
                if (container?.Symbol() is { } owner && IsModuleRoot(owner) &&
                    owner.Exports?.Get(InternalSymbolName.ExportEquals) is { } exported &&
                    c.GetSymbolIfSameReference(exported, symbol) is not null)
                    return owner;
            }
            return null;
        }

        private static bool IsImportAlias(Symbol candidate) =>
            (candidate.Flags & SymbolFlags.Alias) != 0 &&
            candidate.Declarations?.FirstOrDefault()?.Kind is Kind.ImportClause or Kind.ImportSpecifier or
                Kind.NamespaceImport or Kind.ImportEqualsDeclaration;

        // Test the target before resolving the spelling. A different alias may
        // shadow it at the display site, even when both point to the same symbol.
        private bool IsVisibleAliasOf(string name, Symbol candidate, Symbol symbol, SymbolFlags meaning) =>
            AliasTargets(candidate, symbol) &&
            c.ResolveName(enclosingDeclaration, name, meaning, null, false, false) == candidate;

        // A locally visible name, including a renamed import, takes
        // precedence over generating an import type. Respect shadowing.
        private Symbol? ImportName(Symbol symbol, SymbolFlags meaning, bool asQualifier = false)
        {
            // A named default declaration has a separate local symbol.
            // Its written name can start a chain only in its own binding
            // context. Elsewhere the member of a qualified name is default.
            if (symbol.Name == InternalSymbolName.Default &&
                Binding.NameResolver.GetLocalSymbolForExportDefault(symbol) is { } localDefault &&
                FindAncestor(symbol.Declarations![0], IsDefaultContext) == FindAncestor(enclosingDeclaration, IsDefaultContext) &&
                c.ResolveName(enclosingDeclaration, localDefault.Name, meaning, null, false, false) is { } visible &&
                c.GetExportSymbolOfSymbol(visible) == c.GetMergedSymbol(symbol))
                return localDefault;

            for (var scope = enclosingDeclaration; scope is not null; scope = scope.Parent)
            {
                // Import declarations can also belong to ambient modules
                // and import-equals declarations to namespaces.
                if (scope.Kind is not (Kind.SourceFile or Kind.ModuleDeclaration))
                    continue;
                // An exported import-equals alias lives in exports instead
                // of locals. Keep the scope order used by trySymbolTable.
                if (Search(scope.Locals()) is { } local)
                    return local == symbol ? null : local;
                if (Search(c.GetSymbolOfDeclaration(scope)?.Exports) is { } exported)
                    return exported == symbol ? null : exported;
            }
            // Module roots bypass GetSymbolChain's ordinary global lookup.
            return IsModuleRoot(symbol) ? GlobalNamespaceAlias(symbol, meaning) : null;

            static bool IsDefaultContext(Node node) => node is SourceFile || IsAmbientModule(node);

            Symbol? Search(SymbolTable? table)
            {
                if (table is null)
                    return null;
                // Direct lookup takes priority for the symbol itself. For a
                // qualified child, a chain through an alias in this scope can
                // be found before lookup falls back to its declared parent.
                if (!asQualifier && table.Get(symbol.Name) is { } direct &&
                    c.GetExportSymbolOfSymbol(direct) == symbol && !IsModuleRoot(symbol))
                    return symbol;
                Symbol? best = null;
                foreach (var (name, candidate) in table.All())
                {
                    if (!IsImportAlias(candidate))
                        continue;
                    if (IsVisibleAliasOf(name, candidate, symbol, meaning) &&
                        (best is null || c.CompareSymbols(candidate, best) < 0))
                        best = candidate;
                }
                return best;
            }
        }

        // A namespace import can resolve to a synthetic module object with
        // a different identity from the declaring module (for example ESM
        // importing CommonJS). Test the member in the resolved export table
        // before trying to name its parent. The qualifier must be unshadowed.
        private List<Symbol>? QualifiedImportChain(Symbol symbol, SymbolFlags meaning)
        {
            if (symbol.Parent is not { } parent ||
                (parent.Flags & SymbolFlags.Namespace) == 0)
                return null;
            var left = meaning == SymbolFlags.Value ? SymbolFlags.Value : SymbolFlags.Namespace;
            for (var scope = enclosingDeclaration; scope is not null; scope = scope.Parent)
            {
                if (scope.Kind is not (Kind.SourceFile or Kind.ModuleDeclaration))
                    continue;
                // someSymbolTableInScope visits locals before exports, then
                // continues outwards. An exported import lives in exports.
                if (Search(scope.Locals(), out var chain) || Search(c.GetSymbolOfDeclaration(scope)?.Exports, out chain))
                    return chain;
            }
            return null;

            bool Search(SymbolTable? table, out List<Symbol>? chain)
            {
                chain = null;
                if (table is null)
                    return false;
                // Within a table a direct name or unqualified alias is
                // shorter. Leave its ordinary spelling to ImportName.
                if (table.Get(symbol.Name) is { } direct && c.GetExportSymbolOfSymbol(direct) == symbol)
                    return true;
                Symbol? best = null;
                Symbol? member = null;
                foreach (var (name, candidate) in table.All())
                {
                    if (!IsImportAlias(candidate))
                        continue;
                    if (IsVisibleAliasOf(name, candidate, symbol, meaning))
                        return true;
                    // Named imports may also name a namespace. The resolved
                    // export table determines whether they qualify a member.
                    var module = c.ResolveAlias(candidate);
                    if ((module.Flags & SymbolFlags.Namespace) == 0 ||
                        c.GetExportsOfSymbol(module).Get(symbol.Name) is not { } exported ||
                        c.GetSymbolIfSameReference(exported, symbol) is null ||
                        c.ResolveName(enclosingDeclaration, name, left, null, false, false) != candidate ||
                        best is not null && c.CompareSymbols(candidate, best) >= 0)
                        continue;
                    best = candidate;
                    member = exported;
                }
                if (best is not null)
                    chain = [best, member!];
                return chain is not null;
            }
        }

        // isAccessible in symbolaccessibility.go follows reexports even
        // when the intermediate alias also supplies a namespace.
        private bool AliasTargets(Symbol alias, Symbol symbol)
        {
            var sought = c.GetMergedSymbol(symbol);
            HashSet<Symbol>? seen = null;
            while (true)
            {
                var target = c.GetMergedSymbol(c.ResolveAlias(alias))!;
                if (target == sought)
                    return true;
                if ((target.Flags & SymbolFlags.Alias) == 0 || !(seen ??= [alias]).Add(target))
                    return false;
                alias = target;
            }
        }

        // Members of an export= namespace can also be named through the
        // containing module. An existing import alias takes priority. For
        // equal-length alternatives use the same declaration order as tsc.
        private Symbol PreferredModuleParent(Symbol parent, SymbolFlags meaning)
        {
            if (enclosingDeclaration is not null && ExportEqualsContainer(parent) is { } module &&
                c.CompareSymbols(module, parent) < 0)
                return ImportName(parent, meaning) ?? GlobalNamespaceAlias(parent, meaning) ?? module;
            return parent;
        }

        // The path may have been cached for a different reference in the
        // same file. Read attributes from this declaration and check that
        // resolving the generated path with them still selects this module.
        private Type? ImportAttributesForDisplay(Symbol module, string path)
        {
            if (enclosingDeclaration is { } declaration)
            {
                var original = declaration.Kind switch
                {
                    Kind.VariableDeclaration or Kind.BindingElement =>
                        FindAncestor(declaration.Initializer(), IsImportCall)?.ArgumentsList?.FirstOrDefault(),
                    Kind.ImportType => declaration.Type()?.Expression(),
                    _ => GetModuleSpecifierForImportOrExport(declaration) ?? GetModuleSpecifierFromNode(declaration),
                };
                if (original is { Kind: Kind.StringLiteral, Parent: { } parent } &&
                    (parent.ModuleAttributesSlot is not null || parent.Kind == Kind.LiteralType && parent.Parent?.ModuleAttributesSlot is not null ||
                        IsImportCall(parent) && parent.ArgumentsList is { Count: > 1 }))
                {
                    // resolveExternalModule rechecks a variable declaration
                    // in its file's default mode. A nested import() uses its
                    // own mode and need not have populated that resolution.
                    if (IsImportCall(parent) && GetDeclarationOfKind(module, Kind.SourceFile) is SourceFile target)
                    {
                        var file = GetSourceFileOfNode(declaration);
                        if (c.ImpliedEsmFormat(file) is not { } mode || c.ExistingSpecifier(file, target, mode) != path)
                            return null;
                    }
                    var usage = original.Text == path ? original : new Node(Kind.StringLiteral, -1, -1) { Text = path, Parent = parent };
                    if (c.ResolveImportModule(usage, reportErrors: false) is { } resolved &&
                        c.GetMergedSymbol(resolved) == c.GetMergedSymbol(module))
                        return c.GetImportAttributesTypeForModuleSpecifier(original);
                }
            }

            // At other locations a wildcard module can still require the
            // structural attributes declared by the selected pattern.
            return module.Declarations?.FirstOrDefault(IsModuleWithStringLiteralName)?.ModuleAttributesSlot is { } attributes
                ? c.GetTypeFromTypeNode(attributes) : null;
        }

        private string ImportTypeText(Symbol module)
        {
            // A reference from a CommonJS file to an ES module needs
            // an explicit import mode in a Node16/NodeNext import type.
            var esm = c.IsNodeModuleKind &&
                GetDeclarationOfKind(module, Kind.SourceFile) is SourceFile target &&
                FindAncestor(enclosingDeclaration, static d => d is SourceFile) is SourceFile context &&
                c.GetEmitModuleFormatOfFile(target) == ModuleKind.ESNext &&
                c.GetEmitModuleFormatOfFile(context) != ModuleKind.ESNext;
            var path = ModuleSpecifier(module, esm);
            if (writingSignature)
                approximateLength += Encoding.UTF8.GetByteCount(path) + 10;
            var specifier = QuoteString(path);
            var attributes = ImportAttributesForDisplay(module, path);
            if (!esm && attributes is null)
                return "import(" + specifier + ")";
            var entries = new List<string>();
            if (esm)
            {
                if (writingSignature)
                    approximateLength += "resolution-mode".Length + "import".Length + 6;
                entries.Add("\"resolution-mode\": \"import\"");
            }
            if (attributes is not null)
            {
                var properties = c.GetPropertiesOfType(attributes);
                foreach (var property in properties.OrderBy(static p => p.Name, StringComparer.Ordinal))
                {
                    var type = c.GetTypeOfSymbol(property);
                    if ((type.Flags & TypeFlags.StringLiteral) == 0)
                        continue;
                    var name = IsIdentifierText(property.Name) ? property.Name : QuoteString(property.Name);
                    var value = GetStringLiteralValue(type);
                    if (writingSignature)
                        approximateLength += Encoding.UTF8.GetByteCount(name) + Encoding.UTF8.GetByteCount(value) + 4;
                    entries.Add(name + ": " + QuoteString(value));
                }
            }
            if (entries.Count != 0)
            {
                if (writingSignature)
                    approximateLength += 16 + 2 * (entries.Count - 1);
                specifier += ", { with: { " + string.Join(", ", entries) + " } }";
            }
            return "import(" + specifier + ")";
        }

        private static readonly string[] ModuleExtensions =
            [".d.mts", ".d.cts", ".d.ts", ".mts", ".cts", ".tsx", ".ts", ".jsx", ".js"];

        private string ModuleSpecifier(Symbol module, bool forceImport = false)
        {
            if (GetDeclarationOfKind(module, Kind.SourceFile) is not SourceFile target)
            {
                var ambient = module.Declarations!.First(IsModuleWithStringLiteralName);
                return ambient.Name()!.Text;
            }
            // Without an enclosing file (e.g. signature display), TypeScript
            // uses the unquoted module symbol name, including the full path.
            if (FindAncestor(enclosingDeclaration, static d => d is SourceFile) is not SourceFile context)
                return module.Name is ['"', .., '"'] ? module.Name[1..^1] : target.FileName;

            var targetMode = forceImport ? true : c.ImpliedEsmFormat(context);
            if (c.ExistingSpecifier(context, target, targetMode) is { } existing)
                return existing;
            if (c.PackageSpecifier?.Invoke(context, target, enclosingDeclaration) is { } package)
                return package;

            var from = context.FileName.Replace('\\', '/');
            var path = target.FileName.Replace('\\', '/');
            var parts = from.Split('/');
            var destination = path.Split('/');
            var common = 0;
            while (common < parts.Length - 1 && common < destination.Length - 1 && parts[common] == destination[common])
                common++;
            var modules = Array.LastIndexOf(destination, "node_modules");
            // A transitive package may only be reachable through an outer
            // node_modules. Keep the intervening package and node_modules
            // components in the name, as tryGetModuleNameAsNodeModule does.
            var prefix = modules > common ? Array.IndexOf(destination, "node_modules") : modules;
            string specifier;
            // A package's own export assignment can qualify an otherwise
            // inaccessible namespace member. Name its declaration entry by
            // the same bare package name as an external consumer, never ".".
            var ownPackageEntry = context == target && destination[^1] == "index.d.ts";
            var packageEnd = modules >= 0 && modules + 1 < destination.Length
                ? modules + (destination[modules + 1].StartsWith('@') ? 3 : 2) : -1;
            if (prefix >= 0 && prefix <= common && (common < packageEnd || ownPackageEntry && common == packageEnd))
            {
                // modulespecifiers/specifiers.go and module/util.go
                // GetPackageNameFromTypesPackageName: @types/scope__name
                // supplies declarations for the import "@scope/name".
                specifier = string.Join('/', destination.Skip(prefix + 1));
                if (specifier.StartsWith("@types/", StringComparison.Ordinal))
                {
                    specifier = specifier["@types/".Length..];
                    var scope = specifier.IndexOf("__", StringComparison.Ordinal);
                    if (scope >= 0)
                        specifier = "@" + specifier[..scope] + "/" + specifier[(scope + 2)..];
                }
            }
            else
            {
                var relative = string.Join('/', destination.Skip(common));
                specifier = common == parts.Length - 1 ? "./" + relative
                    : string.Concat(Enumerable.Repeat("../", parts.Length - 1 - common)) + relative;
            }
            // processEnding restores an arbitrary extension before applying
            // the ordinary JS/TS ending preference. Only inspect the basename.
            if (specifier.EndsWith(".ts", StringComparison.Ordinal) && !specifier.EndsWith(".d.ts", StringComparison.Ordinal))
            {
                var marker = specifier.IndexOf(".d.", specifier.LastIndexOf('/') + 1, StringComparison.Ordinal);
                if (marker >= 0)
                {
                    var stem = specifier[..^3];
                    return stem[..marker] + stem[stem.LastIndexOf('.')..];
                }
            }
            foreach (var extension in ModuleExtensions)
            {
                if (!specifier.EndsWith(extension, StringComparison.Ordinal))
                    continue;
                // processEnding: TS source paths can keep their extension.
                // Never synthesize a .d.ts import. Prefer the extensionless
                // spelling where allowed, or the JavaScript path in Node ESM.
                if (IsExternalModuleNameRelative(specifier) && c.PreferTypeScriptEnding(context, targetMode))
                {
                    if (extension is ".ts" or ".tsx" or ".mts" or ".cts")
                        return specifier;
                    if (extension == ".d.ts" && !c.IsNodeModuleKind)
                        return specifier[..^extension.Length];
                }
                specifier = specifier[..^extension.Length];
                if (extension is ".d.mts" or ".mts")
                    return specifier + ".mjs";
                if (extension is ".d.cts" or ".cts")
                    return specifier + ".cjs";
                if ((targetMode == true || c.usesImportExtensions.Contains(context)) &&
                    (IsExternalModuleNameRelative(specifier) || !specifier.EndsWith("/index", StringComparison.Ordinal)))
                    return specifier + ".js";
                break;
            }
            if (specifier.EndsWith("/index", StringComparison.Ordinal))
                specifier = specifier[..^"/index".Length];
            return specifier;
        }
    }
}
