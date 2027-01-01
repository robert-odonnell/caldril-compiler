// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/binder.go:
// namespaces and ambient modules. Binder.notConstEnumOnlyModules, bindModuleDeclaration,
// declareModuleSymbol, bindNamespaceExportDeclaration and errorOnFirstToken; the
// ambient-module branch of getDeclarationName is in Binder.cs, where upstream has it.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Includes bindCommonJSTypeExports for TypeScript export assignments.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed partial class Binder
{
    private readonly HashSet<Symbol> notConstEnumOnlyModules = [];

    // TypeScript permits declaration files to attach types and namespaces
    // to an export assignment. Wait for the entire container so declaration
    // order does not change which symbols are visible via the assignment.
    private static void BindCommonJSTypeExports(Symbol module)
    {
        if (module.Exports?.Get(InternalSymbolName.ExportEquals) is not { } assignment)
            return;
        foreach (var (_, symbol) in module.Exports.All())
        {
            if (symbol.Name == InternalSymbolName.ExportEquals ||
                (symbol.Flags & (SymbolFlags.Type | SymbolFlags.Namespace)) == 0)
                continue;
            SymbolTables.GetExports(assignment).Set(symbol.Name, symbol);
            assignment.Flags |= SymbolFlags.NamespaceModule;
        }
    }

    private void BindModuleDeclaration(Node node)
    {
        SetExportContextFlag(node);
        if (IsAmbientModule(node))
        {
            if (HasSyntacticModifier(node, ModifierFlags.Export))
                ErrorOnFirstToken(node, Diagnostic.X_export_modifier_cannot_be_applied_to_ambient_modules_and_module_augmentations_since_they_are_always_visible);
            if (IsModuleAugmentationExternal(node))
            {
                DeclareModuleSymbol(node);
            }
            else
            {
                var name = node.Name()!;
                var symbol = DeclareSymbolAndAddToSymbolTable(node, SymbolFlags.ValueModule);
                if (IsStringLiteral(name))
                {
                    var attributes = node.ModuleAttributesSlot;
                    var pattern = TryParsePattern(name.Text);
                    if (!pattern.IsValid())
                    {
                        // An invalid pattern - must have multiple wildcards.
                        ErrorOnFirstToken(name, Diagnostic.Pattern_0_can_have_at_most_one_Asterisk_character, name.Text);
                    }
                    else if (pattern.StarIndex >= 0)
                    {
                        file.PatternAmbientModules.Add(new PatternAmbientModule(pattern, symbol));
                    }
                    else if (attributes is not null)
                    {
                        ErrorOnNode(name, Diagnostic.An_ambient_module_declaration_with_import_attributes_must_use_a_pattern_name_with_an_Asterisk_character);
                    }
                }
            }
        }
        else
        {
            var state = DeclareModuleSymbol(node);
            if (state != ModuleInstanceState.NonInstantiated)
            {
                var symbol = node.Symbol()!;
                // if module was already merged with some function, class or non-const enum, treat it as non-const-enum-only
                var constEnumOnlyModule = (symbol.Flags & (SymbolFlags.Function | SymbolFlags.Class | SymbolFlags.RegularEnum)) == 0 &&
                    // Current must be `const enum` only
                    state == ModuleInstanceState.ConstEnumOnly &&
                    // Can't have been set to 'false' in a previous merged symbol. ('undefined' OK)
                    !notConstEnumOnlyModules.Contains(symbol);
                if (constEnumOnlyModule)
                {
                    symbol.Flags |= SymbolFlags.ConstEnumOnlyModule;
                }
                else
                {
                    symbol.Flags &= ~SymbolFlags.ConstEnumOnlyModule;
                    notConstEnumOnlyModules.Add(symbol);
                }
            }
        }
    }

    private ModuleInstanceState DeclareModuleSymbol(Node node)
    {
        var state = GetModuleInstanceState(node);
        var instantiated = state != ModuleInstanceState.NonInstantiated;
        DeclareSymbolAndAddToSymbolTable(node, instantiated ? SymbolFlags.ValueModule : SymbolFlags.NamespaceModule);
        return state;
    }

    private void BindNamespaceExportDeclaration(Node node)
    {
        if (node.Modifiers() is not null)
            ErrorOnNode(node, Diagnostic.Modifiers_cannot_appear_here);
        if (!IsSourceFile(node.Parent))
            ErrorOnNode(node, Diagnostic.Global_module_exports_may_only_appear_at_top_level);
        else if (!IsExternalModule((SourceFile)node.Parent!))
            ErrorOnNode(node, Diagnostic.Global_module_exports_may_only_appear_in_module_files);
        else if (!((SourceFile)node.Parent!).IsDeclarationFile)
            ErrorOnNode(node, Diagnostic.Global_module_exports_may_only_appear_in_declaration_files);
        else
            DeclareSymbol(file.GlobalExports ??= new SymbolTable(), file.Symbol(), node, SymbolFlags.Alias);
    }
}
