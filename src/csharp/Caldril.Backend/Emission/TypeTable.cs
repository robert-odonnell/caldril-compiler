using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Interns a type and every type it is built from, so the module's type table
// holds each structural identity a reference, import or signature names
// (ModuleVerifier checks this before serialization).
internal static class TypeTable
{
    public static ModuleTypeId Intern(ModuleBuilder module, ModuleTypeIdentity identity,
        Action<ModuleTypeIdentity.Nominal>? nominalDependency = null)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (identity)
        {
            case ModuleTypeIdentity.Nominal nominal:
                nominalDependency?.Invoke(nominal);
                break;
            case ModuleTypeIdentity.Constructed constructed:
                Intern(module, constructed.Definition, nominalDependency);
                foreach (var argument in constructed.Arguments)
                    Intern(module, argument.Identity, nominalDependency);
                break;
            case ModuleTypeIdentity.Array array:
                Intern(module, array.Element.Identity, nominalDependency);
                break;
            case ModuleTypeIdentity.Function function:
                Intern(module, function.ReturnType.Identity, nominalDependency);
                foreach (var parameter in function.Parameters)
                    Intern(module, parameter.Type.Identity, nominalDependency);
                break;
            case ModuleTypeIdentity.Union union:
                foreach (var member in union.Members)
                    Intern(module, member.Identity, nominalDependency);
                break;
            case ModuleTypeIdentity.Tuple tuple:
                foreach (var element in tuple.Elements)
                    Intern(module, element.Identity, nominalDependency);
                break;
            case ModuleTypeIdentity.Shape shape:
                foreach (var member in shape.Members)
                {
                    Intern(module, member.Type.Identity, nominalDependency);
                    foreach (var parameter in member.Parameters)
                        Intern(module, parameter.Identity, nominalDependency);
                }
                break;
        }
        return module.InternType(identity);
    }

    public static void Intern(ModuleBuilder module, ModuleTypeReference reference)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (reference)
        {
            case ModuleTypeReference.Closed closed:
                Intern(module, closed.Type.Identity);
                break;
            case ModuleTypeReference.Constructed constructed:
                Intern(module, constructed.Definition);
                foreach (var argument in constructed.Arguments)
                    Intern(module, argument);
                break;
            case ModuleTypeReference.Array array:
                Intern(module, array.Element);
                break;
            case ModuleTypeReference.Function function:
                Intern(module, function.ReturnType);
                foreach (var parameter in function.Parameters)
                    Intern(module, parameter.Type);
                break;
        }
    }

    public static void Intern(ModuleBuilder module, SymbolIdentity symbol)
    {
        if (symbol.Owner is SymbolOwnerIdentity.Type type)
            Intern(module, type.Definition);
    }

    public static void Intern(ModuleBuilder module, FunctionSignature signature)
    {
        foreach (var parameter in signature.Parameters)
            Intern(module, parameter.Type);
        Intern(module, signature.ReturnType);
    }
}
