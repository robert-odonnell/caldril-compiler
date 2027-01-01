using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// spec: CMP-IR-014, CMP-IR-015
// Debug information. Both are optional: a frontend that sets nothing gets a module
// with no debug spans, exactly as before they existed, and no `.rdbg` names.
//
// - A span is a range of one stored source, in UTF-8 bytes: the source is named by its index in
//   ExecutableProgram.SourceNames, the catalog of stored source names (CMP-EMIT-013(2)). A
//   statement and an expression may each carry one. Every instruction the backend emits for a node
//   maps to the span of the innermost node that has one and that emitted it, so a pc resolves to the
//   operation that raised a trap there, not to its enclosing statement.
// - A local's declaration kind is what an `.rdbg` record calls it: `arg`, `let` or `mut`
//   (CMP-DRIVER-005(6)).
public readonly record struct IrSpan(int Source, uint Start, uint Length);

public sealed partial record ExecutableProgram
{
    // The stored source names a span's Source indexes, in the frontend's order.
    public ImmutableArray<string> SourceNames { get; init; } = [];

    // spec: RMOD-SECTIONS-012(2). Translate a stored byte offset to one-based check coordinates.
    public Func<IrSpan, (uint Line, uint Column)>? CheckPosition { get; init; }

    // Keep the existing string indices of programs that gain debug spans.
    public bool DeferDebugDocuments { get; init; }
}

public sealed partial record IrFunction
{
    // The source for generated function machinery, including an async worker and wrapper.
    public IrSpan? Span { get; init; }

    // spec: CMP-DRIVER-005(12)
    // What a debugger's call stack calls the function, where that is not its own name.
    public string? SourceName { get; init; }

    // Whether the compiler made it to run another function, which a call stack shows instead.
    public bool IsAdapter { get; init; }
}

public abstract partial record IrStatement
{
    public IrSpan? Span { get; init; }
}

public abstract partial record IrExpression
{
    public IrSpan? Span { get; init; }
}

// How the source declared a local: a parameter (the receiver of a method included), an immutable
// binding, or a mutable one. A local the source never named (an empty Name) has no record.
public enum IrLocalKind : byte
{
    Let,
    Mutable,
    Parameter,
}

public sealed partial record IrLocal
{
    public IrLocalKind Kind { get; init; }
}


// spec: CMP-IR-015(3)
// A variable the source names, and where a frame of the function keeps it: a local slot, or a field
// reached from one. Fields is the path of field ordinals from the slot's object: a capture cell's
// value is field 0 of the cell, and what a closure captured is a field of its environment, local 0.
public sealed record IrVariable(string Name, IrLocalKind Kind, int Local, ImmutableArray<int> Fields)
{
    // The source range in which the name means this variable; null, the whole function.
    public IrSpan? Scope { get; init; }

    // A saved frame already exists before the initializer runs. Until
    // this declaration ends the name shadows any outer name but has no value.
    public IrSpan? Declaration { get; init; }

    // Whether it holds a value when the function starts, as a parameter does. Any other holds one
    // only where every path has stored it.
    public bool IsHeldOnEntry { get; init; }

    // The type the source gives it. Asked for only when names are written.
    public Func<string?>? Type { get; init; }
}

public sealed partial record IrFunction
{
    // The variables a debugger names. Default, the function's named locals are they.
    public ImmutableArray<IrVariable> Variables { get; init; }
}

public sealed partial record ExecutableProgram
{
    // The frontend states each function's variables, so a local's own name is never the source's.
    public bool StatesVariables { get; init; }

    // Fields of linked classes that the source reads as values of the language, by the name the loader
    // gives each class: a linked module carries no names of its own (CMP-DRIVER-005(12)).
    public ImmutableArray<(string Type, ImmutableArray<string> Fields)> LinkedFieldNames { get; init; } = [];

    // Each source file's top-level variables that the module's state holds, for a debugger.
    public ImmutableArray<IrModuleVariables> ModuleVariables { get; init; } = [];
}

// spec: CMP-DRIVER-005(11)
// One source file's top-level variables. The state (Ir/Modules.cs) holds the file's module object in
// its field Field, and the module object's field Stage, a number, counts the declarations that have run.
public sealed record IrModuleVariables(int Source, int Field, int Stage, ImmutableArray<IrModuleVariable> Variables);

// A variable of the module object's field Field. It holds a value once Stage has reached Ordinal and,
// when it has a flag, the Boolean field Assigned is true.
public sealed record IrModuleVariable(string Name, IrLocalKind Kind, int Field, int Ordinal, int? Assigned)
{
    public Func<string?>? Type { get; init; }   // As IrVariable's
}
