// Rebuild at UpstreamCorpus.Revision. Run the binder suite with RILL_TS_PARSER_INPUT
// set to a temporary file. Copy this generator into a disposable copy of tsc/
// (Go internal imports), then GOWORK=off go run ParserEvidence.go < input > ParserEvidence.tsv.
package main

import (
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"strings"
	"unicode/utf16"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/core"
	"github.com/microsoft/TypeScript/tsc/internal/parser"
)

func main() {
	d := json.NewDecoder(os.Stdin)
	var unit struct{ Path, Content string }
	for {
		if err := d.Decode(&unit); err == io.EOF {
			break
		} else if err != nil {
			panic(err)
		}
		file := parser.ParseSourceFile(ast.SourceFileParseOptions{FileName: "/test.ts", PathKey: "/test.ts"}, unit.Content, core.ScriptKindTS)
		if len(file.Diagnostics()) == 0 {
			continue
		}
		fmt.Printf("%s\t%x", unit.Path, sha256.Sum256([]byte(unit.Content)))
		for _, diagnostic := range file.Diagnostics() {
			prefix := unit.Content[:diagnostic.Pos()]
			column := len(utf16.Encode([]rune(prefix[strings.LastIndexByte(prefix, '\n')+1:]))) + 1
			fmt.Printf("\t%d:%d:%d", diagnostic.Code(), strings.Count(prefix, "\n")+1, column)
		}
		fmt.Println()
	}
}
