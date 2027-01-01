using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Backend.Verification;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrScalars;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Records (Ir/Records.cs; spec/40-compiler/24-executable-ir.html, "Records and enums"). One
// program built in IR, with no frontend: a record constructed in one step after each of its values is
// evaluated, a field no value names left zero, and a class constructed with no constructor and a field
// written later. Each printed value depends on one mechanism: a
// value evaluated after the allocation, a value stored in another field, or a field that was not
// zero prints a different line. The verifier's refusals follow, one for each rule.
public sealed class RecordTests
{
    private static IrStatement.Evaluate Show(IrExpression value) =>
        new(BackendSmokeTests.PrintInt32(value));

    private static IrExpression.Local Get(IrLocal local) => new(local);

    private static IrExpression.GetField Read(IrExpression target, int ordinal, IrType type) => new(target, ordinal, type);

    // record Pair(first: i32, weight: f64, second: i32)
    private static readonly IrClass Pair = new("Pair", null,
        [new IrField("first", IrType.I32), new IrField("weight", IrType.Number), new IrField("second", IrType.I32)], [])
    {
        IsRecord = true,
    };

    // class Box(mut value: i32)
    private static readonly IrClass Box = new("Box", null, [new IrField("value", IrType.I32)], []);

    // spec: CMP-IR-028(1)
    // spec: CMP-IR-028(3)
    // spec: CMP-IR-028(4)
    [Fact]
    public async Task ARecordIsBuiltInOneStepAfterItsValues()
    {
        // 1 note(v: i32) -> i32: prints v, then gives it back
        var v = new IrLocal(0, "v", IrType.I32) { Kind = IrLocalKind.Parameter };
        var note = new IrFunction("note", IrFunctionKind.Free, null, 1, [v], IrType.I32, [Show(Get(v)), new IrStatement.Return(Get(v))]);
        IrExpression Note(int value) => new IrExpression.Call(new IrCallee.Function(1), [I32(value)], IrType.I32);

        var pair = new IrLocal(0, "pair", IrType.Of(0)) { Kind = IrLocalKind.Let };
        var box = new IrLocal(1, "box", IrType.Of(1)) { Kind = IrLocalKind.Let };
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [pair, box], IrType.I32,
        [
            // The values in the order the frontend lists them (second, then first), each evaluated
            // before the record exists; the weight is left zero.
            new IrStatement.Assign(pair, new IrExpression.InitializeObject(0,
                [new IrFieldValue(2, Note(2)), new IrFieldValue(0, Note(1))])),
            Show(Read(Get(pair), 0, IrType.I32)),
            Show(Read(Get(pair), 2, IrType.I32)),
            Show(new IrExpression.Convert(Read(Get(pair), 1, IrType.Number), IrType.I32)),
            new IrStatement.Assign(box, new IrExpression.InitializeObject(1, [])),
            new IrStatement.SetField(Get(box), 0, I32(40)),
            new IrStatement.Return(new IrExpression.ScalarBinary(IrScalarOperator.Add, Read(Get(box), 0, IrType.I32),
                Read(Get(pair), 2, IrType.I32), IrType.I32)),
        ]);
        var std = await Toolchain.StandardLibraryAsync();
        var program = Program(std, [Pair, Box], [main, note], []);
        IrVerifier.Require(program);
        var image = ModuleEmitter.Emit(program);

