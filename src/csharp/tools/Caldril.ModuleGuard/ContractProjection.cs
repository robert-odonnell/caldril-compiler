using System.Collections.Immutable;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.ModuleGuard;

// The index-free projection of a module's contract.
// Every table index is replaced by what it names: a type by its identity, a function by
// its symbol identity, an import by its target, a reference ordinal by its module. A set
// is an object keyed by identity, in ordinal key order; a list whose order is part of the
// contract (fields, slots, ERROR_CODES, MODULE_REFERENCES) keeps its order. Bodies, the
// string and type tables, closures, instantiation requests, non-native imports and digest
// values are not part of it: a back half may change them without changing the contract.
internal static class ContractProjection
{
    internal const int Version = 1;

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    internal static string Render(JsonNode projection) => projection.ToJsonString(Indented).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";

    internal static string Text(JsonNode? node) => node?.ToJsonString(Compact) ?? "null";

    internal static JsonObject Project(ModuleImage image) => new Projector(image).Project();

    private sealed class Projector(ModuleImage image)
    {
        private readonly string[] functionNames = Unique(image.Functions.Select(f => Symbol(f.Identity)));
        private readonly string[] templateNames = Unique(image.Templates.Select(t => Symbol(t.Identity)));

        internal JsonObject Project()
        {
            var pins = image.DependencyDigests.Select(d => d.Ordinal).ToHashSet();
            return new JsonObject
            {
                ["projection"] = Version,
                ["module"] = image.Identity.Value,
                ["references"] = Array(image.References.Select(r => new JsonObject
                {
                    ["module"] = r.Identity.Value,
                    ["pinned"] = pins.Contains(r.Ordinal),
                })),
                ["moduleInit"] = image.Initialization is not null,
                ["declarations"] = image.Declarations is not null,
                ["exports"] = Exports(),
                ["layouts"] = Set(image.TypeLayouts.Select(pair => (TypeName(pair.Key), (JsonNode)Layout(pair.Value)))),
                ["dispatch"] = Set(image.DispatchTables.Values.Select(table => (TypeName(table.ClassType), (JsonNode)Dispatch(table)))),
                ["genericDispatch"] = Set(image.GenericDispatch.Select(pair => (TypeName(pair.Key),
                    (JsonNode)Array(pair.Value.Select(slot => (JsonNode)GenericSlot(slot)))))),
                ["typeTemplates"] = Set(image.TypeTemplates.Select(t => (Nominal(t.Identity), (JsonNode)TypeTemplate(t)))),
                ["errorCodes"] = Array(image.ErrorCodes.Select(ErrorCode)),
                ["tokens"] = Set(image.Tokens.Select(t => (Symbol(t.Identity), (JsonNode)Use(t.ServiceType)))),
                ["natives"] = SortedArray(image.Imports.OfType<ModuleImport.Native>().Select(Native)),
                ["nativeTypes"] = Set(image.NativeTypes.Select(w => (TypeName(w.Type), (JsonNode)Array(w.Fields.Select(f => new JsonObject
                {
                    ["name"] = f.Name,
                    ["type"] = Reference(f.Type),
                }))))),
                ["nativeInterfaceBases"] = Set(image.NativeInterfaceBases.Select(b => (TypeName(b.Interface),
                    (JsonNode)Array(b.Bases.Select(t => (JsonNode)TypeName(t)))))),
                ["conformance"] = SortedArray(image.InterfaceConformances.Select(Conformance)),
                ["sources"] = Array(StoredSources().Select(s => (JsonNode)s)),
            };
        }

        private JsonObject Exports() => new()
        {
            ["types"] = Set(image.Contract.Types.Select(t => (Symbol(t.Identity), (JsonNode)ExportedType(t)))),
            ["callables"] = Set(image.Contract.Callables.Select(c => (Symbol(c.Identity), (JsonNode)new JsonObject
            {
                ["generic"] = Generics(c.Parameters),
                ["signature"] = Signature(c.Signature),
                ["body"] = c.Body switch
                {
                    ExportedCallableBody.Function f => "function " + Function(f.Index),
                    ExportedCallableBody.Template t => "template " + Template(t.Index),
                    _ => throw new InvalidDataException("Unknown exported callable body."),
                },
            }))),
            ["tokens"] = Set(image.Contract.Tokens.Select(t => (Symbol(t.Identity), (JsonNode)new JsonObject
            {
                ["token"] = Symbol(image.Tokens[t.Token].Identity),
                ["service"] = Use(t.ServiceType),
            }))),
            ["shapeObligations"] = Array(image.Contract.ShapeObligations.Select(o => new JsonObject
            {
                ["source"] = TypeText(o.Source),
                ["target"] = TypeText(o.Target),
            })),
        };

