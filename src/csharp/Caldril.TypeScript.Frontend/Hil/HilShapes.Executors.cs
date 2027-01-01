using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    // spec: CMP-HIL-020(8). A callable then alone is not the library contract.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Caldril.Shapes.View, Caldril.Shapes.View> promiseLike = new();

    private void RecordPromiseLike(Caldril.Shapes.View view, Checking.Type type)
    {
        if (checker.ImplementsPromiseLike(type))
            promiseLike.Add(view, view);
    }

    internal static bool IsPromiseLike(Caldril.Shapes.Ty type) => type is Builtin { Name: "PromiseLike" } ||
        type is Caldril.Shapes.View view && promiseLike.TryGetValue(view, out _);

    // spec: CMP-HIL-020(8). A resolver reads the thenable. It never
    // gets a writable view of that object as the fulfillment type.
    internal bool ResolvesLike(Signature signature, Node value, Checking.Type place) =>
        PromiseResolver(signature) && (place.Flags & TypeFlags.Union) != 0 &&
        place.Types().Any(t => t.Symbol is { Name: "PromiseLike" } contract && isLibrary(contract) &&
            (typeAt(value).Flags & TypeFlags.Object) != 0 && checker.IsTypeAssignableTo(typeAt(value), t));

    // spec: TS-ASYNC-001(41)
    // The library resolver accepts either the value or a promise. Settlement
    // checks which one it got. Expanding PromiseLike.then here would request
    // another instantiation at every step.
    private bool PromiseResolver(Signature signature) =>
        signature.Parameters.Count == 1 && signature.Declaration is
        {
            Kind: Kind.FunctionType,
            Parent: { Kind: Kind.Parameter, NameSlot.Text: "resolve", Parent: { Kind: Kind.FunctionType,
                Parent.Parent: { Kind: Kind.ConstructSignature, Parent.NameSlot.Text: "PromiseConstructor" } } } parameter
        } && parameter.Symbol() is { } resolve && isLibrary(resolve);
}