        // The record's layout carries the record flag; the class's does not.
        var layouts = image.TypeLayouts.Values.ToList();
        Assert.Single(layouts, static layout => layout.Kind == ModuleLayoutKind.HeapObject && layout.IsRecord && layout.Fields.Length == 3);
        Assert.Single(layouts, static layout => layout.Kind == ModuleLayoutKind.HeapObject && !layout.IsRecord && layout.Fields.Length == 1);

        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("2\n1\n1\n2\n0\n", run.StandardOutput);
        Assert.Equal(42, run.ExitCode);
    }

    // ---- refusals -------------------------------------------------------------------------------

    // spec: CMP-IR-028(2), CMP-IR-028(5)
    [Fact]
    public async Task ForeignRecordsInitializeInSourceOrderAtPinnedSlots()
    {
        var provider = new ModuleIdentity("LinkedRecords");
        var image = ModuleEmitter.Emit(Of([Pair]) with { Identity = provider, Exports = new IrExports([], [], [new IrExportedClass(0, ["first", "weight", "second"])]) });
        var bytes = ModuleContentDigest.Serialize(image);
        var link = LinkedModule.Read(bytes);
        var type = IrType.ForeignOf(0);
        var pair = new IrLocal(0, "pair", type);
        var value = new IrLocal(0, "value", IrType.I32) { Kind = IrLocalKind.Parameter };
        var note = new IrFunction("note", IrFunctionKind.Free, null, 1, [value], IrType.I32, [Show(Get(value)), new IrStatement.Return(Get(value))]);
        IrExpression Note(int n) => new IrExpression.Call(new IrCallee.Function(1), [I32(n)], IrType.I32);
        var initialize = new IrExpression.InitializeForeign(type, [new(3, false, Note(2)), new(0, false, Note(1))]);
        var main = Entry([pair], new IrStatement.Assign(pair, initialize),
            Show(new IrExpression.GetForeignField(Get(pair), 0, false, IrType.I32)),
            Show(new IrExpression.GetForeignField(Get(pair), 3, false, IrType.I32)), new IrStatement.Return(I32(0)));
        var consumer = Of([], main, note) with
        {
            References = [Toolchain.StandardLibrary, link],
            ForeignTypes = [new IrForeignType(link.Image.Contract.Types.Single(), [])],
        };
        using var directory = TestDirectories.Create("foreign-record");
        var path = Path.Combine(directory.FullName, "LinkedRecords.rmod");
        await File.WriteAllBytesAsync(path, bytes);
        var run = await Toolchain.RunImageAsync(ModuleEmitter.Emit(consumer), nameof(ForeignRecordsInitializeInSourceOrderAtPinnedSlots), [path]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\n1\n1\n2\n", run.StandardOutput);

        ExecutableProgram Modify(IrStatement action) => consumer with
        {
            Functions = [Entry([pair], new IrStatement.Assign(pair, initialize), action, new IrStatement.Return(I32(0))), note],
        };
        Refused(Modify(new IrStatement.SetForeignField(Get(pair), 3, false, I32(0))), IrRules.Records, 2);
        foreach (var invalid in new IrExpression[]
        {
            new IrExpression.NewForeign(type, null, []),
            initialize with { Values = [new(0, false, I32(1)), new(0, false, I32(2))] },
            initialize with { Values = [new(2, false, I32(1))] }, // inside the f64 field
            initialize with { Values = [new(1, false, I32(1))] },
            initialize with { Values = [new(3, false, new IrExpression.String("wrong storage"))] },
        })
            Refused(Modify(new IrStatement.Evaluate(invalid)), IrRules.Records, 5);
    }

    // spec: CMP-IR-028(5)
    [Fact]
    public async Task ForeignTemplateInitializationUsesTheDefiningFieldRecipe()
    {
        var box = new IrClass("Box", null, [new IrField("item", IrType.ClassParameter(0)), new IrField("tag", IrType.I32)], [])
        {
            TypeParameterCount = 1,
        };
        var image = ModuleEmitter.Emit(Of([box]) with
        {
            Identity = new("LinkedBoxes"),
            Exports = new IrExports([], [], [new IrExportedClass(0, [])]),
        });
        var bytes = ModuleContentDigest.Serialize(image);
        var link = LinkedModule.Read(bytes);
        var type = IrType.ForeignOf(0);
        var stored = new IrLocal(0, "box", type);
        // The generic field takes two slots, whatever its argument, so the tag is at slot 2.
        var initialize = new IrExpression.InitializeForeign(type, [new(2, false, I32(7))]);
        IrFunction Main(IrExpression value) => Entry([stored], new IrStatement.Assign(stored, value),
            Show(new IrExpression.GetForeignField(Get(stored), 2, false, IrType.I32)), new IrStatement.Return(I32(0)));
        var consumer = Of([], Main(initialize)) with
        {
            References = [Toolchain.StandardLibrary, link],
            ForeignTypes = [new IrForeignType(image.Contract.Types.Single(), [IrType.I32])],
        };
        using var directory = TestDirectories.Create("foreign-template-fields");
        var path = Path.Combine(directory.FullName, "LinkedBoxes.rmod");
        await File.WriteAllBytesAsync(path, bytes);
        var run = await Toolchain.RunImageAsync(ModuleEmitter.Emit(consumer), nameof(ForeignTemplateInitializationUsesTheDefiningFieldRecipe), [path]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7\n", run.StandardOutput);
        foreach (var invalid in new IrForeignFieldValue[]
        {
            new(0, false, I32(0)),
            new(0, true, I32(0)),
            new(1, false, I32(0)),
        })
            Refused(consumer with { Functions = [Main(initialize with { Values = [invalid] })] }, IrRules.Records, 5);
    }

    private static IrFunction Entry(ImmutableArray<IrLocal> locals, params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, locals, IrType.I32, [.. body]);

    private static ExecutableProgram Of(ImmutableArray<IrClass> classes, params IrFunction[] functions) =>
        new(new ModuleIdentity("program"), [], classes, [.. functions], []);

    private static void Refused(ExecutableProgram program, string rule, int clause)
    {
        var result = IrVerifier.Verify(program);
        Assert.False(result.IsValid, "The program was accepted.");
        Assert.Contains(result.Errors, error => error.Rule == IrRules.Clause(rule, clause));
    }

    // A record's field is never written after its construction.
    // spec: CMP-IR-028(2)
    [Fact]
    public void ARecordsFieldWrittenAfterItsConstructionIsRefused()
    {
        var pair = new IrLocal(0, "pair", IrType.Of(0)) { Kind = IrLocalKind.Let };
        var built = new IrStatement.Assign(pair, new IrExpression.InitializeObject(0, []));
        var done = new IrStatement.Return(I32(0));
        Refused(Of([Pair], Entry([pair], built, new IrStatement.SetField(Get(pair), 0, I32(1)), done)), IrRules.Records, 2);
        // The same write to a class's field is accepted.
        var box = new IrLocal(0, "box", IrType.Of(0)) { Kind = IrLocalKind.Let };
        Assert.True(IrVerifier.Verify(Of([Box], Entry([box], new IrStatement.Assign(box, new IrExpression.InitializeObject(0, [])),
            new IrStatement.SetField(Get(box), 0, I32(1)), done))).IsValid);
    }

    // An object initialization names a closed class of the program, each field once and in range, with
    // a value that fits it.
    // spec: CMP-IR-028(3)
    [Fact]
    public void AnObjectInitializationOutsideItsRulesIsRefused()
    {
        IrFunction Initializing(params IrFieldValue[] values) =>
            Entry([], new IrStatement.Evaluate(new IrExpression.InitializeObject(0, [.. values])), new IrStatement.Return(I32(0)));
        Refused(Of([Pair], Initializing(new IrFieldValue(0, I32(1)), new IrFieldValue(0, I32(2)))), IrRules.Records, 3);
        Refused(Of([Pair], Initializing(new IrFieldValue(3, I32(1)))), IrRules.Records, 3);
        Refused(Of([Pair], Initializing(new IrFieldValue(1, I32(1)))), IrRules.NodeTyping, 2);
        Refused(Of([Pair with { TypeParameterCount = 1 }], Initializing()), IrRules.Records, 3);
        Assert.True(IrVerifier.Verify(Of([Pair], Initializing(new IrFieldValue(1, new IrExpression.Number(1))))).IsValid);
    }
}
