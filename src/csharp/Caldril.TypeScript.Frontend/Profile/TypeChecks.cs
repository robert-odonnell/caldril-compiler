using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Profile queries over checked TypeScript types. These need the type engine's
// private marker types, relation caches and error elaboration.
internal sealed partial class Checker
{
    // Whether a name denotes one object throughout: a constant, or a parameter nothing assigns.
    internal bool IsFixedReceiver(Symbol symbol) =>
        IsConstantVariable(symbol) || symbol.ValueDeclaration?.Kind == Kind.Parameter && !IsSymbolAssigned(symbol);

    private bool HidesUnassigned(Type type) =>
        (type.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void)) != 0 || IsErrorTypeOf(type) || ContainsUndefinedType(type);

    // spec: 03-profile.html §5. Readonly<Date> keeps Date's identity.
    internal bool IsProfileDate(Type type)
    {
        if ((type.ObjectFlags & ObjectFlags.Mapped) != 0 &&
            type.AsMappedType().Declaration.Parent?.Symbol() == Library.ProfileLibrary.Instance.File.Locals()?.Get("Readonly"))
            type = GetModifiersTypeFromMappedType(type);
        return (type.ObjectFlags & ObjectFlags.Class) != 0 && type.Symbol == Library.RuntimeSymbols.Instance.Date;
    }
}
