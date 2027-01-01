package main

import (
	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/binder"
	"github.com/microsoft/TypeScript/tsc/internal/core"
)

// Probe lexical lookup at every identifier site, even declarations and
// unresolved names. A script contributes its own globals. A module's bindings
// stay local. The checker is responsible for following aliases across files.
func boundLookup(file *ast.SourceFile, nodes []*ast.Node, symbolID func(*ast.Symbol) int, index func(*ast.Node) int) any {
	options := &core.CompilerOptions{Target: core.ScriptTargetESNext}
	resolver := binder.NameResolver{CompilerOptions: options}
	if ast.IsGlobalSourceFile(file.AsNode()) {
		resolver.Globals = file.AsNode().Locals()
	}
	refs := binder.NewReferenceResolver(options, binder.ReferenceResolverHooks{ResolveName: resolver.Resolve})
	const reference = ast.SymbolFlagsValue | ast.SymbolFlagsExportValue | ast.SymbolFlagsAlias
	rows := make([][11]any, 0)
	for i, node := range nodes {
		if node.Kind != ast.KindIdentifier {
			continue
		}
		lookup := func(meaning ast.SymbolFlags, excludeGlobals bool) int {
			return symbolID(resolver.Resolve(node, node.Text(), meaning, nil, false, excludeGlobals))
		}
		declarations := refs.GetReferencedValueDeclarations(node)
		ids := make([]int, len(declarations))
		for j, declaration := range declarations {
			ids[j] = index(declaration)
		}
		rows = append(rows, [11]any{i, lookup(ast.SymbolFlagsValue, false), lookup(ast.SymbolFlagsType, false),
			lookup(ast.SymbolFlagsNamespace, false), lookup(reference, false), lookup(reference, true),
			index(refs.GetReferencedValueDeclaration(node)), index(refs.GetReferencedImportDeclaration(node)),
			index(refs.GetReferencedExportContainer(node, false)), index(refs.GetReferencedExportContainer(node, true)), ids})
	}
	return rows
}
