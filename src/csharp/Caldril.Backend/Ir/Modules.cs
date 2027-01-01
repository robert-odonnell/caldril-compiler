using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

// Modules (engineering/typescript-evolution/phase-3/27-modules.html).
//
// A frontend whose program has module state (a TypeScript project's module objects) names
// its initializer and its state class here; the backend writes them as MODULE_INIT. The
// initializer is a closed free function of the program with no parameters and a void
// result that nothing else calls, names or exports: the VM runs it once in every isolate,
// before the isolate's entry. It allocates the state, publishes it with
// IntrinsicId.ModuleStatePublish, and builds what the frontend's semantics say it builds;
// the program's code reads the state with IntrinsicId.ModuleState. A program with no module
// state names none, and writes no MODULE_INIT.
public sealed partial record ExecutableProgram
{
    public ImmutableArray<ModuleOrigin> Origins { get; init; } = [];
    public IrModuleInitialization? Initialization { get; init; }
}

// The initializer and the state class, by their indices in ExecutableProgram.Functions and
// ExecutableProgram.Classes; whether the initialization is effectful, and why, in words for a
// person (the statement that made it so), empty exactly when it is inert; and the linked
// modules whose initialization must come first, by their indices in
// ExecutableProgram.References.
public sealed record IrModuleInitialization(
    int Initializer,
    int StateClass,
    bool Effectful,
    string Reason,
    ImmutableArray<int> Dependencies);

public sealed partial record IrFunction
{
    // The namespace of a free function's or closure body's identity in the module (a
    // method's and a constructor's are their class's). Empty for a single-source
    // program; a project's files each name their own (27-modules.md section 4), so two
    // files may declare functions of one name.
    public ImmutableArray<string> Namespace { get; init; } = [];
}
