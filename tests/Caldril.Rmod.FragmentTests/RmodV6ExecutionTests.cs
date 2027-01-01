using System.Buffers;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class RmodV6ExecutionTests
{
    // spec: CMP-CONFORM-006, CONTRACT-DISCIPLINE-002(4), CONTRACT-DISCIPLINE-005(1)
    [Fact]
    public async Task IndependentlyAssembledArithmeticAndImportsConformThroughTheNativeConsumer()
    {
        AssertSuccess(await WriteAndRunAsync(CreateWrappingArithmetic()), 1, string.Empty);
        var trap = await WriteAndRunAsync(CreateTrap());
        Assert.Equal(VmRunOutcome.Trap, trap.Outcome);
        Assert.Contains("NullDeref", trap.StandardError, StringComparison.Ordinal);
        var (provider, consumer) = CreateCallableImportModules();
        var providerBytes = new ArrayBufferWriter<byte>();
        var consumerBytes = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(provider, providerBytes);
        RmodV6Writer.Write(consumer, consumerBytes);
        using var directory = new TemporaryDirectory();
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, provider.Identity.Value + ".rmod"), providerBytes.WrittenMemory.ToArray());
        var input = Path.Combine(directory.Path, consumer.Identity.Value + ".rmod");
        await File.WriteAllBytesAsync(input, consumerBytes.WrittenMemory.ToArray());
        AssertSuccess(await VmRunner.RunAsync(input), 37, string.Empty);
    }

    [Fact]
    public async Task HelloModuleExecutesThroughThePinnedVm()
    {
        var result = await WriteAndRunAsync(FragmentModuleFactory.CreateHello());

        AssertSuccess(result, expectedExitCode: 0, expectedOutput: string.Empty);
    }

    [Fact]
    public async Task ArithmeticModuleExecutesThroughThePinnedVm()
    {
        var result = await WriteAndRunAsync(FragmentModuleFactory.CreateArithmetic());

        AssertSuccess(result, expectedExitCode: 42, expectedOutput: string.Empty);
    }

    [Fact]
    public async Task BranchModuleExecutesThroughThePinnedVm()
    {
        var result = await WriteAndRunAsync(FragmentModuleFactory.CreateBranch());

        AssertSuccess(result, expectedExitCode: 7, expectedOutput: string.Empty);
    }

    [Fact]
    public async Task LoopModuleExecutesThroughThePinnedVm()
    {
        var result = await WriteAndRunAsync(FragmentModuleFactory.CreateLoop());

        AssertSuccess(result, expectedExitCode: 15, expectedOutput: string.Empty);
    }

    [Fact]
    public async Task DirectCallModuleExecutesThroughThePinnedVm()
    {
        var result = await WriteAndRunAsync(FragmentModuleFactory.CreateDirectCall());

        AssertSuccess(result, expectedExitCode: 42, expectedOutput: string.Empty);
    }

    // spec: RMOD-TEMPLATE-001(2)
    [Fact]
    public async Task RichSectionsLoadStampAndExecuteThroughThePinnedVm()
    {
        var image = RmodV6CodecTests.BuildExecutableRichModule();
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);
        foreach (var section in new[]
                 {
                     RmodSectionKind.Templates,
                     RmodSectionKind.Instantiations,
                     RmodSectionKind.Tokens,
                     RmodSectionKind.Exports,
                     RmodSectionKind.Closures,
                     RmodSectionKind.Classes,
                     RmodSectionKind.VTables,
                     RmodSectionKind.ITables
                 })
        {
            Assert.True(envelope.TryGetSection(section, out _), $"Missing {section} section.");
        }

        var result = await WriteAndRunAsync(image.Identity, output.WrittenMemory);

        AssertSuccess(result, expectedExitCode: 11, expectedOutput: string.Empty);
    }

    // spec: VM-LOAD-006(3)
    [Fact]
    public async Task CallableImportLinksAndExecutesAcrossAssemblerProducedModules()
    {
        var (provider, consumer) = CreateCallableImportModules();
        var providerOutput = new ArrayBufferWriter<byte>();
        var consumerOutput = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(provider, providerOutput);
        RmodV6Writer.Write(consumer, consumerOutput);

        var envelope = RmodV6EnvelopeDecoder.Decode(consumerOutput.WrittenSpan);
        Assert.True(
            envelope.TryGetSection(RmodSectionKind.Imports, out _),
            "The consumer did not emit its IMPORTS section.");

        using var directory = new TemporaryDirectory();
        var providerPath = Path.Combine(directory.Path, $"{provider.Identity.Value}.rmod");
        var consumerPath = Path.Combine(directory.Path, $"{consumer.Identity.Value}.rmod");
        await File.WriteAllBytesAsync(providerPath, providerOutput.WrittenMemory.ToArray());
        await File.WriteAllBytesAsync(consumerPath, consumerOutput.WrittenMemory.ToArray());

        var result = await VmRunner.RunAsync(consumerPath);

        AssertSuccess(result, expectedExitCode: 37, expectedOutput: string.Empty);
    }

    // spec: VM-TRAP-008(1), VM-TRAP-008(2)
    [Fact]
    public async Task ATrapIsClassifiedFromTheVmTrapDiagnostic()
    {
        var result = await WriteAndRunAsync(CreateTrap());

        Assert.Equal(VmRunOutcome.Trap, result.Outcome);
        Assert.Equal(1, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.StartsWith("trap NullDeref: ", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("at main pc=", result.StandardError, StringComparison.Ordinal);
    }

    // spec: VM-CONF-006(1)
    [Fact]
    public async Task I32ArithmeticWrapsWithTwoComplementSemantics()
    {
        var result = await WriteAndRunAsync(CreateWrappingArithmetic());

        AssertSuccess(result, expectedExitCode: 1, expectedOutput: string.Empty);
    }

    private static async Task<VmRunResult> WriteAndRunAsync(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return await WriteAndRunAsync(image.Identity, output.WrittenMemory);
    }

    private static async Task<VmRunResult> WriteAndRunAsync(
        ModuleIdentity identity,
        ReadOnlyMemory<byte> bytes)
    {
        using var directory = new TemporaryDirectory();
        var modulePath = Path.Combine(directory.Path, $"{identity.Value}.rmod");
        await File.WriteAllBytesAsync(modulePath, bytes.ToArray());
        return await VmRunner.RunAsync(modulePath);
    }

    private static void AssertSuccess(
        VmRunResult result,
        int expectedExitCode,
        string expectedOutput)
    {
        Assert.True(
            result.Outcome == VmRunOutcome.Success,
            $"Expected VM success, found {result.Outcome} ({result.ExitCode})." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{result.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{result.StandardError}");
        Assert.Equal(expectedExitCode, result.ExitCode);
        Assert.Equal(expectedOutput, result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    private static ModuleImage CreateTrap() => CreateI32Module(
        "fragment.trap",
        registerCount: 1,
        static code => code.EmitThrow((ushort)TrapCode.NullDeref));

    private static ModuleImage CreateWrappingArithmetic() => CreateI32Module(
        "fragment.wrapping-arithmetic",
        registerCount: 5,
        code =>
        {
            code.EmitI32Const(new Register(1), int.MaxValue);
            code.EmitI32Const(new Register(2), 1);
            code.EmitI32Add(new Register(3), new Register(1), new Register(2));
            code.EmitI32Const(new Register(4), int.MinValue);
            code.EmitI32Equal(new Register(0), new Register(3), new Register(4));
            code.EmitReturn(new Register(0));
        });

    private static ModuleImage CreateI32Module(
        string moduleName,
        uint registerCount,
        Action<BytecodeAssembler> emit)
    {
        var identity = new ModuleIdentity(moduleName);
        var builder = new ModuleBuilder(identity);
        builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var type = I32Type();
        var slot = new ValueSlotDescriptor(
            CompilerValueKind.I32,
            type,
            ValueSlotRole.Ordinary);
        var code = new BytecodeAssembler();
        emit(code);

        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], type),
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: registerCount,
                    LocalCount: 0,
                    ArgumentCount: 0,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: Enumerable.Repeat(slot, checked((int)registerCount)).ToImmutableArray(),
                    Locals: [],
                    LocalStorage: [],
                    LocalMemoryReferenceOffsets: []),
                code.Assemble().Code,
                TryRegions: [],
                Handlers: [],
                DebugSpans: [],
                Patches: [],
                Relocations: [])));

        return builder.Build();
    }

    private static (ModuleImage Provider, ModuleImage Consumer) CreateCallableImportModules()
    {
        var providerIdentity = new ModuleIdentity("fragment.import-provider");
        var providerBuilder = new ModuleBuilder(providerIdentity);
        providerBuilder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var i32 = I32Type();
        var answerIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(providerIdentity, new ModuleNamespace(["Api"])),
            "answer",
            SymbolDeclarationKind.FreeFunction,
            0);
        var answerSignature = new FunctionSignature([], i32);
        var answerCode = new BytecodeAssembler();
        answerCode.EmitI32Const(new Register(0), 37);
        answerCode.EmitReturn(new Register(0));
        var answer = providerBuilder.AddFunction(CreateFunction(
            answerIdentity,
            answerSignature,
            1,
            answerCode));
        providerBuilder.Contract = new ModuleContract(
            Types: [],
            Callables:
            [
                new ExportedCallable(
                    answerIdentity,
                    [],
                    answerSignature,
                    new ExportedCallableBody.Function(answer))
            ],
            Tokens: []);

        var consumerIdentity = new ModuleIdentity("fragment.import-consumer");
        var consumerBuilder = new ModuleBuilder(consumerIdentity);
        consumerBuilder.AddReference(new ModuleReference(
            new ModuleOrdinal(0),
            providerIdentity));
        consumerBuilder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var import = consumerBuilder.AddImport(new ModuleImport.Callable(
            answerIdentity,
            [],
            answerSignature));
        var mainCode = new BytecodeAssembler();
        mainCode.EmitCallImportWindow(import, new Register(0), new Register(0));
        mainCode.EmitReturn(new Register(0));
        consumerBuilder.AddFunction(CreateFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(
                    consumerIdentity,
                    new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            answerSignature,
            1,
            mainCode));

        var provider = providerBuilder.Build();
        var consumer = ModuleContentDigest.Pin(consumerBuilder.Build(), new Dictionary<string, byte[]>
        {
            [provider.Identity.Value] = ModuleContentDigest.Compute(ModuleContentDigest.Serialize(provider))
        });
        return (provider, consumer);
    }

    private static CompiledFunction CreateFunction(
        SymbolIdentity identity,
        FunctionSignature signature,
        uint registerCount,
        BytecodeAssembler code)
    {
        var slot = new ValueSlotDescriptor(
            CompilerValueKind.I32,
            I32Type(),
            ValueSlotRole.Ordinary);
        var assembled = code.Assemble();
        return new CompiledFunction(
            identity,
            signature,
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: registerCount,
                    LocalCount: 0,
                    ArgumentCount: 0,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: Enumerable.Repeat(slot, checked((int)registerCount)).ToImmutableArray(),
                    Locals: [],
                    LocalStorage: [],
                    LocalMemoryReferenceOffsets: []),
                assembled.Code,
                TryRegions: [],
                Handlers: [],
                DebugSpans: [],
                Patches: [],
                Relocations: []));
    }

    private static ModuleTypeReference.Closed I32Type() => new(
        new ClosedModuleTypeUse(
            new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
            ModuleNullability.NonNullable));

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"caldril-rmod-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
