using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Tests;

// A shape crossing modules (note 13 section 16). The new compiler compiles one
// project into one module and links only precompiled ones, so this is an IR-level two-module
// test: the backend emits both modules, and the first exports `make()` with a contract that
// names its shape (E2 fixes that ABI once). The TypeScript each module stands for:
//
//   // shapes.lib
//   export interface P { x: number }
//   export function make(): P { return { x: 1.5 }; }
//
//   // program
//   import { make } from "shapes.lib";
//   interface Q { x: number }   interface R { x: number }
//   const q: Q = make();
//   console.log(q.x);           1.5   the library's class, reached through this module's spelling
//   const r: R = q;
//   console.log(q === r);       true  one handle through every view (P-1)
//   r.x = 4;
//   console.log(q.x);           4
public sealed class CrossModuleShapeTests
{
    private const string LibraryName = "shapes.lib";

    // spec: VM-LOAD-016(1), RMOD-IDENTITY-005(3)
    [Fact]
    public async Task AShapeFromAnotherModuleIsOneInterfaceAndOneIdentity()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var (libraryBytes, make) = Library(std);
        var library = LinkedModule.Read(libraryBytes);

        var q = new IrLocal(0, "q", IrType.ShapeOf(0));
        var r = new IrLocal(1, "r", IrType.ShapeOf(1));
        IrExpression Read(IrLocal local) => new IrExpression.Local(local);
        IrExpression X(IrLocal local) => new IrExpression.ShapeGet(Read(local), "x", IrType.Number);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [q, r], IrType.ExitCode,
        [
            new IrStatement.Assign(q, new IrExpression.Call(make, [], IrType.ShapeOf(0))),
            PrintNumber(std, X(q)),
            new IrStatement.Assign(r, new IrExpression.ToShape(Read(q), IrType.ShapeOf(1))),
            PrintBoolean(std, new IrExpression.Binary(IrBinaryOperator.Equal, Read(q), Read(r), IrType.Boolean)),
            new IrStatement.ShapeSet(Read(r), "x", new IrExpression.Number(4)),
            PrintNumber(std, X(q)),
        ]);
        var program = new ExecutableProgram(new ModuleIdentity("program"), [std, library], [], [main], [])
        {
            Shapes = [new IrShape("Q", [IrShapeMember.Property("x", IrType.Number)]), new IrShape("R", [IrShapeMember.Property("x", IrType.Number)])],
        };
        var image = ModuleEmitter.Emit(program);

        // The importer spells the library's shape itself: one identity, no type import.
        var shape = Assert.Single(image.Types.Values.OfType<ModuleTypeIdentity.Shape>());
        Assert.Contains(library.Image.Types.Values, type => type is ModuleTypeIdentity.Shape other && other.RuntimeForm() == shape.RuntimeForm());
        Assert.DoesNotContain(image.Imports, static import => import is ModuleImport.Type type &&
            type.TargetIdentity.Owner is SymbolOwnerIdentity.Namespace { Module.Value: LibraryName });

        var run = await LinkedRunAsync(image, [(LibraryName, libraryBytes)]);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("1.5\ntrue\n4\n", run.StandardOutput);
    }

    // shapes.lib: the literal class of `{x}`, its accessors, and `make`, exported with the
    // contract `() -> {x: f64}` where its body returns `object`.
    private static (byte[] Bytes, IrCallee.Imported Make) Library(LinkedModule std)
    {
        var self = new IrLocal(0, "this", IrType.Of(0));
        var value = new IrLocal(1, "value", IrType.Number);
        var getter = new IrFunction("<>get:x", IrFunctionKind.Method, 0, 0, [self], IrType.Number,
            [new IrStatement.Return(new IrExpression.GetField(new IrExpression.Local(self), 0, IrType.Number))]);
        var setter = new IrFunction("<>set:x", IrFunctionKind.Method, 0, 1, [self, value], IrType.Void,
            [new IrStatement.SetField(new IrExpression.Local(self), 0, new IrExpression.Local(value))]);
        var literal = new IrClass("<>literal0", null, [new IrField("x", IrType.Number)], [])
        {
            IsLiteral = true,
            Conformances = [new IrConformance(0, [2, 3])],
        };
        var make = new IrFunction("make", IrFunctionKind.Free, null, 0, [], IrType.ShapeOf(0),
            [new IrStatement.Return(new IrExpression.ToShape(new IrExpression.New(0, null, [new IrExpression.Number(1.5)]), IrType.ShapeOf(0)))]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, []);
        var program = new ExecutableProgram(new ModuleIdentity(LibraryName), [std], [literal], [main, make, getter, setter], [])
        {
            Shapes = [new IrShape("P", [IrShapeMember.Property("x", IrType.Number)])],
        };
        var emitted = ModuleEmitter.Emit(program);
        var shape = Assert.Single(emitted.Types.Values.OfType<ModuleTypeIdentity.Shape>());
        var index = emitted.Functions.Select((function, position) => (function, position))
            .Single(static item => item.function.Identity.Name == "make").position;
        var function = emitted.Functions[index];
        var contract = new FunctionSignature([], new ModuleTypeReference.Closed(new ClosedModuleTypeUse(shape, ModuleNullability.NonNullable)));
        var exported = emitted with
        {
            Contract = new ModuleContract([], [new ExportedCallable(function.Identity, [], contract, new ExportedCallableBody.Function(new FunctionIndex((uint)index)))], []),
        };
        return (ModuleContentDigest.Serialize(exported), new IrCallee.Imported(function.Identity, contract));
    }

    private static async Task<ToolRun> LinkedRunAsync(ModuleImage image, IReadOnlyList<(string Name, byte[] Bytes)> libraries,
        [CallerMemberName] string test = "")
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
        // Kept beside the single-module runs, in `linked/`, with the libraries each needs, for
        // the native = WASM check (the WASM runtime mounts them as references).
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

    private static IrStatement.Evaluate PrintNumber(LinkedModule std, IrExpression value) =>
        new(BackendSmokeTests.Print(std, new IrExpression.Intrinsic(IntrinsicId.SourceNumberToString, [value], IrType.String)));

    private static IrStatement.Evaluate PrintBoolean(LinkedModule std, IrExpression value) =>
        new(BackendSmokeTests.Print(std, new IrExpression.Intrinsic(IntrinsicId.BoolToString, [value], IrType.String)));
}
