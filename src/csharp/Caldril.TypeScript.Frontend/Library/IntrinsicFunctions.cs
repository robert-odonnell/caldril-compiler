using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Library;

// Profile section 8.6, "Intrinsics". A function declared as
//
//     /** @intrinsic regex_match */
//     declare function regexMatch(pattern: string, ...): number[] | undefined;
//
// is the VM intrinsic of that name (caldril-contracts/intrinsics.json), and each call of it is the
// intrinsic, inline. Any TypeScript file may declare one, for its own calls. All holds the
// intrinsics TypeScript can declare, each with the signature that file gives it; the
// declaration must have exactly the TypeScript form of that signature. The VM checks the grant
// an intrinsic needs at the call (INTRINSIC-004(3)).
internal static class IntrinsicFunctions
{
    // Parameters and Result are the contract's types; a result<T> also names its value, which the
    // contract leaves out. A call is the intrinsic Id, unless Lowerer.Intrinsics.cs builds it.
    internal sealed record Row(IntrinsicId Id, ImmutableArray<(string Name, string Type)> Parameters, string Result)
    {
        // Whether the VM's call takes the witness of its result's value first, which the contract's
        // signature leaves out.
        public bool TakesWitness { get; init; }

        // Whether the declaration has the type parameter T: the call checks that the object the VM
        // gives is one.
        public bool IsGeneric => Result == "T";

        // The parameters a TypeScript declaration writes. TypeScript never holds a world service's
        // capability: it names the service by its grant and the contract it was written against,
        // and the call itself looks the grant up and binds it (Lowerer.Intrinsics.cs).
        public ImmutableArray<(string Name, string Type)> Written { get; } =
            [.. Parameters.SelectMany(static p => p.Type == WorldService
                ? new[] { ("grant", "i32"), ("contractId", "i32"), ("version", "i32") } : [p])];

        // The declaration's signature, for a diagnostic.
        public string Form => (IsGeneric ? "<T>(" : "(") + string.Join(", ", Written.Select(static p => $"{p.Name}: {TypeScriptType(p.Type)}")) + "): " + TypeScriptType(Result);
    }

