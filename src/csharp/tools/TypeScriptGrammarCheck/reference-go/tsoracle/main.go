// tsoracle: a syntax-only oracle over the pinned Microsoft TypeScript Go parser.
//
// Reads JSON lines {"path": display, "file": absolute} on stdin (or {"path", "source"}),
// parses each with tsc/internal/parser.ParseSourceFile and writes one JSON line per
// input: the parser (syntactic) diagnostics and, with "nodes": true, a flat node list.
// Offsets are converted from the parser's UTF-8 byte offsets to UTF-16 code units, the
// unit RDPG reports. "ast": true requests the binder input in ForEachChild
// order. The row layout is documented alongside the comparison test.
//
// This program imports internal packages of github.com/microsoft/TypeScript/tsc, so it is
// built inside that module with `go build -overlay` (see build.sh). It calls upstream; it
// copies no upstream source. Upstream is licensed under Apache-2.0.
package main

import (
	"bufio"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"os"
	"strings"
	"unicode/utf16"
	"unicode/utf8"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/core"
	"github.com/microsoft/TypeScript/tsc/internal/parser"
	"github.com/microsoft/TypeScript/tsc/internal/scanner"
	"github.com/microsoft/TypeScript/tsc/internal/stringutil"
	"github.com/microsoft/TypeScript/tsc/internal/tspath"
)

type input struct {
	Path   string  `json:"path"`
	File   string  `json:"file"`
	Source *string `json:"source"`
	Nodes  bool    `json:"nodes"`
	AST    bool    `json:"ast"`
	Bind   bool    `json:"bind"`
}

type diag struct {
	Code    int32  `json:"code"`
	Start   int    `json:"start"`
	End     int    `json:"end"`
	Message string `json:"message"`
}

type output struct {
	Path        string  `json:"path"`
	Sha256      string  `json:"sha256"`
	ScriptKind  string  `json:"scriptKind"`
	Declaration bool    `json:"declaration"`
	Diagnostics []diag  `json:"diagnostics"`
	Nodes       [][]any `json:"nodes,omitempty"`
	Error       string  `json:"error,omitempty"`
	Binding     any     `json:"binding,omitempty"`
	FileName    string  `json:"fileName,omitempty"`
}

func main() {
	in := bufio.NewScanner(os.Stdin)
	in.Buffer(make([]byte, 1<<20), 1<<28)
	out := bufio.NewWriterSize(os.Stdout, 1<<20)
	defer out.Flush()
	enc := json.NewEncoder(out)
	enc.SetEscapeHTML(false)
	for in.Scan() {
		line := strings.TrimSpace(in.Text())
		if line == "" {
			continue
		}
		var req input
		if err := json.Unmarshal([]byte(line), &req); err != nil {
			enc.Encode(output{Error: err.Error()})
			out.Flush()
			continue
		}
		enc.Encode(run(req))
		// One reply per request, as soon as it is ready: a caller may wait for it before sending the next.
		out.Flush()
	}
}

