using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Tests;

// `typeof x === "function"` is the VM's closure test, @is_closure (Caldril's
// Object.is_closure), not a TYPE_TEST per function type this
// program declares. A closure of a function type only another module declares
// used to read as "object". The new compiler links only precompiled modules,
// so this is an IR-level two-module test, as CrossModuleShapeTests is. The
// TypeScript each module stands for:
//
//   // thunks.lib
//   export function make(): unknown { return () => 7; }
//
//   // program: declares no function type of its own, or `(n: number) => string`
//   import { make } from "thunks.lib";
//   function kindOf(x: unknown): string { ... "absent", "function", "object", "other" }
//   console.log(kindOf(make()), kindOf(new Point()), kindOf(null));   function object absent
public sealed class AnyClosureTests
{
    private const string LibraryName = "thunks.lib";

    // spec: INTRINSIC-CORE-014(1), VM-LAYOUT-010(4)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypeofFunctionHoldsForAClosureOfAnotherModulesFunctionType(bool programDeclaresAFunctionType)
    {
        var std = await Toolchain.StandardLibraryAsync();
        var (libraryBytes, make) = Library(std);
        var library = LinkedModule.Read(libraryBytes);

        var nullableObject = IrType.Object.OrNull();
        var x = new IrLocal(0, "x", nullableObject);
        IrStatement When(IrExpression test, string kind) =>
            new IrStatement.If(test, [new IrStatement.Return(new IrExpression.String(kind))], []);
        IrExpression Is(IrTypeOfKind kind) => new IrExpression.TypeOf(new IrExpression.Local(x), kind);
        var kindOf = new IrFunction("kindOf", IrFunctionKind.Free, null, 1, [x], IrType.String,
        [
            When(new IrExpression.IsNull(new IrExpression.Local(x)), "absent"),
            When(Is(IrTypeOfKind.Function), "function"),
            When(Is(IrTypeOfKind.Object), "object"),
            new IrStatement.Return(new IrExpression.String("other")),
        ]);
        IrExpression Kind(IrExpression value) =>
            new IrExpression.Call(new IrCallee.Function(1), [value], IrType.String);
        IrExpression Join(params IrExpression[] parts) => parts.Aggregate((left, right) =>
            new IrExpression.Intrinsic(IntrinsicId.StringConcat,
                [new IrExpression.Intrinsic(IntrinsicId.StringConcat, [left, new IrExpression.String(" ")], IrType.String), right],
                IrType.String));
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
        [
            new IrStatement.Evaluate(BackendSmokeTests.Print(std, Join(
                Kind(new IrExpression.Call(make, [], IrType.Object)),
                Kind(new IrExpression.Inject(new IrExpression.New(0, null, []), nullableObject)),
                Kind(new IrExpression.Null(nullableObject))))),
        ]);
        ImmutableArray<IrFunctionType> functionTypes = programDeclaresAFunctionType
            ? [new IrFunctionType([IrType.Number], IrType.String)]
            : [];
        var program = new ExecutableProgram(new ModuleIdentity("program"), [std, library],
            [new IrClass("Point", null, [], [])], [main, kindOf], functionTypes);
        var image = ModuleEmitter.Emit(program);

        var run = await LinkedRunAsync(image, [(LibraryName, libraryBytes)],
            $"{nameof(TypeofFunctionHoldsForAClosureOfAnotherModulesFunctionType)}-{programDeclaresAFunctionType}");
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("function object absent\n", run.StandardOutput);
    }

    // thunks.lib: the environment class of `() => 7`, its body, and `make`,
    // exported with the contract `() -> object`, so the importer never names
    // the library's function type.
    private static (byte[] Bytes, IrCallee.Imported Make) Library(LinkedModule std)
    {
        var environment = new IrLocal(0, "<>environment", IrType.Of(0));
        var body = new IrFunction("<>closure0", IrFunctionKind.Closure, 0, 0, [environment], IrType.Number,
            [new IrStatement.Return(new IrExpression.Number(7))]);
        var make = new IrFunction("make", IrFunctionKind.Free, null, 0, [], IrType.Object,
            [new IrStatement.Return(new IrExpression.Inject(new IrExpression.Closure(0, [], 0), IrType.Object))]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, []);
        var program = new ExecutableProgram(new ModuleIdentity(LibraryName), [std],
            [new IrClass("<>env0", null, [], [], ClosureBody: 2)], [main, make, body],
            [new IrFunctionType([], IrType.Number)]);
        var emitted = ModuleEmitter.Emit(program);
        var index = emitted.Functions.Select((function, position) => (function, position))
            .Single(static item => item.function.Identity.Name == "make").position;
        var function = emitted.Functions[index];
        var contract = new FunctionSignature([], new ModuleTypeReference.Closed(
            new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), ModuleNullability.NonNullable)));
        var exported = emitted with
        {
            Contract = new ModuleContract([], [new ExportedCallable(function.Identity, [], contract, new ExportedCallableBody.Function(new FunctionIndex((uint)index)))], []),
        };
        return (ModuleContentDigest.Serialize(exported), new IrCallee.Imported(function.Identity, contract));
    }

    // As CrossModuleShapeTests runs a linked program, keeping it in `linked/`
    // with its library for the native = WASM check.
    private static async Task<ToolRun> LinkedRunAsync(ModuleImage image, IReadOnlyList<(string Name, byte[] Bytes)> libraries,
        string test)
    {
        var std = await Toolchain.StandardLibraryDirectory.Value;
        using var linked = TestDirectories.Create("ts-linked");
        var directory = linked.FullName;
        foreach (var file in Directory.GetFiles(std, "*.rmod"))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
        foreach (var (name, bytes) in libraries)
            await File.WriteAllBytesAsync(Path.Combine(directory, name + ".rmod"), bytes);
        var bytesOfMain = ModuleContentDigest.Serialize(image);
        var modulePath = Path.Combine(directory, "program.rmod");
        await File.WriteAllBytesAsync(modulePath, bytesOfMain);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), modulePath, "--module-path", directory, "--allow", "console");
        if (Environment.GetEnvironmentVariable("RILL_TS_KEEP_DIR") is { Length: > 0 } keep)
        {
            var kept = Directory.CreateDirectory(Path.Combine(keep, "linked", test)).FullName;
            await File.WriteAllBytesAsync(Path.Combine(kept, "program.rmod"), bytesOfMain);
            foreach (var (name, bytes) in libraries)
                await File.WriteAllBytesAsync(Path.Combine(kept, name + ".rmod.lib"), bytes);
            await File.WriteAllTextAsync(Path.Combine(kept, "program.native.txt"), run.StandardOutput);
        }
        return run;
    }
}
