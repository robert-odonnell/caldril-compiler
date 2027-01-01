using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed partial class ModuleVerifierTests
{
    [Fact]
    public void RmodV6RuleBuilderInternsStringsAndProducesAVerifiableEmptyModule()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("fragment.empty"));

        var first = builder.InternString("hello");
        var duplicate = builder.InternString("hello");
        var second = builder.InternString("world");
        var image = builder.Build();
        var verification = ModuleVerifier.Verify(image);

        Assert.Equal(first, duplicate);
        Assert.Equal(1, first.Value);
        Assert.Equal(2, second.Value);
        Assert.Collection(
            image.Strings,
            value => Assert.Equal("hello", value),
            value => Assert.Equal("world", value));
        Assert.True(verification.IsValid);
        Assert.Empty(verification.Errors);
    }

    // spec: RMOD-IDENTITY-002(2)
    [Fact]
    public void RmodV6RuleInstantiationRootsMustReferenceExistingRequests()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("fragment.invalid-root"));
        builder.AddInstantiationRoot(new InstantiationRequestId(1));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.False(verification.IsValid);
        var error = Assert.Single(verification.Errors);
        Assert.Equal("Instantiation root 1 is out of range.", error);
    }

    [Fact]
    public void RmodV6RuleAModuleIdentityIsRequired()
    {
        Assert.Throws<ArgumentException>(() => new ModuleBuilder(default));
    }

    [Fact]
    public void RmodV6RuleAnOrdinaryFunctionWithValidBytecodePassesProducerVerification()
    {
        var image = BuildModule(
            [(byte)OpCode.I32Const, 0, 0, 42, 0, 0, 0, (byte)OpCode.Return, 0, 0],
            registerCount: 1);

        var verification = ModuleVerifier.Verify(image);

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Theory]
    [InlineData(SymbolDeclarationKind.InstanceMethod)]
    [InlineData(SymbolDeclarationKind.Constructor)]
    public void RmodV6RuleNamedReceiversCountAsPhysicalFrameArguments(
        SymbolDeclarationKind kind)
    {
        var identity = new ModuleIdentity("fragment.receiver-arity");
        var builder = new ModuleBuilder(identity);
        var owner = new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Owner",
            0);
        builder.InternType(owner);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        builder.InternType(i32Identity);
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Type(owner),
                kind == SymbolDeclarationKind.Constructor ? "constructor" : "run",
                kind,
                0),
            new FunctionSignature([], i32),
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 1,
                    ArgumentCount: 1,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [],
                    Locals: [],
                    LocalStorage: [],
                    LocalMemoryReferenceOffsets: []),
                Code: [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
                TryRegions: [],
                Handlers: [],
                DebugSpans: [],
                Patches: [],
                Relocations: [])));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Theory]
    [InlineData(SymbolDeclarationKind.InstanceMethod)]
    [InlineData(SymbolDeclarationKind.Constructor)]
    public void RmodV6RuleTemplateReceiversCountAsPhysicalFrameArguments(
        SymbolDeclarationKind kind)
    {
        var verification = ModuleVerifier.Verify(BuildReceiverTemplate(kind, argumentCount: 1));

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Theory]
    [InlineData(SymbolDeclarationKind.InstanceMethod)]
    [InlineData(SymbolDeclarationKind.Constructor)]
    public void RmodV6RuleTemplateFramesCannotOmitTheirReceiver(
        SymbolDeclarationKind kind)
    {
        var verification = ModuleVerifier.Verify(BuildReceiverTemplate(kind, argumentCount: 0));

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "requires 1 physical arguments; its frame has 0 arguments",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleTaskAndAwaitableTypeTemplatesAreProducerValid()
    {
        var fixture = BuildTaskTypeTemplateModule();

        var verification = ModuleVerifier.Verify(fixture.Image);

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    // spec: VM-LOAD-008(2)
    [Fact]
    public void RmodV6RuleExportFingerprintCoversTheExactTypeTemplateRecipe()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var stale = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                task with
                {
                    Layout = task.Layout with { MinimumAlignment = 8 }
                })
        };

        var verification = ModuleVerifier.Verify(stale);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "fingerprint does not match its rebuilt contract evidence",
                StringComparison.Ordinal));
    }

    // spec: VM-LOAD-008(2)
    [Fact]
    public void RmodV6RuleExportFingerprintCoversClosedLayoutAndDispatchEvidence()
    {
        var module = new ModuleIdentity("fragment.fingerprint-evidence");
        var builder = new ModuleBuilder(module);
        var identity = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace([]),
            "Service",
            0);
        var type = builder.InternType(identity);
        var first = AddReturnFunction(builder, module, "first");
        var second = AddReturnFunction(builder, module, "second");
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
            ModuleNullability.NonNullable));
        builder.AddTypeLayout(type, new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject,
            HeaderSize: 4,
            Size: 4,
            Alignment: 4,
            Fields: [],
            ReferenceOffsets: []));
        builder.AddDispatchTable(new ModuleClassDispatchTable(
            type,
            BaseType: null,
            VTableSignatures: [new FunctionSignature([], i32)],
            VTable: [first],
            Interfaces: []));
        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(
                    new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                    "Service",
                    SymbolDeclarationKind.Type,
                    0),
                identity,
                new ExportedTypeBody.Closed(type),
                new ExportedTypeDescriptor(
                    ExportedTypeKind.Class,
                    BaseType: null,
                    Interfaces: [],
                    Fields: [],
                    Methods: [],
                    AliasTarget: null),
                default)],
            [],
            []);
        var image = TypeContractFingerprintBuilder.Stamp(builder.Build());

        var staleLayout = image with
        {
            TypeLayouts = image.TypeLayouts.SetItem(
                type,
                image.TypeLayouts[type] with { Size = 8 })
        };
        var staleDispatch = image with
        {
            DispatchTables = image.DispatchTables.SetItem(
                type,
                image.DispatchTables[type] with
                {
                    VTable = [new ModuleDispatchTarget.Local(second)]
                })
        };

        Assert.Contains(
            ModuleVerifier.Verify(staleLayout).Errors,
            static error => error.Contains(
                "fingerprint does not match its rebuilt contract evidence",
                StringComparison.Ordinal));
        Assert.Contains(
            ModuleVerifier.Verify(staleDispatch).Errors,
            static error => error.Contains(
                "fingerprint does not match its rebuilt contract evidence",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleClassTemplateHeadersAndAlignmentsAreValid()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                task with
                {
                    Layout = task.Layout with { HeaderSize = 8, MinimumAlignment = 3 }
                })
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains("layout header must be one VM slot", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "minimum alignment must be a VM-slot-sized power of two",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleTypeTemplateParametersAreTheExactTypeOwnerVector()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                new TypeTemplateDefinition.Class(
                    task.Identity,
                    [new GenericParameterDeclaration(
                        GenericParameterOwnerKind.Function,
                        0)],
                    task.BaseType,
                    task.Interfaces,
                    task.Layout,
                    task.Methods,
                    task.VTable,
                    task.InterfaceDispatch,
                    task.ClosureBody))
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "expected Type.0",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleGenericParameterFieldsUseHandleStorage()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var value = task.Layout.Fields[2] with { Storage = CompilerValueKind.Reference };
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                task with
                {
                    Layout = task.Layout with { Fields = task.Layout.Fields.SetItem(2, value) }
                })
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "generic parameter storage must be Handle",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleClassMethodsCannotCrossWireCallableTemplateBodies()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var crossWired = task.Methods[0] with
        {
            Body = new TypeTemplateMethodBody.Template(task.Methods[1].Identity)
        };
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                task with { Methods = task.Methods.SetItem(0, crossWired) })
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "identity does not match its body definition",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleInterfaceMemberSlotsAreContiguous()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var awaitable = Assert.IsType<TypeTemplateDefinition.Interface>(
            fixture.Image.TypeTemplates[fixture.AwaitableTemplateIndex]);
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.AwaitableTemplateIndex,
                awaitable with
                {
                    Members = awaitable.Members.SetItem(
                        1,
                        awaitable.Members[1] with { Slot = 3 })
                })
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "expected contiguous slot 1",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleCallableRecipesCannotReferenceTypeInstantiationRequests()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var task = Assert.IsType<TypeTemplateDefinition.Class>(
            fixture.Image.TypeTemplates[fixture.TaskTemplateIndex]);
        var dispatch = task.InterfaceDispatch[0];
        var malformedRecipe = new CallableBindingRecipe.Template(fixture.TypeRootRequest);
        var malformed = fixture.Image with
        {
            TypeTemplates = fixture.Image.TypeTemplates.SetItem(
                fixture.TaskTemplateIndex,
                task with
                {
                    InterfaceDispatch = task.InterfaceDispatch.SetItem(
                        0,
                        dispatch with
                        {
                            MethodsBySlot = dispatch.MethodsBySlot.SetItem(0, malformedRecipe)
                        })
                })
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "template recipe does not target a callable",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleClosureTypeRecipesCannotTargetForeignCallableTemplates()
    {
        var module = new ModuleIdentity("fragment.closure-template");
        var foreign = new ModuleIdentity("fragment.foreign-worker");
        var builder = new ModuleBuilder(module);
        builder.AddReference(new ModuleReference(
            new ModuleOrdinal(0),
            new ModuleIdentity("Prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), foreign));
        var environmentIdentity = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace([]),
            "Environment",
            1);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(environmentIdentity);
        builder.InternType(i32Identity);
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.Oblivious);
        var functionParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Function,
            0,
            ModuleNullability.Oblivious);
        var workerIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(foreign, new ModuleNamespace([])),
            "worker",
            SymbolDeclarationKind.FreeFunction,
            1);
        var workerSignature = new FunctionSignature(
            [new ModuleParameterType(
                new ModuleTypeReference.Constructed(
                    environmentIdentity,
                    [functionParameter],
                    ModuleNullability.NonNullable),
                ModulePassStyle.Value,
                ModuleMutability.Immutable)],
            new ModuleTypeReference.Closed(
                new ClosedModuleTypeUse(
                    i32Identity,
                    ModuleNullability.NonNullable)));
        builder.AddImport(new ModuleImport.Callable(
            workerIdentity,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            workerSignature));
        var request = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(workerIdentity),
            [typeParameter]));
        builder.AddTypeTemplate(new TypeTemplateDefinition.Class(
            environmentIdentity,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            BaseType: null,
            Interfaces: [],
            new TypeTemplateLayoutRecipe(
                HeaderSize: 4,
                MinimumAlignment: 4,
                Fields:
                [
                    new TypeTemplateField(
                        0,
                        "value",
                        typeParameter,
                        CompilerValueKind.Handle,
                        IsMutable: false)
                ]),
            Methods: [],
            VTable: [],
            InterfaceDispatch: [],
            ClosureBody: new CallableBindingRecipe.Template(request)));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "closure body must target a local free function template",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleInstantiationRootsMustBeClosed()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var malformed = fixture.Image with
        {
            InstantiationRoots = [fixture.IsReadyRequest]
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "is open but the request is a root",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleImportedTypeRootResolvesThroughOneStructuralTypeImport()
    {
        var consumer = new ModuleIdentity("Consumer");
        var library = new ModuleIdentity("Library");
        var builder = new ModuleBuilder(consumer);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("Prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), library));
        var definition = new ModuleTypeIdentity.Nominal(
            library,
            new ModuleNamespace(["Contracts"]),
            "Value",
            1);
        builder.InternType(definition);
        builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var target = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(library, new ModuleNamespace(["Contracts"])),
            "Value",
            SymbolDeclarationKind.Type,
            1);
        builder.AddImport(new ModuleImport.Type(
            target,
            definition,
            new TypeContractFingerprint(1, 2, 3, 4)));
        var request = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Type(definition),
            [new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.Oblivious))]));
        builder.AddInstantiationRoot(request);

        var image = builder.Build();
        var verification = ModuleVerifier.Verify(image);

        Assert.True(
            verification.IsValid,
            string.Join(Environment.NewLine, verification.Errors));

        var withoutImport = ModuleVerifier.Verify(image with { Imports = [] });
        Assert.Contains(
            withoutImport.Errors,
            static error => error.Contains(
                "target must resolve to exactly one type-template contract",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleInstantiationRequestsAreStructurallyUnique()
    {
        var fixture = BuildTaskTypeTemplateModule(duplicateTypeRoot: true);

        var verification = ModuleVerifier.Verify(fixture.Image);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "structurally duplicates request",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleExportedTemplateBodiesMatchIdentityAndKind()
    {
        var fixture = BuildTaskTypeTemplateModule();
        var exportedTask = fixture.Image.Contract.Types[0] with
        {
            Body = new ExportedTypeBody.Template(
                new TypeTemplateIndex((uint)fixture.AwaitableTemplateIndex))
        };
        var malformed = fixture.Image with
        {
            Contract = fixture.Image.Contract with
            {
                Types = fixture.Image.Contract.Types.SetItem(0, exportedTask)
            }
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "identity does not match its type-template body",
                StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "descriptor kind does not match its type-template body",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleCallableTemplateExportsCanMatchTheirDefinitions()
    {
        var fixture = BuildCallableTemplateExportModule();

        var verification = ModuleVerifier.Verify(fixture.Image);

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Fact]
    public void RmodV6RuleCallableTemplateExportsCannotCrossWireIdentity()
    {
        var fixture = BuildCallableTemplateExportModule();
        var exported = fixture.Image.Contract.Callables[0];
        var malformed = fixture.Image with
        {
            Contract = fixture.Image.Contract with
            {
                Callables = fixture.Image.Contract.Callables.SetItem(
                    0,
                    exported with
                    {
                        Identity = exported.Identity with { Name = "other" }
                    })
            }
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "identity does not match its template body",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleCallableTemplateExportsCannotCrossWireSignatures()
    {
        var fixture = BuildCallableTemplateExportModule();
        var exported = fixture.Image.Contract.Callables[0];
        var malformed = fixture.Image with
        {
            Contract = fixture.Image.Contract with
            {
                Callables = fixture.Image.Contract.Callables.SetItem(
                    0,
                    exported with
                    {
                        Signature = new FunctionSignature([], fixture.Boolean)
                    })
            }
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "signature does not match its template body",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleCallableTemplateExportsCannotCrossWireParameters()
    {
        var fixture = BuildCallableTemplateExportModule();
        var exported = fixture.Image.Contract.Callables[0];
        var malformed = fixture.Image with
        {
            Contract = fixture.Image.Contract with
            {
                Callables = fixture.Image.Contract.Callables.SetItem(
                    0,
                    exported with
                    {
                        Parameters = [new GenericParameterDeclaration(
                            GenericParameterOwnerKind.Type,
                            0)]
                    })
            }
        };

        var verification = ModuleVerifier.Verify(malformed);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains(
                "generic parameter vector does not match its template body",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleAnExactlyPatchedCallTemplatePlaceholderIsProducerValid()
    {
        var identity = new ModuleIdentity("fragment.call-template-patch");
        var builder = new ModuleBuilder(identity);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var i32Use = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        builder.InternType(i32Identity);
        var target = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
            "identity",
            SymbolDeclarationKind.FreeFunction,
            1);
        var targetSignature = new FunctionSignature(
            [new ModuleParameterType(
                i32Use,
                ModulePassStyle.Value,
                ModuleMutability.Immutable)],
            i32Use);
        var targetCode = new BytecodeAssembler();
        targetCode.EmitI32Const(new Register(0), 0);
        targetCode.EmitReturn(new Register(0));
        var targetAssembly = targetCode.Assemble();
        builder.AddTemplate(new TemplateBody(
            target,
            targetSignature,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    1,
                    1,
                    0,
                    0,
                    [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        i32Use,
                        ValueSlotRole.Ordinary)],
                    [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        i32Use,
                        ValueSlotRole.Ordinary)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                targetAssembly.Code,
                [],
                [],
                [],
                [],
                [])));
        var request = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(target),
            [i32Use]));
        var assembler = new BytecodeAssembler();
        var call = assembler.EmitCallTemplate(
            request,
            new CallFrameOperands(new Register(1), ArgumentCount: 1));
        assembler.EmitReturn(new Register(0));
        var assembled = assembler.Assemble();
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], i32Use),
            new FunctionBodyImage(
                new FunctionFrame(2, 0, 0, 0, 0, [], [], [], []),
                assembled.Code,
                [],
                [],
                [],
                [new BodyPatchSite.CallTemplate(assembled.OffsetOf(call), request)],
                [])));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Fact]
    public void RmodV6RuleRegisterOperandsMustBeInRange()
    {
        var image = BuildModule([(byte)OpCode.Return, 1, 0], registerCount: 1);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("register r1 is out of range", StringComparison.Ordinal));
    }

    // spec: VM-VER-008(3)
    [Theory]
    [InlineData(OpCode.CallInterfaceWindow)]
    [InlineData(OpCode.CallVirtualWindow)]
    public void RmodV6RuleIndirectCallsNeedTheirEvidence(OpCode opCode)
    {
        var image = BuildModule(
        [
            (byte)opCode,
            1, 0,
            0, 0,
            0, 0,
            0, 0, 0, 0,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 3);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("no matching evidence", StringComparison.Ordinal));
    }

    public static TheoryData<int> UnassignedBytes => new(Enumerable.Range(0, 256)
        .Where(number => !RmodV6Catalog.TryDescribe((OpCode)number, out _)));

    // spec: OPCODE-003(1)
    [Theory]
    [MemberData(nameof(UnassignedBytes))]
    public void AModuleThatUsesAnUnknownOpcodeIsRefused(int number)
    {
        var verification = ModuleVerifier.Verify(BuildModule([(byte)number, 0, 0, (byte)OpCode.Return, 0, 0], registerCount: 1));

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                $"contains invalid opcode {number} at pc=0x0000",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleTruncatedInstructionsAreRejected()
    {
        var image = BuildModule([(byte)OpCode.I32Const, 0], registerCount: 1);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("truncated I32Const", StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleBranchesMustTargetInstructionBoundaries()
    {
        var image = BuildModule(
        [
            (byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0,
            (byte)OpCode.Branch, 0xf5, 0xff, 0xff, 0xff,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 1);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("branch target 1 is not an instruction boundary", StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleTemplateBranchesMustTargetInstructionBoundaries()
    {
        var image = BuildReceiverTemplate(SymbolDeclarationKind.InstanceMethod, argumentCount: 1);
        var template = image.Templates[0];
        var body = template.Body with
        {
            Code =
            [
                (byte)OpCode.Branch, 0xfc, 0xff, 0xff, 0xff,
                (byte)OpCode.Return, 0, 0
            ]
        };
        image = image with { Templates = [template with { Body = body }] };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "Template 0 ('run') branch target 1 is not an instruction boundary",
                StringComparison.Ordinal));
    }

    // spec: VM-VAL-005(1)
    [Fact]
    public void RmodV6RuleNonReferenceHandleSlotsRequireGenericAbiProvenance()
    {
        var ordinary = BuildModule(
            [(byte)OpCode.Return, 0, 0],
            registerCount: 1,
            registers:
            [
                BuiltInSlot(CompilerValueKind.Handle, ModuleBuiltInType.Int32)
            ],
            internI32Type: true);
        var genericAbi = ordinary with
        {
            Functions =
            [
                ordinary.Functions[0] with
                {
                    Body = ordinary.Functions[0].Body with
                    {
                        Frame = ordinary.Functions[0].Body.Frame with
                        {
                            Registers =
                            [
                                BuiltInSlot(
                                    CompilerValueKind.Handle,
                                    ModuleBuiltInType.Int32) with
                                {
                                    Role = ValueSlotRole.GenericAbi
                                }
                            ]
                        }
                    }
                }
            ]
        };

        var ordinaryVerification = ModuleVerifier.Verify(ordinary);
        var genericAbiVerification = ModuleVerifier.Verify(genericAbi);

        Assert.Contains(
            ordinaryVerification.Errors,
            error => error.Contains(
                "uses Handle storage for a non-reference semantic type without GenericAbi provenance",
                StringComparison.Ordinal));
        Assert.DoesNotContain(
            genericAbiVerification.Errors,
            error => error.Contains("without GenericAbi provenance", StringComparison.Ordinal));
    }

    // spec: VM-VAL-005(1)
    [Fact]
    public void RmodV6RuleOpenHandleSlotsRequireGenericAbiProvenance()
    {
        var image = BuildReceiverTemplate(SymbolDeclarationKind.InstanceMethod, argumentCount: 1);
        var template = image.Templates[0];
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        var frame = template.Body.Frame with
        {
            Registers =
            [
                new ValueSlotDescriptor(
                    CompilerValueKind.Handle,
                    typeParameter,
                    ValueSlotRole.Ordinary)
            ]
        };
        image = image with
        {
            Templates =
            [
                template with
                {
                    Body = template.Body with { Frame = frame }
                }
            ]
        };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "Template 0 register 0 uses Handle storage for a non-reference semantic type " +
                "without GenericAbi provenance",
                StringComparison.Ordinal));
    }

    // spec: VM-VER-010(2)
    [Fact]
    public void RmodV6RuleTargetedRethrowMustNameACatchHandler()
    {
        byte[] code =
        [
            (byte)OpCode.RethrowHandler, 0, 0, 0, 0,
            (byte)OpCode.Return, 0, 0
        ];
        var invalid = BuildModule(
            code,
            registerCount: 1,
            handlers:
            [
                new ExceptionHandler(
                    ExceptionHandlerKind.Finally,
                    new InstructionOffset(5),
                    CatchCode: null)
            ]);
        var valid = BuildModule(
            code,
            registerCount: 1,
            handlers:
            [
                new ExceptionHandler(
                    ExceptionHandlerKind.Catch,
                    new InstructionOffset(5),
                    TrapCode.AssertFail)
            ]);

        var invalidVerification = ModuleVerifier.Verify(invalid);
        var validVerification = ModuleVerifier.Verify(valid);

        Assert.Contains(
            invalidVerification.Errors,
            error => error.Contains("rethrow target 5 is not a catch handler", StringComparison.Ordinal));
        Assert.DoesNotContain(
            validVerification.Errors,
            error => error.Contains("rethrow target", StringComparison.Ordinal));
    }

    // spec: VM-VER-003(1)
    [Fact]
    public void RmodV6RuleCatchHandlerPcsMustBeUnique()
    {
        var image = BuildModule(
            [(byte)OpCode.Return, 0, 0],
            registerCount: 1,
            handlers:
            [
                new ExceptionHandler(
                    ExceptionHandlerKind.Catch,
                    new InstructionOffset(0),
                    TrapCode.AssertFail),
                new ExceptionHandler(
                    ExceptionHandlerKind.Catch,
                    new InstructionOffset(0),
                    TrapCode.DivByZero)
            ]);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("catch handler PC 0 is used more than once", StringComparison.Ordinal));
    }

    // spec: VM-VER-009(1), INTRINSIC-003(1)
    [Fact]
    public void RmodV6RuleIntrinsicArityComesFromThePinnedCatalog()
    {
        var image = BuildModule(
        [
            (byte)OpCode.CallIntrinsic, (byte)IntrinsicId.StringByteLength, 0, 0, 0,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 2);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("StringByteLength expects 1 arguments, not 0", StringComparison.Ordinal));
    }

    // spec: INTRINSIC-002(5)
    [Fact]
    public void RmodV6RuleARetiredIntrinsicIsRefusedAsTheVmRefusesIt()
    {
        // IteratorGet (15), retired with machine arity 1: the arity agrees, so
        // only the retirement refuses it.
        var image = BuildModule(
        [
            (byte)OpCode.CallIntrinsic, (byte)IntrinsicId.IteratorGet, 0, 1, 0,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 2);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains("intrinsic IteratorGet (15) is retired", StringComparison.Ordinal));
    }

    // spec: INTRINSIC-002(5)
    [Theory]
    [InlineData(IntrinsicId.Cast, "CAST")]
    [InlineData(IntrinsicId.TypeTest, "TYPE_TEST")]
    [InlineData(IntrinsicId.F64Remainder, "F64_REM")]
    [InlineData(IntrinsicId.ProviderCreate, "PROVIDER_CREATE")]
    public void RmodV6RuleAnIntrinsicThatIsAnInstructionIsNeverCalled(IntrinsicId id, string opcode)
    {
        var image = BuildModule(
        [
            (byte)OpCode.CallIntrinsic, (byte)id, 0, 2, 0,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 3);

        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains($"must be lowered to the {opcode} opcode", StringComparison.Ordinal));
    }

    // spec: VM-VER-006(1), VM-VAL-002(1)
    [Fact]
    public void RmodV6RuleNativeRegisterTypeRestrictionsAreCheckedBeforeSerialization()
    {
        var typeId = new ModuleTypeReference.Closed(
            new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.RuntimeTypeId),
                ModuleNullability.NonNullable));
        var image = BuildModule(
            [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
            registerCount: 1,
            registers: [new ValueSlotDescriptor(
                CompilerValueKind.TypeWitness,
                typeId,
                ValueSlotRole.Ordinary)]);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "I32Const does not accept TypeWitness register r0",
                StringComparison.Ordinal));
    }

    // spec: OPCODE-003(1)
    [Fact]
    public void RmodV6RuleAFrameWithAStructIsRefused()
    {
        var image = BuildModule(
        [
            (byte)OpCode.LoadLocal, 0, 0, 0, 0,
            (byte)OpCode.StoreLocal, 0, 0, 0, 0,
            (byte)OpCode.Return, 0, 0
        ],
        registerCount: 1,
        localCount: 1,
        localMemorySize: 4,
        localStorage: [new LocalStorage(
            LocalStorageKind.MemoryRange,
            MemoryOffset: 0,
            MemorySize: 4,
            ReferenceOffsets: default)]);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(verification.Errors, static error => error.Contains(
            "has a struct or an address in its frame, which modules no longer use: build the module again with a current compiler",
            StringComparison.Ordinal));
    }

    // spec: VM-VAL-005(2)
    [Fact]
    public void RmodV6RuleTransportProvenanceIsRestrictedToRawHandleRegisters()
    {
        var i32 = BuiltInSlot(CompilerValueKind.I32, ModuleBuiltInType.Int32);
        var rawHandle = BuiltInSlot(
            CompilerValueKind.Handle,
            ModuleBuiltInType.Handle);
        var nonHandleRegister = BuildModule(
            [(byte)OpCode.Return, 0, 0],
            registerCount: 1,
            registers: [i32 with { Role = ValueSlotRole.Transport }]);
        var nonRawHandleRegister = BuildModule(
            [(byte)OpCode.Return, 0, 0],
            registerCount: 1,
            registers:
            [
                new ValueSlotDescriptor(
                    CompilerValueKind.Handle,
                    i32.SemanticType,
                    ValueSlotRole.Transport)
            ]);
        var transportLocal = BuildModule(
            [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
            registerCount: 1,
            registers: [i32],
            localCount: 1,
            localStorage:
            [
                new LocalStorage(LocalStorageKind.Slot, 0, 0, default)
            ],
            locals: [rawHandle with { Role = ValueSlotRole.Transport }]);

        Assert.Contains(
            ModuleVerifier.Verify(nonHandleRegister).Errors,
            error => error.Contains(
                "uses Transport provenance outside a raw Handle register",
                StringComparison.Ordinal));
        Assert.Contains(
            ModuleVerifier.Verify(nonRawHandleRegister).Errors,
            error => error.Contains(
                "uses Transport provenance outside a raw Handle register",
                StringComparison.Ordinal));
        Assert.Contains(
            ModuleVerifier.Verify(transportLocal).Errors,
            error => error.Contains(
                "uses Transport provenance outside a raw Handle register",
                StringComparison.Ordinal));
    }

    // spec: VM-VER-007(1), VM-VER-007(2)
    [Fact]
    public void RmodV6RuleInterfaceConversionRequiresAnExactTypeWitnessRegister()
    {
        var reference = BuiltInSlot(CompilerValueKind.Reference, ModuleBuiltInType.Object);
        var handle = BuiltInSlot(CompilerValueKind.Handle, ModuleBuiltInType.Handle);
        var image = BuildModule(
            [
                (byte)OpCode.MakeInterface, 0, 0, 1, 0, 2, 0,
                (byte)OpCode.Return, 0, 0
            ],
            registerCount: 3,
            registers: [reference, reference, handle]);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "interface exact type r2 must have TypeWitness storage, not Handle",
                StringComparison.Ordinal));
    }

    // spec: VM-LAYOUT-005(2)
    [Fact]
    public void RmodV6RuleStructLayoutsMustUseValidVmSlotsAndReferenceMaps()
    {
        var identity = new ModuleIdentity("fragment.invalid-struct-layout");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Broken",
            0));
        builder.AddTypeLayout(type, new ModuleTypeLayout(
            ModuleLayoutKind.Struct,
            HeaderSize: 0,
            Size: 6,
            Alignment: 3,
            Fields: [new ModuleFieldLayout(0, 4, 4, true)],
            ReferenceOffsets: [2, 2]));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "alignment must be a non-zero power of two",
                StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "size must be a non-zero VM slot multiple",
                StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "reference offset 0 is invalid",
                StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "reference offsets must be sorted and unique",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RulePrivateEnumI32SlotsRequireExactOwnedEnumLayouts()
    {
        var valid = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(
            new ModuleTypeLayout(
                ModuleLayoutKind.Enum,
                HeaderSize: 0,
                Size: 4,
                Alignment: 4,
                Fields: [],
                ReferenceOffsets: [])));
        Assert.True(valid.IsValid, string.Join(Environment.NewLine, valid.Errors));

        var missing = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(layout: null));
        Assert.Contains(
            missing.Errors,
            error => error.Contains(
                "incompatible I32 semantic storage",
                StringComparison.Ordinal));

        var structTagged = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(
            new ModuleTypeLayout(
                ModuleLayoutKind.Struct,
                HeaderSize: 0,
                Size: 4,
                Alignment: 4,
                Fields: [],
                ReferenceOffsets: [])));
        Assert.Contains(
            structTagged.Errors,
            error => error.Contains(
                "incompatible I32 semantic storage",
                StringComparison.Ordinal));

        var malformed = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(
            new ModuleTypeLayout(
                ModuleLayoutKind.Enum,
                HeaderSize: 0,
                Size: 8,
                Alignment: 4,
                Fields: [],
                ReferenceOffsets: [])));
        Assert.Contains(
            malformed.Errors,
            error => error.Contains(
                "must be an exact fieldless i32 layout",
                StringComparison.Ordinal));

        var conflictingExport = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(
            new ModuleTypeLayout(
                ModuleLayoutKind.Enum,
                HeaderSize: 0,
                Size: 4,
                Alignment: 4,
                Fields: [],
                ReferenceOffsets: []),
            ExportedTypeKind.Struct));
        Assert.Contains(
            conflictingExport.Errors,
            error => error.Contains(
                "conflicts with its exported type descriptor",
                StringComparison.Ordinal));

        var missingExportLayout = ModuleVerifier.Verify(BuildPrivateEnumSlotModule(
            layout: null,
            exportedKind: ExportedTypeKind.Enum));
        Assert.Contains(
            missingExportLayout.Errors,
            error => error.Contains(
                "has no matching Enum layout",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleDispatchTablesAcceptKnownTypesAndFunctions()
    {
        var identity = new ModuleIdentity("fragment.valid-dispatch");
        var builder = new ModuleBuilder(identity);
        var baseType = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Base",
            0));
        var classType = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Derived",
            0));
        var interfaceType = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "IRun",
            0));
        var function = AddReturnFunction(builder, identity, "run");
        var signature = builder.Build().Functions[checked((int)function.Value)].Signature;
        builder.AddDispatchTable(new ModuleClassDispatchTable(
            classType,
            baseType,
            [signature],
            [function],
            [new ModuleInterfaceDispatch(interfaceType, [signature], [function])]));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    // spec: RMOD-IDENTITY-002(2)
    [Fact]
    public void RmodV6RuleDispatchTablesRejectNonCallableGenericAndUnknownImports()
    {
        var identity = new ModuleIdentity("fragment.invalid-imported-dispatch");
        var provider = new ModuleIdentity("fragment.dispatch-provider");
        var builder = new ModuleBuilder(identity);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), provider));
        var classType = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Derived",
            0));
        var objectType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
        builder.InternType(objectType);
        var nonCallable = builder.AddImport(new ModuleImport.Token(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(provider, new ModuleNamespace([])),
                "token",
                SymbolDeclarationKind.Token,
                0),
            new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), ModuleNullability.Oblivious), TokenKind.SymbolDeclaration));
        var parameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Function,
            0,
            ModuleNullability.Oblivious);
        var generic = builder.AddImport(new ModuleImport.Callable(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(provider, new ModuleNamespace([])),
                "generic",
                SymbolDeclarationKind.FreeFunction,
                1),
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            new FunctionSignature(
                [new ModuleParameterType(
                    parameter,
                    ModulePassStyle.Value,
                    ModuleMutability.Immutable)],
                parameter)));
        var dispatchSignature = new FunctionSignature(
            [],
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                objectType,
                ModuleNullability.Oblivious)));
        builder.AddDispatchTable(new ModuleClassDispatchTable(
            classType,
            null,
            [dispatchSignature, dispatchSignature, dispatchSignature],
            [
                new ModuleDispatchTarget.Imported(nonCallable),
                new ModuleDispatchTarget.Imported(generic),
                new ModuleDispatchTarget.Imported(new ImportIndex(2))
            ],
            []));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.Contains(
            verification.Errors,
            static error => error.Contains("import index 0 is not callable", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("callable import index 1 is generic", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("callable import index 2 is out of range", StringComparison.Ordinal));
    }

    // spec: RMOD-IDENTITY-002(2)
    [Fact]
    public void RmodV6RuleDispatchTablesRejectMalformedReferencesAndArrays()
    {
        var identity = new ModuleIdentity("fragment.invalid-dispatch");
        var builder = new ModuleBuilder(identity);
        var firstClass = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "First",
            0));
        var secondClass = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Second",
            0));
        var interfaceType = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "IRun",
            0));
        _ = AddReturnFunction(builder, identity, "run");
        var image = builder.Build();
        var invalidType = ModuleTypeId.FromValue(image.Types.Count + 1);
        var invalidFunction = new FunctionIndex((uint)image.Functions.Length);
        var signature = image.Functions[0].Signature;
        image = image with
        {
            DispatchTables = new Dictionary<ModuleTypeId, ModuleClassDispatchTable>
            {
                [firstClass] = new ModuleClassDispatchTable(
                    invalidType,
                    invalidType,
                    [signature],
                    [invalidFunction],
                    [
                        new ModuleInterfaceDispatch(
                            interfaceType,
                            [signature],
                            [invalidFunction]),
                        new ModuleInterfaceDispatch(interfaceType, default, default),
                        new ModuleInterfaceDispatch(invalidType, [], [])
                    ]),
                [secondClass] = new ModuleClassDispatchTable(
                    secondClass,
                    null,
                    default,
                    default,
                    default)
            }.ToImmutableDictionary()
        };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            static error => error.Contains("does not match class type", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("class type", StringComparison.Ordinal) &&
                error.Contains("out of range", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("base type", StringComparison.Ordinal) &&
                error.Contains("out of range", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("vtable method 0 function index", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("interface 0 method 0 function index", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("duplicates interface type", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("method table is uninitialized", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("interface 2 type", StringComparison.Ordinal) &&
                error.Contains("out of range", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("vtable is uninitialized", StringComparison.Ordinal));
        Assert.Contains(
            verification.Errors,
            static error => error.Contains("interface table is uninitialized", StringComparison.Ordinal));
    }

    // spec: VM-LAYOUT-010(1), VM-LAYOUT-010(2)
    [Fact]
    public void RmodV6RuleClosedClosuresAcceptHeapEnvironmentsAndMatchingHiddenArguments()
    {
        var (image, _, _) = BuildClosureModule();

        var verification = ModuleVerifier.Verify(image);

        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Fact]
    public void RmodV6RuleClosedClosuresRequireTheirExposedFunctionTypeToBeInterned()
    {
        var (image, _, body) = BuildClosureModule(includeFunctionType: false);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 body function {body.Value} exposed function type is not interned.",
            verification.Errors);
    }

    // spec: RMOD-IDENTITY-002(2)
    [Fact]
    public void RmodV6RuleClosedClosureReferencesMustBeInRange()
    {
        var (image, _, _) = BuildClosureModule();
        var invalidEnvironment = ModuleTypeId.FromValue(image.Types.Count + 1);
        var invalidBody = new FunctionIndex((uint)image.Functions.Length);
        image = image with
        {
            Closures = [new ClosureDefinition(invalidEnvironment, invalidBody)]
        };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 environment type {invalidEnvironment.Value} is out of range.",
            verification.Errors);
        Assert.Contains(
            $"Closure 0 body function index {invalidBody.Value} is out of range.",
            verification.Errors);
    }

    [Fact]
    public void RmodV6RuleClosedClosureEnvironmentMappingsMustBeUnique()
    {
        var (image, environment, body) = BuildClosureModule();
        image = image with
        {
            Closures =
            [
                new ClosureDefinition(environment, body),
                new ClosureDefinition(environment, body)
            ]
        };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 1 duplicates environment type {environment.Value}.",
            verification.Errors);
    }

    [Fact]
    public void RmodV6RuleClosedClosureEnvironmentsRequireLayouts()
    {
        var (image, environment, _) = BuildClosureModule(layoutKind: null);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 environment type {environment.Value} has no type layout.",
            verification.Errors);
    }

    // spec: VM-LAYOUT-010(1)
    [Fact]
    public void RmodV6RuleClosedClosureEnvironmentsRequireHeapObjectLayouts()
    {
        var (image, environment, _) = BuildClosureModule(ModuleLayoutKind.Struct);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 environment type {environment.Value} must use a HeapObject layout, not Struct.",
            verification.Errors);
    }

    // spec: VM-LAYOUT-010(2)
    [Fact]
    public void RmodV6RuleClosedClosureBodiesRequireHiddenEnvironmentArguments()
    {
        var (image, _, body) = BuildClosureModule(includeEnvironmentArgument: false);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 body function {body.Value} has no hidden environment argument.",
            verification.Errors);
        Assert.Contains(
            $"Closure 0 body function {body.Value} has no first signature parameter for its " +
            "closed environment type.",
            verification.Errors);
    }

    // spec: VM-LAYOUT-010(2)
    [Fact]
    public void RmodV6RuleClosedClosureBodySignaturesStartWithTheirEnvironmentType()
    {
        var (image, environment, body) = BuildClosureModule(
            useMismatchedEnvironmentParameter: true);

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            $"Closure 0 body function {body.Value} first signature parameter does not name " +
            $"its closed environment type {environment.Value}.",
            verification.Errors);
    }

    // spec: OPCODE-005(2)
    [Fact]
    public void RmodV6RuleFunctionIndexesMustFitTheCallAndEntryAbi()
    {
        var valid = BuildModule([(byte)OpCode.Return, 0, 0], registerCount: 1);
        var function = valid.Functions[0];
        var image = valid with
        {
            Functions = Enumerable.Repeat(function, ushort.MaxValue + 2).ToImmutableArray()
        };

        var verification = ModuleVerifier.Verify(image);

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "RMOD supports at most 65536 addressable functions",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RmodV6RuleConstructorsRequireTypeOwners()
    {
        var identity = new ModuleIdentity("fragment.constructor-owner");
        var builder = new ModuleBuilder(identity);
        var voidType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void);
        builder.InternType(voidType);
        builder.AddImport(new ModuleImport.Callable(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "constructor",
                SymbolDeclarationKind.Constructor,
                0),
            [],
            new FunctionSignature(
                [],
                new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    voidType,
                    ModuleNullability.NonNullable)))));

        var verification = ModuleVerifier.Verify(builder.Build());

        Assert.Contains(
            verification.Errors,
            error => error.Contains(
                "constructor has a namespace owner",
                StringComparison.Ordinal));
    }

    // spec: VM-VER-021(2)
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ProviderCreateChecksExactRegisterTypes(int wrongOperand)
    {
        static ModuleTypeReference BuiltIn(ModuleBuiltInType kind) =>
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(kind), ModuleNullability.NonNullable));
        ValueSlotDescriptor[] slots =
        [
            new(CompilerValueKind.Reference, BuiltIn(ModuleBuiltInType.Object), ValueSlotRole.Ordinary),
            new(CompilerValueKind.Reference,
                new ModuleTypeReference.Array(BuiltIn(ModuleBuiltInType.String), ModuleNullability.NonNullable), ValueSlotRole.Ordinary),
            new(CompilerValueKind.I32, BuiltIn(ModuleBuiltInType.Int32), ValueSlotRole.Ordinary),
        ];
        if (wrongOperand >= 0)
            slots[wrongOperand] = slots[wrongOperand] with { SemanticType = BuiltIn(ModuleBuiltInType.String) };
        var image = BuildModule([(byte)OpCode.ProviderCreate, 0, 0, 1, 0, 2, 0, (byte)OpCode.Return, 2, 0],
            3, [.. slots]);
        var result = ModuleVerifier.Verify(image);
        Assert.Equal(wrongOperand >= 0, result.Errors.Any(error => error.Contains(
            "requires an ordinary object, string array and integer", StringComparison.Ordinal)));
    }

    // VM-FIBER-006(4), VM-VER-015(10): settlement requires its own capability descriptor.
    [Theory]
    [InlineData(OpCode.FiberPending)]
    [InlineData(OpCode.FiberClaim)]
    [InlineData(OpCode.FiberFulfill)]
    [InlineData(OpCode.FiberReject)]
    [InlineData(OpCode.FiberForwardFault)]
    public void DeferredTaskChecksSettlementDescriptor(OpCode operation)
    {
        static ValueSlotDescriptor Slot(CompilerValueKind carrier, ModuleBuiltInType type,
            ModuleNullability nullability = ModuleNullability.NonNullable) => new(carrier,
                new ModuleTypeReference.Closed(new(new ModuleTypeIdentity.BuiltIn(type), nullability)), ValueSlotRole.Ordinary);
        var claim = operation == OpCode.FiberClaim;
        byte[] code = operation == OpCode.FiberForwardFault
            ? [(byte)operation, 2, 0, 0, 0, 1, 0, 1, 0, 0, 0, (byte)OpCode.Return, 0, 0]
            : claim ? [(byte)operation, 2, 0, 0, 0, 1, 0, (byte)OpCode.Return, 0, 0]
            : [(byte)operation, 0, 0, 1, 0, (byte)OpCode.Return, 0, 0];
        var id = Slot(CompilerValueKind.I32, ModuleBuiltInType.Int32);
        var result = Slot(CompilerValueKind.Bool, ModuleBuiltInType.Boolean);
        var cap = Slot(CompilerValueKind.Capability, ModuleBuiltInType.Settlement);
        foreach (var operand in new[] { cap, id, cap with { Role = ValueSlotRole.Transport },
            Slot(CompilerValueKind.Capability, ModuleBuiltInType.Settlement, ModuleNullability.Nullable),
            Slot(CompilerValueKind.Handle, ModuleBuiltInType.Settlement) })
        {
            var verification = ModuleVerifier.Verify(BuildModule(code, 3, [id, operand, result]));
            Assert.Equal(operand != cap, verification.Errors.Any(error => error.Contains("invalid deferred task operands")));
        }
    }

    // VM-VER-015(11). Both modes require an existing THROW code in the issuing module.
    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(0, 0, false)]
    [InlineData(0x8000, 0, false)]
    public void ForwardFaultChecksCodeAndMode(int code, byte mode, bool valid)
    {
        static ValueSlotDescriptor Slot(CompilerValueKind carrier, ModuleBuiltInType type) => new(carrier,
            new ModuleTypeReference.Closed(new(new ModuleTypeIdentity.BuiltIn(type), ModuleNullability.NonNullable)),
            ValueSlotRole.Ordinary);
        var image = BuildModule([(byte)OpCode.FiberForwardFault, 0, 0, 1, 0, 2, 0, (byte)code, (byte)(code >> 8),
            mode, 0, (byte)OpCode.Return, 1, 0], 3, [Slot(CompilerValueKind.Bool, ModuleBuiltInType.Boolean),
                Slot(CompilerValueKind.I32, ModuleBuiltInType.Int32), Slot(CompilerValueKind.Capability, ModuleBuiltInType.Settlement)]);
        Assert.Equal(!valid, ModuleVerifier.Verify(image).Errors.Any(e => e.Contains("invalid FIBER_FORWARD_FAULT mode or error code")));
    }

    // VM-FIBER-006(3): a generic handle or a task id in a transport slot is insufficient.
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ReactionChecksFiberAndWorkerDescriptors(int invalidOperand)
    {
        static ClosedModuleTypeUse BuiltIn(ModuleBuiltInType kind) =>
            new(new ModuleTypeIdentity.BuiltIn(kind), ModuleNullability.NonNullable);
        var id = new ValueSlotDescriptor(CompilerValueKind.I32,
            new ModuleTypeReference.Closed(BuiltIn(ModuleBuiltInType.Int32)), ValueSlotRole.Ordinary);
        var worker = new ModuleTypeIdentity.Function(BuiltIn(ModuleBuiltInType.Void), []);
        ValueSlotDescriptor[] slots = [id, id, new(CompilerValueKind.Handle,
            new ModuleTypeReference.Closed(new(worker, ModuleNullability.NonNullable)), ValueSlotRole.Ordinary)];
        if (invalidOperand == 2)
            slots[2] = slots[2] with { SemanticType = new ModuleTypeReference.Closed(BuiltIn(ModuleBuiltInType.Handle)) };
        else if (invalidOperand >= 0)
            slots[invalidOperand] = id with { Role = ValueSlotRole.Transport };
        var image = BuildModule([(byte)OpCode.FiberReact, 0, 0, 1, 0, 2, 0, (byte)OpCode.Return, 0, 0], 3, [.. slots]);
        var result = ModuleVerifier.Verify(image);
        Assert.Equal(invalidOperand >= 0, result.Errors.Any(error => error.Contains("FIBER_REACT requires")));
    }

    // spec: INTRINSIC-002(6), VM-VER-009(3), VM-CONF-005(2)
    [Fact]
    public void AnOrdinaryModuleMayCallEachIntrinsicAndItsDeclaredRegistersAreChecked()
    {
        ModuleTypeReference i32 = BuiltIn(ModuleBuiltInType.Int32);
        var other = new ValueSlotDescriptor(CompilerValueKind.Capability, i32, ValueSlotRole.Ordinary);
        var transport = new ValueSlotDescriptor(CompilerValueKind.Handle, BuiltIn(ModuleBuiltInType.Handle), ValueSlotRole.Transport);
        foreach (var intrinsic in Enum.GetValues<IntrinsicId>().Where(static id => IntrinsicCatalog.RegisterSignature(id).Length != 0))
        {
            var signature = IntrinsicCatalog.RegisterSignature(intrinsic);
            Assert.True(IntrinsicCatalog.TryGet(intrinsic, out var abi));
            Assert.Equal(abi.RuntimeArity + 1, signature.Length);
            var valid = signature.Select(letter => new ValueSlotDescriptor(letter switch
            {
                'i' => CompilerValueKind.I32,
                'u' => CompilerValueKind.U8,
                'f' => CompilerValueKind.F32,
                'l' => CompilerValueKind.I64,
                'b' => CompilerValueKind.Bool,
                'd' => CompilerValueKind.F64,
                'c' => CompilerValueKind.Capability,
                't' => CompilerValueKind.TypeWitness,
                _ => CompilerValueKind.Reference
            }, i32, ValueSlotRole.Ordinary)).ToImmutableArray();
            Assert.Empty(Refusals(valid));
            Assert.Empty(Refusals([.. signature.Select(_ => transport)]));
            Assert.Equal(signature.Count(static letter => letter is not ('-' or '*')), Refusals(default).Length);
            for (var register = 0; register < signature.Length; register++)
            {
                if (signature[register] is '-' or '*') continue;
                Assert.Single(Refusals(valid.SetItem(register, signature[register] == 'c' ? other with { Kind = CompilerValueKind.TypeWitness } : other)));
                Assert.Single(Refusals(valid.SetItem(register, transport with { Role = ValueSlotRole.GenericAbi })));
                var handle = transport with { Role = ValueSlotRole.Ordinary };
                Assert.Equal(valid[register].Kind == CompilerValueKind.Reference, Refusals(valid.SetItem(register, handle)).Length == 0);
            }

            string[] Refusals(ImmutableArray<ValueSlotDescriptor> registers) =>
                [.. ModuleVerifier.Verify(BuildModule(
                        [(byte)OpCode.CallIntrinsic, (byte)intrinsic, (byte)((ushort)intrinsic >> 8), abi.RuntimeArity, 0, (byte)OpCode.Return, 0, 0],
                        (uint)signature.Length, registers))
                    .Errors.Where(error => error.Contains($"intrinsic {intrinsic} ", StringComparison.Ordinal))];
        }

        static ModuleTypeReference BuiltIn(ModuleBuiltInType kind) =>
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(kind), ModuleNullability.NonNullable));
    }

    // spec: INTRINSIC-008(1)
    [Fact]
    public void ProviderCreateIsRefusedAsAnIntrinsicCall()
    {
        var image = BuildModule([(byte)OpCode.CallIntrinsic, (byte)IntrinsicId.ProviderCreate, 0, 2, 0, (byte)OpCode.Return, 0, 0], 3);
        Assert.Contains(ModuleVerifier.Verify(image).Errors,
            error => error.Contains("must be lowered to the PROVIDER_CREATE opcode", StringComparison.Ordinal));
    }

    private static ModuleImage BuildModule(
        byte[] code,
        uint registerCount,
        ImmutableArray<ValueSlotDescriptor> registers = default,
        uint localCount = 0,
        uint localMemorySize = 0,
        ImmutableArray<LocalStorage> localStorage = default,
        ImmutableArray<BodyPatchSite> patches = default,
        ImmutableArray<ExceptionHandler> handlers = default,
        ImmutableArray<ValueSlotDescriptor> locals = default,
        bool internI32Type = false)
    {
        var identity = new ModuleIdentity("fragment.verify");
        var builder = new ModuleBuilder(identity);
        var i32 = new ModuleTypeReference.Closed(
            new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.NonNullable));
        var function = new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], i32),
            new FunctionBodyImage(
                new FunctionFrame(
                    registerCount,
                    localCount,
                    0,
                    localMemorySize,
                    0,
                    registers.IsDefault ? [] : registers,
                    locals.IsDefault ? [] : locals,
                    localStorage.IsDefault ? [] : localStorage,
                    []),
                ImmutableArray.Create(code),
                [],
                handlers.IsDefault ? [] : handlers,
                [],
                patches.IsDefault ? [] : patches,
                []));
        if (internI32Type)
            builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        builder.AddFunction(function);
        return builder.Build();
    }

    private static FunctionIndex AddReturnFunction(
        ModuleBuilder builder,
        ModuleIdentity identity,
        string name)
    {
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        builder.InternType(i32Identity);
        return builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                name,
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], i32),
            new FunctionBodyImage(
                new FunctionFrame(1, 0, 0, 0, 0, [], [], [], []),
                [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
                [],
                [],
                [],
                [],
                [])));
    }

    private static CallableTemplateExportFixture BuildCallableTemplateExportModule()
    {
        var module = new ModuleIdentity("fragment.callable-template-export");
        var builder = new ModuleBuilder(module);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var booleanIdentity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean);
        builder.InternType(i32Identity);
        builder.InternType(booleanIdentity);
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        var boolean = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            booleanIdentity,
            ModuleNullability.NonNullable));
        var identity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
            "convert",
            SymbolDeclarationKind.FreeFunction,
            1);
        var parameters = ImmutableArray.Create(
            new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0));
        var signature = new FunctionSignature([], i32);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(0), 23);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        var template = builder.AddTemplate(new TemplateBody(
            identity,
            signature,
            parameters,
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    0,
                    0,
                    0,
                    0,
                    [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        i32,
                        ValueSlotRole.Ordinary)],
                    [],
                    [],
                    []),
                assembled.Code,
                [],
                [],
                [],
                [],
                [])));
        builder.Contract = new ModuleContract(
            Types: [],
            Callables:
            [
                new ExportedCallable(
                    identity,
                    parameters,
                    signature,
                    new ExportedCallableBody.Template(template))
            ],
            Tokens: []);
        return new CallableTemplateExportFixture(builder.Build(), boolean);
    }

    private sealed record CallableTemplateExportFixture(
        ModuleImage Image,
        ModuleTypeReference Boolean);

    private static TypeTemplateFixture BuildTaskTypeTemplateModule(
        bool duplicateTypeRoot = false)
    {
        var module = new ModuleIdentity("fragment.task-template");
        var builder = new ModuleBuilder(module);
        var @namespace = new ModuleNamespace([]);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var boolIdentity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean);
        var objectIdentity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
        var taskIdentity = new ModuleTypeIdentity.Nominal(
            module,
            @namespace,
            "Task",
            1);
        var awaitableIdentity = new ModuleTypeIdentity.Nominal(
            module,
            @namespace,
            "Awaitable",
            1);
        builder.InternType(i32Identity);
        builder.InternType(boolIdentity);
        builder.InternType(objectIdentity);
        builder.InternType(taskIdentity);
        builder.InternType(awaitableIdentity);

        var i32 = ClosedType(i32Identity);
        var boolean = ClosedType(boolIdentity);
        var @object = ClosedType(objectIdentity);
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        var genericParameters = ImmutableArray.Create(
            new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0));
        var taskUse = new ModuleTypeReference.Constructed(
            taskIdentity,
            [typeParameter],
            ModuleNullability.NonNullable);
        var awaitableUse = new ModuleTypeReference.Constructed(
            awaitableIdentity,
            [typeParameter],
            ModuleNullability.NonNullable);
        var isReadyIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(taskIdentity),
            "isReady",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var getIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(taskIdentity),
            "get",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var awaitableIsReadyIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(awaitableIdentity),
            "isReady",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var awaitableGetIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(awaitableIdentity),
            "get",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var isReadySignature = new FunctionSignature([], boolean);
        var getSignature = new FunctionSignature([], typeParameter);

        var isReadyCode = new BytecodeAssembler();
        isReadyCode.EmitBoolConst(new Register(0), true);
        isReadyCode.EmitReturn(new Register(0));
        builder.AddTemplate(new TemplateBody(
            isReadyIdentity,
            isReadySignature,
            genericParameters,
            TemplateMethodBody(
                isReadyCode.Assemble(),
                new ValueSlotDescriptor(
                    CompilerValueKind.Bool,
                    boolean,
                    ValueSlotRole.Ordinary),
                taskUse)));

        var getCode = new BytecodeAssembler();
        getCode.EmitReturn(new Register(0));
        builder.AddTemplate(new TemplateBody(
            getIdentity,
            getSignature,
            genericParameters,
            TemplateMethodBody(
                getCode.Assemble(),
                new ValueSlotDescriptor(
                    CompilerValueKind.Handle,
                    typeParameter,
                    ValueSlotRole.GenericAbi),
                taskUse)));

        var isReadyRequest = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(isReadyIdentity),
            [typeParameter]));
        var getRequest = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(getIdentity),
            [typeParameter]));
        var typeRoot = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Type(taskIdentity),
            [i32]));
        builder.AddInstantiationRoot(typeRoot);
        if (duplicateTypeRoot)
        {
            builder.AddInstantiationRequest(new InstantiationRequest(
                new TemplateTargetIdentity.Type(taskIdentity),
                [i32]));
        }

        var taskTemplateIndex = builder.AddTypeTemplate(new TypeTemplateDefinition.Class(
            taskIdentity,
            genericParameters,
            @object,
            [awaitableUse],
            new TypeTemplateLayoutRecipe(
                HeaderSize: 4,
                MinimumAlignment: 4,
                Fields:
                [
                    new TypeTemplateField(
                        0,
                        "fiberId",
                        i32,
                        CompilerValueKind.I32,
                        true),
                    new TypeTemplateField(
                        1,
                        "done",
                        boolean,
                        CompilerValueKind.Bool,
                        true),
                    new TypeTemplateField(
                        2,
                        "value",
                        typeParameter,
                        CompilerValueKind.Handle,
                        true)
                ]),
            [
                new TypeTemplateClassMethod(
                    isReadyIdentity,
                    isReadySignature,
                    genericParameters,
                    new TypeTemplateMethodBody.Template(isReadyIdentity)),
                new TypeTemplateClassMethod(
                    getIdentity,
                    getSignature,
                    genericParameters,
                    new TypeTemplateMethodBody.Template(getIdentity))
            ],
            VTable: [],
            InterfaceDispatch:
            [
                new TypeTemplateInterfaceDispatch(
                    awaitableUse,
                    [isReadySignature, getSignature],
                    [
                        new CallableBindingRecipe.Template(isReadyRequest),
                        new CallableBindingRecipe.Template(getRequest)
                    ])
            ],
            ClosureBody: null));
        var awaitableTemplateIndex = builder.AddTypeTemplate(
            new TypeTemplateDefinition.Interface(
                awaitableIdentity,
                genericParameters,
                BaseInterfaces: [],
                Members:
                [
                    new TypeTemplateInterfaceMember(
                        awaitableIsReadyIdentity,
                        genericParameters,
                        isReadySignature,
                        0),
                    new TypeTemplateInterfaceMember(
                        awaitableGetIdentity,
                        genericParameters,
                        getSignature,
                        1)
                ]));

        builder.Contract = new ModuleContract(
            Types:
            [
                new ExportedType(
                    new SymbolIdentity(
                        new SymbolOwnerIdentity.Namespace(module, @namespace),
                        "Task",
                        SymbolDeclarationKind.Type,
                        1),
                    taskIdentity,
                    new ExportedTypeBody.Template(taskTemplateIndex),
                    new ExportedTypeDescriptor(
                        ExportedTypeKind.Class,
                        @object,
                        [awaitableUse],
                        [
                            new ExportedField(
                                "fiberId",
                                i32,
                                CompilerValueKind.I32,
                                true),
                            new ExportedField(
                                "done",
                                boolean,
                                CompilerValueKind.Bool,
                                true),
                            new ExportedField(
                                "value",
                                typeParameter,
                                CompilerValueKind.Handle,
                                true)
                        ],
                        [
                            new ExportedMethod(
                                isReadyIdentity,
                                "isReady",
                                genericParameters,
                                isReadySignature,
                                null,
                                0),
                            new ExportedMethod(
                                getIdentity,
                                "get",
                                genericParameters,
                                getSignature,
                                null,
                                1)
                        ],
                        AliasTarget: null),
                    default,
                    ExportedIntrinsicTypeRole.Task),
                new ExportedType(
                    new SymbolIdentity(
                        new SymbolOwnerIdentity.Namespace(module, @namespace),
                        "Awaitable",
                        SymbolDeclarationKind.Type,
                        1),
                    awaitableIdentity,
                    new ExportedTypeBody.Template(awaitableTemplateIndex),
                    new ExportedTypeDescriptor(
                        ExportedTypeKind.Interface,
                        BaseType: null,
                        Interfaces: [],
                        Fields: [],
                        Methods:
                        [
                            new ExportedMethod(
                                awaitableIsReadyIdentity,
                                "isReady",
                                genericParameters,
                                isReadySignature,
                                null,
                                0),
                            new ExportedMethod(
                                awaitableGetIdentity,
                                "get",
                                genericParameters,
                                getSignature,
                                null,
                                1)
                        ],
                        AliasTarget: null),
                    default,
                    ExportedIntrinsicTypeRole.Awaitable)
            ],
            Callables: [],
            Tokens: []);

        return new TypeTemplateFixture(
            TypeContractFingerprintBuilder.Stamp(builder.Build()),
            checked((int)taskTemplateIndex.Value),
            checked((int)awaitableTemplateIndex.Value),
            isReadyRequest,
            typeRoot);

        static FunctionBodyImage TemplateMethodBody(
            AssembledBytecode assembled,
            ValueSlotDescriptor result,
            ModuleTypeReference receiver) => new(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 1,
                    ArgumentCount: 1,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [result],
                    Locals: [new ValueSlotDescriptor(
                        CompilerValueKind.Reference,
                        receiver,
                        ValueSlotRole.Ordinary)],
                    LocalStorage: [new LocalStorage(
                        LocalStorageKind.Slot,
                        MemoryOffset: 0,
                        MemorySize: 0,
                        ReferenceOffsets: default)],
                    LocalMemoryReferenceOffsets: []),
                assembled.Code,
                [],
                [],
                [],
                [],
                []);

        static ModuleTypeReference.Closed ClosedType(ModuleTypeIdentity identity) =>
            new(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));
    }

    private sealed record TypeTemplateFixture(
        ModuleImage Image,
        int TaskTemplateIndex,
        int AwaitableTemplateIndex,
        InstantiationRequestId IsReadyRequest,
        InstantiationRequestId TypeRootRequest);

    private static ModuleImage BuildReceiverTemplate(
        SymbolDeclarationKind kind,
        uint argumentCount)
    {
        var identity = new ModuleIdentity("fragment.template-receiver-arity");
        var builder = new ModuleBuilder(identity);
        var owner = new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Owner",
            1);
        builder.InternType(owner);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(i32Identity);
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        var receiver = new ModuleTypeReference.Constructed(
            owner,
            [typeParameter],
            ModuleNullability.NonNullable);
        builder.AddTemplate(new TemplateBody(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Type(owner),
                kind == SymbolDeclarationKind.Constructor ? "constructor" : "run",
                kind,
                0),
            new FunctionSignature([], i32),
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 1,
                    ArgumentCount: argumentCount,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        i32,
                        ValueSlotRole.Ordinary)],
                    Locals: [new ValueSlotDescriptor(
                        CompilerValueKind.Reference,
                        receiver,
                        ValueSlotRole.Ordinary)],
                    LocalStorage: [new LocalStorage(
                        LocalStorageKind.Slot,
                        MemoryOffset: 0,
                        MemorySize: 0,
                        ReferenceOffsets: default)],
                    LocalMemoryReferenceOffsets: []),
                Code: [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
                TryRegions: [],
                Handlers: [],
                DebugSpans: [],
                Patches: [],
                Relocations: [])));
        return builder.Build();
    }

    private static (ModuleImage Image, ModuleTypeId Environment, FunctionIndex Body)
        BuildClosureModule(
            ModuleLayoutKind? layoutKind = ModuleLayoutKind.HeapObject,
            bool includeEnvironmentArgument = true,
            bool useMismatchedEnvironmentParameter = false,
            bool includeFunctionType = true)
    {
        var identity = new ModuleIdentity("fragment.closure-metadata");
        var builder = new ModuleBuilder(identity);
        var environmentIdentity = new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "<>lambda00000001",
            0);
        var environment = builder.InternType(environmentIdentity);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(i32Identity);
        if (includeFunctionType)
        {
            builder.InternType(new ModuleTypeIdentity.Function(
                new ClosedModuleTypeUse(i32Identity, ModuleNullability.NonNullable),
                []));
        }
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            i32Identity,
            ModuleNullability.NonNullable));
        var environmentType = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            environmentIdentity,
            ModuleNullability.NonNullable));
        var parameters = includeEnvironmentArgument
            ? ImmutableArray.Create(new ModuleParameterType(
                useMismatchedEnvironmentParameter ? i32 : environmentType,
                ModulePassStyle.Value,
                ModuleMutability.Immutable))
            : ImmutableArray<ModuleParameterType>.Empty;
        var argumentCount = includeEnvironmentArgument ? 1u : 0u;
        var body = builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "<>lambda00000001",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature(parameters, i32),
            new FunctionBodyImage(
                new FunctionFrame(1, argumentCount, argumentCount, 0, 0, [], [], [], []),
                [(byte)OpCode.I32Const, 0, 0, 0, 0, 0, 0, (byte)OpCode.Return, 0, 0],
                [],
                [],
                [],
                [],
                [])));

        if (layoutKind is { } kind)
        {
            builder.AddTypeLayout(environment, new ModuleTypeLayout(
                kind,
                HeaderSize: kind == ModuleLayoutKind.HeapObject ? 4u : 0u,
                Size: 4,
                Alignment: 4,
                Fields: [],
                ReferenceOffsets: []));
        }
        builder.AddClosure(new ClosureDefinition(environment, body));
        return (builder.Build(), environment, body);
    }

    private static ModuleImage BuildPrivateEnumSlotModule(
        ModuleTypeLayout? layout,
        ExportedTypeKind? exportedKind = null)
    {
        var identity = new ModuleIdentity("fragment.private-enum");
        var builder = new ModuleBuilder(identity);
        var enumIdentity = new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Color",
            0);
        var enumType = builder.InternType(enumIdentity);
        var enumReference = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            enumIdentity,
            ModuleNullability.NonNullable));
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], enumReference),
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 0,
                    ArgumentCount: 0,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        enumReference,
                        ValueSlotRole.Ordinary)],
                    Locals: [],
                    LocalStorage: [],
                    LocalMemoryReferenceOffsets: []),
                Code:
                [
                    (byte)OpCode.I32Const, 0, 0, 1, 0, 0, 0,
                    (byte)OpCode.Return, 0, 0
                ],
                TryRegions: [],
                Handlers: [],
                DebugSpans: [],
                Patches: [],
                Relocations: [])));
        if (layout is not null)
            builder.AddTypeLayout(enumType, layout);
        if (exportedKind is { } kind)
        {
            var typeSymbol = new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(identity, new ModuleNamespace([])),
                "Color",
                SymbolDeclarationKind.Type,
                0);
            builder.Contract = new ModuleContract(
                [new ExportedType(
                    typeSymbol,
                    enumIdentity,
                    new ExportedTypeBody.Closed(enumType),
                    new ExportedTypeDescriptor(
                        kind,
                        BaseType: null,
                        Interfaces: [],
                        Fields: [],
                        Methods: [],
                        AliasTarget: null),
                    default)],
                [],
                []);
        }
        return builder.Build();
    }

    private static ValueSlotDescriptor BuiltInSlot(
        CompilerValueKind kind,
        ModuleBuiltInType type) =>
        new(
            kind,
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(type),
                ModuleNullability.NonNullable)),
            ValueSlotRole.Ordinary);
}
