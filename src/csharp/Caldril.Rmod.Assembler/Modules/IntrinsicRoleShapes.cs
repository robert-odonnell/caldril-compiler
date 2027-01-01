namespace Caldril.Modules;

// VM-LOAD-009(6): what a declaration must be to carry a role. A module of any name may declare a
// role, so the check reads the declaration's kind and members and never the names of the module or
// the type. The VM's loader makes the same check (module_format.cpp, roleShapeProblem).
public static class IntrinsicRoleShapes
{
    public static bool IsByteStorage(ExportedIntrinsicTypeRole role) =>
        role is >= ExportedIntrinsicTypeRole.ArrayBuffer and <= ExportedIntrinsicTypeRole.DataView;

    // The type whose shape does not satisfy its role: what the role needs. Null for one that does,
    // and for the roles whose declarations the compiler and the loader check where they use them.
    public static string? Problem(ModuleTypeIdentity.Nominal type, ExportedTypeDescriptor descriptor, ExportedIntrinsicTypeRole role)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(descriptor);
        return role switch
        {
            ExportedIntrinsicTypeRole.TypedResult => IsRoot(ExportedTypeKind.Interface, 1) && descriptor.Fields.IsEmpty && descriptor.Methods.IsEmpty
                ? null : "an interface with one type parameter and no members",
            ExportedIntrinsicTypeRole.Undefined => IsRoot(ExportedTypeKind.Record, 0) && descriptor.Fields.IsEmpty
                ? null : "a record with no fields, type parameters or base",
            ExportedIntrinsicTypeRole.Map => IsRoot(ExportedTypeKind.Class, 2) && (IsColumnMap() || IsEntryMap())
                ? null : "a class of two type parameters K and V with the fields keyAt: array<K>, valueAt: array<V>, hashAt: array<i32>, liveAt: array<bool>, used: i32, count: i32 and slots: array<i32>, " +
                    "or entries: array<E<K, V>?>, hashes: array<f64>, order: array<f64>, live: array<bool>, slots: array<f64>, used: f64, size: f64 and next: f64, where E is a class of the fields key: K and value: V",
            ExportedIntrinsicTypeRole.Dictionary => IsRoot(ExportedTypeKind.Class, 1) && Constructor() &&
                    Method("set", static result => BuiltIn(result, ModuleBuiltInType.Void),
                        static type => BuiltIn(type, ModuleBuiltInType.String), static type => Parameter(type, 0)) &&
                    Method("entries", static result => Element(result) is { } entry && Applied(entry))
                ? null : "a class of one type parameter T with a constructor of no arguments, set(string, T) -> void and entries() -> array<E<T>>",
            ExportedIntrinsicTypeRole.Providers => IsRoot(ExportedTypeKind.Class, 1) &&
                    Method("count", IsCount) && Method("at", Applied, IsCount)
                ? null : "a class of one type parameter T with count() -> i32 and at(i32) -> P<T>, or f64 for either i32",
            _ when IsByteStorage(role) => IsRoot(ExportedTypeKind.Class, 0) && descriptor.Fields.IsEmpty &&
                    descriptor.Methods.All(static method => method.Identity.Kind == SymbolDeclarationKind.Constructor && method.Signature.Parameters.IsEmpty)
                ? null : "a class with no members, type parameters, base or interfaces",
            _ => null,
        };

        bool IsRoot(ExportedTypeKind kind, uint arity) => descriptor.Kind == kind && type.GenericArity == arity &&
            (descriptor.BaseType is null || BuiltIn(descriptor.BaseType, ModuleBuiltInType.Object)) &&
            (descriptor.Interfaces.IsEmpty || kind == ExportedTypeKind.Class && !IsByteStorage(role));

        // The two layouts of a map, which a host reads through the VM (native_values::mapFields): the
        // keys and the values in an array each, or TypeScript's, an object for each entry and counts
        // in f64.
        bool IsColumnMap() =>
            ArrayField("keyAt", static type => Parameter(type, 0)) && ArrayField("valueAt", static type => Parameter(type, 1)) &&
            ArrayField("hashAt", static type => BuiltIn(type, ModuleBuiltInType.Int32)) &&
            ArrayField("liveAt", static type => BuiltIn(type, ModuleBuiltInType.Boolean)) &&
            Field("used", static type => BuiltIn(type, ModuleBuiltInType.Int32)) && Field("count", static type => BuiltIn(type, ModuleBuiltInType.Int32)) &&
            ArrayField("slots", static type => BuiltIn(type, ModuleBuiltInType.Int32));

