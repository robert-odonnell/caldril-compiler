namespace Caldril.Backend.Ir;

// Definite assignment (CMP-IR-006). Every frame starts zeroed
// (VM-EXEC-004(2)), so a local read before any assignment reads its slot's zero value: 0, false or
// undefined. A frontend whose language assigns every local before reading it (Caldril's checker
// does) declares so, and the verifier then holds every function to it. The TypeScript frontend
// declares that it does not: some of its lowerings guard a temporary's write and its reads by one
// condition, which no path-insensitive analysis can follow.
public sealed partial record ExecutableProgram
{
    public bool DefinitelyAssignsLocals { get; init; } = true;
}

// Whether the frontend completes the module image after the backend emits it, and verifies the
// completed image itself (CMP-IR-010(4)). The TypeScript frontend does when it
// attaches source interface implementations (PinnedInterfaceImplementation): the image the
// backend finishes is then not yet the module. Every other image is verified by the finalizer.
public sealed partial record ExecutableProgram
{
    public bool CompletedAfterEmission { get; init; }
}
