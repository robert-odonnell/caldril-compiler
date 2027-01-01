using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Debug information from the IR (Ir/Debug.cs): debug spans, and the names of the `.rdbg` sidecar.
public sealed class DebugInformationTests
{
    // spec: CMP-IR-014(1)
    // spec: CMP-IR-014(2)
    // spec: CMP-IR-014(3)
    // spec: CMP-IR-001(4)
    [Fact]
    public async Task EachInstructionMapsToTheSpanOfTheInnermostNodeThatEmittedIt()
    {
        var std = await Toolchain.StandardLibraryAsync();
        // console.println(numberText(1 / 3)), the division spanning bytes 10 to 15 of the
        // statement's 0 to 20.
        var division = new IrExpression.Binary(IrBinaryOperator.Divide, Num(1), Num(3), IrType.Number) { Span = new IrSpan(0, 10, 5) };
        var statement = new IrStatement.Evaluate(Print(std, NumberText(division))) { Span = new IrSpan(0, 0, 20) };
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, [statement]);
        var program = Program(std, [], [main], []) with { SourceNames = ["src/main.caldril"] };

        var image = ModuleEmitter.Emit(program);
        var body = image.Functions[0].Body;
        var instructions = Instructions.Of(body.Code);
        DebugSourceSpan At(OpCode opCode)
        {
            var pc = instructions.Single(instruction => instruction.OpCode == opCode).Offset;
            return Assert.Single(body.DebugSpans, span => span.Start.Value <= pc && pc < span.End.Value).Source;
        }
        var divide = At(OpCode.F64Divide);
        var call = At(OpCode.CallImportWindow);
        Assert.Equal((10u, 5u), (divide.Start, divide.Length));
        Assert.Equal((0u, 20u), (call.Start, call.Length));
        Assert.Equal("src/main.caldril", image.Strings[divide.Document]);
        // The spans do not overlap, and the default return no node emitted has none.
        Assert.True(body.DebugSpans.Zip(body.DebugSpans.Skip(1)).All(static pair => pair.First.End.Value <= pair.Second.Start.Value));
        Assert.True(body.DebugSpans[^1].End.Value < (uint)body.Code.Length);

