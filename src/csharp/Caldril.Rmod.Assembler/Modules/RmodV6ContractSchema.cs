namespace Caldril.Modules;

internal static class RmodV6ContractSchema
{
    internal const uint ImportedDispatchTargetTag = 1u << 31;
    // An Inherited dispatch target: an older reader refuses it as an import out of range.
    internal const uint InheritedDispatchTarget = uint.MaxValue;
    internal const ushort Version = 1;
    // TOKENS: schema 2 adds the kind of each row, schema 3 the description of a service token.
    internal const ushort TokenDescriptionsVersion = 3;
    internal const ushort ExportsVersion = 2;
    internal const ushort ExportsDefaultsVersion = 3;
    // Schema 3 followed by the shape-obligation table.
    internal const ushort ExportsObligationsVersion = 4;
    // TYPES: schema 2 admits the contract identities below.
    internal const ushort ContractIdentityVersion = 2;
    internal const byte UnionIdentity = 5;
    internal const byte StringChoiceIdentity = 6;
    internal const byte TupleIdentity = 7;
    internal const byte ShapeIdentity = 8;
    // A shape back-reference, a varu depth.
    internal const byte ShapeRecursionIdentity = 9;
    internal const uint ShapeRecursionDepthLimit = 65535;
    internal const ushort Flags = 0;

    internal const byte NamespaceOwner = 0;
    internal const byte TypeOwner = 1;

    internal const byte FreeFunction = 0;
    internal const byte StaticMethod = 1;
    internal const byte InstanceMethod = 2;
    internal const byte TypeDeclaration = 3;
    internal const byte TokenDeclaration = 4;
    internal const byte Constructor = 5;
    internal const byte ErrorCodeDeclaration = 6;

    internal const byte TypeParameterOwner = 0;
    internal const byte FunctionParameterOwner = 1;

    internal const byte ClosedTypeReference = 0;
    internal const byte GenericParameterTypeReference = 1;
    internal const byte ConstructedTypeReference = 2;
    internal const byte ArrayTypeReference = 3;
    internal const byte FunctionTypeReference = 4;

    internal const byte CallableImport = 0;
    internal const byte TypeImport = 1;
    internal const byte TokenImport = 2;
    internal const byte NativeImport = 3;
    internal const byte ErrorCodeImport = 4;

    // ERROR_CODES.
    internal const ushort ErrorCodesSchema = 1;
    internal const byte ErrorCodeDefinition = 0;
    internal const byte ErrorCodeImportEntry = 1;
    internal const byte ErrorCodeExported = 0x01;
    internal const byte ErrorCodeHasPayload = 0x02;

    internal const byte ClosedTypeBody = 0;
    internal const byte TypeTemplateBody = 1;
    internal const byte ReExportTypeBody = 2;
    internal const ushort ExportsReExportVersion = 5;
    internal const int MaximumProviderDepth = 8;
    internal const byte FunctionBody = 0;
    internal const byte CallableTemplateBody = 1;

    internal const byte ClassType = 0;
    internal const byte InterfaceType = 1;
    internal const byte StructType = 2;
    internal const byte RecordType = 3;
    internal const byte EnumType = 4;
    internal const byte AliasType = 5;

    internal const byte StructLayout = 0;
    internal const byte HeapObjectLayout = 1;
    internal const byte EnumLayout = 2;
    internal const byte RecordLayout = 3;
    // A compiler-generated capture cell (VM-RELOC-008(2), CMP-SHARE-006(2)).
    internal const byte CellLayout = 4;
    internal const uint NoFieldType = uint.MaxValue;
}