        private static JsonObject ExportedType(ExportedType type)
        {
            var descriptor = type.Descriptor;
            return new JsonObject
            {
                ["type"] = Nominal(type.Type),
                ["kind"] = descriptor.Kind.ToString(),
                ["role"] = type.IntrinsicRole.ToString(),
                ["body"] = type.Body switch
                {
                    ExportedTypeBody.Closed => "closed",
                    ExportedTypeBody.Template => "template",
                    ExportedTypeBody.ReExport r => "re-export " + r.Provider.Image.Identity.Value + " " +
                        Symbol(r.Provider.Image.Contract.Types[r.ExportIndex].Identity),
                    _ => throw new InvalidDataException("Unknown exported type body."),
                },
                ["fingerprint"] = Fingerprint(type.ContractFingerprint),
                ["base"] = Optional(descriptor.BaseType),
                ["interfaces"] = Array(descriptor.Interfaces.Select(i => (JsonNode)Reference(i))),
                ["fields"] = Array(descriptor.Fields.Select(f => new JsonObject
                {
                    ["name"] = f.Name,
                    ["type"] = Reference(f.Type),
                    ["storage"] = f.Storage.ToString(),
                    ["mutable"] = f.IsMutable,
                    ["defaultRecord"] = Optional(f.DefaultRecord),
                })),
                ["methods"] = Array(descriptor.Methods.Select(m => new JsonObject
                {
                    ["identity"] = Symbol(m.Identity),
                    ["name"] = m.Name,
                    ["generic"] = Generics(m.Parameters),
                    ["signature"] = Signature(m.Signature),
                    ["virtualSlot"] = m.VirtualSlot,
                    ["interfaceSlot"] = m.InterfaceSlot,
                })),
                ["aliasTarget"] = Optional(descriptor.AliasTarget),
            };
        }

        private JsonObject Layout(ModuleTypeLayout layout) => new()
        {
            ["kind"] = layout.Kind.ToString(),
            ["header"] = layout.HeaderSize,
            ["size"] = layout.Size,
            ["alignment"] = layout.Alignment,
            ["record"] = layout.IsRecord,
            ["cell"] = layout.IsCell,
            ["fields"] = Array(layout.Fields.Select(f => new JsonObject
            {
                ["offset"] = f.Offset,
                ["size"] = f.Size,
                ["alignment"] = f.Alignment,
                ["reference"] = f.IsReference,
                ["capability"] = f.IsCapability,
                ["type"] = f.Type is { } type ? TypeName(type) : null,
            })),
            ["referenceOffsets"] = Array(layout.ReferenceOffsets.Select(o => (JsonNode)o)),
        };

        // Slot order is the contract: each slot's signature and the symbol it binds.
        private JsonObject Dispatch(ModuleClassDispatchTable table) => new()
        {
            ["base"] = table.BaseType is { } baseType ? TypeName(baseType) : null,
            ["vtable"] = Slots(table.VTableSignatures, table.VTable),
            ["interfaces"] = Set(table.Interfaces.Select(i => (TypeName(i.InterfaceType), (JsonNode)Slots(i.Signatures, i.Methods)))),
        };

        private JsonArray Slots(ImmutableArray<FunctionSignature> signatures, ImmutableArray<ModuleDispatchTarget> targets) =>
            Array(signatures.Zip(targets).Select(slot => new JsonObject
            {
                ["signature"] = Signature(slot.First),
                ["target"] = Target(slot.Second),
            }));

        private string GenericSlot(GenericSlotBinding slot) => slot switch
        {
            GenericSlotBinding.Template t => "template " + Template(t.Index),
            GenericSlotBinding.Inherited => "inherited",
            _ => throw new InvalidDataException("Unknown generic slot binding."),
        };

