// A second native reference for compile-safety comparisons. This entry point
// knows nothing about fixtures, harness directives, editor requests, baselines
// or answers from the first pass. The caller supplies the compilation inputs.
package testrunner

import (
	"bufio"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"strings"
	"testing"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/bundled"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
	"github.com/microsoft/TypeScript/tsc/internal/core"
	"github.com/microsoft/TypeScript/tsc/internal/diagnostics"
	"github.com/microsoft/TypeScript/tsc/internal/parser"
	"github.com/microsoft/TypeScript/tsc/internal/testutil/harnessutil"
	"github.com/microsoft/TypeScript/tsc/internal/tsoptions"
	"github.com/microsoft/TypeScript/tsc/internal/tspath"
	"github.com/microsoft/TypeScript/tsc/internal/vfs/vfstest"
)

type projectSource struct {
	Path string  `json:"path"`
	Text *string `json:"text"`
}

type projectInput struct {
	Files   []projectSource `json:"files"`
	Main    *string         `json:"main"`
	Options map[string]any  `json:"options"`
	Library *projectSource  `json:"library"`
}

type projectResult struct {
	Diagnostics        [][4]any `json:"diagnostics"`
	Syntax             [][4]any `json:"syntax"`
	Program            [][4]any `json:"program"`
	LibraryDiagnostics [][4]any `json:"libraryDiagnostics"`
	Error              string   `json:"error,omitempty"`
}

// Reuse only library syntax, keyed by path, parse options and exact text as
// in the native harness. Each request has its own program, binder environment,
// checker and virtual filesystem. Do not retain source ASTs across requests.
type projectHost struct {
	compiler.CompilerHost
	library      string
	forceModules bool
	cache        map[harnessutil.SourceFileCacheKey]*ast.SourceFile
}

func (h *projectHost) GetSourceFile(opts ast.SourceFileParseOptions) *ast.SourceFile {
	name := opts.FileName.AsString()
	if name != h.library && !bundled.IsBundled(name) {
		file := h.CompilerHost.GetSourceFile(opts)
		if h.forceModules {
			parser.RillForceDeclarationModule(file)
		}
		return file
	}
	text, ok := h.FS().ReadFile(opts.FileName)
	if !ok {
		return nil
	}
	key := harnessutil.GetSourceFileCacheKey(opts, text, core.EnsureScriptKindFromFileName(opts.FileName))
	if file := h.cache[key]; file != nil {
		return file
	}
	file := h.CompilerHost.GetSourceFile(opts)
	h.cache[key] = file
	return file
}

func TestRillProject(t *testing.T) {
	cache := make(map[harnessutil.SourceFileCacheKey]*ast.SourceFile)
	reader := bufio.NewReader(os.Stdin)
	for {
		line, err := reader.ReadBytes('\n')
		if len(line) > 0 {
			result := checkProject(t.Context(), line, cache)
			data, encodeError := json.Marshal(result)
			if encodeError != nil {
				t.Fatal(encodeError)
			}
			fmt.Printf("CALDRIL %s\n", data)
		}
		if err != nil {
			if err != io.EOF {
				t.Fatal(err)
			}
			return
		}
	}
}

