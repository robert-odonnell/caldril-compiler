using Caldril.Backend.Ir;

namespace Caldril.Backend.Emission;

// Function-type variance (Ir/FunctionVariance.cs): a
// function value enters a slot of a function type it is callable through unchanged, by a move.
internal sealed partial class ModuleEmitterContext
{
    private FunctionVariance.Relations? varianceRelations;

    public bool CallableThrough(int closure, int through) =>
        FunctionVariance.CallableThrough(program.FunctionTypes, closure, through,
            varianceRelations ??= new(DerivesFrom, (left, right) => ShapeView(left).Key == ShapeView(right).Key,
                ListsResultShape, index => program.ConstructedTypes[index].Class));

    private bool ListsResultShape(IrType result, int view)
    {
        // The same proof required of a direct class-to-interface conversion, including
        // the dispatch table in a linked module. A successful call moves one handle.
        CheckShapeConversion(result, IrType.ShapeOf(view));
        return true;
    }
}
