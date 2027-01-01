using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // A type parameter was inferred from what a test or an assignment had shown a variable to have, and code that ran since
    // may have changed the variable. The callee takes any value, but can hand it on or give it back at the inferred type.
    // spec: CMP-HIL-005(3,4)
    internal const string Narrowed = "at a narrowed type";
    internal const string NarrowedResult = "gives a narrowed type";

    private string? NarrowedArgument(Node call)
    {
        if (call.ArgumentsList is not { Count: > 0 } given || !given.Exists(one => Named(SkipOuter(one)) is not null) ||
            checker.GetResolvedSignatureAt(call) is not { Declaration: { } declaration } signature ||
            declaration.ParametersList is not { } parameters) return null;
        string? found = null;
        for (var i = 0; i < given.Count && i < parameters.Count && given[i].Kind != Kind.SpreadElement; i++)
        {
            if (parameters[i].Symbol() is not { } parameter || TypeOf(parameter) is not TypeParameter variable ||
                DeclaredSource(given[i]) is not { } origin || checker.TryGetTypeAtPosition(signature, i) is not { } taken ||
                checker.IsTypeAssignableTo(origin, taken)) continue;
            var own = signature.Target?.TypeParameters?.Contains(variable) == true;
            if (!own || parameters.Where((_, at) => at != i).Any(p => p.Symbol() is { } other && checker.CouldContainTypeVariables(TypeOf(other))))
                return Narrowed;
            if (checker.CouldContainTypeVariables(checker.GetReturnTypeOfSignature(signature.Target!))) found = NarrowedResult;
        }
        return found;
    }

    // The declared type of the variable or field that is read, also through constants that only copy it.
    private Type? DeclaredSource(Node read)
    {
        var node = SkipOuter(read);
        for (var steps = 0; steps < 100; steps++)
        {
            if (Named(node) is not { } symbol) return null;
            if (symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, TypeSlot: null, InitializerSlot: { } from } || changed.Contains(symbol) ||
                Named(SkipOuter(from)) is null) return TypeOf(symbol);
            node = SkipOuter(from);
        }
        return null;
    }
}