        bool IsEntryMap() =>
            ArrayField("entries", static type => type is ModuleTypeReference.Constructed
                { Nullability: ModuleNullability.Nullable, Arguments: [var key, var value] } && Parameter(key, 0) && Parameter(value, 1)) &&
            ArrayField("hashes", IsFloat64) && ArrayField("order", IsFloat64) &&
            ArrayField("live", static type => BuiltIn(type, ModuleBuiltInType.Boolean)) && ArrayField("slots", IsFloat64) &&
            Field("used", IsFloat64) && Field("size", IsFloat64) && Field("next", IsFloat64);

        bool Field(string name, Func<ModuleTypeReference, bool> matches) =>
            descriptor.Fields.Where(field => field.Name == name).ToArray() is [var field] && matches(field.Type);

        bool ArrayField(string name, Func<ModuleTypeReference, bool> element) => Field(name, type => Element(type) is { } held && element(held));

        bool Method(string name, Func<ModuleTypeReference, bool> result, params Func<ModuleTypeReference, bool>[] parameters) =>
            descriptor.Methods.Where(method => method.Name == name).ToArray() is [var method] &&
            method.Identity.Kind == SymbolDeclarationKind.InstanceMethod && method.Parameters.All(static parameter => parameter.OwnerKind == GenericParameterOwnerKind.Type) &&
            Matches(method.Signature, result, parameters);

        bool Constructor() => descriptor.Methods.Any(static method =>
            method.Identity.Kind == SymbolDeclarationKind.Constructor && method.Signature.Parameters.IsEmpty);
    }

    // CMP-TOKEN-003(1): a function of a provision token's service type T that takes the VM's provider
    // collection and returns a type of the Providers role at T.
    public static bool IsProviderDiscovery(ExportedCallable callable, Func<ModuleTypeIdentity.Nominal, ExportedIntrinsicTypeRole> role)
    {
        ArgumentNullException.ThrowIfNull(callable);
        ArgumentNullException.ThrowIfNull(role);
        return callable.Identity.Kind == SymbolDeclarationKind.FreeFunction && callable.Parameters.Length == 1 &&
            callable.Signature.ReturnType is ModuleTypeReference.Constructed
                { Definition: ModuleTypeIdentity.Nominal definition, Arguments: [ModuleTypeReference.GenericParameter
                    { OwnerKind: GenericParameterOwnerKind.Function, Ordinal: 0, Nullability: not ModuleNullability.Nullable }],
                  Nullability: not ModuleNullability.Nullable } &&
            role(definition) == ExportedIntrinsicTypeRole.Providers &&
            Matches(callable.Signature, static _ => true, [static type => Element(type) is { } text && BuiltIn(text, ModuleBuiltInType.String)]);
    }

    private static bool Matches(FunctionSignature signature, Func<ModuleTypeReference, bool> result, Func<ModuleTypeReference, bool>[] parameters) =>
        result(signature.ReturnType) && signature.Parameters.Length == parameters.Length &&
        signature.Parameters.Zip(parameters).All(static pair => pair.First.Passing == ModulePassStyle.Value && pair.Second(pair.First.Type));

    private static bool BuiltIn(ModuleTypeReference type, ModuleBuiltInType kind) => type is ModuleTypeReference.Closed
        { Type: { Identity: ModuleTypeIdentity.BuiltIn builtIn, Nullability: not ModuleNullability.Nullable } } && builtIn.Kind == kind;

    private static bool IsFloat64(ModuleTypeReference type) => BuiltIn(type, ModuleBuiltInType.Float64);

    // Caldril counts in i32 and TypeScript in f64.
    private static bool IsCount(ModuleTypeReference type) => BuiltIn(type, ModuleBuiltInType.Int32) || IsFloat64(type);

    private static bool Parameter(ModuleTypeReference type, uint ordinal) => type is ModuleTypeReference.GenericParameter
        { OwnerKind: GenericParameterOwnerKind.Type, Nullability: not ModuleNullability.Nullable } parameter && parameter.Ordinal == ordinal;

    // A template of one parameter applied to the type's own first parameter.
    private static bool Applied(ModuleTypeReference type) => type is ModuleTypeReference.Constructed
        { Arguments: [var argument], Nullability: not ModuleNullability.Nullable } && Parameter(argument, 0);

    private static ModuleTypeReference? Element(ModuleTypeReference type) => type switch
    {
        ModuleTypeReference.Array { Nullability: not ModuleNullability.Nullable } array => array.Element,
        ModuleTypeReference.Closed { Type: { Identity: ModuleTypeIdentity.Array array, Nullability: not ModuleNullability.Nullable } } =>
            new ModuleTypeReference.Closed(array.Element),
        _ => null,
    };
}
