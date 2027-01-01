package main

import (
	"strconv"
	"strings"
	"unicode/utf16"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/binder"
	"github.com/microsoft/TypeScript/tsc/internal/locale"
)

// See BoundFile.cs for the matching representation. AST indices identify
// declarations. Number symbols at first use, following tables in insertion
// order, so independent processes agree even for anonymous and merged symbols.
func boundFile(file *ast.SourceFile, conv func(int) int) any {
	binder.BindSourceFile(file)
	nodes := []*ast.Node{}
	indices := make(map[*ast.Node]int)
	var visit func(*ast.Node) bool
	visit = func(n *ast.Node) bool {
		indices[n] = len(nodes)
		nodes = append(nodes, n)
		return n.ForEachChild(visit)
	}
	visit(file.AsNode())
	index := func(n *ast.Node) int {
		if n == nil {
			return -1
		}
		if i, ok := indices[n]; ok {
			return i
		}
		panic("binder points outside the syntax tree")
	}
	symbols := []*ast.Symbol{}
	ids := make(map[*ast.Symbol]int)
	id := func(s *ast.Symbol) int {
		if s == nil {
			return -1
		}
		if i, ok := ids[s]; ok {
			return i
		}
		i := len(symbols)
		ids[s] = i
		symbols = append(symbols, s)
		return i
	}
	// Replace only the compiler-generated portion of private and pattern
	// names. Verify the ID belongs to the actual owner before replacing it.
	name := func(s *ast.Symbol, text string) any {
		if !strings.HasPrefix(text, ast.InternalSymbolNamePrefix) {
			return jsText(text)
		}
		if strings.HasPrefix(text, ast.InternalSymbolNamePrefix+"#") && len(s.Declarations()) > 0 {
			// In a destructuring assignment the symbol's parent is the object,
			// but the private name is still scoped to its enclosing class.
			if class := ast.GetContainingClass(s.Declarations()[0]); class != nil {
				owner := class.Symbol()
				prefix := binder.GetSymbolNameForPrivateIdentifier(owner, "")
				if strings.HasPrefix(text, prefix) {
					return []any{"private", id(owner), jsText(text[len(prefix):])}
				}
			}
		}
		if strings.Contains(text, "pattern@") && len(s.Declarations()) > 0 {
			d := s.Declarations()[0]
			if d.Kind == ast.KindModuleDeclaration {
				if a := d.AsModuleDeclaration().Attributes; a != nil {
					suffix := strconv.FormatUint(uint64(ast.GetNodeId(a)), 10)
					if strings.HasSuffix(text, "pattern@"+suffix) {
						return []any{"pattern", index(a), jsText(text[1 : len(text)-len(suffix)])}
					}
				}
			}
		}
		return []any{"internal", jsText(text[1:])}
	}
	table := func(t ast.SymbolTable) [][]any {
		rows := [][]any{}
		for key, s := range t.All() {
			rows = append(rows, []any{name(s, key), id(s)})
		}
		return rows
	}
	bindings := [][]any{}
	for _, n := range nodes {
		var next *ast.Node
		if data := n.LocalsContainerData(); data != nil {
			next = data.NextContainer
		}
		bindings = append(bindings, []any{n.Flags, id(n.Symbol()), id(n.LocalSymbol()), index(next), table(n.Locals())})
	}
	globals := table(file.GlobalExports)
	patterns := [][]any{}
	for _, p := range file.PatternAmbientModules {
		patterns = append(patterns, []any{jsText(p.Pattern.Text), len(utf16.Encode([]rune(p.Pattern.Text[:p.Pattern.StarIndex]))), id(p.Symbol)})
	}
	lookup := boundLookup(file, nodes, id, index)
	rows := [][]any{}
	for i := 0; i < len(symbols); i++ {
		s := symbols[i]
		decls := []int{}
		for _, d := range s.Declarations() {
			decls = append(decls, index(d))
		}
		rows = append(rows, []any{name(s, s.Name()), s.Flags(), decls, index(s.ValueDeclaration()), id(s.Parent()), id(s.ExportSymbol()), table(s.Members()), table(s.Exports())})
	}
	var diagnostics func([]*ast.Diagnostic) [][]any
	diagnostics = func(list []*ast.Diagnostic) [][]any {
		result := [][]any{}
		for _, d := range list {
			result = append(result, []any{d.Code(), conv(d.Pos()), conv(d.End()), jsText(d.Localize(locale.Default)), diagnostics(d.RelatedInformation()), d.Category(), diagnostics(d.MessageChain())})
		}
		return result
	}
	return map[string]any{
		"count": file.SymbolCount, "external": index(file.ExternalModuleIndicator), "globals": globals, "patterns": patterns,
		"nodes": bindings, "symbols": rows, "lookup": lookup, "flow": boundFlow(nodes, indices), "diagnostics": diagnostics(file.BindDiagnostics()),
	}
}
