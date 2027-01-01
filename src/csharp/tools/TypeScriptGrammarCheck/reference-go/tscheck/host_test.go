// The overlay puts this test beside the pinned native compiler test runner.
// Run only TestRillChecker. The usual baseline suite cleans its output
// directory, while this test only opens fixtures and writes JSON to stdout.
package testrunner

import (
	"bufio"
	"cmp"
	"encoding/json"
	"fmt"
	"maps"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/bundled"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
	"github.com/microsoft/TypeScript/tsc/internal/core"
	"github.com/microsoft/TypeScript/tsc/internal/repo"
	"github.com/microsoft/TypeScript/tsc/internal/testutil/harnessutil"
	"github.com/microsoft/TypeScript/tsc/internal/tspath"
)

type rillFile struct {
	Path     string `json:"path"`
	Text     string `json:"text"`
	External bool   `json:"external"`
	Skip     bool   `json:"skip"`
	Facts    any    `json:"facts"`
}

type rillConfig struct {
	Name        string            `json:"name"`
	Redirects   map[string]string `json:"redirects,omitempty"`
	Files       []rillFile        `json:"files"`
	Libs        []string          `json:"libs"`
	Options     map[string]any    `json:"options"`
	Diagnostics [][4]any          `json:"diagnostics"`
	Syntax      [][4]any          `json:"syntax"`
	Program     [][4]any          `json:"program"`
	Error       string            `json:"error,omitempty"`
}

type rillFixture struct {
	Fixture string        `json:"fixture"`
	Configs []*rillConfig `json:"configs"`
	Error   string        `json:"error,omitempty"`
}

func TestRillChecker(t *testing.T) {
	in := bufio.NewScanner(os.Stdin)
	for in.Scan() {
		fixture := in.Text()
		result := rillFixture{Fixture: fixture, Configs: []*rillConfig{}}
		t.Run(fixture, func(t *testing.T) {
			defer rillFailure(t, &result.Error, &result)
			if !filepath.IsLocal(fixture) || filepath.ToSlash(filepath.Clean(fixture)) != fixture || !(strings.HasPrefix(fixture, "compiler/") ||
				strings.HasPrefix(fixture, "conformance/") || strings.HasPrefix(fixture, "transpile/")) {
				result.Error = "invalid fixture path"
				return
			}
			filename := filepath.ToSlash(filepath.Join(repo.TestDataPath(), "tests", "cases", fixture))
			test := getCompilerFileBasedTest(t, filename)
			configs := test.configurations
			if strings.HasPrefix(fixture, "transpile/") {
				// Transpile fixtures have no semantic baselines. Apply the compiler
				// checker to their sources using the transpile runner's variations.
				configs = harnessutil.GetFileBasedTestConfigurations(t, extractCompilerSettings(test.content), transpileVaryBy)
			}
			if len(configs) == 0 {
				configs = []*harnessutil.NamedTestConfiguration{{}}
			}
			slices.SortFunc(configs, func(a, b *harnessutil.NamedTestConfiguration) int {
				return cmp.Compare(a.Name, b.Name)
			})
			for _, config := range configs {
				row := &rillConfig{Name: config.Name}
				result.Configs = append(result.Configs, row)
				t.Run("config-"+config.Name, func(t *testing.T) {
					defer rillFailure(t, &row.Error, nil)
					payload := makeUnitsFromTest(test.content, filename)
					c := newCompilerTest(t, filepath.Base(filename), filename, &payload, config)
					row.capture(t, c)
				})
			}
		})
		// Prefix the payload to distinguish it from the Go test runner's
		// messages if a malformed fixture causes t.Fatal in the harness.
		data, err := json.Marshal(result)
		if err != nil {
			t.Fatal(err)
		}
		fmt.Printf("CALDRIL %s\n", data)
	}
	if err := in.Err(); err != nil {
		t.Fatal(err)
	}
}

// Go's harness may fail or skip a subtest through runtime.Goexit. Keep an
// explicit record even in that case, and keep other configurations running.
func rillFailure(t *testing.T, message *string, fixture *rillFixture) {
	if r := recover(); r != nil {
		*message = fmt.Sprint("native panic: ", r)
	} else if t.Skipped() {
		*message = "native harness skipped this configuration"
	} else if t.Failed() && (fixture == nil || len(fixture.Configs) == 0) {
		// An individual failed configuration marks its parent failed too.
		// Keep the other configurations available for comparison.
		*message = "native harness failed this configuration"
	}
}

