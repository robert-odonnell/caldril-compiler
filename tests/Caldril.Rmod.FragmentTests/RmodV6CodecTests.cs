using System.Buffers;
using System.Buffers.Binary;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Rmod.FragmentTests;

public sealed class RmodV6CodecTests
{
    // spec: VM-LOAD-008(2)
    [Fact]
    public void TypeContractFingerprintMatchesTheNativeEvidenceVector()
    {
        var module = new ModuleIdentity("Test");
        var builder = new ModuleBuilder(module);
        var identity = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace([]),
            "Awaitable",
            1);
        builder.InternType(identity);
        var template = builder.AddTypeTemplate(new TypeTemplateDefinition.Interface(
            identity,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            [],
            []));
        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(
                    new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                    "Awaitable",
                    SymbolDeclarationKind.Type,
                    1),
                identity,
                new ExportedTypeBody.Template(template),
                new ExportedTypeDescriptor(
                    ExportedTypeKind.Interface,
                    null,
                    [],
                    [],
                    [],
                    null),
                default)],
            [],
            []);

        var image = TypeContractFingerprintBuilder.Stamp(builder.Build());
        var exported = Assert.Single(image.Contract.Types);

        Assert.Equal(
            new TypeContractFingerprint(
                0xA823F40BE7B72138UL,
                0x134FDF06762171E4UL,
                0xEC5F74251E17CDCDUL,
                0x4E583D5881B81C04UL),
            exported.ContractFingerprint);
        Assert.Equal(
            exported.ContractFingerprint,
            TypeContractFingerprintBuilder.Rebuild(image, exported));
    }

    [Fact]
    public void EnumLayoutUsesItsExplicitWireTag()
    {
        var identity = new ModuleIdentity("enum.layout.codec");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Color",
            0));
        builder.AddTypeLayout(type, new ModuleTypeLayout(
            ModuleLayoutKind.Enum,
            HeaderSize: 0,
            Size: 4,
            Alignment: 4,
            Fields: [],
            ReferenceOffsets: []));

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        var layout = Assert.Single(decoded.TypeLayouts);
        Assert.Equal(type, layout.Key);
        Assert.Equal(ModuleLayoutKind.Enum, layout.Value.Kind);

        var malformed = output.WrittenSpan.ToArray();
        var classes = FindSection(malformed, RmodSectionKind.Classes);
        var kindOffset = checked(classes.Offset + 4 + 1 + sizeof(uint));
        Assert.Equal(2, malformed[kindOffset]);
        malformed[kindOffset] = 5;
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(malformed));
        Assert.Contains("invalid kind 5", error.Message, StringComparison.Ordinal);

        // A cell carries its marker in the layout itself.
        malformed[kindOffset] = 4;
        Assert.True(Assert.Single(ModuleReader.Read(malformed).TypeLayouts).Value.IsCell);
    }

    // spec: VM-RELOC-008(2), CMP-SHARE-006(2)
    [Fact]
    public void CellLayoutCarriesItsMarkerWithTheRequiredFlags()
    {
        var identity = new ModuleIdentity("cell.layout.codec");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Cell",
            0));
        var int32 = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        builder.AddTypeLayout(type, new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject,
            HeaderSize: 4,
            Size: 8,
            Alignment: 4,
            Fields: [new ModuleFieldLayout(4, 4, 4, IsReference: false, Type: int32)],
            ReferenceOffsets: [],
            IsCell: true));

        Assert.Equal(3, ModuleContentDigest.Serialize(builder.Build())[6]);

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);
        var layout = Assert.Single(decoded.TypeLayouts).Value;
        Assert.Equal(ModuleLayoutKind.HeapObject, layout.Kind);
        Assert.True(layout.IsCell);
        Assert.False(layout.IsRecord);

        // The old flag is forbidden even on a cell.
        var file = output.WrittenSpan.ToArray();
        file[6] |= 4;
        Assert.ThrowsAny<Exception>(() => ModuleReader.Read(file));
    }

    // spec: RMOD-SECTIONS-007(1), RMOD-SECTIONS-007(2)
    [Fact]
    public void RecordLayoutCarriesItsMarkerAndFieldTypes()
    {
        var identity = new ModuleIdentity("record.layout.codec");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(
            identity,
            new ModuleNamespace([]),
            "Point",
            0));
        var int32 = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        builder.AddTypeLayout(type, new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject,
            HeaderSize: 4,
            Size: 12,
            Alignment: 4,
            Fields:
            [
                new ModuleFieldLayout(4, 4, 4, IsReference: false, Type: int32),
                new ModuleFieldLayout(8, 4, 4, IsReference: false, Type: int32)
            ],
            ReferenceOffsets: [],
            IsRecord: true));

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        var layout = Assert.Single(decoded.TypeLayouts).Value;
        Assert.Equal(ModuleLayoutKind.HeapObject, layout.Kind);
        Assert.True(layout.IsRecord);
        Assert.All(layout.Fields, field => Assert.Equal(int32, field.Type));
    }

    // spec: RMOD-SECTIONS-007(7), VM-CAP-002
    [Fact]
    public void LookupFieldsRequireVerifiedStorageAndPermission()
    {
        var identity = new ModuleIdentity("lookup.layout.codec");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(identity, new ModuleNamespace([]), "Row", 0));
        var text = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String));
        var word = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var field = new ModuleFieldLayout(4, 4, 4, true, Type: text, OutputName: "item",
            OutputPresence: (1, int.MinValue), LookupOnly: true);
        var bit = new ModuleFieldLayout(8, 4, 4, false, Type: word);
        var layout = new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 12, 4, [field, bit], [4],
            Access: LayoutAccess.Read | LayoutAccess.Has);
        builder.AddTypeLayout(type, layout);
        var image = builder.Build();
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var actual = Assert.Single(ModuleReader.Read(output.WrittenMemory).TypeLayouts).Value;
        Assert.Equal(layout.Access, actual.Access);
        Assert.Equal(field, actual.Fields[0]);

        void Refused(ModuleTypeLayout broken) =>
            Assert.NotEmpty(ModuleVerifier.Verify(image with { TypeLayouts = image.TypeLayouts.SetItem(type, broken) }).Errors);
        Refused(layout with { Access = LayoutAccess.None });
        Refused(layout with { Access = LayoutAccess.ObjectPrototype });
        Refused(layout with { Fields = [field with { OutputPresence = (1, 3) }, bit] });
        Refused(layout with { Fields = [field with { OutputPresence = (2, 1) }, bit] });
        Refused(layout with { Fields = [field with { Type = word }, bit] });
        Refused(layout with { Fields = [field with { IsReference = false, IsCapability = true }, bit] });
        Refused(layout with { ReferenceOffsets = [] });
    }

    // spec: RMOD-SECTIONS-007, INTRINSIC-015
    [Fact]
    public void OptionalWritesRequireOwnerPermissionAndExactStorage()
    {
        var identity = new ModuleIdentity("write.layout.codec");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(identity, new ModuleNamespace([]), "Row", 0));
        var any = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object));
        var text = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        var str = builder.InternType(text);
        var array = builder.InternType(new ModuleTypeIdentity.Array(new(text, ModuleNullability.NonNullable)));
        var word = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var field = new ModuleFieldLayout(4, 4, 4, true, Type: any, OutputName: "item",
            OutputPresence: (1, 1), LookupOnly: true, WritePrefix: 1);
        var bit = new ModuleFieldLayout(8, 4, 4, false, Type: word);
        var order = new ModuleFieldLayout(12, 4, 4, true, Type: array);
        var layout = new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 16, 4, [field, bit, order], [4, 12],
            OutputOrder: 2, Access: LayoutAccess.Write);
        builder.AddTypeLayout(type, layout);
        var image = builder.Build();
        var actual = Assert.Single(ModuleReader.Read(ModuleContentDigest.Serialize(image)).TypeLayouts).Value;
        Assert.Equal(field, actual.Fields[0]);
        Assert.Equal(LayoutAccess.Write, actual.Access);

        void Refused(ModuleTypeLayout broken) =>
            Assert.NotEmpty(ModuleVerifier.Verify(image with { TypeLayouts = image.TypeLayouts.SetItem(type, broken) }).Errors);
        Refused(layout with { Access = LayoutAccess.Read });
        Refused(layout with { Fields = [field with { WritePrefix = 0 }, bit, order] });
        Refused(layout with { Fields = [field with { WritePrefix = 2 }, bit, order] });
        Refused(layout with { Fields = [field with { Type = str }, bit, order] });
        Refused(layout with { Fields = [field with { OutputPresence = null }, bit, order] });
        Refused(layout with { OutputOrder = 0 });
        Refused(layout with { OutputOrder = null });
        Refused(layout with { ReferenceOffsets = [4] });
    }

    [Fact]
    public void DispatchRoundTripsOrdinaryCallableImportTargets()
    {
        var module = new ModuleIdentity("dispatch.consumer");
        var provider = new ModuleIdentity("dispatch.provider");
        var builder = new ModuleBuilder(module);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), provider));
        var @namespace = new ModuleNamespace(["Api"]);
        var baseIdentity = new ModuleTypeIdentity.Nominal(
            provider,
            @namespace,
            "Base",
            0);
        var classIdentity = new ModuleTypeIdentity.Nominal(
            module,
            @namespace,
            "Derived",
            0);
        var baseType = builder.InternType(baseIdentity);
        var classType = builder.InternType(classIdentity);
        var i32 = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
            ModuleNullability.Oblivious));
        builder.InternType(i32.Type.Identity);
        var baseExportIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(provider, @namespace),
            "Base",
            SymbolDeclarationKind.Type,
            0);
        builder.AddImport(new ModuleImport.Type(
            baseExportIdentity,
            baseIdentity,
            new TypeContractFingerprint(1, 2, 3, 4)));
        var methodIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(baseIdentity),
            "value",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var callableImport = builder.AddImport(new ModuleImport.Callable(
            methodIdentity,
            [],
            new FunctionSignature([], i32)));
        builder.AddDispatchTable(new ModuleClassDispatchTable(
            classType,
            baseType,
            [new FunctionSignature([], i32)],
            [new ModuleDispatchTarget.Imported(callableImport)],
            []));

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        var target = Assert.IsType<ModuleDispatchTarget.Imported>(
            Assert.Single(Assert.Single(decoded.DispatchTables).Value.VTable));
        Assert.Equal(callableImport, target.Import);
    }

    [Fact]
    public void ModuleReaderRoundTripsImportsTokensAndModuleContract()
    {
        var original = BuildContractModule();
        var output = new ArrayBufferWriter<byte>();

        RmodV6Writer.Write(original, output);
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        Assert.True(envelope.TryGetSection(RmodSectionKind.Imports, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.Tokens, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.Exports, out _));
        Assert.Collection(
            decoded.Imports,
            import =>
            {
                var callable = Assert.IsType<ModuleImport.Callable>(import);
                Assert.Equal("map", callable.TargetIdentity.Name);
                var generic = Assert.Single(callable.ExpectedParameters);
                Assert.Equal(GenericParameterOwnerKind.Function, generic.OwnerKind);
                var parameter = Assert.Single(callable.ExpectedSignature.Parameters);
                var parameterType = Assert.IsType<ModuleTypeReference.Array>(parameter.Type);
                Assert.IsType<ModuleTypeReference.GenericParameter>(parameterType.Element);
            },
            import =>
            {
                var constructor = Assert.IsType<ModuleImport.Callable>(import);
                Assert.Equal(SymbolDeclarationKind.Constructor, constructor.TargetIdentity.Kind);
                Assert.Equal("constructor", constructor.TargetIdentity.Name);
                var owner = Assert.IsType<SymbolOwnerIdentity.Type>(constructor.TargetIdentity.Owner);
                Assert.Equal("Box", owner.Definition.Name);
                var generic = Assert.Single(constructor.ExpectedParameters);
                Assert.Equal(GenericParameterOwnerKind.Type, generic.OwnerKind);
                Assert.IsType<ModuleTypeReference.GenericParameter>(
                    Assert.Single(constructor.ExpectedSignature.Parameters).Type);
            },
            import =>
            {
                var type = Assert.IsType<ModuleImport.Type>(import);
                Assert.Equal("Service", type.TargetIdentity.Name);
                Assert.Equal(new TypeContractFingerprint(1, 2, 3, 4), type.ExpectedContractFingerprint);
                Assert.Equal("Service", Assert.IsType<ModuleTypeIdentity.Nominal>(type.ExpectedIdentity).Name);
            },
            import =>
            {
                var token = Assert.IsType<ModuleImport.Token>(import);
                Assert.Equal("remoteClock", token.TargetIdentity.Name);
                Assert.Equal(TokenKind.Provision, token.Kind);
                Assert.Equal("Service", Assert.IsType<ModuleTypeIdentity.Nominal>(token.ExpectedServiceType.Identity).Name);
            });

        var definition = Assert.Single(decoded.Tokens.Values);
        Assert.Equal("clock", definition.Identity.Name);
        Assert.Equal(TokenKind.Provision, definition.Kind);   // spec: RMOD-SECTIONS-010(1)
        var exportedType = Assert.Single(decoded.Contract.Types);
        Assert.Equal("Widget", exportedType.Type.Name);
        Assert.Equal(ExportedIntrinsicTypeRole.Task, exportedType.IntrinsicRole);
        Assert.Equal(
            TypeContractFingerprintBuilder.Rebuild(decoded, exportedType),
            exportedType.ContractFingerprint);
        Assert.IsType<ModuleTypeReference.Closed>(exportedType.Descriptor.BaseType);
        var exportedInterface = Assert.Single(exportedType.Descriptor.Interfaces);
        var constructedInterface = Assert.IsType<ModuleTypeReference.Constructed>(exportedInterface);
        Assert.Equal("Box", Assert.IsType<ModuleTypeIdentity.Nominal>(constructedInterface.Definition).Name);
        Assert.IsType<ModuleTypeReference.GenericParameter>(Assert.Single(constructedInterface.Arguments));
        var field = Assert.Single(exportedType.Descriptor.Fields);
        Assert.Equal("value", field.Name);
        Assert.True(field.IsMutable);
        Assert.IsType<ModuleTypeReference.GenericParameter>(field.Type);
        var method = Assert.Single(
            exportedType.Descriptor.Methods,
            static candidate => candidate.Identity.Kind == SymbolDeclarationKind.InstanceMethod);
        Assert.Equal("convert", method.Name);
        Assert.Equal(2U, method.VirtualSlot);
        Assert.Null(method.InterfaceSlot);
        Assert.IsType<ModuleTypeReference.Function>(
            Assert.Single(method.Signature.Parameters).Type);
        var constructor = Assert.Single(
            exportedType.Descriptor.Methods,
            static candidate => candidate.Identity.Kind == SymbolDeclarationKind.Constructor);
        Assert.Equal("constructor", constructor.Name);
        var constructorOwner = Assert.IsType<SymbolOwnerIdentity.Type>(constructor.Identity.Owner);
        Assert.Equal(exportedType.Type, constructorOwner.Definition);
        var constructorParameter = Assert.Single(constructor.Parameters);
        Assert.Equal(GenericParameterOwnerKind.Type, constructorParameter.OwnerKind);
        Assert.IsType<ModuleTypeReference.GenericParameter>(
            Assert.Single(constructor.Signature.Parameters).Type);
        var constructorResult = Assert.IsType<ModuleTypeReference.Closed>(
            constructor.Signature.ReturnType);
        Assert.Equal(
            ModuleBuiltInType.Void,
            Assert.IsType<ModuleTypeIdentity.BuiltIn>(constructorResult.Type.Identity).Kind);
        var exportedCallable = Assert.Single(decoded.Contract.Callables);
        Assert.Equal("main", exportedCallable.Identity.Name);
        Assert.Equal(0U, Assert.IsType<ExportedCallableBody.Function>(exportedCallable.Body).Index.Value);
        var exportedToken = Assert.Single(decoded.Contract.Tokens);
        Assert.Equal(new ModuleTokenId(1), exportedToken.Token);
        Assert.Equal(definition.Identity, exportedToken.Identity);

        var reencoded = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(decoded, reencoded);
        Assert.Equal(output.WrittenSpan.ToArray(), reencoded.WrittenSpan.ToArray());
    }

    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void ContractSectionsRejectUnknownSchemasFlagsAndKinds()
    {
        var file = WriteContract();
        var imports = FindSection(file, RmodSectionKind.Imports);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(imports.Offset), 3);
        var schemaError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("IMPORTS schema version 3", schemaError.Message, StringComparison.Ordinal);

        file = WriteContract();
        var exports = FindSection(file, RmodSectionKind.Exports);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(exports.Offset), 1);
        var legacyExportsError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("EXPORTS schema version 1", legacyExportsError.Message, StringComparison.Ordinal);

        file = WriteContract();
        var tokens = FindSection(file, RmodSectionKind.Tokens);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(tokens.Offset + sizeof(ushort)), 1);
        var flagsError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("TOKENS contains unknown section flags", flagsError.Message, StringComparison.Ordinal);

        // spec: RMOD-SECTIONS-010(1). The row ends with its declaration kind.
        foreach (var (offset, value, message) in new (int, byte, string)[]
        {
            (0, 4, "TOKENS schema version 4"),
            (0, 1, "TOKENS requires explicit kinds"),
            (0, 3, "TOKENS schema version 3"),
            (tokens.Size - 1, 0, "unknown token kind"),
            (tokens.Size - 1, 3, "unknown token kind"),
            (tokens.Size - 1, byte.MaxValue, "unknown token kind"),
        })
        {
            file = WriteContract();
            file[tokens.Offset + offset] = value;
            var tokenError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
            Assert.Contains(message, tokenError.Message, StringComparison.Ordinal);
        }

        file = WriteContract();
        imports = FindSection(file, RmodSectionKind.Imports);
        file[imports.Offset + sizeof(ushort) * 2 + 1] = byte.MaxValue;
        var kindError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("invalid kind 255", kindError.Message, StringComparison.Ordinal);

        file = WriteContract();
        exports = FindSection(file, RmodSectionKind.Exports);
        BinaryPrimitives.WriteUInt32LittleEndian(
            file.AsSpan(exports.Offset + exports.Size - 9),
            1);
        var indexError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("token index 1 is out of range", indexError.Message, StringComparison.Ordinal);

        file = WriteContract();
        exports = FindSection(file, RmodSectionKind.Exports);
        file[exports.Offset + exports.Size - 1] = (byte)ModuleNullability.Nullable;
        var contractError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("service type does not match", contractError.Message, StringComparison.Ordinal);
    }

    // spec: VM-LOAD-009(1)
    [Fact]
    public void ContractRejectsInvalidAndDuplicateIntrinsicTypeRoles()
    {
        var image = BuildContractModule();
        var exported = Assert.Single(image.Contract.Types);
        var invalid = image with
        {
            Contract = image.Contract with
            {
                Types = [exported with
                {
                    IntrinsicRole = (ExportedIntrinsicTypeRole)byte.MaxValue
                }]
            }
        };
        var invalidVerification = ModuleVerifier.Verify(invalid);
        Assert.Contains(
            invalidVerification.Errors,
            static error => error.Contains("invalid intrinsic type role", StringComparison.Ordinal));

        var duplicate = image with
        {
            Contract = image.Contract with { Types = [exported, exported] }
        };
        var duplicateVerification = ModuleVerifier.Verify(duplicate);
        Assert.Contains(
            duplicateVerification.Errors,
            static error => error.Contains("duplicates intrinsic type role", StringComparison.Ordinal));
    }

    [Fact]
    public void ModuleReaderRoundTripsNestedTypesAndOrdinaryFunctionBody()
    {
        var module = new ModuleIdentity("reader.roundtrip");
        var dependency = new ModuleIdentity("reader.dependency");
        var builder = new ModuleBuilder(module);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("caldril.prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), dependency));

        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var nominal = new ModuleTypeIdentity.Nominal(
            dependency,
            new ModuleNamespace(["Collections"]),
            "Box",
            1);
        var constructed = new ModuleTypeIdentity.Constructed(
            nominal,
            [new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable)]);
        var array = new ModuleTypeIdentity.Array(
            new ClosedModuleTypeUse(constructed, ModuleNullability.Nullable));
        builder.InternType(i32);
        builder.InternType(nominal);
        builder.InternType(constructed);
        builder.InternType(array);
        var document = builder.InternString("answer.caldril");

        var i32Reference = Closed(i32);
        var arrayReference = Closed(array);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(0), 42);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        var handlerOffset = assembled.InstructionOffsets[1];
        var original = new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
                "answer",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature(
                [new ModuleParameterType(
                    arrayReference,
                    ModulePassStyle.Value,
                    ModuleMutability.Immutable)],
                i32Reference),
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    1,
                    1,
                    0,
                    0,
                    [Slot(CompilerValueKind.I32, i32Reference)],
                    [Slot(CompilerValueKind.Reference, arrayReference)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                assembled.Code,
                [new TryRegion(
                    assembled.InstructionOffsets[0],
                    handlerOffset,
                    new TableRange(0, 1))],
                [new ExceptionHandler(ExceptionHandlerKind.Finally, handlerOffset, null)],
                [new PcSpan(
                    assembled.InstructionOffsets[0],
                    new InstructionOffset((uint)assembled.Code.Length),
                    new DebugSourceSpan(document, 10, 6))],
                [],
                []));
        builder.AddFunction(original);

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        Assert.Equal(module, decoded.Identity);
        Assert.Collection(
            decoded.References,
            reference => Assert.Equal("caldril.prelude", reference.Identity.Value),
            reference => Assert.Equal(dependency, reference.Identity));
        Assert.Equal(4, decoded.Types.Count);
        var decodedArray = Assert.IsType<ModuleTypeIdentity.Array>(
            decoded.Types[new ModuleTypeId(4)]);
        var decodedConstructed = Assert.IsType<ModuleTypeIdentity.Constructed>(
            decodedArray.Element.Identity);
        Assert.Equal(ModuleNullability.Nullable, decodedArray.Element.Nullability);
        Assert.Equal("Box", Assert.IsType<ModuleTypeIdentity.Nominal>(decodedConstructed.Definition).Name);

        var function = Assert.Single(decoded.Functions);
        Assert.Equal("answer", function.Identity.Name);
        Assert.Equal(SymbolDeclarationKind.FreeFunction, function.Identity.Kind);
        Assert.Equal(0U, function.Identity.DeclaredGenericArity);
        var owner = Assert.IsType<SymbolOwnerIdentity.Namespace>(function.Identity.Owner);
        Assert.Equal(module, owner.Module);
        Assert.Equal(["Api"], owner.Path.Segments.ToArray());
        Assert.Equal(original.Body.Code.ToArray(), function.Body.Code.ToArray());
        Assert.Equal(original.Body.TryRegions.ToArray(), function.Body.TryRegions.ToArray());
        Assert.Equal(original.Body.Handlers.ToArray(), function.Body.Handlers.ToArray());
        Assert.Equal(original.Body.DebugSpans.ToArray(), function.Body.DebugSpans.ToArray());
        Assert.Equal(original.Body.Frame.Registers[0], function.Body.Frame.Registers[0]);
        var decodedLocal = Assert.Single(function.Body.Frame.Locals);
        Assert.Equal(CompilerValueKind.Reference, decodedLocal.Kind);
        Assert.Equal(ValueSlotRole.Ordinary, decodedLocal.Role);
        var decodedLocalType = Assert.IsType<ModuleTypeReference.Closed>(decodedLocal.SemanticType);
        Assert.Equal(ModuleNullability.NonNullable, decodedLocalType.Type.Nullability);
        Assert.IsType<ModuleTypeIdentity.Array>(decodedLocalType.Type.Identity);
        Assert.Equal(original.Body.Frame.LocalStorage.ToArray(), function.Body.Frame.LocalStorage.ToArray());
        var parameter = Assert.Single(function.Signature.Parameters);
        var parameterType = Assert.IsType<ModuleTypeReference.Closed>(parameter.Type);
        Assert.IsType<ModuleTypeIdentity.Array>(parameterType.Type.Identity);
        Assert.Equal(ModulePassStyle.Value, parameter.Passing);
        Assert.Equal(ModuleMutability.Immutable, parameter.Mutability);
        Assert.Equal(i32Reference, function.Signature.ReturnType);

        var reencoded = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(decoded, reencoded);
        Assert.Equal(output.WrittenSpan.ToArray(), reencoded.WrittenSpan.ToArray());
    }

    [Fact]
    public void ModuleReaderRoundTripsTransportSlotRole()
    {
        var module = new ModuleIdentity("transport.roundtrip");
        var builder = new ModuleBuilder(module);
        var handleIdentity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Handle);
        builder.InternType(handleIdentity);
        var handle = Closed(handleIdentity);
        var code = new BytecodeAssembler();
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                "transport",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], handle),
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    0,
                    0,
                    0,
                    0,
                    [new ValueSlotDescriptor(
                        CompilerValueKind.Handle,
                        handle,
                        ValueSlotRole.Transport)],
                    [],
                    [],
                    []),
                assembled.Code,
                [],
                [],
                [],
                [],
                [])));

        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        var slot = Assert.Single(Assert.Single(decoded.Functions).Body.Frame.Registers);
        Assert.Equal(CompilerValueKind.Handle, slot.Kind);
        Assert.Equal(ValueSlotRole.Transport, slot.Role);
        Assert.Equal(handle, slot.SemanticType);

        var reencoded = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(decoded, reencoded);
        Assert.Equal(output.WrittenSpan.ToArray(), reencoded.WrittenSpan.ToArray());
    }

    [Fact]
    public void ModuleReaderRoundTripsPhysicalReceiversForFunctionsAndTemplates()
    {
        var original = BuildReceiverArityModule();
        var output = new ArrayBufferWriter<byte>();

        RmodV6Writer.Write(original, output);
        var decoded = ModuleReader.Read(output.WrittenMemory);

        var constructor = Assert.Single(decoded.Functions);
        Assert.Equal(SymbolDeclarationKind.Constructor, constructor.Identity.Kind);
        Assert.Empty(constructor.Signature.Parameters);
        Assert.Equal(1U, constructor.Body.Frame.ArgumentCount);
        var template = Assert.Single(decoded.Templates);
        Assert.Equal(SymbolDeclarationKind.InstanceMethod, template.Identity.Kind);
        Assert.Empty(template.Signature.Parameters);
        Assert.Equal(1U, template.Body.Frame.ArgumentCount);

        var reencoded = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(decoded, reencoded);
        Assert.Equal(output.WrittenSpan.ToArray(), reencoded.WrittenSpan.ToArray());
    }

    [Theory]
    [InlineData(0U, 1U, "Function 0 signature has 0 named parameters and requires 1 physical arguments")]
    [InlineData(1U, 0U, "Template 0 signature has 0 named parameters and requires 1 physical arguments")]
    public void WriterRejectsReceiverlessPhysicalFrames(
        uint functionArgumentCount,
        uint templateArgumentCount,
        string expected)
    {
        var output = new ArrayBufferWriter<byte>();

        var error = Assert.Throws<InvalidOperationException>(() =>
            RmodV6Writer.Write(
                BuildReceiverArityModule(functionArgumentCount, templateArgumentCount),
                output));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ModuleReaderRoundTripsRichExecutableAndTemplateMetadata()
    {
        var original = BuildRichModule();
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(original, output);
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);

        Assert.True(envelope.TryGetSection(RmodSectionKind.Templates, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.Instantiations, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.Closures, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.Classes, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.VTables, out _));
        Assert.True(envelope.TryGetSection(RmodSectionKind.ITables, out _));

        var decoded = ModuleReader.Read(output.WrittenMemory);
        var function = Assert.Single(decoded.Functions);
        Assert.Equal(CodeOperand.Catalogue(TrapCode.DivByZero), Assert.Single(function.Body.Handlers).CatchCode);
        Assert.Collection(
            function.Body.Patches,
            patch =>
            {
                var constTid = Assert.IsType<BodyPatchSite.ConstTid>(patch);
                Assert.Equal(RuntimeTypeIdPurpose.ExactType, constTid.Purpose);
            },
            patch =>
            {
                var call = Assert.IsType<BodyPatchSite.CallTemplate>(patch);
                Assert.Equal(new InstantiationRequestId(1), call.Request);
            });
        var callable = Assert.IsType<BodyRelocationSite.CallableIndex>(Assert.Single(function.Body.Relocations));
        Assert.IsType<CallableBindingRecipe.Template>(callable.Callable);
        Assert.Equal("service", Assert.Single(decoded.Tokens).Identity.Name);

        Assert.Equal(3, decoded.Templates.Length);
        var template = decoded.Templates[0];
        Assert.Equal("convert", template.Identity.Name);
        Assert.IsType<ModuleTypeReference.GenericParameter>(
            Assert.Single(template.Signature.Parameters).Type);
        Assert.Equal(CodeOperand.Catalogue(TrapCode.InvalidHandle), Assert.Single(template.Body.Handlers).CatchCode);
        Assert.IsType<BodyPatchSite.ConstTid>(Assert.Single(template.Body.Patches));
        Assert.Equal("<>lambda00000002", decoded.Templates[1].Identity.Name);
        Assert.Equal("read", decoded.Templates[2].Identity.Name);

        Assert.Collection(
            decoded.Instantiations.Values,
            request =>
            {
                Assert.IsType<TemplateTargetIdentity.Callable>(request.Template);
                Assert.IsType<ModuleTypeReference.Closed>(Assert.Single(request.TypeArguments));
            },
            request =>
            {
                Assert.IsType<TemplateTargetIdentity.Callable>(request.Template);
                Assert.IsType<ModuleTypeReference.GenericParameter>(
                    Assert.Single(request.TypeArguments));
            },
            request =>
            {
                Assert.IsType<TemplateTargetIdentity.Callable>(request.Template);
                Assert.IsType<ModuleTypeReference.GenericParameter>(
                    Assert.Single(request.TypeArguments));
            });
        Assert.Equal(new InstantiationRequestId(1), Assert.Single(decoded.InstantiationRoots));
        var closure = Assert.Single(decoded.Closures);
        var layout = Assert.Single(decoded.TypeLayouts);
        var dispatch = Assert.Single(decoded.DispatchTables).Value;
        Assert.Equal(closure.EnvironmentType, layout.Key);
        Assert.NotEqual(closure.EnvironmentType, dispatch.ClassType);
        Assert.Single(dispatch.VTable);
        Assert.Single(Assert.Single(dispatch.Interfaces).Methods);
        Assert.Collection(
            decoded.TypeTemplates,
            value =>
            {
                var @class = Assert.IsType<TypeTemplateDefinition.Class>(value);
                Assert.Single(@class.Layout.Fields);
                Assert.Single(@class.VTable);
                Assert.Single(@class.InterfaceDispatch);
                Assert.IsType<CallableBindingRecipe.Template>(@class.ClosureBody);
            },
            value => Assert.Single(Assert.IsType<TypeTemplateDefinition.Interface>(value).Members));
        Assert.IsType<ExportedTypeBody.Template>(Assert.Single(decoded.Contract.Types).Body);
        Assert.IsType<ExportedCallableBody.Template>(Assert.Single(decoded.Contract.Callables).Body);

        var reencoded = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(decoded, reencoded);
        Assert.Equal(output.WrittenSpan.ToArray(), reencoded.WrittenSpan.ToArray());
    }

    // spec: RMOD-SECTIONS-001(1), RMOD-SECTIONS-001(3)
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DecoderRejectsLegacyFunctionSchemas(int schemaVersion)
    {
        var file = WriteFunctionModule();
        var functions = FindSection(file, RmodSectionKind.Functions);
        BinaryPrimitives.WriteUInt16LittleEndian(
            file.AsSpan(functions.Offset),
            checked((ushort)schemaVersion));

        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));

        Assert.Contains(
            $"FUNCTIONS schema version {schemaVersion}",
            error.Message,
            StringComparison.Ordinal);
        Assert.Contains("expected 3", error.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-SECTIONS-001(1), RMOD-ENVELOPE-002(3)
    [Fact]
    public void RichSectionsRejectBadHeadersRootsAndTrailingPayload()
    {
        var file = WriteRichModule();
        var templates = FindSection(file, RmodSectionKind.Templates);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(templates.Offset), 1);
        var legacySchemaError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("TEMPLATES schema version 1", legacySchemaError.Message, StringComparison.Ordinal);

        file = WriteRichModule();
        templates = FindSection(file, RmodSectionKind.Templates);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(templates.Offset), ushort.MaxValue);
        var schemaError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("TEMPLATES schema version 65535", schemaError.Message, StringComparison.Ordinal);

        file = WriteRichModule();
        var instantiations = FindSection(file, RmodSectionKind.Instantiations);
        BinaryPrimitives.WriteUInt32LittleEndian(
            file.AsSpan(instantiations.Offset + instantiations.Size - sizeof(uint)),
            uint.MaxValue);
        var rootError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("root 0 request index", rootError.Message, StringComparison.Ordinal);

        file = WriteRichModule();
        instantiations = FindSection(file, RmodSectionKind.Instantiations);
        file[instantiations.Offset + instantiations.Size - sizeof(uint) - 1] = 0;
        var trailingError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains("trailing payload bytes", trailingError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ModuleReaderRejectsCorruptCompilerSlotsAndBytecode()
    {
        var file = WriteFunctionModule();
        var badSlot = (byte[])file.Clone();
        badSlot[FindFirstRegisterKindOffset(badSlot)] = byte.MaxValue;

        var slotError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(badSlot));
        Assert.Contains("invalid value kind", slotError.Message, StringComparison.Ordinal);

        var badCode = (byte[])file.Clone();
        var code = FindSection(badCode, RmodSectionKind.Code);
        badCode[code.Offset] = byte.MaxValue;

        var codeError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(badCode));
        Assert.Contains("verification", codeError.Message, StringComparison.OrdinalIgnoreCase);
    }

    // spec: RMOD-SECTIONS-001(1)
    // RMOD-ENVELOPE-002(2). The first slot must define a descriptor.
    [Theory]
    [InlineData(new byte[] { 1 }, "Unknown slot descriptor")]
    [InlineData(new byte[] { 128, 0 }, "non-minimal")]
    [InlineData(new byte[] { 128, 128, 128, 128, 16 }, "overflows varu32")]
    public void RejectsInvalidDescriptorIndex(byte[] encoding, string reason)
    {
        var file = WriteFunctionModule();
        encoding.CopyTo(file, FindFirstRegisterKindOffset(file) - 1);
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ModuleReaderRejectsReservedSectionsExplicitly()
    {
        var moduleBytes = WriteFunctionModule();
        var envelope = RmodV6EnvelopeDecoder.Decode(moduleBytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Code, out _));
        var directoryOffset = checked((int)envelope.DirectoryOffset);
        for (var index = 0; index < envelope.Sections.Length; index++)
        {
            if (envelope.Sections[index].Kind != RmodSectionKind.Code)
                continue;
            BinaryPrimitives.WriteUInt32LittleEndian(
                moduleBytes.AsSpan(directoryOffset + index * 12),
                (uint)RmodSectionKind.Debug);
            break;
        }

        var sectionError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(moduleBytes));
        Assert.Contains("reserved", sectionError.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void FunctionsRejectUnknownSchemaAndNonlocalOrGenericOwners()
    {
        var badSchema = WriteFunctionModule();
        var functions = FindSection(badSchema, RmodSectionKind.Functions);
        BinaryPrimitives.WriteUInt16LittleEndian(badSchema.AsSpan(functions.Offset), ushort.MaxValue);
        var schemaError = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(badSchema));
        Assert.Contains("schema version 65535", schemaError.Message, StringComparison.Ordinal);

        var image = FragmentModuleFactory.CreateArithmetic();
        var original = Assert.Single(image.Functions);
        var nonlocalIdentity = original.Identity with
        {
            Owner = new SymbolOwnerIdentity.Namespace(
                new ModuleIdentity("other.module"),
                new ModuleNamespace([]))
        };
        var nonlocal = image with { Functions = [original with { Identity = nonlocalIdentity }] };
        var ownerError = Assert.Throws<InvalidOperationException>(
            () => RmodV6Writer.Write(nonlocal, new ArrayBufferWriter<byte>()));
        Assert.Contains("not 'fragment.arithmetic'", ownerError.Message, StringComparison.Ordinal);

        var genericIdentity = original.Identity with { DeclaredGenericArity = 1 };
        var generic = image with { Functions = [original with { Identity = genericIdentity }] };
        var genericError = Assert.Throws<NotSupportedException>(
            () => RmodV6Writer.Write(generic, new ArrayBufferWriter<byte>()));
        Assert.Contains("generic arity", genericError.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-IDENTITY-001(2), RMOD-IDENTITY-001(3)
    [Fact]
    public void WriterRoundTripsTheCompleteStructuralIdentityGraph()
    {
        var module = new ModuleIdentity("identity.main");
        var dependency = new ModuleIdentity("identity.dependency");
        var builder = new ModuleBuilder(module);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("caldril.prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), dependency));

        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var nominal = new ModuleTypeIdentity.Nominal(
            dependency,
            new ModuleNamespace(["Collections"]),
            "Box",
            1);
        var constructed = new ModuleTypeIdentity.Constructed(
            nominal,
            [new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable)]);
        var array = new ModuleTypeIdentity.Array(
            new ClosedModuleTypeUse(constructed, ModuleNullability.Nullable));
        var function = new ModuleTypeIdentity.Function(
            new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable),
            [new ClosedModuleParameterType(
                new ClosedModuleTypeUse(array, ModuleNullability.Nullable),
                ModulePassStyle.RefMut,
                ModuleMutability.Mutable)]);

        builder.InternType(i32);
        builder.InternType(nominal);
        builder.InternType(constructed);
        builder.InternType(array);
        builder.InternType(function);
        var output = new ArrayBufferWriter<byte>();

        RmodV6Writer.Write(builder.Build(), output);
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);
        var decoded = RmodV6IdentityDecoder.Decode(output.WrittenSpan);

        Assert.Equal(RmodV6Catalog.RequiredFlags, envelope.Flags);
        Assert.Collection(
            decoded.References,
            reference =>
            {
                Assert.Equal(0U, reference.Ordinal);
                Assert.Equal("caldril.prelude", decoded.Strings[checked((int)reference.IdentityStringIndex)]);
            },
            reference =>
            {
                Assert.Equal(1U, reference.Ordinal);
                Assert.Equal("identity.dependency", decoded.Strings[checked((int)reference.IdentityStringIndex)]);
            });
        Assert.Collection(
            decoded.Types,
            type => Assert.Equal(
                ModuleBuiltInType.Int32,
                Assert.IsType<RmodV6TypeRecord.BuiltIn>(type).Kind),
            type =>
            {
                var value = Assert.IsType<RmodV6TypeRecord.Nominal>(type);
                Assert.Equal("identity.dependency", decoded.Strings[checked((int)value.ModuleIdentityStringIndex)]);
                Assert.Equal(
                    "Collections",
                    decoded.Strings[checked((int)Assert.Single(value.NamespaceStringIndexes))]);
                Assert.Equal("Box", decoded.Strings[checked((int)value.NameStringIndex)]);
                Assert.Equal(1U, value.GenericArity);
            },
            type =>
            {
                var value = Assert.IsType<RmodV6TypeRecord.Constructed>(type);
                Assert.Equal(1U, value.DefinitionTypeIndex);
                var argument = Assert.Single(value.Arguments);
                Assert.Equal(0U, argument.TypeIndex);
                Assert.Equal(ModuleNullability.NonNullable, argument.Nullability);
            },
            type =>
            {
                var value = Assert.IsType<RmodV6TypeRecord.Array>(type);
                Assert.Equal(2U, value.Element.TypeIndex);
                Assert.Equal(ModuleNullability.Nullable, value.Element.Nullability);
            },
            type =>
            {
                var value = Assert.IsType<RmodV6TypeRecord.Function>(type);
                Assert.Equal(0U, value.ReturnType.TypeIndex);
                var parameter = Assert.Single(value.Parameters);
                Assert.Equal(3U, parameter.Type.TypeIndex);
                Assert.Equal(ModulePassStyle.RefMut, parameter.Passing);
                Assert.Equal(ModuleMutability.Mutable, parameter.Mutability);
            });
        Assert.Equal("identity.main", decoded.Strings[checked((int)decoded.Runtime.ModuleIdentityStringIndex)]);
        Assert.Equal(0U, decoded.Runtime.Int32TypeIndex);
    }

    // spec: RMOD-IDENTITY-002(1)
    [Fact]
    public void WriterRequiresEveryStructuralComponentInTheTypeTable()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("identity.invalid"));
        builder.InternType(new ModuleTypeIdentity.Array(
            new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.NonNullable)));

        var error = Assert.Throws<InvalidOperationException>(
            () => RmodV6Writer.Write(builder.Build(), new ArrayBufferWriter<byte>()));

        Assert.Contains("absent from the TYPES table", error.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-IDENTITY-002(2)
    [Fact]
    public void DecoderRejectsOutOfRangeForwardTypeReferences()
    {
        var file = WriteMinimalModule();
        var types = FindSection(file, RmodSectionKind.Types);
        // version, count=2, built-in(Int32), array(type index + nullability)
        file[types.Offset + 6] = 9;

        var error = Assert.Throws<InvalidDataException>(
            () => RmodV6IdentityDecoder.Decode(file));

        Assert.Contains("out of range", error.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-ENVELOPE-002(2)
    [Fact]
    public void DecoderRejectsCyclicTypesAndNonMinimalVarUInts()
    {
        var cyclic = WriteMinimalModule();
        var cyclicTypes = FindSection(cyclic, RmodSectionKind.Types);
        // Type 1 is the array record; make its component refer to itself.
        cyclic[cyclicTypes.Offset + 6] = 1;
        var cyclicError = Assert.Throws<InvalidDataException>(
            () => RmodV6IdentityDecoder.Decode(cyclic));
        Assert.Contains("cyclic", cyclicError.Message, StringComparison.Ordinal);

        var nonMinimal = WriteMinimalModule();
        var nonMinimalTypes = FindSection(nonMinimal, RmodSectionKind.Types);
        // Encode type count 2 as 0x82 0x00, consuming the first kind byte as
        // an intentionally redundant high group.
        nonMinimal[nonMinimalTypes.Offset + 2] = 0x82;
        var varUIntError = Assert.Throws<InvalidDataException>(
            () => RmodV6IdentityDecoder.Decode(nonMinimal));
        Assert.Contains("non-minimal varu", varUIntError.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-SECTIONS-001(1), RMOD-ENVELOPE-002(3)
    [Fact]
    public void DecoderRejectsPayloadVersionMismatchAndTrailingBytes()
    {
        var badVersion = WriteMinimalModule();
        var references = FindSection(badVersion, RmodSectionKind.ModuleReferences);
        badVersion[references.Offset] = 2;
        var versionError = Assert.Throws<InvalidDataException>(
            () => RmodV6IdentityDecoder.Decode(badVersion));
        Assert.Contains("schema version 2", versionError.Message, StringComparison.Ordinal);

        var trailing = WriteMinimalModule();
        var runtime = FindSection(trailing, RmodSectionKind.Runtime);
        // Turn has-int32 into absent, leaving the encoded index as forbidden trailing bytes.
        trailing[runtime.Offset + 6] = 0;
        var trailingError = Assert.Throws<InvalidDataException>(
            () => RmodV6IdentityDecoder.Decode(trailing));
        Assert.Contains("trailing payload bytes", trailingError.Message, StringComparison.Ordinal);
    }

    private static byte[] WriteMinimalModule()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("identity.minimal"));
        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(i32);
        builder.InternType(new ModuleTypeIdentity.Array(
            new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable)));
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        return output.WrittenSpan.ToArray();
    }

    private static byte[] WriteContract()
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(BuildContractModule(), output);
        return output.WrittenSpan.ToArray();
    }

    private static ModuleImage BuildContractModule()
    {
        var module = new ModuleIdentity("contract.main");
        var dependency = new ModuleIdentity("contract.dependency");
        var builder = new ModuleBuilder(module);
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("caldril.prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), dependency));

        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var voidType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void);
        var objectType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
        var service = new ModuleTypeIdentity.Nominal(
            dependency,
            new ModuleNamespace(["Api"]),
            "Service",
            0);
        var box = new ModuleTypeIdentity.Nominal(
            dependency,
            new ModuleNamespace(["Collections"]),
            "Box",
            1);
        var widget = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace(["Api"]),
            "Widget",
            1);
        builder.InternType(i32);
        builder.InternType(voidType);
        builder.InternType(objectType);
        builder.InternType(service);
        builder.InternType(box);
        var widgetId = builder.InternType(widget);

        var i32Reference = Closed(i32);
        var serviceUse = new ClosedModuleTypeUse(service, ModuleNullability.NonNullable);
        var functionIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
            "main",
            SymbolDeclarationKind.FreeFunction,
            0);
        var signature = new FunctionSignature([], i32Reference);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(0), 7);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        var functionIndex = builder.AddFunction(new CompiledFunction(
            functionIdentity,
            signature,
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    0,
                    0,
                    0,
                    0,
                    [Slot(CompilerValueKind.I32, i32Reference)],
                    [],
                    [],
                    []),
                assembled.Code,
                [],
                [],
                [],
                [],
                [])));

        var functionParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Function,
            0,
            ModuleNullability.Nullable);
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        builder.AddImport(new ModuleImport.Callable(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(dependency, new ModuleNamespace(["Api"])),
                "map",
                SymbolDeclarationKind.FreeFunction,
                1),
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            new FunctionSignature(
                [new ModuleParameterType(
                    new ModuleTypeReference.Array(functionParameter, ModuleNullability.NonNullable),
                    ModulePassStyle.Ref,
                    ModuleMutability.Mutable)],
                functionParameter)));
        builder.AddImport(new ModuleImport.Callable(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Type(box),
                "constructor",
                SymbolDeclarationKind.Constructor,
                0),
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            new FunctionSignature(
                [new ModuleParameterType(
                    typeParameter,
                    ModulePassStyle.Value,
                    ModuleMutability.Immutable)],
                Closed(voidType))));
        builder.AddImport(new ModuleImport.Type(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(dependency, new ModuleNamespace(["Api"])),
                "Service",
                SymbolDeclarationKind.Type,
                0),
            service,
            new TypeContractFingerprint(1, 2, 3, 4)));
        builder.AddImport(new ModuleImport.Token(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(dependency, new ModuleNamespace(["Services"])),
                "remoteClock",
                SymbolDeclarationKind.Token,
                0),
            serviceUse, TokenKind.Provision));

        var tokenIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Services"])),
            "clock",
            SymbolDeclarationKind.Token,
            0);
        var tokenId = builder.AddToken(new TokenDefinition(tokenIdentity, serviceUse, TokenKind.Provision));
        var methodIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(widget),
            "convert",
            SymbolDeclarationKind.InstanceMethod,
            1);
        var methodFunctionType = new ModuleTypeReference.Function(
            typeParameter,
            [new ModuleParameterType(
                functionParameter,
                ModulePassStyle.Value,
                ModuleMutability.Immutable)],
            ModuleNullability.Nullable);
        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(
                    new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
                    "Widget",
                    SymbolDeclarationKind.Type,
                    1),
                widget,
                new ExportedTypeBody.Closed(widgetId),
                new ExportedTypeDescriptor(
                    ExportedTypeKind.Class,
                    Closed(objectType),
                    [new ModuleTypeReference.Constructed(
                        box,
                        [typeParameter],
                        ModuleNullability.NonNullable)],
                    [new ExportedField("value", typeParameter, CompilerValueKind.Reference, true)],
                    [
                        new ExportedMethod(
                            methodIdentity,
                            "convert",
                            [
                                new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0),
                                new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)
                            ],
                            new FunctionSignature(
                                [new ModuleParameterType(
                                    methodFunctionType,
                                    ModulePassStyle.Value,
                                    ModuleMutability.Immutable)],
                                typeParameter),
                            2,
                            null),
                        new ExportedMethod(
                            new SymbolIdentity(
                                new SymbolOwnerIdentity.Type(widget),
                                "constructor",
                                SymbolDeclarationKind.Constructor,
                                0),
                            "constructor",
                            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
                            new FunctionSignature(
                                [new ModuleParameterType(
                                    typeParameter,
                                    ModulePassStyle.Value,
                                    ModuleMutability.Immutable)],
                                Closed(voidType)),
                            null,
                            null)
                    ],
                    null),
                new TypeContractFingerprint(11, 12, 13, 14),
                ExportedIntrinsicTypeRole.Task)],
            [new ExportedCallable(functionIdentity, [], signature,
                new ExportedCallableBody.Function(functionIndex))],
            [new ExportedToken(tokenIdentity, tokenId, serviceUse, TokenKind.Provision)]);
        return TypeContractFingerprintBuilder.Stamp(builder.Build());
    }

    private static byte[] WriteFunctionModule()
    {
        var module = new ModuleIdentity("reader.corruption");
        var builder = new ModuleBuilder(module);
        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(i32);
        var type = Closed(i32);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(0), 7);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                "main",
                SymbolDeclarationKind.FreeFunction,
                0),
            new FunctionSignature([], type),
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    0,
                    0,
                    0,
                    0,
                    [Slot(CompilerValueKind.I32, type)],
                    [],
                    [],
                    []),
                assembled.Code,
                [],
                [],
                [],
                [],
                [])));
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        return output.WrittenSpan.ToArray();
    }

    private static ModuleImage BuildReceiverArityModule(
        uint functionArgumentCount = 1,
        uint templateArgumentCount = 1)
    {
        var module = new ModuleIdentity("receiver.arity");
        var builder = new ModuleBuilder(module);
        var i32Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var owner = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace([]),
            "Owner",
            0);
        var genericOwner = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace([]),
            "GenericOwner",
            1);
        builder.InternType(i32Identity);
        builder.InternType(owner);
        builder.InternType(genericOwner);
        var i32 = Closed(i32Identity);
        var closedReceiver = Closed(owner);
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        var openReceiver = new ModuleTypeReference.Constructed(
            genericOwner,
            [typeParameter],
            ModuleNullability.NonNullable);
        var code = new BytecodeAssembler();
        code.EmitI32Const(new Register(0), 7);
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();

        builder.AddFunction(new CompiledFunction(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Type(owner),
                "constructor",
                SymbolDeclarationKind.Constructor,
                0),
            new FunctionSignature([], i32),
            ReceiverBody(
                assembled,
                functionArgumentCount,
                new ValueSlotDescriptor(
                    CompilerValueKind.Reference,
                    closedReceiver,
                    ValueSlotRole.Ordinary),
                i32)));
        builder.AddTemplate(new TemplateBody(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Type(genericOwner),
                "read",
                SymbolDeclarationKind.InstanceMethod,
                0),
            new FunctionSignature([], i32),
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            ReceiverBody(
                assembled,
                templateArgumentCount,
                new ValueSlotDescriptor(
                    CompilerValueKind.Reference,
                    openReceiver,
                    ValueSlotRole.Ordinary),
                i32)));
        return builder.Build();

        static FunctionBodyImage ReceiverBody(
            AssembledBytecode assembled,
            uint argumentCount,
            ValueSlotDescriptor receiver,
            ModuleTypeReference resultType) => new(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 1,
                    ArgumentCount: argumentCount,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [new ValueSlotDescriptor(
                        CompilerValueKind.I32,
                        resultType,
                        ValueSlotRole.Ordinary)],
                    Locals: [receiver],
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
    }

    private static byte[] WriteRichModule()
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(BuildRichModule(), output);
        return output.WrittenSpan.ToArray();
    }

    private static ModuleImage BuildRichModule()
    {
        var module = new ModuleIdentity("rich.main");
        var builder = new ModuleBuilder(module);
        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var objectType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
        var runtimeTypeId = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.RuntimeTypeId);
        var classType = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace(["Api"]),
            "Box",
            1);
        var interfaceType = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace(["Api"]),
            "Readable",
            1);
        var closureEnvironmentType = new ModuleTypeIdentity.Nominal(
            module,
            new ModuleNamespace(["Generated"]),
            "<>lambda00000001",
            0);
        var service = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace(["Services"]), "Service", 0);
        var text = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        builder.InternType(text);
        var collection = new ModuleTypeIdentity.Array(new ClosedModuleTypeUse(text, ModuleNullability.NonNullable));
        builder.InternType(i32);
        builder.InternType(objectType);
        builder.InternType(runtimeTypeId);
        builder.InternType(new ModuleTypeIdentity.Function(
            new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable),
            []));
        var classTypeId = builder.InternType(classType);
        var interfaceTypeId = builder.InternType(interfaceType);
        var closureEnvironmentTypeId = builder.InternType(closureEnvironmentType);
        builder.InternType(service);
        builder.InternType(collection);
        var document = builder.InternString("rich.caldril");
        var i32Reference = Closed(i32);
        var runtimeTypeIdReference = Closed(runtimeTypeId);
        var collectionReference = Closed(collection);
        var closureEnvironmentReference = Closed(closureEnvironmentType);
        var typeParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type,
            0,
            ModuleNullability.NonNullable);
        var functionParameter = new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Function,
            0,
            ModuleNullability.NonNullable);
        var templateIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
            "convert",
            SymbolDeclarationKind.FreeFunction,
            1);
        var requestId = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(templateIdentity),
            [i32Reference]));
        builder.AddInstantiationRoot(requestId);

        var tokenIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Services"])),
            "service",
            SymbolDeclarationKind.Token,
            0);
        var tokenId = builder.AddToken(new TokenDefinition(
            tokenIdentity,
            new ClosedModuleTypeUse(service, ModuleNullability.NonNullable), TokenKind.Provision));

        var ordinaryCode = new BytecodeAssembler();
        var exactType = ordinaryCode.EmitConstTid(new Register(2));
        ordinaryCode.EmitProviders(
            new Register(3),
            checked((uint)(tokenId.Value - 1)));
        var callableRecipe = ordinaryCode.EmitI32Const(new Register(0), 7);
        var templateCall = ordinaryCode.EmitCallTemplate(
            requestId,
            new CallFrameOperands(new Register(1), ArgumentCount: 1));
        var returnInstruction = ordinaryCode.EmitReturn(new Register(0));
        var ordinary = ordinaryCode.Assemble();
        var functionIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
            "main",
            SymbolDeclarationKind.FreeFunction,
            0);
        var firstInstruction = ordinary.OffsetOf(exactType);
        var templateCallInstruction = ordinary.OffsetOf(templateCall);
        var handlerInstruction = ordinary.OffsetOf(returnInstruction);
        var functionIndex = builder.AddFunction(new CompiledFunction(
            functionIdentity,
            new FunctionSignature(
                [new ModuleParameterType(
                    closureEnvironmentReference,
                    ModulePassStyle.Value,
                    ModuleMutability.Immutable)],
                i32Reference),
            new FunctionBodyImage(
                new FunctionFrame(
                    4,
                    1,
                    1,
                    0,
                    0,
                    [
                        Slot(CompilerValueKind.I32, i32Reference),
                        Slot(CompilerValueKind.I32, i32Reference),
                        Slot(CompilerValueKind.TypeWitness, runtimeTypeIdReference),
                        Slot(CompilerValueKind.Reference, collectionReference)
                    ],
                    [Slot(CompilerValueKind.Reference, closureEnvironmentReference)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                ordinary.Code,
                [new TryRegion(firstInstruction, handlerInstruction, new TableRange(0, 1))],
                [new ExceptionHandler(
                    ExceptionHandlerKind.Catch,
                    handlerInstruction,
                    TrapCode.DivByZero)],
                [new PcSpan(
                    firstInstruction,
                    new InstructionOffset((uint)ordinary.Code.Length),
                    new DebugSourceSpan(document, 0, 4))],
                [
                    new BodyPatchSite.ConstTid(
                        new OperandLocation(
                            ordinary.OffsetOf(exactType),
                            RmodV6Catalog.ConstTidTypeOperand.OperandOrdinal),
                        Closed(classType),
                        RuntimeTypeIdPurpose.ExactType),
                    new BodyPatchSite.CallTemplate(templateCallInstruction, requestId)
                ],
                [
                    new BodyRelocationSite.CallableIndex(
                        new OperandLocation(
                            ordinary.OffsetOf(callableRecipe),
                            RmodV6Catalog.I32ConstValueOperand.OperandOrdinal),
                        new CallableBindingRecipe.Template(requestId))
                ])));

        var templateCode = new BytecodeAssembler();
        var outerWitness = templateCode.EmitConstTid(new Register(1));
        templateCode.EmitI32Const(new Register(0), 11);
        var templateReturn = templateCode.EmitReturn(new Register(0));
        var templateAssembly = templateCode.Assemble();
        var templateSignature = new FunctionSignature(
            [new ModuleParameterType(
                functionParameter,
                ModulePassStyle.Value,
                ModuleMutability.Immutable)],
            i32Reference);
        var templateIndex = builder.AddTemplate(new TemplateBody(
            templateIdentity,
            templateSignature,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            new FunctionBodyImage(
                new FunctionFrame(
                    2,
                    1,
                    1,
                    0,
                    0,
                    [
                        Slot(CompilerValueKind.I32, i32Reference),
                        Slot(CompilerValueKind.TypeWitness, runtimeTypeIdReference)
                    ],
                    [Slot(CompilerValueKind.Reference, functionParameter)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                templateAssembly.Code,
                [new TryRegion(
                    templateAssembly.OffsetOf(outerWitness),
                    templateAssembly.OffsetOf(templateReturn),
                    new TableRange(0, 1))],
                [new ExceptionHandler(
                    ExceptionHandlerKind.Catch,
                    templateAssembly.OffsetOf(templateReturn),
                    TrapCode.InvalidHandle)],
                [],
                [new BodyPatchSite.ConstTid(
                    new OperandLocation(
                        templateAssembly.OffsetOf(outerWitness),
                        RmodV6Catalog.ConstTidTypeOperand.OperandOrdinal),
                    functionParameter,
                    RuntimeTypeIdPurpose.OuterWitness)],
                [])));

        var methodIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(classType),
            "read",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var interfaceMethodIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Type(interfaceType),
            "read",
            SymbolDeclarationKind.InstanceMethod,
            0);
        var constructedInterface = new ModuleTypeReference.Constructed(
            interfaceType,
            [typeParameter],
            ModuleNullability.NonNullable);
        var constructedClass = new ModuleTypeReference.Constructed(
            classType,
            [typeParameter],
            ModuleNullability.NonNullable);
        var constructedClassForClosureBody = new ModuleTypeReference.Constructed(
            classType,
            [functionParameter],
            ModuleNullability.NonNullable);
        var closureBodyIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(
                module,
                new ModuleNamespace(["Generated"])),
            "<>lambda00000002",
            SymbolDeclarationKind.FreeFunction,
            1);
        var closureBodySignature = new FunctionSignature(
            [new ModuleParameterType(
                constructedClassForClosureBody,
                ModulePassStyle.Value,
                ModuleMutability.Immutable)],
            i32Reference);
        var closureBodyCode = new BytecodeAssembler();
        closureBodyCode.EmitI32Const(new Register(0), 19);
        closureBodyCode.EmitReturn(new Register(0));
        var closureBodyAssembly = closureBodyCode.Assemble();
        builder.AddTemplate(new TemplateBody(
            closureBodyIdentity,
            closureBodySignature,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    1,
                    1,
                    0,
                    0,
                    [Slot(CompilerValueKind.I32, i32Reference)],
                    [Slot(
                        CompilerValueKind.Reference,
                        constructedClassForClosureBody)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                closureBodyAssembly.Code,
                [],
                [],
                [],
                [],
                [])));
        var closureBodyRequest = builder.AddInstantiationRequest(
            new InstantiationRequest(
                new TemplateTargetIdentity.Callable(closureBodyIdentity),
                [typeParameter]));
        var methodSignature = new FunctionSignature([], i32Reference);
        var methodCode = new BytecodeAssembler();
        methodCode.EmitI32Const(new Register(0), 17);
        methodCode.EmitReturn(new Register(0));
        var methodAssembly = methodCode.Assemble();
        builder.AddTemplate(new TemplateBody(
            methodIdentity,
            methodSignature,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            new FunctionBodyImage(
                new FunctionFrame(
                    1,
                    1,
                    1,
                    0,
                    0,
                    [Slot(CompilerValueKind.I32, i32Reference)],
                    [Slot(CompilerValueKind.Reference, constructedClass)],
                    [new LocalStorage(LocalStorageKind.Slot, 0, 0, default)],
                    []),
                methodAssembly.Code,
                [],
                [],
                [],
                [],
                [])));
        var methodRequest = builder.AddInstantiationRequest(new InstantiationRequest(
            new TemplateTargetIdentity.Callable(methodIdentity),
            [typeParameter]));
        var classTemplateIndex = builder.AddTypeTemplate(new TypeTemplateDefinition.Class(
            classType,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            null,
            [constructedInterface],
            new TypeTemplateLayoutRecipe(
                4,
                4,
                [new TypeTemplateField(
                    0,
                    "value",
                    typeParameter,
                    CompilerValueKind.Handle,
                    true)]),
            [new TypeTemplateClassMethod(
                methodIdentity,
                methodSignature,
                [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
                new TypeTemplateMethodBody.Template(methodIdentity))],
            [new TypeTemplateVTableEntry(
                0,
                methodSignature,
                new CallableBindingRecipe.Template(methodRequest))],
            [new TypeTemplateInterfaceDispatch(
                constructedInterface,
                [methodSignature],
                [new CallableBindingRecipe.Template(methodRequest)])],
            new CallableBindingRecipe.Template(closureBodyRequest)));
        builder.AddTypeTemplate(new TypeTemplateDefinition.Interface(
            interfaceType,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            [],
            [new TypeTemplateInterfaceMember(
                interfaceMethodIdentity,
                [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
                methodSignature,
                0)]));

        builder.AddClosure(new ClosureDefinition(closureEnvironmentTypeId, functionIndex));
        builder.AddTypeLayout(closureEnvironmentTypeId, new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject,
            4,
            8,
            4,
            [new ModuleFieldLayout(4, 4, 4, false)],
            []));
        var dispatchSignature = builder.Build()
            .Functions[checked((int)functionIndex.Value)]
            .Signature;
        builder.AddDispatchTable(new ModuleClassDispatchTable(
            classTypeId,
            null,
            [dispatchSignature],
            [functionIndex],
            [new ModuleInterfaceDispatch(
                interfaceTypeId,
                [dispatchSignature],
                [functionIndex])]));

        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(
                    new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(["Api"])),
                    "Box",
                    SymbolDeclarationKind.Type,
                    1),
                classType,
                new ExportedTypeBody.Template(classTemplateIndex),
                new ExportedTypeDescriptor(
                    ExportedTypeKind.Class,
                    null,
                    [constructedInterface],
                    [new ExportedField(
                        "value",
                        typeParameter,
                        CompilerValueKind.Handle,
                        true)],
                    [new ExportedMethod(
                        methodIdentity,
                        "read",
                        [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
                        methodSignature,
                        0,
                        null)],
                    null),
                new TypeContractFingerprint(1, 2, 3, 4))],
            [new ExportedCallable(
                templateIdentity,
                [new GenericParameterDeclaration(GenericParameterOwnerKind.Function, 0)],
                templateSignature,
                new ExportedCallableBody.Template(templateIndex))],
            [new ExportedToken(
                tokenIdentity,
                tokenId,
                new ClosedModuleTypeUse(service, ModuleNullability.NonNullable), TokenKind.Provision)]);
        return TypeContractFingerprintBuilder.Stamp(builder.Build());
    }

    internal static ModuleImage BuildExecutableRichModule()
    {
        var image = BuildRichModule();
        var i32 = Closed(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));

        var template = image.Templates[0];
        var executableTemplateSignature = new FunctionSignature([], i32);
        template = template with
        {
            Signature = executableTemplateSignature,
            Body = template.Body with
            {
                Frame = template.Body.Frame with
                {
                    LocalCount = 0,
                    ArgumentCount = 0,
                    Locals = [],
                    LocalStorage = []
                }
            }
        };

        var support = image.Functions[0] with
        {
            Identity = image.Functions[0].Identity with { Name = "<>richSupport" }
        };
        var mainIdentity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(image.Identity, new ModuleNamespace(["Api"])),
            "main",
            SymbolDeclarationKind.FreeFunction,
            0);
        var code = new BytecodeAssembler();
        var call = code.EmitCallTemplate(
            new InstantiationRequestId(1),
            new CallFrameOperands(new Register(1), ArgumentCount: 0));
        code.EmitReturn(new Register(0));
        var assembled = code.Assemble();
        var main = new CompiledFunction(
            mainIdentity,
            new FunctionSignature([], i32),
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: 1,
                    LocalCount: 0,
                    ArgumentCount: 0,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: [Slot(CompilerValueKind.I32, i32)],
                    Locals: [],
                    LocalStorage: [],
                    LocalMemoryReferenceOffsets: []),
                assembled.Code,
                [],
                [],
                [],
                [new BodyPatchSite.CallTemplate(
                    assembled.OffsetOf(call),
                    new InstantiationRequestId(1))],
                []));

        var exportedTemplate = image.Contract.Callables[0] with
        {
            Signature = executableTemplateSignature
        };
        var exportedMain = new ExportedCallable(
            mainIdentity,
            [],
            main.Signature,
            new ExportedCallableBody.Function(new FunctionIndex(1)));
        return image with
        {
            Functions = [support, main],
            Templates = image.Templates.SetItem(0, template),
            Contract = image.Contract with
            {
                Callables = [exportedTemplate, exportedMain]
            }
        };
    }

    private static int FindFirstRegisterKindOffset(byte[] file)
    {
        var functions = FindSection(file, RmodSectionKind.Functions);
        var position = functions.Offset;
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(position)));
        position += sizeof(ushort);
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(position)));
        position += sizeof(ushort);
        Assert.Equal(1UL, ReadVarUInt(file, ref position));
        Assert.Equal((byte)0, file[position++]); // namespace owner
        ReadVarUInt(file, ref position); // module
        Assert.Equal(0UL, ReadVarUInt(file, ref position)); // no namespace
        ReadVarUInt(file, ref position); // name
        position++; // declaration kind
        ReadVarUInt(file, ref position); // arity
        Assert.Equal(0UL, ReadVarUInt(file, ref position)); // no parameters
        ReadVarUInt(file, ref position); // return type
        position++; // nullability
        for (var i = 0; i < 5; i++)
            ReadVarUInt(file, ref position);
        Assert.NotEqual(0UL, ReadVarUInt(file, ref position));
        Assert.Equal(0UL, ReadVarUInt(file, ref position)); // descriptor definition
        return position;
    }

    private static ulong ReadVarUInt(byte[] bytes, ref int position)
    {
        ulong value = 0;
        var shift = 0;
        byte next;
        do
        {
            next = bytes[position++];
            value |= (ulong)(next & 0x7f) << shift;
            shift += 7;
        }
        while ((next & 0x80) != 0);
        return value;
    }

    private static ModuleTypeReference.Closed Closed(ModuleTypeIdentity identity) =>
        new(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));

    private static ValueSlotDescriptor Slot(
        CompilerValueKind kind,
        ModuleTypeReference semanticType) =>
        new(kind, semanticType, ValueSlotRole.Ordinary);

    private static (int Offset, int Size) FindSection(byte[] file, RmodSectionKind kind)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(file);
        Assert.True(envelope.TryGetSection(kind, out var section));
        return (checked((int)section.Offset), checked((int)section.Size));
    }
}
