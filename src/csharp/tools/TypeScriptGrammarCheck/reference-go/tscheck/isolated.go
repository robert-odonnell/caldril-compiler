// Overlaid into tsc/internal/testutil/harnessutil. For checkOrder=isolated
// the native harness asks a separate program per file for diagnostics.
// Requesting them on the baseline program would prime its checker before
// the .types walk and change the results of order-sensitive fixtures.
package harnessutil

import (
	"testing"

	"github.com/microsoft/TypeScript/tsc/internal/ast"
	"github.com/microsoft/TypeScript/tsc/internal/compiler"
)

func RillIsolatedDiagnostics(t *testing.T, host compiler.CompilerHost, program compiler.ProgramLike) []*ast.Diagnostic {
	return getCheckerDiagnostics(t, t.Context(), host, program.Program().CommandLine(), program, "isolated")
}
