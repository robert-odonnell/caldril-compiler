using Caldril.Backend.Ir;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.TypeScript.Frontend.Tests.RuntimeIr.IrPrograms;

namespace Caldril.TypeScript.Frontend.Tests.RuntimeIr;

// The code-point intrinsics as IR primitives (Ir/CodePoints.cs). The VM's own tables of cases are
// components/caldril-vm/tests/portable/code_point_tests.cpp.
public sealed class CodePointTests
{
    // "aé€😀z": 11 bytes, code-point boundaries at 0 1 3 6 10 11.
    private const string Mixed = "aé€😀z";

    // spec: INTRINSIC-STRING-015(1), INTRINSIC-STRING-016(1), INTRINSIC-STRING-017(1)
    [Fact]
    public async Task ThePrimitivesCountAdvanceAndSearchInBytes()
    {
        var run = await RunMainAsync(main =>
        [
            PrintNumber(CodePointCount(Text(Mixed), Num(0), Num(11))),
            PrintNumber(CodePointCount(Text(Mixed), Num(1), Num(10))),
            PrintNumber(CodePointCount(Text("ascii"), Num(1), Num(4))),
            PrintNumber(CodePointAdvance(Text(Mixed), Num(1), Num(2))),
            PrintNumber(CodePointAdvance(Text(Mixed), Num(6), Num(100))),
            PrintNumber(CodePointAdvance(Text(Mixed), Num(3), Num(0))),
            PrintNumber(ByteIndexOf(Text(Mixed), Text("😀"), Num(0))),
            PrintNumber(ByteIndexOf(Text(Mixed), Text("😀"), Num(7))),
            PrintNumber(ByteIndexOf(Text(Mixed), Text(""), Num(11))),
        ]);

        AssertOutput(run, "5\n3\n3\n6\n11\n3\n6\n-1\n11\n");
    }

    // An offset inside a sequence, or one that is not an i32 (a fraction),
    // is a bug: a hard trap that a catch around it does not see.
    // spec: INTRINSIC-STRING-014(3), INTRINSIC-STRING-015(2), INTRINSIC-STRING-016(2)
    [Theory]
    [InlineData("inside a sequence")]
    [InlineData("a fraction")]
    [InlineData("a negative count")]
    [InlineData("outside the string")]
    public async Task ABadOffsetHardTraps(string bad)
    {
        var run = await RunMainAsync(main =>
        {
            var e = main.Local("e", IrType.String);
            return
            [
                Do(Print(Text("before"))),
                new IrStatement.Try(
                    [PrintNumber(bad switch
                    {
                        "inside a sequence" => CodePointCount(Text("é"), Num(0), Num(1)),
                        "a fraction" => CodePointAdvance(Text("abc"), Num(0.5), Num(1)),
                        "a negative count" => CodePointAdvance(Text("abc"), Num(0), Num(-1)),
                        _ => ByteIndexOf(Text("abc"), Text("c"), Num(4)),
                    })],
                    new IrCatch(e, [Do(Print(Text("caught")))]),
                    null),
            ];
        });

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith("trap InvalidString:", run.StandardError);
    }

    // Ill-formed text that reaches the library's string methods by a path
    // that did not validate it hard-traps where an intrinsic meets it, and is
    // never reinterpreted: the catch does not run.
    // spec: INTRINSIC-STRING-014(3)
    [Theory]
    [InlineData("length")]
    [InlineData("charAt")]
    [InlineData("codePointAt")]
    [InlineData("split")]
    [InlineData("for…of step")]
    public async Task IllFormedTextHardTrapsInTheStringMethods(string method)
    {
        var run = await StringTests.RunWithLibraryAsync((library, main) =>
        {
            var e = main.Local("e", IrType.String);
            var text = main.Local("text", IrType.String);
            IrExpression value = method switch
            {
                "length" => NumberText(library.StringLength(Get(text))),
                "charAt" => library.CharAt(Get(text), Num(1)),
                "codePointAt" => NumberText(library.CodePointAt(Get(text), Num(1))),
                "split" => NumberText(Length(library.Split(Get(text), Text(""), Num(9)))),
                _ => library.CodePointStringAt(Get(text), Num(1)),
            };
            return
            [
                // "a", then E2 82 cut short by "b": not UTF-8.
                Set(text, new IrExpression.StringFromBytes(new IrExpression.ArrayLiteral(IrType.Bytes, [Num(0x61), Num(0xE2), Num(0x82), Num(0x62)]))),
                Do(Print(Text("before"))),
                new IrStatement.Try([Do(Print(value))], new IrCatch(e, [Do(Print(Text("caught")))]), null),
            ];
        });

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith("trap InvalidString:", run.StandardError);
    }
}
