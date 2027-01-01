// tsanalysis runs inside the pinned TypeScript module through a Go overlay.
// The input is a list of declaration-name positions in UTF-8 bytes. Return the
// checker's context-free displays in request order, as used by the index.
package main

import (
	"context"
	"encoding/json"
	"log"
	"os"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/astnav"
	"github.com/microsoft/TypeScript/tsc/internal/bundled"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
	"github.com/microsoft/TypeScript/tsc/internal/tsoptions"
	"github.com/microsoft/TypeScript/tsc/internal/tspath"
	"github.com/microsoft/TypeScript/tsc/internal/vfs/osvfs"
)

type query struct {
	Path   string
	Name   string
	Offset int
}

func main() {
	var queries []query
	if err := json.NewDecoder(os.Stdin).Decode(&queries); err != nil {
		log.Fatal(err)
	}
	dir, err := os.Getwd()
	if err != nil {
		log.Fatal(err)
	}
	cwd := tspath.RootedDirectoryPathFromAbsolute(dir)
	fs := bundled.WrapFS(osvfs.FS())
	config := tsoptions.ParseCommandLine(os.Args[1:], fs, cwd)
	if len(config.Errors) != 0 {
		log.Fatalf("Invalid compiler arguments %v", config.Errors)
	}
	ctx := context.Background()
	program, err := compiler.NewProgram(ctx, compiler.ProgramOptions{
		Config: config,
		Host:   compiler.NewCompilerHost(fs, bundled.LibPath(), nil, nil, nil),
	})
	if err != nil {
		log.Fatal(err)
	}
	program.BindSourceFiles()
	program.GetSemanticDiagnostics(ctx, nil)

	displays := make([]string, len(queries))
	for i, q := range queries {
		file := program.GetSourceFile(tspath.ToRootedFilePath(q.Path, cwd))
		if file == nil || q.Offset < 0 || q.Offset >= len(file.Text()) {
			log.Fatalf("Missing query location %s at byte %d", q.Path, q.Offset)
		}
		node := astnav.GetTokenAtPosition(file, q.Offset)
		if node == nil || !ast.IsIdentifier(node) || node.Text() != q.Name {
			log.Fatalf("Expected %s in %s at byte %d", q.Name, q.Path, q.Offset)
		}
		checker, release := program.GetTypeCheckerForFile(ctx, file)
		displays[i] = checker.TypeToString(checker.GetTypeAtLocation(node))
		release()
	}
	if err := json.NewEncoder(os.Stdout).Encode(displays); err != nil {
		log.Fatal(err)
	}
}