func (r *rillConfig) capture(t *testing.T, c *compilerTest) {
	program := c.result.Program
	r.Name = c.configuredName
	r.Options = rillOptions(c.options)
	r.Files = []rillFile{}
	r.Libs = []string{}
	ctx := t.Context()
	r.Syntax = rillDiagnostics(program.GetSyntacticDiagnostics(ctx, nil))
	r.Program = rillDiagnostics(slices.Concat(program.GetConfigFileParsingDiagnostics(), program.GetProgramDiagnostics()))
	if c.harnessOptions.CheckOrder == "isolated" {
		r.Diagnostics = rillDiagnostics(harnessutil.RillIsolatedDiagnostics(t, c.result.Host, program))
	} else {
		r.Diagnostics = rillDiagnostics(slices.Concat(program.GetSemanticDiagnostics(ctx, nil), program.GetGlobalDiagnostics(ctx)))
	}
	// The baseline writer visits all input names, including a duplicate
	// package redirected to a canonical file. The checker sees one file.
	// Record the correspondence for the baseline coverage audit.
	r.Redirects = map[string]string{}
	// In isolated mode the baseline is the first semantic query on this
	// program. Walk in verifyTypesAndSymbols input order, which may differ
	// from dependency order. Keep the emitted files in program order.
	facts := make(map[*ast.SourceFile]any)
	libPrefix := bundled.LibPath().AsString() + "/"
	for _, input := range slices.Concat(c.toBeCompiled, c.otherFiles) {
		name := tspath.ToRootedFilePath(input.UnitName, c.currentDirectory)
		file := program.GetSourceFile(name)
		if file == nil {
			continue
		}
		if name != file.FileName() {
			r.Redirects[name.AsString()] = file.FileName().AsString()
		}
		if c.harnessOptions.CheckOrder == "isolated" && facts[file] == nil && !strings.HasPrefix(file.FileName().AsString(), libPrefix) {
			facts[file] = captureFacts(program, file, len(c.result.Diagnostics) > 0)
		}
	}
	for _, sf := range program.GetSourceFiles() {
		if strings.HasPrefix(sf.FileName().AsString(), libPrefix) {
			r.Libs = append(r.Libs, sf.FileName().BaseName())
			continue
		}
		if facts[sf] == nil {
			facts[sf] = captureFacts(program, sf, len(c.result.Diagnostics) > 0)
		}
		r.Files = append(r.Files, rillFile{
			Path:     sf.FileName().AsString(),
			Text:     sf.Text(),
			External: ast.IsExternalModule(sf),
			Skip:     program.Program().SkipTypeChecking(sf, false),
			Facts:    facts[sf],
		})
	}
}

func rillDiagnostics(diags []*ast.Diagnostic) [][4]any {
	result := make([][4]any, 0, len(diags))
	for _, d := range compiler.SortAndDeduplicateDiagnostics(diags) {
		if sf := d.File(); sf != nil {
			result = append(result, [4]any{normalizedName(sf), d.Code(), utf16Position(sf, d.Pos()), utf16Position(sf, d.End())})
		} else {
			result = append(result, [4]any{"", d.Code(), 0, 0})
		}
	}
	return result
}

// Preserve unset vs explicit false. CompilerOptions has omitzero tags and
// Tristate encodes as a bool, but the option enums otherwise encode as ints.
func rillOptions(o *core.CompilerOptions) map[string]any {
	data, err := json.Marshal(o)
	if err != nil {
		panic(err)
	}
	var options map[string]any
	if err := json.Unmarshal(data, &options); err != nil {
		panic(err)
	}
	if o.Paths != nil {
		options["paths"] = maps.Collect(o.Paths.Entries())
	}
	if o.Target != 0 {
		options["target"] = o.Target.String()
	}
	if o.Module != 0 {
		options["module"] = o.Module.String()
	}
	if o.ModuleResolution != 0 {
		options["moduleResolution"] = o.ModuleResolution.String()
	}
	if o.ModuleDetection != 0 {
		options["moduleDetection"] = []string{"", "auto", "legacy", "force"}[o.ModuleDetection]
	}
	if o.NewLine != 0 {
		options["newLine"] = []string{"", "crlf", "lf"}[o.NewLine]
	}
	if o.Jsx != 0 {
		options["jsx"] = o.Jsx.String()
	}
	return options
}
