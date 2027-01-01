using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-VALUE-011(21). A generic helper may return the
    // callback's result unchanged. Only discard a hidden void result
    // if the helper and its caller have no other use for it.
    private readonly HashSet<Function> ignoredResults = [];

    private void PlanIgnoredResult(Function scope, Op call, Variable formal, Operand argument)
    {
        if (argument is not Operand.Code { Function: { Kind: FunctionKind.Arrow, IsAsync: false } arrow } ||
            !arrow.Result.Only(Kinds.Undefined) || GivesUndefined(arrow) ||
            call.Target is not Target.OneOf { Functions: [_], And: null } ||
            call.Result is not { } unused || StepsOf(scope).Any(s => s.Uses.Contains(unused)) ||
            formal.IsCaptured || formal.Changes || formal.Owner.IsAsync || formal.Owner.IsGenerator ||
            formal.Type.Shape?.Value.Arms.ToArray() is not [Hil.HilShapes.Callable { Result: var result }] ||
            result != Ty.Unknown ||
            program.Functions.Any(f => f != formal.Owner && f.Member == formal.Owner.Member && f.Kind == FunctionKind.Method) ||
            AllOps.SelectMany(pair => pair.Op.Uses).Count(v => v == argument) != 1) return;
        var body = StepsOf(formal.Owner);
        var parameter = new Operand.Named(formal);
        if (body.Where(s => s.Uses.Contains(parameter)).ToArray() is not
            [{ Target: Target.Value { Held: var target }, Result: { } returned, Parts.Count: 0 }] ||
            target != parameter) return;
        var uses = body.Where(s => s.Uses.Contains(returned)).ToArray();
        if (uses is [{ Kind: OpKind.Store, Variable: { Changes: false, IsCaptured: false } local }])
            uses = body.Where(s => s.Uses.Contains(new Operand.Named(local)) || s.Variable == local && s.Kind == OpKind.Load).ToArray();
        if (uses is not [{ Kind: OpKind.Return }]) return;
        ignoredResults.Add(arrow);
        undefinedResults.Add(arrow);
    }
}
