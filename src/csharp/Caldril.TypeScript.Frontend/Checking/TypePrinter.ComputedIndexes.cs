// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/
// nodebuilderimpl.go: indexInfoToObjectComputedNamesOrSignatureDeclaration,
// isTriviallySerializableComputedName, getPropertyNameNodeForSymbolFromNameType,
// createExpressionFromSymbolChain, symbolaccessibility.go: IsSymbolAccessibleByFlags,
// emitsupport.go: isEntityNameVisible,
// hasVisibleDeclarations, nodecopy.go: trackExistingEntityName.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: print TypeScript display text directly. An annotation edit still
// needs an index signature for a computed key whose type is not a literal.
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed partial class NodeBuilder
    {
        // An enum key is an expression in the destination scope. A type-only
        // spelling such as import("./api").E cannot qualify that expression.
        // If no visible value names the enum, print its literal key instead.
        private string? ComputedEnumKey(Symbol property, Node? destination)
        {
            if (forAnnotation || destination is null ||
                c.ValueSymbolLinksOf(property).NameType is not { Symbol: { } member } nameType ||
                (nameType.Flags & TypeFlags.EnumLiteral) == 0)
                return null;
            var saved = enclosingDeclaration;
            enclosingDeclaration = destination;
            try
            {
                var owner = c.GetParentOfSymbol(member) ?? member;
                var root = GetSymbolChain(owner, SymbolFlags.Value, yieldModule: true)[0];
                if (IsModuleRoot(root) || !IsAccessibleByName(root, SymbolFlags.Value) ||
                    root.Declarations?.Any(static d => !IsComputedNameDeclarationVisible(d, allowAlias: true)) == true)
                    return null;

                var chain = GetSymbolChain(member, SymbolFlags.Value, yieldModule: true);
                var computed = "[" + ExpressionFromSymbolChain(chain) + "]";
                ChargeText(computed.Length);
                if (writingSignature)
                    approximateLength += Encoding.UTF8.GetByteCount(computed) - 1;
                return computed;
            }
            finally
            {
                enclosingDeclaration = saved;
            }
        }

        // createExpressionFromSymbolChain. Only identifier names can
        // follow a dot. String and numeric member names use element access.
        private string ExpressionFromSymbolChain(List<Symbol> chain)
        {
            var text = new StringBuilder(DisplayName(chain[0], initial: true));
            for (var i = 1; i < chain.Count; i++)
            {
                var part = DisplayName(chain[i], initial: false);
                if (IsIdentifierText(part))
                    text.Append('.').Append(part);
                else
                    text.Append('[').Append(part).Append(']');
            }
            return text.ToString();
        }

        private void AddIndexInfoToElementList(IndexInfo info, TypeText? placeholder, List<string> elements)
        {
            // Only reuse the computed names as a group. A partial list would
            // drop the contribution made by an unprintable key.
            if (forAnnotation || enclosingDeclaration is null || info.Components is not { Count: > 0 } components ||
                !components.All(CanDisplayComputedIndexName))
            {
                elements.Add(IndexInfoToText(info, placeholder) + ";");
                return;
            }

            foreach (var component in components)
            {
                // Literal and unique-symbol keys already have a named member.
                if (c.HasLateBindableName(component))
                    continue;
                var name = PropertyNameText(component.Name()!);
                ChargeText(name.Length);
                var type = placeholder ?? TypeToText(c.GetTypeOfSymbol(component.Symbol()!));
                var suffix = component.PostfixToken()?.Kind switch
                {
                    Kind.QuestionToken => "?",
                    Kind.ExclamationToken => "!",
                    _ => "",
                };
                elements.Add((info.IsReadonly ? "readonly " : "") + name + suffix + ": " + type.Text + ";");
            }
        }

        private bool CanDisplayComputedIndexName(Node declaration)
        {
            if (declaration.Symbol() is null || declaration.Name() is not { Kind: Kind.ComputedPropertyName } name ||
                name.Expression() is not { } expression || !IsEntityNameExpression(expression))
                return false;
            var first = GetFirstIdentifier(expression);
            const SymbolFlags meaning = SymbolFlags.Value | SymbolFlags.ExportValue;
            var visible = c.ResolveName(enclosingDeclaration, first.Text, meaning, null, false, false);
            if (visible is null || visible == c.unknownSymbol ||
                visible.Declarations?.Any(static d => !IsComputedNameDeclarationVisible(d, allowAlias: true)) == true)
                return false;
            var original = c.ResolveEntityName(first, meaning, true, true, null);
            return original is null || c.GetSymbolIfSameReference(c.GetExportSymbolOfValueSymbolIfExported(visible)!,
                c.GetExportSymbolOfValueSymbolIfExported(original)!) is not null;
        }

        // File-level imports and variables can be made visible on demand.
        // Parameters inherit the visibility of the declaring signature. A
        // block-local variable cannot be named in its function's return type.
        private static bool IsComputedNameDeclarationVisible(Node node, bool allowAlias)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            node = GetRootDeclaration(node);
            switch (node.Kind)
            {
                case Kind.SourceFile or Kind.NamespaceExportDeclaration or Kind.Identifier or Kind.TypeParameter:
                    return true;
                case Kind.Parameter or Kind.ModuleBlock or Kind.Constructor or Kind.CallSignature or Kind.ConstructSignature
                    or Kind.IndexSignature or Kind.FunctionType or Kind.ConstructorType or Kind.TypeLiteral:
                    return node.Parent is { } parent && IsComputedNameDeclarationVisible(parent, allowAlias: false);
                case Kind.MethodDeclaration or Kind.MethodSignature or Kind.PropertyDeclaration or Kind.PropertySignature
                    or Kind.GetAccessor or Kind.SetAccessor:
                    return GetEffectiveDeclarationFlags(node, ModifierFlags.Private | ModifierFlags.Protected) == 0 &&
                        IsComputedNameDeclarationVisible(node.Parent!, allowAlias: false);
                case Kind.ImportClause or Kind.ImportSpecifier or Kind.NamespaceImport:
                    return allowAlias && IsComputedNameDeclarationVisible(GetDeclarationContainer(node), allowAlias: false);
                case Kind.VariableDeclaration or Kind.ModuleDeclaration or Kind.ClassDeclaration or Kind.FunctionDeclaration
                    or Kind.InterfaceDeclaration or Kind.EnumDeclaration or Kind.TypeAliasDeclaration or Kind.ImportEqualsDeclaration:
                    var container = GetDeclarationContainer(node);
                    return (allowAlias || IsGlobalSourceFile(container) || (GetCombinedModifierFlags(node) & ModifierFlags.Export) != 0 ||
                        node.Kind != Kind.ImportEqualsDeclaration && container.Kind != Kind.SourceFile && (container.Flags & NodeFlags.Ambient) != 0) &&
                        IsComputedNameDeclarationVisible(container, allowAlias: false);
                default:
                    return false;
            }
        }
    }
}
