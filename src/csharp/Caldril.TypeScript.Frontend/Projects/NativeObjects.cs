using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Projects;

// A native method's parameter of type `object` (03-profile.html section 8.9):
//
//     export declare const Arguments: { fromSource(values: object): Arguments; };
//     Arguments.fromSource({ width: 40, name: "lid", size: { x: 1 } })
//
// The host reads the plain object's fields by their names, and builds what it needs from them. An
// object the compiler sees has a field the host cannot read, or is no plain object, is refused
// here. A value that is an `object` already is the host's to check: it finds a type of record for
// a plain object only.
internal sealed partial class NativeTypes
{
    internal string? ObjectRefusal(CheckerType type)
    {
        var seen = new HashSet<CheckerType>();
        return Walk("The argument", type);

        string? Walk(string path, CheckerType value)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (var member in value.Distributed())
            {
                if ((member.Flags & (TypeFlags.NonPrimitive | TypeFlags.TypeParameter)) != 0) continue;
                if (!PlainRecord(member))
                    return $"{path} is of type '{Name(member)}', but the host reads the fields of a plain object: pass an object literal or a value of an object type.";
                if (!seen.Add(member)) continue;
                foreach (var field in checker.GetPropertiesOf(member))
                    if (Field(field, path == "The argument" ? field.Name : $"{path}.{field.Name}") is { } problem)
                        return problem;
            }
            return null;
        }

        string? Field(Symbol field, string path)
        {
            if (field.Declarations?.Any(d => d.Name() is { Kind: Kind.ComputedPropertyName } key &&
                (checker.GetTypeAtLocation(key.ExpressionSlot!).Flags & TypeFlags.ESSymbolLike) != 0) == true)
                return "A field of the argument has a symbol as its key, but the host reads fields by their names.";
            var declared = checker.GetTypeOfSymbol(field);
            var value = Present(declared);
            var arrays = new HashSet<CheckerType>();
            while (value != null && checker.IsArrayType(value) && arrays.Add(value))
                value = Present(checker.GetTypeArguments(value)[0]);
            if (value == null || NativeOf(value) != null) return null;
            var members = value.Distributed();
            if (members.All(t => (t.Flags & TypeFlags.NumberLike) != 0) ||
                members.All(t => (t.Flags & TypeFlags.StringLike) != 0) ||
                members.All(t => (t.Flags & TypeFlags.BooleanLike) != 0)) return null;
            if (members.All(t => (t.Flags & TypeFlags.NonPrimitive) != 0 || PlainRecord(t))) return Walk(path, value);
            return $"The field '{path}' is of type '{Name(declared)}', but the host reads a field that is a number, string, boolean, native handle or plain object, an array of them, or absent.";
        }
    }
}
