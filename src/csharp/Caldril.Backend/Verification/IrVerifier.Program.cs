using System.Globalization;
using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Verification;

// The program-wide rules: structure (CMP-IR-004), the relocating-stores
// declaration (CMP-IR-011), and each function's body (IrVerifier.Body.cs).
internal sealed partial class ProgramVerifier(ExecutableProgram program, ErrorSink errors)
{
    private const string Structure = IrRules.ProgramStructure;

    public void Run()
    {
        CheckAuthorityDeclarations();
        CheckErrorCode();   // IrVerifier.Errors.cs
        for (var index = 0; index < program.Classes.Length && !errors.Full; index++)
            CheckClass(index);
        CheckInterfaces();   // IrVerifier.Interfaces.cs
        foreach (var type in program.FunctionTypes)
        {
            foreach (var parameter in type.Parameters)
                CheckType(parameter, null, "a function type's parameter", TypeScope.Open);
            CheckType(type.Result, null, "a function type's result", TypeScope.Open);
        }
        for (var index = 0; index < program.ConstructedTypes.Length; index++)
            CheckConstructedType(index);
        for (var index = 0; index < program.Functions.Length && !errors.Full; index++)
            CheckFunction(program.Functions[index]);
        for (var index = 0; index < program.Templates.Length && !errors.Full; index++)
            CheckFunction(program.Templates[index]);
    }

    // (1) A class's base, dispatch slots and closure body name what exists; a base chain ends.
    private void CheckClass(int index)
    {
        var @class = program.Classes[index];
        var generic = @class.TypeParameterCount > 0;
        if (@class.Base is { } baseClass)
        {
            if ((uint)baseClass >= (uint)program.Classes.Length)
                errors.Add(Structure, 1, null, $"Class '{@class.Name}' derives from class {baseClass}, which does not exist.");
            else if (BaseChainCycles(index))
                errors.Add(Structure, 1, null, $"Class '{@class.Name}' derives from itself through its base chain.");
        }
        var slots = generic ? program.Templates.Length : program.Functions.Length;
        foreach (var slot in @class.VTable)
        {
            // InheritedSlot: inherited unchanged, or, in a root class, a slot with no implementation.
            if (slot == IrClass.InheritedSlot)
                continue;
            if ((uint)slot >= (uint)slots)
                errors.Add(Structure, 1, null, $"A dispatch slot of class '{@class.Name}' names {(generic ? "template" : "function")} {slot}, which does not exist.");
        }
        if (@class.ClosureBody is { } body && (uint)body >= (uint)slots)
            errors.Add(Structure, 1, null, $"Closure environment '{@class.Name}' names {(generic ? "template" : "function")} {body} as its body, which does not exist.");
        foreach (var field in @class.Fields)
            CheckType(field.Type, null, $"field '{field.Name}' of class '{@class.Name}'", new TypeScope(@class.TypeParameterCount, 0));
        CheckSuppliedClassFacts(@class);   // IrVerifier.Records.cs
        CheckImplementations(index);   // IrVerifier.Interfaces.cs
    }

    private bool BaseChainCycles(int start)
    {
        var seen = new HashSet<int>();
        for (int? current = start; current is { } index; current = program.Classes[index].Base)
        {
            if ((uint)index >= (uint)program.Classes.Length)
                return false;
            if (!seen.Add(index))
                return true;
        }
        return false;
    }

    private void CheckConstructedType(int index)
    {
        var constructed = program.ConstructedTypes[index];
        if ((uint)constructed.Class >= (uint)program.Classes.Length)
        {
            errors.Add(Structure, 3, null, $"Constructed type {index} applies class {constructed.Class}, which does not exist.");
            return;
        }
        var definition = program.Classes[constructed.Class];
        if (definition.TypeParameterCount == 0 || constructed.Arguments.Length != definition.TypeParameterCount)
            errors.Add(Structure, 3, null,
                $"Constructed type {index} applies {constructed.Arguments.Length} type arguments to class '{definition.Name}', which has {definition.TypeParameterCount} type parameters.");
        foreach (var argument in constructed.Arguments)
        {
            if (argument.Kind == IrTypeKind.Capability)
                errors.Add(IrRules.Authority, 1, null, $"A {argument.Kind} cannot be an argument of constructed type {index}.");
            CheckType(argument, null, $"a type argument of constructed type {index}", TypeScope.Open);
        }
    }