        // Without spans, the table stays empty and no source name is interned.
        var unspanned = new IrStatement.Evaluate(Print(std, NumberText(division with { Span = null })));
        var plain = ModuleEmitter.Emit(Program(std, [], [main with { Body = [unspanned] }], []) with { SourceNames = ["src/main.caldril"] });
        Assert.Empty(plain.Functions[0].Body.DebugSpans);
        Assert.DoesNotContain("src/main.caldril", plain.Strings);

        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("0.3333333333333333\n", run.StandardOutput);
    }

    // spec: CMP-IR-014(2), RMOD-SECTIONS-012(2)
    [Fact]
    public void GuardSitesShareCoordinatesWithoutShiftingCodeStrings()
    {
        var flag = new IrLocal(0, "flag", IrType.Boolean);
        var failed = new IrStatement.Trap(TrapCode.NullDeref, "absent");
        var check = If(Not(Get(flag)), failed);
        var function = new IrFunction("check", IrFunctionKind.Free, null, 1, [flag], IrType.String,
            [check, check, Return(Text("after"))]);
        var plain = new ExecutableProgram(new ModuleIdentity("checks"), [], [], [function], []);
        var program = plain with
        {
            SourceNames = ["body.ts"],
            DeferDebugDocuments = true,
            CheckPosition = span => (5, span.Start + 1),
            Functions = [function with { Span = new IrSpan(0, 8, 6) }],
        };
        var image = ModuleEmitter.Emit(program);
        var site = Assert.Single(image.Sites);
        Assert.False(site.Unpositioned);
        Assert.Equal((5u, 9u), (site.Line, site.Column));
        Assert.Equal("body.ts", image.Strings.Values[(int)site.File]);
        var body = image.Functions[0].Body;
        Assert.Single(body.DebugSpans);
        Assert.Equal(2, Instructions.Of(body.Code).Count(op => op.OpCode == OpCode.Guard));
        var unlocated = ModuleEmitter.Emit(plain);
        Assert.True(Assert.Single(unlocated.Sites).Unpositioned);
        Assert.Equal(unlocated.Functions[0].Body.Code.ToArray(), body.Code.ToArray());

        var other = check with { Span = new IrSpan(0, 13, 1) };
        var nested = If(Not(Get(flag)), failed with { Span = new IrSpan(1, 13, 1) });
        var distinct = ModuleEmitter.Emit(program with
        {
            SourceNames = ["body.ts", "inner.ts"],
            Functions = [program.Functions[0] with { Body = [check, other, nested, Return(Text("after"))] }],
        });
        Assert.Equal([9u, 14u, 14u], distinct.Sites.Select(row => row.Column));
        Assert.Equal(["body.ts", "body.ts", "inner.ts"], distinct.Sites.Select(row => distinct.Strings.Values[(int)row.File]));
    }

    // spec: CMP-IR-014(2)
    [Fact]
    public void RemovingALocalReadJoinsTheSurroundingSourceSpan()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var read = Get(x) with { Span = new IrSpan(0, 10, 1) };
        var add = Add(Num(4), read) with { Span = new IrSpan(0, 6, 5) };
        var compute = new IrFunction("compute", IrFunctionKind.Free, null, 0, [x], IrType.Number,
            [Set(x, Num(2)), Return(add)]);
        var program = new ExecutableProgram(new ModuleIdentity("debug-spans"), [], [], [compute], [])
        {
            SourceNames = ["sample.caldril"],
        };

        var body = ModuleEmitter.Emit(program).Functions[0].Body;
        var span = Assert.Single(body.DebugSpans);
        Assert.Equal((11u, 29u), (span.Start.Value, span.End.Value));
        Assert.Equal((6u, 5u), (span.Source.Start, span.Source.Length));
    }

    // spec: CMP-IR-015(1)
    // spec: CMP-IR-015(2)
    [Fact]
    public async Task TheSidecarNamesEachLocalByItsDeclarationAndEachFieldByItsOrdinal()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var point = new IrClass("Point", null, [new IrField("x", IrType.Number), new IrField("y", IrType.Number)], []);
        var w = new IrLocal(0, "w", IrType.Number) { Kind = IrLocalKind.Parameter };
        var h = new IrLocal(1, "h", IrType.Number) { Kind = IrLocalKind.Parameter };
        var area = new IrLocal(2, "area", IrType.Number);
        var total = new IrLocal(3, "total", IrType.Number) { Kind = IrLocalKind.Mutable };
        var temporary = new IrLocal(4, "", IrType.Number);
        var measure = new IrFunction("measure", IrFunctionKind.Free, null, 2, [w, h, area, total, temporary], IrType.Number,
        [
            Set(area, Mul(Get(w), Get(h))),
            Set(total, Get(area)),
            Set(temporary, Get(total)),
            Return(Get(temporary)),
        ]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [Do(Print(std, NumberText(Call(1, IrType.Number, Num(2), Num(3)))))]);

        var emitted = ModuleEmitter.Compile(Program(std, [point], [main, measure], []));
        var bytes = ModuleContentDigest.Serialize(emitted.Image);
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        Assert.Equal(
            "rdbg 3\n" +
            "module program\n" +
            "bytes " + digest + "\n" +
            "type program.Point\n" +
            "  field 0 x\n" +
            "  field 1 y\n" +
            "fn 0 main\n" +
            "fn 1 measure\n" +
            "  arg 0 w\n" +
            "  arg 1 h\n" +
            "  let 2 area\n" +
            "  mut 3 total\n",
            emitted.DebugNames.Render(bytes));
        var run = await Toolchain.RunImageAsync(emitted.Image);
        Assert.Equal("6\n", run.StandardOutput);
    }

    // A frontend that states its variables has them named where every path has stored them, the
    // innermost of two of one name first, and a cell's value by its place in the cell.
    // spec: CMP-IR-015(3)
    [Fact]
    public void AStatedVariableIsNamedWhereItHoldsAValue()
    {
        var cell = new IrClass("Cell", null, [new IrField("value", IrType.Number)], []);
        var flag = new IrLocal(0, "", IrType.Boolean);
        var x = new IrLocal(1, "", IrType.Number);
        var inner = new IrLocal(2, "", IrType.Number);
        var shared = new IrLocal(3, "", IrType.Of(0));
        IrStatement At(int start, IrStatement statement) => statement with { Span = new IrSpan(0, (uint)start, 5) };
        var choose = new IrFunction("choose", IrFunctionKind.Free, null, 1, [flag, x, inner, shared], IrType.Number,
        [
            At(0, new IrStatement.If(Get(flag), [At(10, Set(x, Num(1)))], [At(20, Set(x, Num(2)))])),
            At(30, Set(shared, new IrExpression.New(0, null, []))),
            At(40, Set(inner, Num(3))),
            At(50, new IrStatement.SetField(Get(shared), 0, Get(inner))),
            At(60, Return(Get(x))),
        ])
        {
            Variables =
            [
                new("flag", IrLocalKind.Parameter, 0, []) { IsHeldOnEntry = true },
                new("x", IrLocalKind.Mutable, 1, []),
                new("x", IrLocalKind.Let, 2, []) { Scope = new IrSpan(0, 40, 20) },
                new("shared", IrLocalKind.Let, 3, [0]),
                new("never", IrLocalKind.Let, 3, [1]) { Scope = new IrSpan(0, 90, 5) },
            ],
        };
        var program = new ExecutableProgram(new ModuleIdentity("variables"), [], [cell], [choose], [])
        {
            SourceNames = ["variables.ts"], StatesVariables = true,
        };

        var emitted = ModuleEmitter.Compile(program);
        var spans = emitted.Image.Functions[0].Body.DebugSpans;
        var locals = Assert.Single(emitted.DebugNames.Functions).Locals;
        // The statements at whose first instruction the variable holds a value.
        int[] Held(int index) => [.. spans.GroupBy(static span => span.Source.Start).OrderBy(static group => group.Key)
            .Where(group => locals[index].Ranges.Any(range => range.Start <= group.Min(static span => span.Start.Value) &&
                group.Min(static span => span.Start.Value) < range.End)).Select(static group => (int)group.Key)];

        Assert.Equal(["flag", "x", "x", "shared"], locals.Select(static local => local.Name));
        Assert.Equal([0, 10, 20, 30, 40, 50, 60], Held(0));
        Assert.Equal([30, 60], Held(1));   // the inner x hides it, before its own store too
        Assert.Equal([50], Held(2));
        Assert.Equal([60], Held(3));       // the cell exists from 30, and has no value until 50
        Assert.Equal([0], locals[3].Fields);
        // A build without names is the same with the variables and without.
        Assert.Equal(ModuleContentDigest.Serialize(ModuleEmitter.Emit(program with { Functions = [choose with { Variables = default }] })),
            ModuleContentDigest.Serialize(ModuleEmitter.Emit(program)));
    }
}