func run(req input) (res output) {
	res.Path = req.Path
	res.Diagnostics = []diag{}
	defer func() {
		if r := recover(); r != nil {
			res.Error = "panic"
		}
	}()
	var text string
	if req.Source != nil {
		text = *req.Source
	} else {
		bytes, err := os.ReadFile(req.File)
		if err != nil {
			res.Error = err.Error()
			return res
		}
		text = string(bytes)
	}
	sum := sha256.Sum256([]byte(text))
	res.Sha256 = hex.EncodeToString(sum[:])
	fileName := tspath.ToRootedFilePath("/"+strings.TrimPrefix(req.Path, "/"), "/")
	kind := core.GetScriptKindFromFileName(fileName)
	res.ScriptKind = kind.String()
	sf := parser.ParseSourceFile(ast.SourceFileParseOptions{FileName: fileName, PathKey: tspath.PathKey(fileName)}, text, kind)
	res.Declaration = sf.IsDeclarationFile
	// UTF-8 byte offset -> UTF-16 code unit offset.
	ascii := true
	for i := 0; i < len(text); i++ {
		if text[i] >= utf8.RuneSelf {
			ascii = false
			break
		}
	}
	var table []int32
	if !ascii {
		table = make([]int32, len(text)+1)
		units := int32(0)
		for i := 0; i < len(text); {
			r, size := utf8.DecodeRuneInString(text[i:])
			for k := 0; k < size; k++ {
				table[i+k] = units
			}
			if r >= 0x10000 {
				units += 2
			} else {
				units++
			}
			i += size
		}
		table[len(text)] = units
	}
	conv := func(pos int) int {
		if pos < 0 {
			return 0
		}
		if table == nil {
			return pos
		}
		if pos > len(text) {
			pos = len(text)
		}
		return int(table[pos])
	}
	for _, d := range sf.Diagnostics() {
		res.Diagnostics = append(res.Diagnostics, diag{d.Code(), conv(d.Pos()), conv(d.End()), d.MessageText()})
	}
	if req.Nodes || req.AST {
		var walk func(n *ast.Node, parent int)
		walk = func(n *ast.Node, parent int) {
			id := len(res.Nodes)
			var row []any
			if req.AST {
				row = astRow(n, parent, conv)
			} else {
				start := n.Pos()
				if n.Kind != ast.KindSourceFile {
					start = scanner.GetTokenPosOfNode(n, sf, false)
				}
				row = []any{strings.TrimPrefix(n.Kind.String(), "Kind"), conv(start), conv(n.End()), parent}
				switch n.Kind {
				case ast.KindPrefixUnaryExpression:
					row = append(row, strings.TrimPrefix(n.AsPrefixUnaryExpression().Operator.String(), "Kind"))
				case ast.KindPostfixUnaryExpression:
					row = append(row, strings.TrimPrefix(n.AsPostfixUnaryExpression().Operator.String(), "Kind"))
				}
			}
			res.Nodes = append(res.Nodes, row)
			n.ForEachChild(func(c *ast.Node) bool {
				walk(c, id)
				return false
			})
		}
		walk(sf.AsNode(), -1)
	}
	if req.Bind && len(res.Diagnostics) == 0 {
		res.FileName = fileName.AsString()
		res.Binding = boundFile(sf, conv)
	}
	return res
}

// astRow retains the full start (before trivia). Only tokens represented
// by the upstream AST are visited. Unary operators and heritage keywords
// are stored as values, not child tokens.
func astRow(n *ast.Node, parent int, conv func(int) int) []any {
	var value string
	var operator ast.Kind
	switch n.Kind {
	case ast.KindIdentifier, ast.KindPrivateIdentifier, ast.KindStringLiteral, ast.KindNumericLiteral,
		ast.KindBigIntLiteral, ast.KindNoSubstitutionTemplateLiteral, ast.KindTemplateHead,
		ast.KindTemplateMiddle, ast.KindTemplateTail, ast.KindRegularExpressionLiteral:
		value = n.Text()
	case ast.KindJsxText:
		value = n.AsJsxText().Text
	case ast.KindPrefixUnaryExpression:
		operator = n.AsPrefixUnaryExpression().Operator
	case ast.KindPostfixUnaryExpression:
		operator = n.AsPostfixUnaryExpression().Operator
	case ast.KindTypeOperator:
		operator = n.AsTypeOperatorNode().Operator
	case ast.KindHeritageClause:
		operator = n.AsHeritageClause().Token
	case ast.KindMetaProperty:
		operator = n.AsMetaProperty().KeywordToken
	case ast.KindModuleDeclaration:
		operator = n.AsModuleDeclaration().Keyword
	case ast.KindImportClause:
		operator = n.AsImportClause().PhaseModifier
	}
	return []any{int(n.Kind), conv(n.Pos()), conv(n.End()), parent, uint32(n.Flags), jsText(value), strings.TrimPrefix(n.Kind.String(), "Kind"), int(operator), n.IsTypeOnly(), n.Kind == ast.KindExportAssignment && n.AsExportAssignment().IsExportEquals}
}

// JSON would replace isolated surrogates stored as WTF-8 with U+FFFD.
// Preserve those JavaScript strings as an array of UTF-16 code units.
func jsText(value string) any {
	if utf8.ValidString(value) {
		return value
	}
	var units []uint16
	for len(value) > 0 {
		r, size := stringutil.DecodeJSStringRune(value)
		if r > 0xffff {
			units = utf16.AppendRune(units, r)
		} else {
			units = append(units, uint16(r))
		}
		value = value[size:]
	}
	return units
}