    // (2) Locals: slot i holds the local whose Index is i, the arguments come first, and only an
    // argument is declared a parameter.
    private void CheckFunction(IrFunction function)
    {
        var name = function.Name;
        if (!Enum.IsDefined(function.Kind))
            errors.Add(IrRules.NodeKinds, 3, name, $"The function kind {function.Kind} is not one the backend knows.");
        if (function.Kind is IrFunctionKind.Constructor or IrFunctionKind.Method or IrFunctionKind.Static &&
            function.ImportedMember is null && function.Owner is null)
            errors.Add(Structure, 1, name, $"A {function.Kind} needs the class that owns it.");
        if (function.Owner is { } owner && (uint)owner >= (uint)program.Classes.Length)
        {
            errors.Add(Structure, 1, name, $"The function's owner, class {owner}, does not exist.");
            return;
        }
        if (function.ParameterCount < 0 || function.ArgumentCount > function.Locals.Length)
            errors.Add(Structure, 2, name, $"The function takes {function.ArgumentCount} arguments but has {function.Locals.Length} locals.");
        var scope = Scope(function);
        var firstParameter = function.HasReceiver ? 1 : 0;
        for (var slot = 0; slot < function.Locals.Length; slot++)
        {
            var local = function.Locals[slot];
            var declaredParameter = slot >= firstParameter && slot < function.ArgumentCount;
            if (local.Index != slot)
                errors.Add(Structure, 2, name, $"Local slot {slot} holds the local '{local.Name}' of index {local.Index}.");
            if (!Enum.IsDefined(local.Kind))
                errors.Add(IrRules.NodeKinds, 3, name, $"Local '{local.Name}' has the declaration kind {local.Kind}, which is not one the backend knows.");
            if (local.Kind == IrLocalKind.Parameter && slot >= function.ArgumentCount)
                errors.Add(Structure, 2, name, $"Local '{local.Name}' is declared a parameter but slot {slot} is not an argument.");
            CheckType(local.Type, name, $"local '{local.Name}'", scope);
        }
        CheckType(function.ReturnType, name, "the return type", scope);
        if (function.IsReaction && (!function.IsAsync || function.Kind != IrFunctionKind.Free ||
            function.ArgumentCount == 0 || function.Locals.IsEmpty || function.Locals[0].Type.Kind != IrTypeKind.Task ||
            function.Locals[0].Type.IsNullable))
            errors.Add(IrRules.NodeTyping, 1, name, "A reaction must be a free async helper with its source task first.");
        if (function.IsAsync && function.Kind == IrFunctionKind.Constructor)
            errors.Add(IrRules.NodeTyping, 1, name, "A constructor cannot be async.");
        else if (function.IsAsync && function.ReturnType.Kind != IrTypeKind.Task)
            errors.Add(IrRules.NodeTyping, 1, name, $"An async function must return a task, not {Describe(function.ReturnType)}.");
        if (errors.Full)
            return;
        new BodyVerifier(this, function).Run();
    }

    // The type parameters a function's types may name: its class's, when its class is generic,
    // and its own.
    private TypeScope Scope(IrFunction function)
    {
        var classParameters = function.Owner is { } owner && (uint)owner < (uint)program.Classes.Length
            ? program.Classes[owner].TypeParameterCount
            : 0;
        // A closure body made in generic code is a template whose environment is a generic class:
        // it sees that class's parameters through its environment (Ir/Generics.cs).
        if (function.Kind == IrFunctionKind.Closure && function.Locals.Length != 0 &&
            function.Locals[0].Type is { Kind: IrTypeKind.Constructed } environment &&
            (uint)environment.Index < (uint)program.ConstructedTypes.Length &&
            (uint)program.ConstructedTypes[environment.Index].Class < (uint)program.Classes.Length)
            classParameters = Math.Max(classParameters, program.Classes[program.ConstructedTypes[environment.Index].Class].TypeParameterCount);
        return new TypeScope(classParameters, function.TypeParameterCount);
    }

