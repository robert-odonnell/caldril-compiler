// Overlaid into tsc/internal/parser. CompileProject gives every user source
// a module scope. The pinned parser exempts declaration files from force
// detection and has already collected their references as scripts.
package parser

import "github.com/microsoft/TypeScript/tsc/internal/ast"

// RillForceDeclarationModule runs before binding, only on project inputs.
// Preserve the source tree and offsets. Recollect the same lists as
// parseSourceFileWorker with the final module indicator in place.
func RillForceDeclarationModule(file *ast.SourceFile) {
	if file == nil || !file.IsDeclarationFile || file.ExternalModuleIndicator != nil {
		return
	}
	file.ExternalModuleIndicator = file.AsNode()
	ast.SetImportsOfSourceFile(file, nil)
	file.AmbientModuleNames = nil
	file.ModuleAugmentations = nil
	collectExternalModuleReferences(file)
}
