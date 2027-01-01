using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Modules;

namespace Caldril.Backend.Tests;

// Backend tests build an executable program directly in IR, with no
// frontend, and run it on the native VM. The pattern each backend feature's
// tests follow: a `main` free function at index 0 returning the exit code,
// Std as the one reference, console output through Std's Console.println.
public sealed class BackendSmokeTests
{
    // spec: CMP-EMIT-001(1)
    [Fact]
    public async Task AProgramBuiltInIrRunsOnTheNativeVm()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
                [new IrStatement.Evaluate(Print(std, new IrExpression.String("built in IR")))]);
            return Program(std, [], [main], []);
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("built in IR\n", run.StandardOutput);
    }

    internal static ExecutableProgram Program(
        LinkedModule std, ImmutableArray<IrClass> classes, ImmutableArray<IrFunction> functions, ImmutableArray<IrFunctionType> functionTypes) =>
        new(new ModuleIdentity("program"), [std], classes, functions, functionTypes);

    // An i32 on a line of its own, through Std.
    internal static IrExpression PrintInt32(IrExpression value) =>
        Print(Toolchain.StandardLibrary, new IrExpression.Intrinsic(Caldril.Rmod.IntrinsicId.SourceNumberToString,
            [new IrExpression.Convert(value, IrType.Number)], IrType.String));

    internal static IrExpression Print(LinkedModule std, IrExpression text)
    {
        var println = std.FindStaticMethod("Console", "println") ??
            throw new InvalidOperationException("Std has no Console.println.");
        return new IrExpression.Call(new IrCallee.Imported(println.Identity, println.Signature), [text], IrType.Void);
    }
}
