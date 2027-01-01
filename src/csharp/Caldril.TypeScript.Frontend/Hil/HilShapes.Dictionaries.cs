using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    // spec: TS-RECORD-001(1), TS-VALUE-009(11). A plain literal
    // can enter a union through its dictionary arm. Use the same
    // representation at the literal, the inferred result and the read.
    private Ty? DictionaryContext(Type type)
    {
        if (type.Symbol?.Declarations is not [{ Kind: Kind.ObjectLiteralExpression } node] ||
            (ArgumentPlaces.GetValueOrDefault(node) ?? checker.GetContextualTypeOf(node)) is not { } context || context == type)
            return null;
        var target = checker.GetNonNullableType(context);
        if ((target.Flags & TypeFlags.Union) != 0)
        {
            var candidates = target.Types().Where(t => (t.Flags & TypeFlags.Object) != 0 &&
                !checker.IsArrayOrTupleType(t) && checker.GetSignaturesOfType(t, SignatureKind.Call).Count == 0).ToArray();
            // spec: TS-RECORD-001(1). Select the dictionary that
            // admits the literal's entries before allocating the object.
            if (candidates.Length > 1 && candidates.All(t =>
                    checker.GetIndexInfosOf(t).Any(info => (info.KeyType.Flags & TypeFlags.StringLike) != 0)))
                candidates = candidates.Where(t => checker.IsTypeAssignableTo(type, t)).ToArray();
            if (candidates is not [var only]) return null;
            target = only;
        }
        if (target == type || (target.Flags & TypeFlags.Object) == 0 ||
            target.Symbol?.Declarations is [{ Kind: Kind.ObjectLiteralExpression }] ||
            !checker.GetIndexInfosOf(target).Any(info => (info.KeyType.Flags & TypeFlags.StringLike) != 0))
            return null;
        // spec: TS-SYNTAX-014(15). The left side of ?? can
        // suggest a dictionary whose item type rejects this fallback.
        return checker.IsTypeAssignableTo(type, target) ? Of(target) : null;
    }
}