        private JsonObject TypeTemplate(TypeTemplateDefinition definition) => definition switch
        {
            TypeTemplateDefinition.Class c => new JsonObject
            {
                ["kind"] = "class",
                ["generic"] = Generics(c.Parameters),
                ["base"] = Optional(c.BaseType),
                ["interfaces"] = Array(c.Interfaces.Select(i => (JsonNode)Reference(i))),
                ["layout"] = new JsonObject
                {
                    ["header"] = c.Layout.HeaderSize,
                    ["minimumAlignment"] = c.Layout.MinimumAlignment,
                    ["fields"] = Array(c.Layout.Fields.Select(f => new JsonObject
                    {
                        ["ordinal"] = f.Ordinal,
                        ["name"] = f.Name,
                        ["type"] = Reference(f.Type),
                        ["storage"] = f.Storage.ToString(),
                        ["mutable"] = f.IsMutable,
                    })),
                },
                ["methods"] = Array(c.Methods.Select(m => new JsonObject
                {
                    ["identity"] = Symbol(m.Identity),
                    ["generic"] = Generics(m.Parameters),
                    ["signature"] = Signature(m.Signature),
                    ["body"] = m.Body is TypeTemplateMethodBody.Template body ? Symbol(body.Definition) : throw new InvalidDataException("Unknown method body."),
                })),
                ["vtable"] = Array(c.VTable.Select(v => new JsonObject
                {
                    ["slot"] = v.Slot,
                    ["signature"] = Signature(v.Signature),
                    ["target"] = Recipe(v.Implementation),
                })),
                ["interfaceDispatch"] = Array(c.InterfaceDispatch.Select(d => new JsonObject
                {
                    ["interface"] = Reference(d.Interface),
                    ["slots"] = Array(d.Signatures.Zip(d.MethodsBySlot).Select(slot => new JsonObject
                    {
                        ["signature"] = Signature(slot.First),
                        ["target"] = Recipe(slot.Second),
                    })),
                })),
                ["closureBody"] = c.ClosureBody is { } closure ? Recipe(closure) : null,
                ["cell"] = c.IsCell,
            },
            TypeTemplateDefinition.Interface i => new JsonObject
            {
                ["kind"] = "interface",
                ["generic"] = Generics(i.Parameters),
                ["bases"] = Array(i.BaseInterfaces.Select(b => (JsonNode)Reference(b))),
                ["members"] = Array(i.Members.Select(m => new JsonObject
                {
                    ["identity"] = Symbol(m.Identity),
                    ["generic"] = Generics(m.Parameters),
                    ["signature"] = Signature(m.Signature),
                    ["slot"] = m.Slot,
                })),
            },
            _ => throw new InvalidDataException("Unknown type template."),
        };

        private string Recipe(CallableBindingRecipe recipe) => recipe switch
        {
            CallableBindingRecipe.Closed c => Symbol(c.Function),
            CallableBindingRecipe.Template t => "instantiate " + Instantiation(image.Instantiations[t.Request]),
            CallableBindingRecipe.Inherited => "inherited",
            _ => throw new InvalidDataException("Unknown callable binding recipe."),
        };

        private static string Instantiation(InstantiationRequest request) => (request.Template switch
        {
            TemplateTargetIdentity.Callable c => Symbol(c.Identity),
            TemplateTargetIdentity.Type t => Nominal(t.Identity),
            _ => throw new InvalidDataException("Unknown instantiation target."),
        }) + "<" + string.Join(", ", request.TypeArguments.Select(Reference)) + ">";

        private JsonObject ErrorCode(ErrorCodeEntry entry) => entry switch
        {
            ErrorCodeEntry.Definition d => new JsonObject
            {
                ["defines"] = Symbol(d.Identity),
                ["exported"] = d.IsExported,
                ["payload"] = d.PayloadType is { } payload ? Use(payload) : null,
            },
            ErrorCodeEntry.Import i => image.Imports[(int)i.Ordinal.Value] is ModuleImport.ErrorCode code
                ? new JsonObject
                {
                    ["imports"] = Symbol(code.TargetIdentity),
                    ["payload"] = code.ExpectedPayloadType is { } payload ? Use(payload) : null,
                }
                : throw new InvalidDataException("An imported error code names no ErrorCode import."),
            _ => throw new InvalidDataException("Unknown ERROR_CODES entry."),
        };

