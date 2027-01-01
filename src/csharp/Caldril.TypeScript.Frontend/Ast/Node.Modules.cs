// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/ast.go: the module
// declaration's Attributes, PatternAmbientModule, and the SourceFile fields the binder fills
// for ambient modules (PatternAmbientModules, GlobalExports).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. A ModuleDeclaration keeps its keyword (`namespace`, `module`,
// `global`) in OperatorKind.

namespace Caldril.TypeScript.Frontend.Ast;

internal partial class Node
{
    // ModuleDeclaration.Attributes: `declare module "*.css" with { ... }` (a TypeLiteral).
    internal Node? ModuleAttributesSlot { get => Get<Node>(Slot.ModuleAttributesSlot); set => Set(Slot.ModuleAttributesSlot, value); }
    internal bool IsTypeOf { get => (details & Detail.IsTypeOf) != 0; set => Set(Detail.IsTypeOf, value); } // The value side of an import type, e.g. typeof import("./file").value
}

internal sealed record PatternAmbientModule(Pattern Pattern, Symbol Symbol);

internal sealed partial class SourceFile
{
    public List<PatternAmbientModule> PatternAmbientModules { get; } = [];

    // `export as namespace N` declarations of a module declaration file.
    public SymbolTable? GlobalExports { get; set; }

    // A file of the standard library that every compilation reads, and the imports found in it.
    public bool IsShared { get; set; }
    public List<Node>? References { get; set; }
}
