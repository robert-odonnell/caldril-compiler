// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/symbolflags.go:
// the SymbolFlags enumeration.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Ast;

// Upstream defines range and alias members with equal values on purpose.
#pragma warning disable CA1069

[Flags]
internal enum SymbolFlags : uint
{

    None = 0,
    FunctionScopedVariable = 1 << 0, // Variable (var) or parameter
    BlockScopedVariable = 1 << 1, // A block-scoped variable (let or const)
    Property = 1 << 2, // Property or enum member
    EnumMember = 1 << 3, // Enum member
    Function = 1 << 4, // Function
    Class = 1 << 5, // Class
    Interface = 1 << 6, // Interface
    ConstEnum = 1 << 7, // Const enum
    RegularEnum = 1 << 8, // Enum
    ValueModule = 1 << 9, // Instantiated module
    NamespaceModule = 1 << 10, // Uninstantiated module
    TypeLiteral = 1 << 11, // Type Literal or mapped type
    ObjectLiteral = 1 << 12, // Object Literal
    Method = 1 << 13, // Method
    Constructor = 1 << 14, // Constructor
    GetAccessor = 1 << 15, // Get accessor
    SetAccessor = 1 << 16, // Set accessor
    Signature = 1 << 17, // Call, construct, or index signature
    TypeParameter = 1 << 18, // Type parameter
    TypeAlias = 1 << 19, // Type alias
    ExportValue = 1 << 20, // Exported value marker (see comment in declareModuleMember in binder)
    Alias = 1 << 21, // An alias for another symbol (see comment in isAliasSymbolDeclaration in checker)
    Prototype = 1 << 22, // Prototype property (no source representation)
    ExportStar = 1 << 23, // Export * declaration
    Optional = 1 << 24, // Optional property
    Transient = 1 << 25, // Transient symbol (created during type check)
    Assignment = 1 << 26, // Assignment to property on function acting as declaration (eg `func.prop = 1`)
    ModuleExports = 1 << 27, // Symbol for CommonJS `module` of `module.exports`
    ConstEnumOnlyModule = 1 << 28, // Module contains only const enums or other modules with only const enums
    ReplaceableByMethod = 1 << 29,
    GlobalLookup = 1 << 30, // Flag to signal this is a global lookup (internal to NameResolver)
    NameProxy = 1 << 30, // Renamed symbol proxy (internal to symbol tables)
    All = (1 << 30) - 1, // All flags except SymbolFlagsGlobalLookup/NameProxy

    Enum = RegularEnum | ConstEnum,
    Variable = FunctionScopedVariable | BlockScopedVariable,
    Value = Variable | Property | EnumMember | ObjectLiteral | Function | Class | Enum | ValueModule | Method | GetAccessor | SetAccessor,
    Type = Class | Interface | Enum | EnumMember | TypeLiteral | TypeParameter | TypeAlias,
    Namespace = ValueModule | NamespaceModule | Enum,
    Module = ValueModule | NamespaceModule,
    Accessor = GetAccessor | SetAccessor,

    // Variables can be redeclared, but can not redeclare a block-scoped declaration with the
    // same name, or any other value that is not a variable, e.g. ValueModule or Class
    FunctionScopedVariableExcludes = Value & ~FunctionScopedVariable,

    // Block-scoped declarations are not allowed to be re-declared
    // they can not merge with anything in the value space
    BlockScopedVariableExcludes = Value,

    ParameterExcludes = Value,
    PropertyExcludes = Value & ~(Property | Accessor),
    EnumMemberExcludes = Value | Type,
    FunctionExcludes = Value & ~(Function | ValueModule | Class),
    ClassExcludes = (Value | Type) & ~(ValueModule | Interface | Function), // class-interface mergability done in checker.ts
    InterfaceExcludes = Type & ~(Interface | Class),
    RegularEnumExcludes = (Value | Type) & ~(RegularEnum | ValueModule), // regular enums merge only with regular enums and modules
    ConstEnumExcludes = (Value | Type) & ~ConstEnum, // const enums merge only with const enums
    ValueModuleExcludes = Value & ~(Function | Class | RegularEnum | ValueModule),
    NamespaceModuleExcludes = None,
    MethodExcludes = Value & ~Method,
    GetAccessorExcludes = Value & ~(SetAccessor | Property),
    SetAccessorExcludes = Value & ~(GetAccessor | Property),
    AccessorExcludes = Value & ~Property,
    TypeParameterExcludes = Type & ~TypeParameter,
    TypeAliasExcludes = Type,
    AliasExcludes = Alias,
    ModuleMember = Variable | Function | Class | Interface | Enum | Module | TypeAlias | Alias,
    ExportHasLocal = Function | Class | Enum | ValueModule,
    BlockScoped = BlockScopedVariable | Class | Enum,
    PropertyOrAccessor = Property | Accessor,
    ClassMember = Method | Accessor | Property,
    ExportSupportsDefaultModifier = Class | Function | Interface,
    ExportDoesNotSupportDefaultModifier = ~ExportSupportsDefaultModifier,
    LateBindingContainer = Class | Interface | TypeLiteral | ObjectLiteral | Function,
}

// The binder usually has one declaration kind. A merged or late-bound
// checker symbol can have several, and excludes the union of their masks.
// Assignment exceptions and duplicate diagnostics depend on the operation.
internal static class SymbolCompatibility
{
    public static SymbolFlags Exclusions(this SymbolFlags flags)
    {
        var result = SymbolFlags.None;
        for (var remaining = (uint)flags; remaining != 0; remaining &= remaining - 1)
        {
            // Isolate one kind without allocating or enumerating enum aliases.
            var kind = (SymbolFlags)(remaining & ~(remaining - 1));
            result |= kind switch
            {
                SymbolFlags.BlockScopedVariable => SymbolFlags.BlockScopedVariableExcludes,
                SymbolFlags.FunctionScopedVariable => SymbolFlags.FunctionScopedVariableExcludes,
                SymbolFlags.Property => SymbolFlags.PropertyExcludes,
                SymbolFlags.EnumMember => SymbolFlags.EnumMemberExcludes,
                SymbolFlags.Function => SymbolFlags.FunctionExcludes,
                SymbolFlags.Class => SymbolFlags.ClassExcludes,
                SymbolFlags.Interface => SymbolFlags.InterfaceExcludes,
                SymbolFlags.RegularEnum => SymbolFlags.RegularEnumExcludes,
                SymbolFlags.ConstEnum => SymbolFlags.ConstEnumExcludes,
                SymbolFlags.ValueModule => SymbolFlags.ValueModuleExcludes,
                SymbolFlags.Method => SymbolFlags.MethodExcludes,
                SymbolFlags.GetAccessor => SymbolFlags.GetAccessorExcludes,
                SymbolFlags.SetAccessor => SymbolFlags.SetAccessorExcludes,
                SymbolFlags.TypeParameter => SymbolFlags.TypeParameterExcludes,
                SymbolFlags.TypeAlias => SymbolFlags.TypeAliasExcludes,
                SymbolFlags.Alias => SymbolFlags.AliasExcludes,
                _ => SymbolFlags.None,
            };
        }
        return (flags & SymbolFlags.ReplaceableByMethod) != 0 ? result & ~SymbolFlags.Method : result;
    }
}
