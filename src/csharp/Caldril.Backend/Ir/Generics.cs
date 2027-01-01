using System.Collections.Immutable;
using Caldril.Modules;
using Caldril.Bytecode;

namespace Caldril.Backend.Ir;

// Generics (engineering/typescript-evolution/phase-3/09-generics.html). The
// backend compiles a generic definition once, as a VM template, and the VM
// stamps a concrete copy per closed argument vector at load time
// (VM-GENERICS, CMP-GENERICS). The IR therefore keeps type parameters: a
// frontend never substitutes them, it names the type arguments at every use.
//
// A generic definition is one of:
// - a generic class (TypeParameterCount > 0), whose fields may be typed by
//   its parameters (IrType.ClassParameter);
// - a template, in ExecutableProgram.Templates: a function or method with
//   type parameters of its own (IrType.FunctionParameter), every
//   constructor and method of a generic class, and the body of a closure
//   made inside a generic definition.
// Closed functions stay in ExecutableProgram.Functions, at the indices every
// other part of the IR already uses.
public sealed partial record ExecutableProgram
{
    // Templates, by template index. IrCallee.Generic, IrCallee.GenericVirtual,
    // IrExpression.NewGeneric, a generic class's VTable and a generic closure
    // environment's ClosureBody name them by this index.
    public ImmutableArray<IrFunction> Templates { get; init; } = [];

    // Generic interface definitions, including inherited slots, in portable form.
    public ImmutableArray<TypeTemplateDefinition.Interface> InterfaceTemplates { get; init; } = [];

    // Generic classes applied to type arguments, by index; IrType.Constructed
    // names them. A frontend interns each distinct application once.
    public ImmutableArray<IrConstructedType> ConstructedTypes { get; init; } = [];
}

// A generic class applied to as many type arguments as it has parameters.
// An argument is any one-cell type (a number, boolean, string, class
// instance, constructed type, function value, or a type parameter of the
// code that names it); Void and ExitCode are not arguments.
public sealed record IrConstructedType(int Class, ImmutableArray<IrType> Arguments)
{
    public ImmutableArray<ModuleTypeReference> ContractArguments { get; init; } = [];
}

public readonly partial record struct IrType
{
    // The class's own type parameter, inside the class's field types and the
    // bodies of its constructors and methods.
    public static IrType ClassParameter(int ordinal) => new(IrTypeKind.ClassTypeParameter, ordinal);

    // A type parameter the template declares itself.
    public static IrType FunctionParameter(int ordinal) => new(IrTypeKind.FunctionTypeParameter, ordinal);

    public static IrType ConstructedOf(int constructedType) => new(IrTypeKind.Constructed, constructedType);

    public bool IsTypeParameter => Kind is IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter;
}

// A generic class: TypeParameterCount > 0. Its constructors and methods are
// templates, so its VTable names templates by index; a slot whose
// implementation is inherited unchanged from the (closed) base holds
// InheritedSlot. A generic closure environment's ClosureBody and a generic
// cell follow the same rule. A generic class's base, if any, is a closed
// class (VM: a class template's base is closed, module_image.cpp).
public sealed partial record IrClass
{
    public const int InheritedSlot = -1;

    public int TypeParameterCount { get; init; }
}

// A template's own type parameters (a method of a generic class also sees
// the class's). A closed function has none.
public sealed partial record IrFunction
{
    // A local method reached only by direct template calls needs no entry in its
    // class layout. A class method entry would instantiate it at every receiver.
    public bool IsCallOnly { get; init; }

    public int TypeParameterCount { get; init; }
}

public abstract partial record IrExpression
{
    // Allocates an instance of a generic class at a constructed type and
    // runs the constructor template on it, or, with no constructor, stores
    // the arguments into its fields in order (a generic cell), or, with none,
    // leaves its fields zero (a task, Emission/ModuleEmitter.Async.cs).
    public sealed record NewGeneric(IrType Instance, int? Constructor, ImmutableArray<IrExpression> Arguments) : IrExpression(Instance);

    // Creates a closure whose environment is a generic class applied to the
    // enclosing definition's type parameters.
    public sealed record GenericClosure(IrType Environment, ImmutableArray<IrExpression> Captures, int FunctionType)
        : IrExpression(IrType.FunctionOf(FunctionType));

    // Whether the value is an instance of the constructed type (one
    // instantiation of a generic class, or a class derived from it), or,
    // when Instance is the generic class itself, of any instantiation
    // (Ir/GenericsCompleteness.cs).
    public sealed record InstanceOfGeneric(IrExpression Value, IrType Instance) : IrExpression(IrType.Boolean);

    // The same value seen at another type that has the same representation in
    // every instantiation: a value of a type parameter seen at its
    // constraint (`T extends Shape` as Shape, `T extends number` as number),
    // or a value seen at a type parameter. The frontend vouches for the
    // constraint; the backend moves the cell.
    public sealed record Reinterpret(IrExpression Value, IrType As) : IrExpression(As);
}

public abstract partial record IrCallee
{
    // A template, by its index in ExecutableProgram.Templates, at type
    // arguments: the owning generic class's arguments first (for its
    // constructors and methods), then the template's own. For a method or
    // constructor the receiver is the first argument.
    public sealed record Generic(int Template, ImmutableArray<IrType> TypeArguments) : IrCallee
    {
        public ImmutableArray<ModuleTypeReference> ContractArguments { get; init; } = [];
    }

    // A virtual method a generic class declares, by slot, on a receiver of a
    // constructed type; Method is the template that declares the slot. A
    // slot a closed base declares is called through IrCallee.Virtual.
    public sealed record GenericVirtual(IrType Receiver, int Slot, int Method) : IrCallee;

    // A template a linked module exports (a generic free function of its
    // contract: ExportedCallable with a Template body), at type arguments of
    // this program. Identity, Parameters and Signature are the contract's.
    public sealed record ImportedGeneric(
        SymbolIdentity Identity,
        ImmutableArray<GenericParameterDeclaration> Parameters,
        FunctionSignature Signature,
        ImmutableArray<IrType> TypeArguments) : IrCallee
    {
        // Preserve a linked provider's exact argument spelling when its carrier
        // has the same representation but different nominal nullability metadata.
        public ImmutableArray<ModuleTypeReference> ContractArguments { get; init; } = [];
    }
}