        private static JsonObject Native(ModuleImport.Native native) => new()
        {
            ["library"] = native.Library,
            ["version"] = native.Version,
            ["interface"] = native.Interface,
            ["symbol"] = native.Symbol,
            ["create"] = native.IsCreate,
            ["static"] = native.IsStatic,
            ["rights"] = Array(native.Rights.Select(r => (JsonNode)r)),
            ["signature"] = Signature(native.ExpectedSignature),
            ["interfaceType"] = Reference(native.InterfaceType),
        };

        private JsonObject Conformance(InterfaceConformance row) => new()
        {
            ["export"] = Symbol(image.Contract.Types[(int)row.Export].Identity),
            ["class"] = TypeName(row.Class),
            ["interface"] = TypeName(row.Interface),
            ["constructor"] = Function(row.Constructor),
            ["members"] = Array(row.Members.Select(m => (JsonNode)Target(m))),
        };

        // The stored source names: every document a debug span names.
        private IEnumerable<string> StoredSources() => image.Functions.Select(f => f.Body).Concat(image.Templates.Select(t => t.Body))
            .SelectMany(b => b.DebugSpans).Select(s => image.Strings[s.Source.Document])
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

        private string Target(ModuleDispatchTarget target) => target switch
        {
            ModuleDispatchTarget.Local local => Function(local.Function),
            ModuleDispatchTarget.Imported imported => Import(imported.Import),
            ModuleDispatchTarget.Inherited => "inherited",
            _ => throw new InvalidDataException("Unknown dispatch target."),
        };

        private string Import(ImportIndex index) => image.Imports[(int)index.Value] switch
        {
            ModuleImport.Native n => "native " + n.Library + "@" + n.Version.ToString(CultureInfo.InvariantCulture) + " " + n.Interface + "." + n.Symbol,
            var other => "import " + Symbol(other.Target),
        };

        private string Function(FunctionIndex index) => functionNames[(int)index.Value];

        private string Template(TemplateIndex index) => templateNames[(int)index.Value];

        private string TypeName(ModuleTypeId id) => TypeText(image.Types[id]);
    }

