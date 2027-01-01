using System.Collections.Immutable;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using SourceSpan = Caldril.Core.SourceSpan;

namespace Caldril.Backend.Ir;

// The backend's only input: a program whose every operation is already decided.
// A frontend builds it; the backend lowers it to bytecode and a module image.
// It is sized to what RMOD needs and grows slice by slice
// (engineering/typescript-evolution/phase-3/01-new-compiler.html section 5).
//
// Slice 1: free functions over numbers (binary64), booleans and strings;
// locals; structured control flow; direct, imported and intrinsic calls.
public sealed partial record ExecutableProgram(
    ModuleIdentity Identity,
    ImmutableArray<LinkedModule> References,
    ImmutableArray<IrClass> Classes,
    ImmutableArray<IrFunction> Functions,
    ImmutableArray<IrFunctionType> FunctionTypes)
{
    public ImmutableDictionary<IrType, SourceSpan> TypeLocations { get; init; } = ImmutableDictionary<IrType, SourceSpan>.Empty;
}

// A function type, `(parameters) => result`; function values of one type are
// interchangeable.
public sealed partial record IrFunctionType(ImmutableArray<IrType> Parameters, IrType Result);

public enum IrTypeKind : byte
{
    Void,
    Number,
    Boolean,
    String,

    // Only a module entry point returns one: the process exit code.
    ExitCode,

    // An instance of a class of this program, by its index in
    // ExecutableProgram.Classes; null is not one of its values.
    Class,

    // A function value (a closure), by its type's index in
    // ExecutableProgram.FunctionTypes.
    Function,

    // The union carrier (Ir/Unions.cs): any reference, or a number or
    // boolean in its scalar box.
    Object,
    // A task (Ir/Async.cs): what an async function returns, IrType.TaskOf.
    Task,
    // Generics (Ir/Generics.cs): a type parameter of the class that owns
    // the code, a type parameter the function declares itself, both by
    // ordinal, and a generic class applied to type arguments, by its index in
    // ExecutableProgram.ConstructedTypes.
    ClassTypeParameter,
    FunctionTypeParameter,
    Constructed,
    // A raw array (a VM array) of an element type (Ir/Arrays.cs).
    Array,
    // A structural view, by its index in ExecutableProgram.Shapes (Ir/Shapes.cs).
    Shape,
    // A class, record or interface of a linked module, by its index in
    // ExecutableProgram.ForeignTypes (Ir/Foreign.cs).
    Foreign,
    // The VM's i32, u8 and i64 (Ir/Scalars.cs).
    I32,
    U8,
    I64,
    // The VM's erased reference (Ir/Witnesses.cs): any reference, a scalar's box included.
    Handle,
    // A runtime type id (Ir/Witnesses.cs): what a type witness gives and a witnessed intrinsic takes.
    TypeId,
    // A nominal interface of this program, by its index in ExecutableProgram.Interfaces
    // (Ir/Interfaces.cs): an interface box.
    Interface,
    Capability,
    BigInt,
}

// Index is the class for Class, the function type for Function, and unused
// otherwise.
public readonly partial record struct IrType(IrTypeKind Kind, int Index = -1)
{
    public int Class => Index;

    // The instance state the features add. A partial struct's fields must all
    // be in one declaration (CS0282), so they are declared here; each is
    // explained where it is used.
    //
    // Whether the absent values (IrAbsence) are also
    // values of this type (Ir/Unions.cs). Only a reference-shaped type is
    // nullable: a string, a class, a function type, Object, an array or a
    // generic class instance.
    public bool IsNullable { get; init; }

    // The element of an array type (Ir/Arrays.cs); null for every other kind.
    // Part of the record's equality, and not printed by its ToString.
    private readonly ArrayElement? element;

    // Compare enums directly. The shared ReadyToRun implementation of the
    // record comparer can box them on every slot comparison.
    public bool Equals(IrType other) => Kind == other.Kind && Index == other.Index &&
        IsNullable == other.IsNullable && element == other.element;

    public override int GetHashCode() => HashCode.Combine((int)Kind, Index, IsNullable, element);

    public static readonly IrType Void = new(IrTypeKind.Void);
    public static readonly IrType Number = new(IrTypeKind.Number);
    public static readonly IrType Boolean = new(IrTypeKind.Boolean);
    public static readonly IrType String = new(IrTypeKind.String);
    public static readonly IrType BigInt = new(IrTypeKind.BigInt);
    public static readonly IrType ExitCode = new(IrTypeKind.ExitCode);

    public static IrType Of(int @class) => new(IrTypeKind.Class, @class);

    public static IrType FunctionOf(int functionType) => new(IrTypeKind.Function, functionType);

    public bool IsReference => Kind is IrTypeKind.String or IrTypeKind.BigInt or IrTypeKind.Class or IrTypeKind.Function or IrTypeKind.Object or IrTypeKind.Task or IrTypeKind.Constructed or IrTypeKind.Array or IrTypeKind.Shape or IrTypeKind.Foreign or IrTypeKind.Handle or IrTypeKind.Interface;
}

