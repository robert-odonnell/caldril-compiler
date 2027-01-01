// Triage only. The raw comparison still records every different display string.
// This worker compares the information written in the two displays. It does
// not resolve names or prove that different aliases denote the same type.
package testrunner

import (
	"bufio"
	"encoding/json"
	"fmt"
	"os"
	"slices"
	"strconv"
	"strings"
	"testing"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/core"
	"github.com/microsoft/TypeScript/tsc/internal/parser"
)

type presentationPair struct {
	Kind  string `json:"kind"`
	Left  string `json:"left"`
	Right string `json:"right"`
}

type presentationResult struct {
	Equivalent bool   `json:"equivalent"`
	Reason     string `json:"reason"`
}

func TestRillPresentation(t *testing.T) {
	if os.Getenv("RILL_TS_PRESENTATION") != "1" {
		t.Skip("set RILL_TS_PRESENTATION=1 to compare display pairs on stdin")
	}
	lines := bufio.NewScanner(os.Stdin)
	lines.Buffer(nil, 16<<20)
	for lines.Scan() {
		var pair presentationPair
		if err := json.Unmarshal(lines.Bytes(), &pair); err != nil {
			t.Fatal(err)
		}
		data, err := json.Marshal(comparePresentation(pair))
		if err != nil {
			t.Fatal(err)
		}
		fmt.Printf("CALDRIL %s\n", data)
	}
	if err := lines.Err(); err != nil {
		t.Fatal(err)
	}
}

func comparePresentation(pair presentationPair) (result presentationResult) {
	// A failed parse never turns an observation into a match.
	defer func() {
		if recover() != nil {
			result = presentationResult{Reason: "unparsed"}
		}
	}()
	if len(pair.Left) > 65536 || len(pair.Right) > 65536 {
		return presentationResult{Reason: "limit"}
	}
	left, right := parsePresentation(pair.Kind, pair.Left), parsePresentation(pair.Kind, pair.Right)
	if left == nil || right == nil {
		return presentationResult{Reason: "unparsed"}
	}
	if left.key(false) == right.key(false) {
		return presentationResult{true, "same-syntax"}
	}
	if left.hasUnion && right.hasUnion && left.key(true) == right.key(true) {
		return presentationResult{true, "union-order"}
	}
	return presentationResult{Reason: "different"}
}

type presentation struct {
	root     *ast.Node
	source   string
	hasUnion bool
}

func parsePresentation(kind, text string) *presentation {
	text = strings.TrimSpace(text)
	// Refuse elisions, comments, and text that may have been replaced by
	// the JSON decoder (e.g. a lone surrogate). Keep legal rest parameters.
	if text == "" || strings.Contains(text, "... ") || strings.Contains(text, "…") ||
		strings.Contains(text, "/*") || strings.Contains(text, "//") || strings.ContainsRune(text, '\uFFFD') {
		return nil
	}
	prefix, suffix := "type RillDisplay = ", ""
	switch kind {
	case "types":
	case "signatures":
		prefix, suffix = "interface RillDisplay { ", " }"
	default:
		return nil
	}
	source := prefix + text + suffix
	file := parser.ParseSourceFile(ast.SourceFileParseOptions{FileName: "/display.ts", PathKey: "/display.ts"}, source, core.ScriptKindTS)
	if len(file.Diagnostics()) != 0 || len(file.Statements.Nodes) != 1 {
		return nil
	}
	declaration := file.Statements.Nodes[0]
	var root *ast.Node
	if kind == "types" && declaration.Kind == ast.KindTypeAliasDeclaration {
		root = declaration.Type()
	} else if kind == "signatures" && declaration.Kind == ast.KindInterfaceDeclaration && len(declaration.Members()) == 1 {
		root = declaration.Members()[0]
		if (root.Kind != ast.KindCallSignature && root.Kind != ast.KindConstructSignature) || root.Type() == nil {
			return nil
		}
	}
	if root == nil || root.End() != len(prefix)+len(text) || strings.TrimSpace(source[root.Pos():root.End()]) != text {
		return nil
	}
	return &presentation{root, source, false}
}

func (p *presentation) key(sortUnions bool) string {
	var key strings.Builder
	p.write(&key, p.root, sortUnions, 0)
	return key.String()
}