    // Two callables can share a symbol identity (generated adapters); occurrence order then
    // tells them apart, which is the order the back half must keep in any case.
    private static string[] Unique(IEnumerable<string> names)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        return [.. names.Select(name =>
        {
            var count = seen.GetValueOrDefault(name);
            seen[name] = count + 1;
            return count == 0 ? name : name + " #" + count.ToString(CultureInfo.InvariantCulture);
        })];
    }

    private static JsonObject Set(IEnumerable<(string Key, JsonNode Value)> items)
    {
        var result = new JsonObject();
        foreach (var group in items.GroupBy(item => item.Key, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var values = group.Select(item => item.Value).ToArray();
            result[group.Key] = values.Length == 1 ? values[0] : SortedArray(values);
        }
        return result;
    }

    private static JsonArray Array(IEnumerable<JsonNode?> items) => new([.. items]);

    private static JsonArray SortedArray(IEnumerable<JsonNode> items) =>
        new([.. items.Select(item => (Text: Text(item), Item: item)).OrderBy(pair => pair.Text, StringComparer.Ordinal).Select(pair => pair.Item)]);

    private static JsonArray Generics(ImmutableArray<GenericParameterDeclaration> parameters) =>
        Array(parameters.Select(p => (JsonNode)(p.OwnerKind + "#" + p.Ordinal.ToString(CultureInfo.InvariantCulture))));

    private static JsonObject Signature(FunctionSignature signature) => new()
    {
        ["parameters"] = Array(signature.Parameters.Select(p => new JsonObject
        {
            ["type"] = Reference(p.Type),
            ["passing"] = p.Passing.ToString(),
            ["mutability"] = p.Mutability.ToString(),
        })),
        ["returns"] = Reference(signature.ReturnType),
    };

    private static string Fingerprint(TypeContractFingerprint value) => string.Create(CultureInfo.InvariantCulture,
        $"{value.A:x16}{value.B:x16}{value.C:x16}{value.D:x16}");

    private static string? Optional(ModuleTypeReference? reference) => reference is null ? null : Reference(reference);

    internal static string Symbol(SymbolIdentity identity) => identity.Owner switch
    {
        SymbolOwnerIdentity.Namespace owner => owner.Module.Value + "::" + Qualified(owner.Path, identity.Name),
        SymbolOwnerIdentity.Type owner => Nominal(owner.Definition) + "." + identity.Name,
        _ => throw new InvalidDataException("Unknown symbol owner."),
    } + Arity(identity.DeclaredGenericArity) + " (" + identity.Kind + ")";

    private static string Qualified(ModuleNamespace path, string name) => path.Segments.Length == 0 ? name : string.Join('.', path.Segments) + "." + name;

    private static string Arity(uint arity) => arity == 0 ? "" : "`" + arity.ToString(CultureInfo.InvariantCulture);

    internal static string Nominal(ModuleTypeIdentity.Nominal type) => type.Module.Value + "::" + Qualified(type.Namespace, type.Name) + Arity(type.GenericArity);

    internal static string TypeText(ModuleTypeIdentity type)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return type switch
        {
            ModuleTypeIdentity.BuiltIn builtIn => builtIn.Kind.ToString(),
            ModuleTypeIdentity.Nominal nominal => Nominal(nominal),
            ModuleTypeIdentity.Constructed constructed => TypeText(constructed.Definition) + "<" + string.Join(", ", constructed.Arguments.Select(Use)) + ">",
            ModuleTypeIdentity.Array array => Use(array.Element) + "[]",
            ModuleTypeIdentity.Function function => "fn(" + string.Join(", ", function.Parameters.Select(p =>
                Passing(p.Passing, p.Mutability) + Use(p.Type))) + ") -> " + Use(function.ReturnType),
            ModuleTypeIdentity.Union union => "union(" + string.Join(" | ", union.Members.Select(Use)) + ")",
            ModuleTypeIdentity.Tuple tuple => "tuple(" + string.Join(", ", tuple.Elements.Select(Use)) + ")",
            ModuleTypeIdentity.StringChoice choice => "choice(" + string.Join(" | ", choice.Values.Select(v => JsonSerializer.Serialize(v, Compact))) + ")",
            ModuleTypeIdentity.Shape shape => "{" + string.Join("; ", shape.Members.Select(Member)) + "}",
            ModuleTypeIdentity.ShapeRecursion recursion => "^" + recursion.Depth.ToString(CultureInfo.InvariantCulture),
            _ => throw new InvalidDataException("Unknown type identity."),
        };
    }

    private static string Member(ShapeMember member) => JsonSerializer.Serialize(member.Name, Compact) +
        (member.Flags.HasFlag(ShapeMemberFlags.Optional) ? "?" : "") + (member.Flags.HasFlag(ShapeMemberFlags.Readonly) ? " readonly" : "") +
        (member.Kind == ShapeMemberKind.Property ? ": " + Use(member.Type) : "(" + string.Join(", ", member.Parameters.Select(Use)) + ") -> " + Use(member.Type));

    internal static string Use(ClosedModuleTypeUse use) => TypeText(use.Identity) + Nullability(use.Nullability);

    internal static string Reference(ModuleTypeReference reference)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return reference switch
        {
            ModuleTypeReference.Closed closed => Use(closed.Type),
            ModuleTypeReference.GenericParameter parameter => (parameter.OwnerKind == GenericParameterOwnerKind.Type ? "!" : "!!") +
                parameter.Ordinal.ToString(CultureInfo.InvariantCulture) + Nullability(parameter.Nullability),
            ModuleTypeReference.Constructed constructed => TypeText(constructed.Definition) + "<" +
                string.Join(", ", constructed.Arguments.Select(Reference)) + ">" + Nullability(constructed.Nullability),
            ModuleTypeReference.Array array => Reference(array.Element) + "[]" + Nullability(array.Nullability),
            ModuleTypeReference.Function function => "(fn(" + string.Join(", ", function.Parameters.Select(p =>
                Passing(p.Passing, p.Mutability) + Reference(p.Type))) + ") -> " + Reference(function.ReturnType) + ")" + Nullability(function.Nullability),
            _ => throw new InvalidDataException("Unknown type reference."),
        };
    }

    private static string Passing(ModulePassStyle passing, ModuleMutability mutability) => (passing switch
    {
        ModulePassStyle.Ref => "ref ",
        ModulePassStyle.RefMut => "ref mut ",
        _ => "",
    }) + (mutability == ModuleMutability.Mutable ? "mut " : "");

    // Oblivious, Caldril's form, is unmarked; non-nullable and nullable are marked.
    private static string Nullability(ModuleNullability nullability) => nullability switch
    {
        ModuleNullability.Nullable => "?",
        ModuleNullability.NonNullable => "!",
        _ => "",
    };
}