// A class: its name, its base, every field in layout order (the base's fields
// first), and its virtual methods by slot (the base's slots first; an
// override takes over its slot). The frontend decides all of it; the backend
// lays the fields out and builds the dispatch table.
//
// Two kinds of class are synthetic. A capture cell (IsCell) holds one value
// of a shared binding (CMP-SHARED-BINDINGS): layout kind 4, and the module
// then requires relocating stores. A closure environment (ClosureBody) holds a
// closure's captured values, and calling the closure runs ClosureBody with
// the environment as its first argument.
public sealed partial record IrClass(
    string Name,
    int? Base,
    ImmutableArray<IrField> Fields,
    ImmutableArray<int> VTable,
    bool IsCell = false,
    int? ClosureBody = null)
{
    public LayoutAccess Access { get; init; }
    public bool JsonData { get; init; }
    public string? DisplayPrefix { get; init; }
    public int? OutputOrder { get; init; }

    // The layout is used to address fields and inherited slots during emission.
    // Its definition and fingerprint belong to the linked module.
    public Caldril.Modules.ExportedType? ImportedDefinition { get; init; }
}

public sealed record IrField(string Name, IrType Type)
{
    public uint WritePrefix { get; init; }
    public bool LookupMember { get; init; }
    public bool OutputMember { get; init; }
    public bool IsMutable { get; init; } = true;
    public ModuleTypeReference? NativeContractType { get; init; }

    // For a field that may be read before it is assigned: the boolean field of the same class that
    // says whether it has been (Verification/IrVerifier.Unset.cs).
    public int? AssignedFlag { get; init; }

    // For an optional member of a literal: the field and the bit of it that say the member is there.
    public (int Field, int Bit)? Presence { get; init; }

    public string? DisplayName { get; init; }         // Source spelling if the storage name differs.
    public Func<string?>? WrittenType { get; init; }   // For a debugger, as IrVariable.Type (Ir/Debug.cs)
}

// A local slot of a function. A method's or constructor's receiver is local
// 0; the declared parameters follow it, in order.
public sealed partial record IrLocal(int Index, string Name, IrType Type);

public enum IrFunctionKind : byte
{
    Free,
    Constructor,
    Method,

    // A closure's body: its receiver is the environment, which its signature
    // lists as the first parameter.
    Closure,

    // A static method or accessor of the class Owner: no receiver, and a
    // static callable of the class in RMOD (SymbolDeclarationKind.StaticMethod).
    Static,
}

public sealed partial record IrFunction(
    string Name,
    IrFunctionKind Kind,
    int? Owner,
    int ParameterCount,
    ImmutableArray<IrLocal> Locals,
    IrType ReturnType,
    ImmutableArray<IrStatement> Body)
{
    // For diagnostics even when no debug spans are emitted.
    public SourceSpan DeclarationSpan { get; init; }

    // A source declaration may preserve identities erased in its locals, including a nullable scalar's boxed storage.
    public FunctionSignature? DeclaredSignature { get; init; }

    // The interface slot the function fills states the exact shape it returns (IrInterfaceSlot.StatesShape).
    public bool StatesShape { get; init; }

    // A local adapter for a linked instance member. Its receiver is explicit in the
    // emitted free function. A dispatch table names the imported member directly.
    public IrCallee.Imported? ImportedMember { get; init; }

    public bool HasReceiver => Kind is not (IrFunctionKind.Free or IrFunctionKind.Static);

    // The locals the caller fills: the receiver, if any, then the parameters.
    public int ArgumentCount => ParameterCount + (HasReceiver ? 1 : 0);

    public IEnumerable<IrLocal> Parameters => Locals.Skip(HasReceiver ? 1 : 0).Take(ParameterCount);
}

public abstract partial record IrStatement
{
    private IrStatement()
    {
    }

