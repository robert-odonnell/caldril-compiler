// Overlaid into tsc/internal/testutil/tsbaseline at build time. The eligibility
// predicate follows type_symbol_baseline.go visitNode at 502a981.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified to keep each baseline row attached to its AST node.
package tsbaseline

import (
	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
)

// RillBaseline opens the native baseline walker on the program that produced
// the diagnostics. Use the actual .types writer, including its exceptions
// for aliases, JSX tags, 'any' and base classes. Preserve traversal order
// even for two identical expressions with the same text on a single line.
func RillBaseline(program compiler.ProgramLike, file *ast.SourceFile, hadErrors bool) ([]*ast.Node, func(*ast.Node) (string, int, bool)) {
	walker := newTypeWriterWalker(program, hadErrors)
	walker.currentSourceFile = file
	return forEachASTNode(file.AsNode()), func(node *ast.Node) (string, int, bool) {
		if result := walker.writeTypeOrSymbol(node, false); result != nil {
			return result.typ, result.line, true
		}
		return "", 0, false
	}
}

func RillBaselineSite(n *ast.Node, symbol bool) bool {
	return ast.IsExpressionNode(n) || n.Kind == ast.KindIdentifier || ast.IsDeclarationName(n) ||
		ast.IsQualifiedName(n) && ast.IsNameOfHeritageClauseTypeReference(n) && (symbol || ast.IsQualifiedName(n.Parent))
}