// Serialize an ordered tree, retaining unvisited syntax between children.
// For example, a TypeOperator's operator is a field, not an AST child.
// Quote each token fragment separately so that text can never masquerade
// as tree structure. Only unions are compared as multisets on the second pass.
func (p *presentation) write(key *strings.Builder, node *ast.Node, sortUnions bool, depth int) {
	if depth > 256 || ast.NodeIsMissing(node) {
		panic("incomplete or deeply nested display")
	}
	if node.Kind == ast.KindParenthesizedType {
		p.write(key, node.Type(), sortUnions, depth+1)
		return
	}
	if parent := node.Parent; parent != nil && parent.Kind == ast.KindPropertySignature && parent.Name() == node {
		name := node
		if name.Kind == ast.KindComputedPropertyName && name.Expression().Kind == ast.KindStringLiteral {
			name = name.Expression()
		}
		if name.Kind == ast.KindIdentifier || name.Kind == ast.KindStringLiteral {
			key.WriteString("property" + strconv.Quote(name.Text()))
			return
		}
	}
	key.WriteByte('(')
	key.WriteString(strconv.Itoa(int(node.Kind)))
	if node.Kind == ast.KindStringLiteral {
		key.WriteString(strconv.Quote(node.Text()))
	} else if node.Kind == ast.KindUnionType {
		p.hasUnion = true
		var parts []string
		node.ForEachChild(func(child *ast.Node) bool {
			var part strings.Builder
			p.write(&part, child, sortUnions, depth+1)
			parts = append(parts, part.String())
			return false
		})
		if sortUnions {
			slices.Sort(parts)
		}
		for _, part := range parts {
			key.WriteString(part)
		}
	} else {
		pos := node.Pos()
		node.ForEachChild(func(child *ast.Node) bool {
			key.WriteString(strconv.Quote(strings.TrimSpace(p.source[pos:child.Pos()])))
			p.write(key, child, sortUnions, depth+1)
			pos = child.End()
			return false
		})
		tail := strings.TrimSpace(p.source[pos:node.End()])
		// An optional final separator belongs to the type member, and
		// cannot change the order or grouping of the parsed members.
		switch node.Kind {
		case ast.KindCallSignature, ast.KindConstructSignature, ast.KindMethodSignature,
			ast.KindPropertySignature, ast.KindIndexSignature:
			if tail == ";" || tail == "," {
				tail = ""
			}
		}
		key.WriteString(strconv.Quote(tail))
	}
	key.WriteByte(')')
}

func TestRillPresentationPairs(t *testing.T) {
	for _, c := range []struct{ kind, left, right, reason string }{
		{"types", "((A | B))[]", "(A|B)[]", "same-syntax"},
		{"types", `'a\u0020b'`, `"a b"`, "same-syntax"},
		{"types", `{ ["a"]?: 'x'; b: B; }`, `{a?: "x", "b": B}`, "same-syntax"},
		{"types", "string | null | undefined", "undefined | string | null", "union-order"},
		{"signatures", "(x: A | B): 'ok'", "(x:B|A): \"ok\"", "union-order"},
		{"signatures", "new (x: (A)): T", "new (x:A): T", "same-syntax"},
		{"types", "A|B[]", "(A|B)[]", "different"},
		{"types", "string | undefined", "string", "different"},
		{"types", "T", "globalThis.T", "different"},
		{"types", "A & B", "B & A", "different"},
		{"types", "readonly T[]", "keyof T[]", "different"},
		{"types", "{ [name]: A }", "{ name: A }", "different"},
		{"types", "{ a?: T }", "{ a: T | undefined }", "different"},
		{"types", "{ readonly a: T }", "{ a: T }", "different"},
		{"types", "'x  y'", "'x y'", "different"},
		{"types", "{ (x: A): B; (x: C): D }", "{ (x: C): D; (x: A): B }", "different"},
		{"signatures", "(...x: A[]): B", "(x: A[]): B", "different"},
		{"types", "{ x: T; ... 8 more ... }", "{ x: T; ... 8 more ... }", "unparsed"},
		{"types", "A; type X = B", "A", "unparsed"},
		{"types", "bad<", "bad<", "unparsed"},
		{"signatures", "(x: A): B; (x: C): D", "(x: A): B", "unparsed"},
	} {
		got := comparePresentation(presentationPair{c.kind, c.left, c.right})
		if got.Reason != c.reason || got.Equivalent != (c.reason == "same-syntax" || c.reason == "union-order") {
			t.Errorf("%s %q / %q: %+v, want %s", c.kind, c.left, c.right, got, c.reason)
		}
	}
}