    // An expression evaluated for its effect; its value, if any, is discarded.
    public sealed record Evaluate(IrExpression Expression) : IrStatement;

    public sealed record Assign(IrLocal Target, IrExpression Value) : IrStatement;

    // Field is the field's index in its class's layout order.
    public sealed record SetField(IrExpression Target, int Field, IrExpression Value) : IrStatement;

    public sealed record If(IrExpression Condition, ImmutableArray<IrStatement> Then, ImmutableArray<IrStatement> Else) : IrStatement;

    // `Step` runs after the body and on `continue`, as a three-clause `for`
    // needs; a `while` has none.
    public sealed record Loop(IrExpression Condition, ImmutableArray<IrStatement> Body, ImmutableArray<IrStatement> Step) : IrStatement;

    public sealed record Break : IrStatement;

    public sealed record Continue : IrStatement;

    // Value is null only in a function returning Void.
    public sealed record Return(IrExpression? Value) : IrStatement;
}

public enum IrBinaryOperator : byte
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    BitwiseAnd,
    BitwiseOr,
    BitwiseXor,
    ShiftLeft,
    ShiftRight,
    UnsignedShiftRight,
}

public enum IrUnaryOperator : byte
{
    Negate,
    Not,
}

public enum IrLogicalOperator : byte
{
    And,
    Or,
}

public abstract partial record IrExpression(IrType Type)
{
    public sealed record Number(double Value) : IrExpression(IrType.Number);

    public sealed record Boolean(bool Value) : IrExpression(IrType.Boolean);

    public sealed record String(string Text) : IrExpression(IrType.String);

    public sealed record Local(IrLocal Source) : IrExpression(Source.Type);

    // Arithmetic and ordering on numbers; equality on numbers, booleans,
    // strings (by value) or class instances (by identity). Comparisons yield
    // Boolean. Equality also compares nullable and union values, and a union
    // value with a member's (Ir/Unions.cs).
    public sealed record Binary(IrBinaryOperator Operator, IrExpression Left, IrExpression Right, IrType Result) : IrExpression(Result);

    public sealed record Unary(IrUnaryOperator Operator, IrExpression Operand) : IrExpression(Operand.Type);

    // Short-circuit; both operands Boolean.
    public sealed record Logical(IrLogicalOperator Operator, IrExpression Left, IrExpression Right) : IrExpression(IrType.Boolean);

    public sealed record Conditional(IrExpression Condition, IrExpression WhenTrue, IrExpression WhenFalse) : IrExpression(WhenTrue.Type);

    public sealed record Call(IrCallee Callee, ImmutableArray<IrExpression> Arguments, IrType Result) : IrExpression(Result);

    public sealed record Intrinsic(IntrinsicId Id, ImmutableArray<IrExpression> Arguments, IrType Result) : IrExpression(Result);

    // Allocates an instance of the class and runs the constructor on it, or,
    // with no constructor, stores the arguments into its fields in order.
    public sealed record New(int Class, int? Constructor, ImmutableArray<IrExpression> Arguments) : IrExpression(IrType.Of(Class));

    // Creates a closure: an instance of the environment class holding the
    // captured values, typed as the function type.
    public sealed record Closure(int Environment, ImmutableArray<IrExpression> Captures, int FunctionType) : IrExpression(IrType.FunctionOf(FunctionType));

    // Calls a function value.
    public sealed record CallValue(IrExpression Callee, ImmutableArray<IrExpression> Arguments, IrType Result) : IrExpression(Result);

    public sealed record GetField(IrExpression Target, int Field, IrType Result) : IrExpression(Result)
    {
        // The frontend has shown that the field is assigned here, so the read needs no test of its flag.
        public bool IsAssigned { get; init; }
    }

    // Whether the value's exact class is the class or derives from it.
    public sealed record InstanceOf(IrExpression Value, int Class) : IrExpression(IrType.Boolean);
}

public abstract partial record IrCallee
{
    private IrCallee()
    {
    }

    // A function of this program, by its index in ExecutableProgram.Functions.
    // For a method or constructor the receiver is the first argument.
    public sealed record Function(int Index) : IrCallee;

    // A virtual method of the class, by slot; the receiver is the first
    // argument. Signature is the method's (without the receiver).
    public sealed record Virtual(int Class, int Slot, int Method) : IrCallee;

    // A callable exported by a linked module, named by its contract identity.
    public sealed record Imported(SymbolIdentity Identity, FunctionSignature Signature) : IrCallee;
}