    public static IReadOnlyDictionary<string, Row> All { get; } = new Dictionary<string, Row>(StringComparer.Ordinal)
    {
        ["fiber_cancel_source_new"] = new(IntrinsicId.FiberCancelSourceNew, [], "i32"),
        ["fiber_cancel"] = new(IntrinsicId.FiberCancel, [("tokenId", "i32")], "void"),
        ["fiber_is_cancelled"] = new(IntrinsicId.FiberIsCancelled, [("tokenId", "i32")], "bool"),
        ["fiber_spawn_with_cancel"] = new(IntrinsicId.FiberSpawnWithCancel, [("f", FiberEntry), ("tokenId", "i32")], "i32"),
        ["fiber_start"] = new(IntrinsicId.FiberStart, [("fiberId", "i32")], "void"),
        ["timer_wait_ms"] = new(IntrinsicId.TimerWait, [("ms", "i32")], "void"),
        ["string_to_bytes_utf8"] = new(IntrinsicId.StringToUtf8, [("s", "string")], "array<u8>"),
        ["string_from_bytes_utf8"] = new(IntrinsicId.StringFromUtf8, [("b", "array<u8>")], "string"),
        ["read_json"] = new(IntrinsicId.ReadJson, [("text", "string"), ("dictionary", "object?"), ("mode", "i32")], "object?"),
        ["render_value"] = new(IntrinsicId.RenderValue, [("value", "object?"), ("names", "object?"), ("gap", "string"), ("style", "i32"), ("level", "f64")], "object?"),
        ["bigint_from_f64"] = new(IntrinsicId.BigIntFromF64, [("value", "f64")], "bigint?"),
        ["bigint_parse"] = new(IntrinsicId.BigIntParse, [("text", "string"), ("radix", "i32")], "result<bigint>"),
        ["bigint_format"] = new(IntrinsicId.BigIntFormat, [("value", "bigint"), ("radix", "f64")], "string?"),
        ["bigint_unary"] = new(IntrinsicId.BigIntUnary, [("value", "bigint"), ("operation", "i32")], "bigint?"),
        ["bigint_binary"] = new(IntrinsicId.BigIntBinary, [("left", "bigint"), ("right", "bigint"), ("operation", "i32")], "bigint?"),
        ["bigint_narrow"] = new(IntrinsicId.BigIntNarrow, [("width", "f64"), ("value", "bigint"), ("signedResult", "bool")], "bigint?"),
        ["service_request"] = new(IntrinsicId.ServiceRequest,
            [("service", WorldService), ("op", "i32"), ("request", "array<u8>"), ("deadlineMs", "i32")], "result<array<u8>>"),
        ["regex_check"] = new(IntrinsicId.RegexCheck, [("pattern", "string"), ("flags", "string")], "i64"),
        ["regex_match"] = new(IntrinsicId.RegexMatch,
            [("pattern", "string"), ("flags", "string"), ("text", "string"), ("start", "i32"), ("mode", "i32")], "array<f64>?"),
        ["regex_unit_check"] = new(IntrinsicId.RegexUnitCheck, [("pattern", "string"), ("flags", "string")], "i64"),
        ["regex_unit_match"] = new(IntrinsicId.RegexUnitMatch,
            [("pattern", "string"), ("flags", "string"), ("text", "string"), ("start", "i32"), ("mode", "i32")], "array<f64>?"),
        ["string_unit_length"] = new(IntrinsicId.StringUnitLength, [("s", "string")], "i32"),
        ["string_unit_slice"] = new(IntrinsicId.StringUnitSlice, [("s", "string"), ("from", "i32"), ("to", "i32")], "string"),
        ["string_unit_index_of"] = new(IntrinsicId.StringUnitIndexOf, [("s", "string"), ("needle", "string"), ("from", "i32")], "i32"),
        ["provider_create"] = new(IntrinsicId.ProviderCreate, [("data", "array<string>"), ("index", "i32")], "T"),
        ["provider_not_found"] = new(IntrinsicId.ProviderNotFound,
            [("data", "array<string>"), ("moduleName", "string"), ("digest", "string"), ("typeName", "string")], "void"),
    };

    // A fiber's entry. TypeScript passes a function without parameters or a result: the caller
    // already holds the token the VM passes, and nothing joins the fiber.
    internal const string FiberEntry = "handle";

    // A world service's capability, which is a parameter only.
    private const string WorldService = "Cap<WorldService>";

    // How TypeScript sees a type of the prelude. An i32 argument must be an integer in range, or
    // the call traps; an i64 result is rounded to a number. A result<T> is its value, or
    // its error code, a number.
    internal static string TypeScriptType(string type) => type switch
    {
        "void" or "string" or "bigint" or "T" => type,
        "f64" or "i32" or "i64" => "number",
        "bool" => "boolean",
        "object?" => "unknown",
        FiberEntry => "() => void",
        "array<f64>" => "number[]",
        "array<string>" => "string[]",
        "array<u8>" => "Uint8Array",
        "result<bigint>" => "number | bigint",
        "result<array<u8>>" => "number | Uint8Array",
        _ when type.EndsWith('?') => TypeScriptType(type[..^1]) + " | undefined",   // the missing result is undefined
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No TypeScript form."),
    };

    internal static bool IsDeclaration(Node? node) =>
        node is { Kind: Kind.FunctionDeclaration, Parent.Kind: Kind.SourceFile } &&
        HasSyntacticModifier(node, ModifierFlags.Ambient) && MarkerTags.IntrinsicTag(node) is not null;

    internal static Row? Of(Node declaration) =>
        MarkerTags.IntrinsicTag(declaration) is { } name ? All.GetValueOrDefault(name) : null;
}
