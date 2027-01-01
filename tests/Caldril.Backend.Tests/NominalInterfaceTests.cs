using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Backend.Verification;
using Caldril.Modules;
using static Caldril.Backend.Ir.IrScalars;

namespace Caldril.Backend.Tests;

// Nominal interfaces (Ir/Interfaces.cs; spec/40-compiler/24-executable-ir.html, "Nominal interfaces").
// The verifier's rules, each broken once in a program built in IR around one interface `Named` with
// one slot `size() -> i32`, which class `Item` implements with its method: two slots of one name, an implementation with the wrong signature, a derived class that drops its base's
// interface, a box of a class that does not implement the interface, and a call whose receiver is not
// a box. The Caldril frontend's programs exercise the accepted forms (BackHalfInterfaceTests).
public sealed class NominalInterfaceTests
{
    private static readonly IrInterface Named = new("Named", [new IrInterfaceSlot("size", [], IrType.I32)]);

    private static IrFunction Size(int owner, IrType result) =>
        new("size", IrFunctionKind.Method, owner, 0, [new IrLocal(0, "this", IrType.Of(owner)) { Kind = IrLocalKind.Parameter }], result,
            [new IrStatement.Return(result == IrType.I32 ? I32(1) : new IrExpression.Number(1))]);

    private static ExecutableProgram Program(IrInterface @interface, ImmutableArray<IrClass> classes, IrFunction size, ImmutableArray<IrStatement> main) =>
        new(new ModuleIdentity("program"), [], classes,
            [new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.I32, main), size], [])
        {
            Interfaces = [@interface],
        };

    private static IrClass Item(ImmutableArray<IrImplementation> implementations) =>
        new("Item", null, [], []) { Implementations = implementations };

    private static readonly ImmutableArray<IrStatement> ReturnZero = [new IrStatement.Return(I32(0))];

    public static TheoryData<string, int> Refusals => new()
    {
        { "slot", 1 },
        { "signature", 2 },
        { "base", 2 },
        { "box", 3 },
        { "receiver", 4 },
    };

    // spec: CMP-IR-032(1)
    // spec: CMP-IR-032(2)
    // spec: CMP-IR-032(3)
    // spec: CMP-IR-032(4)
    [Theory]
    [MemberData(nameof(Refusals))]
    public void TheVerifierRefusesABrokenInterfaceRule(string broken, int clause)
    {
        var implements = ImmutableArray.Create(new IrImplementation(IrType.InterfaceOf(0), [1]));
        var program = broken switch
        {
            // Two slots of one name.
            "slot" => Program(Named with { Slots = [.. Named.Slots, .. Named.Slots] }, [Item([])], Size(0, IrType.I32), ReturnZero),
            "signature" => Program(Named, [Item(implements)], Size(0, IrType.Number), ReturnZero),
            "base" => Program(Named, [Item(implements), new IrClass("Derived", 0, [], [])], Size(0, IrType.I32), ReturnZero),
            "box" => Program(Named, [Item([]), new IrClass("Other", null, [], [])], Size(0, IrType.I32),
                [new IrStatement.Evaluate(new IrExpression.MakeInterface(new IrExpression.New(1, null, []), IrType.InterfaceOf(0))), .. ReturnZero]),
            "receiver" => Program(Named, [Item(implements)], Size(0, IrType.I32),
                [new IrStatement.Return(new IrExpression.Call(new IrCallee.LocalInterface(0, 0), [new IrExpression.New(0, null, [])], IrType.I32))]),
            _ => throw new ArgumentOutOfRangeException(nameof(broken)),
        };
        var result = IrVerifier.Verify(program);
        Assert.False(result.IsValid, "The program was accepted.");
        Assert.Contains(result.Errors, error => error.Rule == IrRules.Clause(IrRules.NominalInterfaces, clause));
    }

    // The same program with every rule kept is accepted, so each refusal above is its rule's.
    [Fact]
    public void AProgramThatKeepsTheRulesIsAccepted()
    {
        var implements = ImmutableArray.Create(new IrImplementation(IrType.InterfaceOf(0), [1]));
        var box = new IrExpression.MakeInterface(new IrExpression.New(0, null, []), IrType.InterfaceOf(0));
        var program = Program(Named, [Item(implements), new IrClass("Derived", 0, [], []) { Implementations = implements }], Size(0, IrType.I32),
            [new IrStatement.Return(new IrExpression.Call(new IrCallee.LocalInterface(0, 0), [box], IrType.I32))]);
        var result = IrVerifier.Verify(program);
        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(static error => error.Message)));
    }
}
