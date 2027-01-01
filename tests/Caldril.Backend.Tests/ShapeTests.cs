using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Rmod;

namespace Caldril.Backend.Tests;

// Structural views in the backend (Ir/Shapes.cs, phase-3/20-structural-types-phase-a.md),
// built in IR as the frontend lowers the TypeScript quoted above each test.
// The VM enforces the safety boundary. An object
// whose class does not list a shape's interface traps TypeMismatch at its first access
// through the shape, where JavaScript would read whatever the object has.
public sealed class ShapeTests
{
    private static readonly IrType NullableObject = IrType.Object.OrNull();

    // interface P { x: number; y: number }  and an equal-keyed  type Q = { x: number; y: number }
    private static readonly ImmutableArray<IrShape> PointShapes =
    [
        new IrShape("P", [IrShapeMember.Property("y", IrType.Number), IrShapeMember.Property("x", IrType.Number)]),
        new IrShape("Q", [IrShapeMember.Property("x", IrType.Number), IrShapeMember.Property("y", IrType.Number)]),
    ];

    // The literal class of `{x, y}` (class 0), its four accessors (functions 1 to 4), and a
    // conformance to P's key, which Q shares.
    private static (IrClass Class, ImmutableArray<IrFunction> Accessors) PointLiteral(int @class, int firstFunction)
    {
        var accessors = ImmutableArray.CreateBuilder<IrFunction>();
        foreach (var (field, name) in new[] { (0, "x"), (1, "y") })
        {
            var self = new IrLocal(0, "this", IrType.Of(@class));
            var value = new IrLocal(1, "value", IrType.Number);
            accessors.Add(new IrFunction($"<>get:{name}", IrFunctionKind.Method, @class, 0, [self], IrType.Number,
                [new IrStatement.Return(new IrExpression.GetField(new IrExpression.Local(self), field, IrType.Number))]));
            accessors.Add(new IrFunction($"<>set:{name}", IrFunctionKind.Method, @class, 1, [self, value], IrType.Void,
                [new IrStatement.SetField(new IrExpression.Local(self), field, new IrExpression.Local(value))]));
        }
        var slots = PointShapes[0].Slots.Select(slot =>
            firstFunction + (slot.Member == "x" ? 0 : 2) + (slot.Kind == IrShapeSlotKind.Get ? 0 : 1)).ToImmutableArray();
        var literal = new IrClass("<>literal0", null, [new IrField("x", IrType.Number), new IrField("y", IrType.Number)], [])
        {
            IsLiteral = true,
            Conformances = [new IrConformance(0, slots)],
        };
        return (literal, accessors.ToImmutable());
    }