func checkProject(ctx context.Context, line []byte, cache map[harnessutil.SourceFileCacheKey]*ast.SourceFile) (result projectResult) {
	result = projectResult{Diagnostics: [][4]any{}, Syntax: [][4]any{}, Program: [][4]any{}, LibraryDiagnostics: [][4]any{}}
	defer func() {
		if failure := recover(); failure != nil {
			result.Error = fmt.Sprint("native project panic: ", failure)
		}
	}()
	var input projectInput
	if err := json.Unmarshal(line, &input); err != nil {
		result.Error = err.Error()
		return
	}
	if len(input.Files) == 0 || input.Options == nil {
		result.Error = "a project requires sources and compiler options"
		return
	}

	texts := make(map[string]string)
	original := make(map[string]string)
	var roots []string
	add := func(file projectSource) bool {
		path := strings.TrimLeft(file.Path, "/")
		if file.Text == nil || path == "" || strings.ContainsAny(path, "\\:") ||
			tspath.ToRootedFilePath(path, "/").AsString() != "/"+path {
			result.Error = "invalid project source " + file.Path
			return false
		}
		path = "/" + path
		if _, exists := texts[path]; exists {
			result.Error = "duplicate project source " + file.Path
			return false
		}
		texts[path] = strings.TrimPrefix(*file.Text, "\uFEFF")
		original[path] = file.Path
		roots = append(roots, path)
		return true
	}

	// Caldril uses main to select the entry point for lowering. TypeScript
	// checks every project source, including those not imported by main.
	for _, file := range input.Files {
		if !add(file) {
			return
		}
	}
	if input.Main != nil {
		if _, ok := texts["/"+strings.TrimLeft(*input.Main, "/")]; !ok {
			result.Error = "missing main source " + *input.Main
			return
		}
	}
	var library string
	if input.Library != nil {
		if !tspath.IsDeclarationFileName(input.Library.Path) {
			result.Error = "the project library must be a declaration file"
			return
		}
		if !add(*input.Library) {
			return
		}
		library = roots[len(roots)-1]
		if value, explicit := input.Options["noLib"]; !explicit {
			input.Options["noLib"] = true
		} else if value != true {
			result.Error = "custom project libraries require noLib"
			return
		}
	}
	fs := vfstest.FromMap(texts, tspath.CaseSensitive)
	if input.Library == nil {
		if !bundled.Embedded {
			result.Error = "this worker requires embedded TypeScript libraries"
			return
		}
		fs = bundled.WrapFS(fs)
	}
	host := &projectHost{
		CompilerHost: compiler.NewCompilerHost(fs, bundled.LibPath(), nil, nil, nil),
		library:      library,
		cache:        cache,
	}
	config := tsoptions.ParseJsonConfigFileContent(
		map[string]any{"compilerOptions": input.Options, "files": roots},
		tsoptions.NewDefaultParseConfigHost(fs), "/", nil, "/tsconfig.json", nil, nil)
	errorsOnly := func(items []*ast.Diagnostic) [][4]any {
		rows := rillDiagnostics(core.Filter(items, func(d *ast.Diagnostic) bool {
			return d.Category() == diagnostics.CategoryError
		}))
		for i := range rows {
			if path, exists := original[rows[i][0].(string)]; exists {
				rows[i][0] = path
			}
		}
		return rows
	}
	if result.Program = errorsOnly(config.GetConfigFileParsingDiagnostics()); len(result.Program) > 0 {
		return
	}
	opts := config.CompilerOptions()
	if opts.NoCheck.IsTrue() || opts.SkipLibCheck.IsTrue() {
		result.Error = "the project reference must check all files"
		return
	}
	host.forceModules = opts.GetEmitModuleDetectionKind() == core.ModuleDetectionKindForce
	program, err := compiler.NewProgram(ctx, compiler.ProgramOptions{
		Host: host, Config: config, SingleThreaded: core.TSTrue,
	})
	if err != nil {
		result.Error = err.Error()
		return
	}
	result.Program = errorsOnly(program.GetProgramDiagnostics())
	for _, name := range roots {
		if program.GetSourceFile(tspath.RootedFilePath(name)) == nil {
			result.Error = "source missing from native program: " + name
			return
		}
	}

	// Check every file in native dependency order, including all project
	// declarations. Only the dedicated library (or bundled fallback) gets
	// its own channel. Global diagnostics remain project diagnostics.
	var syntax, semantic, system []*ast.Diagnostic
	for _, file := range program.GetSourceFiles() {
		name := file.FileName().AsString()
		parseErrors := program.GetSyntacticDiagnostics(ctx, file)
		checkErrors := program.GetSemanticDiagnostics(ctx, file)
		if name == library || bundled.IsBundled(name) {
			system = append(system, parseErrors...)
			system = append(system, checkErrors...)
		} else {
			syntax = append(syntax, parseErrors...)
			semantic = append(semantic, checkErrors...)
		}
	}
	result.Syntax = errorsOnly(syntax)
	result.Diagnostics = errorsOnly(append(semantic, program.GetGlobalDiagnostics(ctx)...))
	result.LibraryDiagnostics = errorsOnly(system)
	return
}

