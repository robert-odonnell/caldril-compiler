using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Checking;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    // spec: TS-FUNCTION-012(25). One stored function serves all
    // overloads. Each call still checks its own promised result.
    private Caldril.Shapes.Reference? OverloadStorage(Type type)
    {
        var calls = checker.GetSignaturesOfType(type, SignatureKind.Call);
        if (calls.Count < 2 || checker.GetSignaturesOfType(type, SignatureKind.Construct).Count != 0) return null;
        var width = calls.Max(static s => s.Parameters.Count);
        var variadic = calls.Where(Checker.SignatureHasRestParameter).ToArray();
        // spec: TS-FUNCTION-009(38). A shorter overload supplies no
        // rest arguments. Merge the item types, never the array types.
        var rest = variadic.Length != 0;
        if (rest && (calls.Any(s => s.Parameters.Count == width && !Checker.SignatureHasRestParameter(s)) ||
            variadic.Any(s => s.Parameters.Count != width ||
                !checker.IsArrayType(checker.GetTypeOfSymbol(s.Parameters[^1]))))) return null;
        return Definition.OnDemand("call", () =>
        {
            var parameters = Enumerable.Range(0, rest ? width - 1 : width).Select(i =>
                Ty.Or(calls.Select(s => i < s.Parameters.Count
                    ? Of(checker.GetTypeOfSymbol(s.Parameters[i])) : Ty.Undefined))).ToList();
            if (rest)
            {
                var items = variadic.Select(s => checker.GetTypeArguments(checker.GetTypeOfSymbol(s.Parameters[^1]))[0]);
                parameters.Add(new Sequence(Ty.Or(items.Select(Of)), isReadonly: false));
            }
            return new Callable([.. parameters], Ty.Or(calls.Select(s => Of(checker.GetReturnTypeOfSignature(s)))), rest);
        });
    }
}