    // (3) Every type names what exists: a class, function type, constructed type, shape or foreign
    // type by an index in range, a type parameter within its scope, and only a reference-shaped
    // type as nullable.
    internal void CheckType(IrType type, string? function, string what, TypeScope scope)
    {
        if (!Enum.IsDefined(type.Kind))
        {
            errors.Add(IrRules.NodeKinds, 2, function, $"{what} has the unknown type kind {(byte)type.Kind}.");
            return;
        }
        if (type.Kind == IrTypeKind.Capability)
            CheckAuthorityType(type, function, what);
        var (count, table) = type.Kind switch
        {
            IrTypeKind.Class => (program.Classes.Length, "class"),
            IrTypeKind.Function => (program.FunctionTypes.Length, "function type"),
            IrTypeKind.Constructed => (program.ConstructedTypes.Length, "constructed type"),
            IrTypeKind.Shape => (program.Shapes.Length, "shape"),
            IrTypeKind.Foreign => (program.ForeignTypes.Length, "foreign type"),
            IrTypeKind.Interface => (program.Interfaces.Length, "interface"),
            _ => (-1, ""),
        };
        if (count >= 0 && (uint)type.Index >= (uint)count)
            errors.Add(Structure, 3, function, $"{what} names {table} {type.Index}, which does not exist.");
        if (type.Kind == IrTypeKind.ClassTypeParameter && !scope.IsOpen && (uint)type.Index >= (uint)scope.ClassParameters)
            errors.Add(Structure, 3, function, $"{what} names class type parameter {type.Index}, outside its class's {scope.ClassParameters}.");
        if (type.Kind == IrTypeKind.FunctionTypeParameter && !scope.IsOpen && (uint)type.Index >= (uint)scope.FunctionParameters)
            errors.Add(Structure, 3, function, $"{what} names function type parameter {type.Index}, outside its function's {scope.FunctionParameters}.");
        if (type.IsNullable && !(type.IsReference || type.IsTypeParameter))
            errors.Add(Structure, 3, function, $"{what} is a {type.Kind}, which cannot be nullable: only a reference or a type parameter is.");
        if (type.IsArray)
            CheckType(type.ElementType(), function, what + "'s element", scope);
        else if (type.Kind == IrTypeKind.Task)
            CheckType(type.TaskResult(), function, what + "'s result", scope);
    }

    internal ExecutableProgram Program => program;

    internal ErrorSink Errors => errors;

    // A type as the verifier's messages spell it: its kind, its index where it has one, an array's
    // element and a task's result, and `?` when it is nullable.
    internal static string Describe(IrType type)
    {
        var text = type.Kind switch
        {
            IrTypeKind.Class or IrTypeKind.Function or IrTypeKind.Constructed or IrTypeKind.Shape or IrTypeKind.Foreign or IrTypeKind.Interface or
                IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter or IrTypeKind.Capability =>
                $"{type.Kind}#{type.Index.ToString(CultureInfo.InvariantCulture)}",
            IrTypeKind.Array => type.IsByteArray ? "Bytes" : $"Array<{Describe(type.ElementType())}>",
            IrTypeKind.Task => $"Task<{Describe(type.TaskResult())}>",
            _ when Enum.IsDefined(type.Kind) => type.Kind.ToString(),
            _ => $"Kind{((byte)type.Kind).ToString(CultureInfo.InvariantCulture)}",
        };
        return type.IsNullable ? text + "?" : text;
    }

    // The type parameters in scope; an open scope (a function type, a type argument) is checked
    // where it is used.
    internal readonly record struct TypeScope(int ClassParameters, int FunctionParameters, bool IsOpen = false)
    {
        public static TypeScope Open => new(0, 0, IsOpen: true);
    }

    internal static bool IsAllowedTrap(TrapCode code) =>
        code != TrapCode.AssertFail && CodeOperand.IsThrowable(code);
}
