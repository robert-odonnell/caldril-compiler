// Overlaid into tsc/internal/testrunner for the pinned checker comparison.
// Facts are keyed by a source file, raw UTF-16 AST range and numeric node kind.
package testrunner

import (
	"context"
	"fmt"
	"strings"
	"unicode/utf8"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/bundled"
	"github.com/microsoft/TypeScript/tsc/internal/checker"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
	"github.com/microsoft/TypeScript/tsc/internal/scanner"
	"github.com/microsoft/TypeScript/tsc/internal/stringutil"
	"github.com/microsoft/TypeScript/tsc/internal/testutil/tsbaseline"
)

func utf16Position(file *ast.SourceFile, pos int) int {
	if file == nil || pos < 0 {
		return pos
	}
	return file.GetPositionMap().UTF8ToUTF16(pos)
}

func normalizedName(file *ast.SourceFile) string {
	if file == nil {
		return ""
	}
	name := file.FileName().AsString()
	if strings.HasPrefix(name, bundled.LibPath().AsString()+"/") {
		return file.FileName().BaseName()
	}
	return name
}

// The scanner represents lone surrogates in WTF-8. Match System.Text.Json
// (one replacement character per unpaired UTF-16 code unit, not per byte).
func factText(text string) string {
	if utf8.ValidString(text) {
		return text
	}
	var out strings.Builder
	text = stringutil.CombineSurrogatePairs(text)
	for len(text) > 0 {
		r, size := stringutil.DecodeJSStringRune(text)
		out.WriteRune(r)
		text = text[size:]
	}
	return out.String()
}

// Normalize allocation IDs only on compiler-generated names. Ordered
// declaration locations below distinguish different owners of the same name.
func factName(name string) string {
	if internal, ok := strings.CutPrefix(name, ast.InternalSymbolNamePrefix); ok {
		if strings.HasPrefix(internal, "#") {
			if _, tail, ok := strings.Cut(internal, "@"); ok {
				name = ast.InternalSymbolNamePrefix + "#@" + tail
			}
		} else if strings.HasPrefix(internal, "@") || strings.Contains(internal, "\"pattern@") {
			if at := strings.LastIndexByte(name, '@'); at > 1 {
				name = name[:at]
			}
		}
	}
	return factText(ast.EscapeAllInternalSymbolNames(name))
}

func factDeclaration(node *ast.Node) any {
	if node == nil {
		return nil
	}
	file := ast.GetSourceFileOfNode(node)
	return [4]any{normalizedName(file), utf16Position(file, node.Pos()), utf16Position(file, node.End()), node.Kind}
}

func captureFacts(program compiler.ProgramLike, file *ast.SourceFile, hadErrors bool) any {
	nodes, typeAt := tsbaseline.RillBaseline(program, file, hadErrors)
	types := [][4]any{}
	// Match each printed baseline row to its 0-based source line and
	// trivia-free start without copying the text of nested expressions.
	sites := [][2]int{}
	symbols := [][5]any{}
	signatures := [][6]any{}
	errors := [][5]any{}

	// A failed API query must be counted separately from a missing result.
	// Continue to query other sites in the file, including the other passes.
	probe := func(metric string, n *ast.Node, query func(start, end int)) {
		start, end := utf16Position(file, n.Pos()), utf16Position(file, n.End())
		defer func() {
			if failure := recover(); failure != nil {
				errors = append(errors, [5]any{metric, start, end, n.Kind, fmt.Sprint(failure)})
			}
		}()
		query(start, end)
	}

	for _, n := range nodes {
		if tsbaseline.RillBaselineSite(n, false) {
			probe("type", n, func(start, end int) {
				if text, line, ok := typeAt(n); ok {
					actual := scanner.SkipTrivia(file.Text(), n.Pos())
					sites = append(sites, [2]int{line, utf16Position(file, actual)})
					types = append(types, [4]any{start, end, n.Kind, factText(text)})
				}
			})
		}
	}

	c, done := program.Program().GetTypeCheckerForFile(context.Background(), file)
	defer done()
	cache := make(map[*ast.Symbol]any)
	describe := func(s *ast.Symbol) any {
		if s == nil {
			return nil
		}
		if row, ok := cache[s]; ok {
			return row
		}
		declarations := make([]any, len(s.Declarations()))
		for i, decl := range s.Declarations() {
			declarations[i] = factDeclaration(decl)
		}
		row := [2]any{factName(s.Name()), declarations}
		cache[s] = row
		return row
	}

	// Compare both ends of an import or re-export. The printed .symbols
	// baseline collapses declarations past the fifth one and hides library
	// offsets, so ask for the complete symbol directly at the same sites.
	for _, n := range nodes {
		if tsbaseline.RillBaselineSite(n, true) {
			probe("symbol", n, func(start, end int) {
				if s := c.GetSymbolAtLocation(n); s != nil {
					var target *ast.Symbol
					if s.Flags()&ast.SymbolFlagsAlias != 0 {
						target = c.GetAliasedSymbol(s)
					}
					symbols = append(symbols, [5]any{start, end, n.Kind, describe(s), describe(target)})
				}
			})
		}
	}

	// Include calls whose selected overload is synthetic. A null declaration
	// still has a signature, and the explicit instantiation can carry type
	// arguments that never appear in the parameter or return type.
	for _, n := range nodes {
		if ast.IsCallLikeExpression(n) {
			probe("signature", n, func(start, end int) {
				sig := c.GetResolvedSignature(n)
				text := c.SignatureToStringEx(sig, nil, checker.TypeFormatFlagsNone, nil)
				args := []string{}
				for _, arg := range c.GetTypeArgumentsForResolvedSignature(sig) {
					const flags = checker.TypeFormatFlagsNoTruncation | checker.TypeFormatFlagsAllowUniqueESSymbolType
					args = append(args, factText(c.TypeToStringEx(arg, nil, flags, nil)))
				}
				signatures = append(signatures, [6]any{start, end, n.Kind, factDeclaration(sig.Declaration()), factText(text), args})
			})
		}
	}
	return map[string]any{"types": types, "sites": sites, "symbols": symbols, "signatures": signatures, "errors": errors}
}
