using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.Tests.RuntimeIr;

// The runtime library's helpers (Caldril.TypeScript.Runtime) are IR, so their tests build programs in IR
// around them, as the backend's own tests do (components/caldril-compiler/tests/Caldril.Backend.Tests): a `main` free
// function at index 0 returning the exit code, with console output as a console request.
internal static class IrPrograms
{
    // The runtime library's helpers read some locals only where a value they computed shows the
    // locals were assigned (Text.sequenceAt's low and high), as the TypeScript frontend declares
    // for every program it compiles (CMP-IR-006).
    internal static ExecutableProgram Program(
        ImmutableArray<IrClass> classes, ImmutableArray<IrFunction> functions, ImmutableArray<IrFunctionType> functionTypes) =>
        new(new ModuleIdentity("program"), [], classes, functions, functionTypes) { DefinitelyAssignsLocals = false };

    // One line of text, as a write request to the console service through the isolate's grant
    // (RuntimeLibrary.Console.cs): the text's byte length, little-endian, then its bytes. The text is
    // written twice, for its length and its bytes, so it must have no effect.
    internal static IrExpression Print(IrExpression text)
    {
        IrExpression LengthByte(int shift) => Rem(Floor(Div(ByteLength(text), Num(1 << shift))), Num(256));
        var service = Intrinsic(IntrinsicId.ServiceBind, IrType.Settlement,
            Intrinsic(IntrinsicId.GrantLookup, IrType.Settlement, IrScalars.I32(1)), IrScalars.I32(1999118142), IrScalars.I32(3));
        var length = new IrExpression.StringFromBytes(new IrExpression.ArrayLiteral(IrType.Bytes,
            [LengthByte(0), LengthByte(8), LengthByte(16), LengthByte(24)]));
        return Intrinsic(IntrinsicId.ServiceRequest, IrType.Object, service,
            IrScalars.I32(2), new IrExpression.StringToBytes(Concat(length, text)), IrScalars.I32(0));
    }

    internal delegate IEnumerable<IrStatement> MainBody(IrFunctionBuilder main);

    // Runs `main` (function 0) with the given body, after which it returns 0.
    internal static Task<ToolRun> RunMainAsync(MainBody body, ImmutableArray<IrClass> classes = default,
        ImmutableArray<IrFunctionType> functionTypes = default, Func<ImmutableArray<IrFunction>>? more = null,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "") =>
        Toolchain.EmitAndRunAsync(() =>
        {
            var main = new IrFunctionBuilder("main", IrType.ExitCode);
            var statements = body(main).ToArray();
            return Program(classes.IsDefault ? [] : classes,
                [main.Build(statements), .. more?.Invoke() ?? []],
                functionTypes.IsDefault ? [] : functionTypes);
        }, test);

    internal static IrStatement PrintNumber(IrExpression value) => Do(Print(NumberText(value)));

    internal static IrStatement PrintBoolean(IrExpression value) =>
        Do(Print(Intrinsic(IntrinsicId.BoolToString, IrType.String, value)));

    internal static void AssertOutput(ToolRun run, string expected)
    {
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(expected, run.StandardOutput);
    }
}