// No file on the host machine, baseline or fixture directive supplies a
// declaration. The project .d.ts has its own scope, the supplied library
// remains ambient, and an invalid declaration in either is still checked.
func TestRillProjectDeclarationScopes(t *testing.T) {
	request := []byte(`{
        "main":"index.ts",
        "options":{"module":"ESNext","moduleDetection":"force","target":"ES2026","strict":true,"noEmit":true,"noLib":true},
        "library":{"path":"/.lib/custom.d.ts","text":"declare const ambient: number; type Bad = MissingLibrary;"},
        "files":[
            {"path":"decl.d.ts","text":"declare const local: number; type Bad = MissingProject;"},
            {"path":"index.ts","text":"const x = ambient + local;"}
        ]
    }`)
	entries := checkProject(t.Context(), request, make(map[harnessutil.SourceFileCacheKey]*ast.SourceFile))
	if entries.Error != "" || len(entries.Program) != 0 || len(entries.Syntax) != 0 {
		t.Fatalf("project failed: %+v", entries)
	}
	// The deliberately tiny library lacks several global interfaces.
	var user, globals int
	for _, d := range entries.Diagnostics {
		if d[0] == "" {
			globals++
			continue
		}
		user++
		if d[1] != int32(2304) || !(d[0] == "decl.d.ts" && d[2] == 40 || d[0] == "index.ts" && d[2] == 20) {
			t.Fatalf("unexpected user diagnostic: %v", d)
		}
	}
	if user != 2 || globals == 0 || len(entries.LibraryDiagnostics) != 1 ||
		entries.LibraryDiagnostics[0][0] != "/.lib/custom.d.ts" || entries.LibraryDiagnostics[0][1] != int32(2304) {
		t.Fatalf("incorrect diagnostic attribution: %+v", entries)
	}
}

// Forcing a script declaration file changes which declarations augment
// modules and which imports belong to the file. Dynamic imports survive.
func TestRillProjectDeclarationReferences(t *testing.T) {
	file := parser.ParseSourceFile(ast.SourceFileParseOptions{FileName: "/decl.d.ts", PathKey: "/decl.d.ts"}, `
declare module "device" {
    import { T } from "nested";
    global { var console: T }
}
declare global { interface Extra {} }
type Value = import("./item").Value;
`, core.ScriptKindTS)
	parser.RillForceDeclarationModule(file)
	if !ast.IsExternalModule(file) || len(file.AmbientModuleNames) != 0 ||
		len(file.ModuleAugmentations) != 2 || file.ModuleAugmentations[0] != file.Statements.Nodes[0].AsModuleDeclaration().Name() ||
		file.ModuleAugmentations[1] != file.Statements.Nodes[1].AsModuleDeclaration().Name() ||
		len(file.Imports()) != 1 || file.Imports()[0].Text() != "./item" {
		t.Fatalf("incorrect module references: ambient=%v augmentations=%v imports=%v", file.AmbientModuleNames, file.ModuleAugmentations, file.Imports())
	}
}

// isolatedModulesShadowGlobalTypeNotValue.ts. A nested global block in a
// forced module is invalid and must not merge into the library. A top-level
// global augmentation must merge and report both sides of a real collision.
func TestRillProjectDeclarationAugmentations(t *testing.T) {
	const nested = `declare module "device" { global { var console: number; } }`
	const global = "declare global { var console: number; }"
	library := "declare const console: number;"
	cache := make(map[harnessutil.SourceFileCacheKey]*ast.SourceFile)
	for _, tc := range []struct {
		mode, source string
		code         int32
		start, end   int
	}{
		{"force", nested, 2669, 26, 32},
		{"force", nested + "\nexport {};", 2669, 26, 32},
		{"force", global, 2451, 21, 28},
		{"force", global + "\nexport {};", 2451, 21, 28},
		{"legacy", nested, 2451, 39, 46},
	} {
		input := projectInput{
			Options: map[string]any{"module": "ESNext", "moduleDetection": tc.mode, "target": "ES2026", "strict": true, "noEmit": true, "noLib": true},
			Library: &projectSource{Path: "/.lib/host.d.ts", Text: &library},
			Files:   []projectSource{{Path: "/decl.d.ts", Text: &tc.source}},
		}
		request, err := json.Marshal(input)
		if err != nil {
			t.Fatal(err)
		}
		result := checkProject(t.Context(), request, cache)
		var project [][4]any
		for _, d := range result.Diagnostics {
			if d[0] != "" { // The deliberately tiny library lacks global types.
				project = append(project, d)
			}
		}
		if result.Error != "" || len(result.Syntax) != 0 || len(result.Program) != 0 || len(project) != 1 ||
			project[0] != [4]any{"/decl.d.ts", tc.code, tc.start, tc.end} {
			t.Fatalf("%s %q: unexpected project result: %+v", tc.mode, tc.source, result)
		}
		redeclaration := tc.code == 2451
		if redeclaration && (len(result.LibraryDiagnostics) != 1 || result.LibraryDiagnostics[0] != [4]any{"/.lib/host.d.ts", int32(2451), 14, 21}) ||
			!redeclaration && len(result.LibraryDiagnostics) != 0 {
			t.Fatalf("%s %q: unexpected library diagnostics: %v", tc.mode, tc.source, result.LibraryDiagnostics)
		}
	}
}