    // const p: P = { x: 1, y: 2 };
    // const q: Q = p;
    // p.x = 5;
    // console.log(p.x + p.y);     7
    // console.log(q.x);           5
    // console.log(p === q);       true: one object through two views
    [Fact]
    public async Task ALiteralIsReachedThroughItsShapeInterfaceAndKeepsItsIdentity()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var (literal, accessors) = PointLiteral(0, 1);
            var p = new IrLocal(0, "p", IrType.ShapeOf(0));
            var q = new IrLocal(1, "q", IrType.ShapeOf(1));
            IrExpression Get(IrLocal local, string member) => new IrExpression.ShapeGet(Read(local), member, IrType.Number);
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [p, q], IrType.ExitCode,
            [
                new IrStatement.Assign(p, new IrExpression.ToShape(new IrExpression.New(0, null, [Num(1), Num(2)]), IrType.ShapeOf(0))),
                new IrStatement.Assign(q, new IrExpression.ToShape(Read(p), IrType.ShapeOf(1))),
                new IrStatement.ShapeSet(Read(p), "x", Num(5)),
                PrintNumber(std, new IrExpression.Binary(IrBinaryOperator.Add, Get(p, "x"), Get(p, "y"), IrType.Number)),
                PrintNumber(std, Get(q, "x")),
                PrintBoolean(std, new IrExpression.Binary(IrBinaryOperator.Equal, Read(p), Read(q), IrType.Boolean)),
            ]);
            return Program(std, [literal], [main, .. accessors]) with { Shapes = PointShapes };
        });

        AssertOutput(run, "7\n5\ntrue\n");
    }

    // class Pair { first: string; second: number }   // no conformance to P
    // const p = <P><unknown>new Pair("a", 1);         // forged past the frontend
    // console.log("before");
    // console.log(p.x);           JavaScript: undefined. Here CALL_IFACE traps TypeMismatch on
    //                             the raw receiver: the VM never reads Pair's
    //                             string slot as P's number.
    [Fact]
    public async Task AnObjectWhoseClassDoesNotListTheShapeTrapsInsteadOfBeingRead()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var (literal, accessors) = PointLiteral(0, 1);
            var pair = new IrClass("Pair", null, [new IrField("first", IrType.String), new IrField("second", IrType.Number)], []);
            var p = new IrLocal(0, "p", IrType.ShapeOf(0));
            // An Assign of a Pair into a shape local: the moves the IR forbids, which the
            // backend's ToShape check would have refused. Only the VM stands between it and a
            // confused read.
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [p], IrType.ExitCode,
            [
                new IrStatement.Assign(p, new IrExpression.New(1, null, [new IrExpression.String("a"), Num(1)])),
                Do(Print(std, new IrExpression.String("before"))),
                PrintNumber(std, new IrExpression.ShapeGet(Read(p), "x", IrType.Number)),
            ]);
            return Program(std, [literal, pair], [main, .. accessors]) with { Shapes = PointShapes };
        }, expectedTrap: "TypeMismatch");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.Contains("TypeMismatch", run.StandardError);
        // E1 names the class and the site's interface (VM-EXEC-015); Phase A's MAKE_IFACE said
        // "class does not implement interface".
        Assert.Contains("class `program.Pair` does not implement interface `", run.StandardError);
    }

    // const u: unknown = { x: 3, y: 4 };   const v: unknown = new Pair("a", 1);
    // console.log(isP(u), isP(v));          true false  (a conformance test, R8)
    // const p = u as P;                    the same object: p === u
    // console.log(p.y, p === u);            4 true
    // (v as P).x                            traps TypeMismatch (a checked `as`, profile section 3)
    [Fact]
    public async Task NarrowingToAShapeTestsConformanceKeepsTheHandleAndTrapsOnFailure()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var (literal, accessors) = PointLiteral(0, 1);
            var pair = new IrClass("Pair", null, [new IrField("first", IrType.String), new IrField("second", IrType.Number)], []);
            var u = new IrLocal(0, "u", NullableObject);
            var v = new IrLocal(1, "v", NullableObject);
            var p = new IrLocal(2, "p", IrType.ShapeOf(0));
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [u, v, p], IrType.ExitCode,
            [
                new IrStatement.Assign(u, new IrExpression.Inject(
                    new IrExpression.ToShape(new IrExpression.New(0, null, [Num(3), Num(4)]), IrType.ShapeOf(0)), NullableObject)),
                new IrStatement.Assign(v, new IrExpression.Inject(new IrExpression.New(1, null, [new IrExpression.String("a"), Num(1)]), NullableObject)),
                PrintBoolean(std, new IrExpression.HasType(Read(u), IrType.ShapeOf(1))),
                PrintBoolean(std, new IrExpression.HasType(Read(v), IrType.ShapeOf(1))),
                new IrStatement.Assign(p, new IrExpression.Narrow(Read(u), IrType.ShapeOf(0))),
                PrintNumber(std, new IrExpression.ShapeGet(Read(p), "y", IrType.Number)),
                PrintBoolean(std, new IrExpression.Binary(IrBinaryOperator.Equal, Read(p), Read(u), IrType.Boolean)),
                PrintNumber(std, new IrExpression.ShapeGet(new IrExpression.Narrow(Read(v), IrType.ShapeOf(0)), "x", IrType.Number)),
            ]);
            return Program(std, [literal, pair], [main, .. accessors]) with { Shapes = PointShapes };
        }, expectedTrap: "TypeMismatch");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("true\nfalse\n4\ntrue\n", run.StandardOutput);
        Assert.Contains("TypeMismatch", run.StandardError);
    }

    // A ToShape the conformances do not cover is the frontend's bug: the emitter refuses it
    // before anything runs, as it refuses a slot function with the wrong signature.
    [Fact]
    public async Task TheEmitterRefusesAConversionOrAConformanceTheProgramDoesNotProve()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var (literal, accessors) = PointLiteral(0, 1);
        var pair = new IrClass("Pair", null, [new IrField("first", IrType.String), new IrField("second", IrType.Number)], []);
        var p = new IrLocal(0, "p", IrType.ShapeOf(0));
        var unproven = new IrFunction("main", IrFunctionKind.Free, null, 0, [p], IrType.ExitCode,
            [new IrStatement.Assign(p, new IrExpression.ToShape(new IrExpression.New(1, null, [new IrExpression.String("a"), Num(1)]), IrType.ShapeOf(0)))]);
        var refused = Assert.Throws<NotSupportedException>(() =>
            ModuleEmitter.Emit(Program(std, [literal, pair], [unproven, .. accessors]) with { Shapes = PointShapes }));
        Assert.Contains("does not conform", refused.Message);

        // The setter of x given for the getter's slot.
        var swapped = literal with { Conformances = [new IrConformance(0, [2, 1, 3, 4])] };
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, []);
        var wrongSlot = Assert.Throws<NotSupportedException>(() =>
            ModuleEmitter.Emit(Program(std, [swapped], [main, .. accessors]) with { Shapes = PointShapes }));
        Assert.Contains("cannot implement slot", wrongSlot.Message);
    }

    // E2 retires Phase A's nominal names (the key text, or a digest above 96
    // characters): a view is a structural identity, so the key stays only the backend's own
    // canonical structure, checked against the runtime form the VM derives.
    [Fact]
    public void KeysAreCanonical()
    {
        var a = new IrShape("A", [IrShapeMember.Property("b", NullableObject), IrShapeMember.Method("a", [IrType.Number], IrType.String)]);
        var b = new IrShape("B", [IrShapeMember.Method("a", [IrType.Number], IrType.String), IrShapeMember.Property("b", NullableObject)]);
        Assert.Equal("{a(f64):string;b:object?}", a.Key);
        Assert.Equal(a.Key, b.Key);
        var one = new IrShape("One", [IrShapeMember.Property("x:f64;y", IrType.Number)]);
        var two = new IrShape("Two", [IrShapeMember.Property("x", IrType.Number), IrShapeMember.Property("y", IrType.Number)]);
        Assert.NotEqual(one.Key, two.Key);
        Assert.Equal(["a", "b", "b"], a.Slots.Select(static slot => slot.Member));
        Assert.Equal([IrShapeSlotKind.Call, IrShapeSlotKind.Get, IrShapeSlotKind.Set], a.Slots.Select(static slot => slot.Kind));
        Assert.Throws<ArgumentException>(() => new IrShape("Bad", [IrShapeMember.Property("x", IrType.Of(0))]));
    }

    private static ExecutableProgram Program(LinkedModule std, ImmutableArray<IrClass> classes, ImmutableArray<IrFunction> functions) =>
        BackendSmokeTests.Program(std, classes, functions, []);

    private static IrExpression Print(LinkedModule std, IrExpression text) => BackendSmokeTests.Print(std, text);

    private static IrStatement.Evaluate Do(IrExpression expression) => new(expression);

    private static IrStatement.Evaluate PrintNumber(LinkedModule std, IrExpression value) =>
        Do(Print(std, new IrExpression.Intrinsic(IntrinsicId.SourceNumberToString, [value], IrType.String)));

    private static IrStatement.Evaluate PrintBoolean(LinkedModule std, IrExpression value) =>
        Do(Print(std, new IrExpression.Intrinsic(IntrinsicId.BoolToString, [value], IrType.String)));

    private static void AssertOutput(ToolRun run, string expected)
    {
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(expected, run.StandardOutput);
    }

    private static IrExpression.Local Read(IrLocal local) => new(local);

    private static IrExpression.Number Num(double value) => new(value);
}
