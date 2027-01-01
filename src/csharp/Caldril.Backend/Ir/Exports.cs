using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

// Exports (engineering/typescript-evolution/phase-3/27-modules.html section 16).
// A frontend whose module other modules import names what
// it exports; the backend writes the EXPORTS contract from the program it lowered, so each entry
// states exactly the identity, signature, layout and dispatch slots the module's own code has:
// - a free function or a generic free function (a template), by its index;
// - a class: its own fields (after its base's), readonly or mutable, its constructor, its methods
//   and static methods, each with the dispatch slot it has; a generic class is its type template,
//   and its constructor and methods are templates. Every constructor and method is an exported
//   callable as well, so another module imports it by its identity.
// The frontend's source-level declarations, when it writes any (ModuleDeclarations), travel in
// the module beside the contract; the backend only writes them.
public sealed partial record ExecutableProgram
{
    public IrExports? Exports { get; init; }

    public ImmutableArray<ModuleTypeIdentity.Nominal> ReExportedTypes { get; init; } = [];

    // DECLARATIONS: the source-level declarations of what the module exports, or null.
    public ModuleDeclarations? Declarations { get; init; }
}

// Functions and Templates index ExecutableProgram.Functions and .Templates; each is a free
// function. Classes are closed or generic classes of the program.
public sealed record IrExports(
    ImmutableArray<int> Functions,
    ImmutableArray<int> Templates,
    ImmutableArray<IrExportedClass> Classes)
{
    public ImmutableArray<SymbolIdentity> Tokens { get; init; } = [];

    // The native interfaces the module declares. The host implements them, so each is its type
    // alone: no layout, slots or members. The library, version, grants and signatures are in each
    // caller's native imports.
    public ImmutableArray<ExportedType> NativeInterfaces { get; init; } = [];

    // Interfaces that carry a role and have no members: Capability (VM-LOAD-009(6)). Each
    // is one of ExecutableProgram.InterfaceTemplates.
    public ImmutableArray<IrExportedRole> RoleInterfaces { get; init; } = [];

    // The nominal interfaces the module exports, by their index in ExecutableProgram.Interfaces.
    public ImmutableArray<int> Interfaces { get; init; } = [];

    // Each shape that the module views as another one, by their indices in ExecutableProgram.Shapes (RMOD-IDENTITY-005(4)).
    public ImmutableArray<(int Source, int Target)> ShapeViews { get; init; } = [];
}

public sealed record IrExportedRole(ModuleTypeIdentity.Nominal Interface, ExportedIntrinsicTypeRole Role);

// A class the module exports, by its index in ExecutableProgram.Classes, and the names of its own
// fields that are readonly.
public sealed record IrExportedClass(int Class, ImmutableHashSet<string> ReadonlyFields)
{
    public ImmutableDictionary<string, string> WellKnownKeys { get; init; } = ImmutableDictionary<string, string>.Empty;
    // The role the declaration states (VM-LOAD-009(6)); the module's verifier checks its shape.
    public Caldril.Modules.ExportedIntrinsicTypeRole Role { get; init; }
    public ImmutableDictionary<string, string> SymbolKeys { get; init; } = ImmutableDictionary<string, string>.Empty;
}
