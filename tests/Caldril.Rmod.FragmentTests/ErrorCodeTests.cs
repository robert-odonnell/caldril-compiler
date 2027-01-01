using System.Buffers;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// ERROR_CODES, ErrorCode imports and code operands in the assembler:
// the writer and reader agree byte for byte, the
// verifiers refuse what the VM refuses, and the pinned VM runs what the
// assembler writes.
public sealed class ErrorCodeTests
{
    private static readonly ModuleIdentity Identity = new("fragment.errors");
    private static readonly ModuleTypeIdentity I32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
    private static readonly ModuleTypeIdentity Problem =
        new ModuleTypeIdentity.Nominal(Identity, new ModuleNamespace(["Api"]), "Problem", 0);
    private static readonly ModuleTypeReference I32Type =
        new ModuleTypeReference.Closed(new ClosedModuleTypeUse(I32, ModuleNullability.NonNullable));

    private static SymbolIdentity Code(ModuleIdentity module, string name) =>
        new(new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])), name, SymbolDeclarationKind.ErrorCode, 0);

    // main(): try { THROW <thrown> } catch (<caught>) { return 7 }; return 1.
    private static ModuleImage Build(
        Func<ModuleBuilder, (CodeOperand Thrown, CodeOperand Caught)> codes,
        Action<ModuleBuilder>? extra = null)
    {
        var builder = new ModuleBuilder(Identity);
        builder.InternType(I32);
        builder.InternType(Problem);
        var (thrown, caught) = codes(builder);
        extra?.Invoke(builder);
        var code = new BytecodeAssembler();
        var start = code.CreateLabel();
        var end = code.CreateLabel();
        var handler = code.CreateLabel();
        code.MarkLabel(start);
        code.EmitThrow(thrown);
        code.MarkLabel(end);
        code.EmitI32Const(new Register(0), 1);
        code.EmitReturn(new Register(0));
        code.MarkLabel(handler);
        code.EmitI32Const(new Register(0), 7);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        var slot = new ValueSlotDescriptor(CompilerValueKind.I32, I32Type, ValueSlotRole.Ordinary);
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(Identity, new ModuleNamespace([])), "main", SymbolDeclarationKind.FreeFunction, 0),
            new FunctionSignature([], I32Type),
            new FunctionBodyImage(
                new FunctionFrame(1, 0, 0, 0, 0, [slot], [], [], []),
                assembled.Code,
                [new TryRegion(assembled.OffsetOf(start), assembled.OffsetOf(end), new TableRange(0, 1))],
                [new ExceptionHandler(ExceptionHandlerKind.Catch, assembled.OffsetOf(handler), caught)],
                [],
                [],
                [])));
        return builder.Build();
    }

    private static (CodeOperand, CodeOperand) Defined(ModuleBuilder builder)
    {
        var error = builder.AddErrorCode(new ErrorCodeEntry.Definition(
            Code(Identity, "Error"), true, new ClosedModuleTypeUse(Problem, ModuleNullability.NonNullable)));
        var failure = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Failure"), false, null));
        var import = builder.AddImport(new ModuleImport.ErrorCode(Code(new ModuleIdentity("fragment.other"), "Error"), null));
        builder.AddErrorCode(new ErrorCodeEntry.Import(import));
        _ = error;
        return (failure, failure);
    }

    private static byte[] Write(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenSpan.ToArray();
    }

    // spec: RMOD-ERRORS-001(1)
    [Fact]
    public void ErrorCodesRoundTripByteForByte()
    {
        var image = Build(Defined);
        var bytes = Write(image);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.ErrorCodes, out _));
        var decoded = ModuleReader.Read(bytes);
        Assert.Equal(3, decoded.ErrorCodes.Length);
        var error = Assert.IsType<ErrorCodeEntry.Definition>(decoded.ErrorCodes[0]);
        Assert.Equal("Error", error.Identity.Name);
        Assert.Equal(SymbolDeclarationKind.ErrorCode, error.Identity.Kind);
        Assert.True(error.IsExported);
        Assert.Equal(Problem, error.PayloadType!.Value.Identity);
        var failure = Assert.IsType<ErrorCodeEntry.Definition>(decoded.ErrorCodes[1]);
        Assert.False(failure.IsExported);
        Assert.Null(failure.PayloadType);
        Assert.Equal(new ImportIndex(0), Assert.IsType<ErrorCodeEntry.Import>(decoded.ErrorCodes[2]).Ordinal);
        Assert.IsType<ModuleImport.ErrorCode>(Assert.Single(decoded.Imports));
        Assert.Equal(CodeOperand.ErrorCode(new ErrorCodeIndex(1)), Assert.Single(decoded.Functions[0].Body.Handlers).CatchCode);
        Assert.Equal(bytes, Write(decoded));
    }

    // spec: RMOD-ERRORS-001(1)
    [Fact]
    public void AModuleWithoutErrorCodesWritesNoSection()
    {
        var bytes = Write(Build(_ => (TrapCode.AssertFail, TrapCode.AssertFail)));
        Assert.False(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.ErrorCodes, out _));
        Assert.Empty(ModuleReader.Read(bytes).ErrorCodes);
    }

    // spec: VM-TRAP-016(1)
    [Fact]
    public void CodeOperandsAreCatalogueCodesOrErrorCodeEntries()
    {
        Assert.Equal(17, CodeOperand.Catalogue(TrapCode.AssertFail).Value);
        Assert.Equal(0x8003, CodeOperand.ErrorCode(new ErrorCodeIndex(3)).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeOperand.Catalogue(TrapCode.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeOperand.Catalogue(TrapCode.ProgramCode));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeOperand.ErrorCode(new ErrorCodeIndex(0x8000)));
        foreach (var refused in new ushort[] { 0, 31, 32, 273, 0x7FFF, 0x8002 })
            Assert.Null(CodeOperand.FromWire(refused, 2));
        foreach (var accepted in new ushort[] { 1, 28, 29, 30, 0x8000, 0x8001 })
            Assert.NotNull(CodeOperand.FromWire(accepted, 2));
    }

    // spec: VM-TRAP-016(1), VM-CONF-005(2)
    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)31)]
    [InlineData((ushort)273)]
    [InlineData((ushort)0x7FFF)]
    [InlineData((ushort)0x8003)]
    public void TheVerifierRefusesAThrowThatNamesNoCode(ushort operand)
    {
        var image = Build(Defined);
        var function = image.Functions[0];
        var code = function.Body.Code.ToArray();
        // The THROW is the first instruction: one opcode byte, then its u16.
        code[1] = (byte)operand;
        code[2] = (byte)(operand >> 8);
        var tampered = image with { Functions = [function with { Body = function.Body with { Code = [.. code] } }] };
        var result = ModuleVerifier.Verify(tampered);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("names no error code", StringComparison.Ordinal));
        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("; ", ModuleVerifier.Verify(image).Errors));
    }

    // spec: RMOD-ERRORS-001(1), VM-LOAD-004(4)
    [Fact]
    public void TheVerifierRefusesMalformedErrorCodeTables()
    {
        var payload = new ClosedModuleTypeUse(Problem, ModuleNullability.NonNullable);
        var cases = new (string Name, Func<ModuleBuilder, (CodeOperand, CodeOperand)> Codes)[]
        {
            ("a duplicate identity", builder =>
            {
                builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error"), true, null));
                var again = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error"), false, null));
                return (again, again);
            }),
            ("another module's definition", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(new ModuleIdentity("fragment.other"), "Error"), true, null));
                return (code, code);
            }),
            ("a nullable payload", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error"), true, payload with { Nullability = ModuleNullability.Nullable }));
                return (code, code);
            }),
            ("a scalar payload", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error"), true, new ClosedModuleTypeUse(I32, ModuleNullability.NonNullable)));
                return (code, code);
            }),
            ("an identity of another kind", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error") with { Kind = SymbolDeclarationKind.Token }, true, null));
                return (code, code);
            }),
            ("an import entry naming nothing", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Import(new ImportIndex(4)));
                return (code, code);
            }),
            ("an ErrorCode import no entry names", builder =>
            {
                builder.AddImport(new ModuleImport.ErrorCode(Code(new ModuleIdentity("fragment.other"), "Error"), null));
                return (TrapCode.AssertFail, TrapCode.AssertFail);
            }),
            ("a handler naming a missing entry", builder =>
            {
                var code = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Error"), true, null));
                return (code, CodeOperand.ErrorCode(new ErrorCodeIndex(1)));
            }),
        };
        foreach (var (name, codes) in cases)
        {
            var result = ModuleVerifier.Verify(Build(codes));
            Assert.False(result.IsValid, name);
        }
    }

    // spec: VM-TRAP-005(1), VM-TRAP-014(2)
    [Fact]
    public async Task ThePinnedVmCatchesAProgramCodeByIdentityAndReportsItsName()
    {
        // Caught by its own handler.
        var caught = await RunAsync(Build(builder =>
        {
            var failure = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Failure"), false, null));
            return (failure, failure);
        }));
        Assert.Equal(7, caught.ExitCode);

        // Not caught by AssertFail's: the run traps with the display name.
        var uncaught = await RunAsync(Build(builder =>
        {
            var failure = builder.AddErrorCode(new ErrorCodeEntry.Definition(Code(Identity, "Failure"), false, null));
            return (failure, TrapCode.AssertFail);
        }));
        Assert.True(uncaught.IsTrap, uncaught.StandardError);
        Assert.Contains("trap fragment.errors.Api.Failure", uncaught.StandardError, StringComparison.Ordinal);
    }

    private static async Task<VmRunResult> RunAsync(ModuleImage image)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-rmod-errors-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, $"{image.Identity.Value}.rmod");
            await File.WriteAllBytesAsync(path, Write(image));
            return await VmRunner.RunAsync(path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
