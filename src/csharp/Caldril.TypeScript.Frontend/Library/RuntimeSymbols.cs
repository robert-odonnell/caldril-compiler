using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Library;

// The runtime library's declarations in lib.profile.d.ts that lowering binds to the runtime
// library's helpers or to VM primitives (phase-3/19-runtime-library-start.md): Array<T> and
// ReadonlyArray<T>, String, Math, Number and the global functions. Lowering recognises a
// member by its declaring symbol here, never by its name alone, so a member of a user's class
// is never mistaken for one of these; within one of these symbols the member's name selects
// the binding, and a name without a binding is refused.
//
// Read once per process from the shared ProfileLibrary; a library without these declarations
// is a build defect and throws.
internal sealed class RuntimeSymbols
{
    private static readonly Lazy<RuntimeSymbols> Shared = ProfileLibrary.SharedTable(static () => new RuntimeSymbols(ProfileLibrary.Instance));

    private readonly SourceFile file;

    private RuntimeSymbols(ProfileLibrary library)
    {
        file = library.File;
        functions = [Global("Function"), Global("CallableFunction"), Global("NewableFunction")];
        ObjectConstructor = Global("ObjectConstructor");
        Json = Global("JSON");
        JsonGlobal = Global("JsonGlobal");
        JsonValue = Global("JsonValue");
        JsonObject = Global("JsonObject");
        Array = Global("Array");
        ArrayConstructor = Global("ArrayConstructor");
        Promise = Global("Promise");
        PromiseConstructor = Global("PromiseConstructor");
        TemplateStringsArray = Global("TemplateStringsArray");
        ReadonlyArray = Global("ReadonlyArray");
        Boolean = Global("Boolean");
        BooleanConstructor = Global("BooleanConstructor");
        BooleanConversion = Global("BooleanConversion");
        StringConversion = Global("StringConversion");
        StringConvertible = Global("StringConvertible");
        String = Global("String");
        Date = Global("Date");
        RegExp = Global("RegExp");
        RegExpMatch = Global("RegExpMatchArray");
        RegExpGroups = Global("RegExpGroups");
        byteViews = Enum.GetValues<ByteViewKind>().ToDictionary(kind => Global(kind.ToString()));
        TypedArray = Global("ProfileTypedArray");
        StringConstructor = Global("StringConstructor");
        Math = Global("Math");
        Number = Global("Number");
        NumberConstructor = Global("NumberConstructor");
        NumberConversion = Global("NumberConversion");
        BigInt = Global("BigInt");
        BigIntConstructor = Global("BigIntConstructor");
        ParseInt = Global("parseInt");
        ParseFloat = Global("parseFloat");
        IsNaN = Global("isNaN");
        IsFinite = Global("isFinite");
        uriFunctions = [Global("encodeURIComponent"), Global("decodeURIComponent"), Global("encodeURI"), Global("decodeURI")];
        NaN = Global("NaN");
        Infinity = Global("Infinity");
    }

    public static RuntimeSymbols Instance => Shared.Value;

    // `interface Array<T>`, `interface ReadonlyArray<T>`: the members of T[] and readonly T[].
    public Symbol Array { get; }

    public Symbol ArrayConstructor { get; }

    public Symbol ObjectConstructor { get; }

    // `interface Function` and the two that TypeScript gives a value with call or construct signatures.
    private readonly Symbol[] functions;
    public bool IsFunctionMember(Symbol member) => member.Parent is { } owner && functions.Contains(owner) && IsDeclaredHere(member);

    public Symbol Json { get; }
    public Symbol JsonGlobal { get; }
    public Symbol JsonValue { get; }
    public Symbol JsonObject { get; }

    public bool IsRegexType(Symbol symbol) => symbol == RegExp || symbol == RegExpMatch;

    private readonly Dictionary<Symbol, ByteViewKind> byteViews;
    public Symbol TypedArray { get; }
    public bool IsByteViewDeclarer(Symbol symbol) => symbol == TypedArray || byteViews.ContainsKey(symbol);

    public bool IsJsonObject(Symbol? symbol) =>
        ReferenceEquals(symbol, JsonObject) && IsDeclaredHere(JsonObject);

    public Symbol Promise { get; }

    public Symbol PromiseConstructor { get; }

    public Symbol TemplateStringsArray { get; }

    public Symbol ReadonlyArray { get; }

    // `interface String` and `declare var String: StringConstructor`: one merged symbol, whose
    // members are a string's and whose value is String(x)'s callee.
    public Symbol Boolean { get; }
    public Symbol BooleanConstructor { get; }
    public Symbol BooleanConversion { get; }
    public Symbol StringConversion { get; }
    public Symbol StringConvertible { get; }

    public Symbol String { get; }
    public Symbol Date { get; }
    public Symbol RegExp { get; }
    public Symbol RegExpMatch { get; }
    public Symbol RegExpGroups { get; }

    // String.fromCodePoint and String(x)'s call signature.
    public Symbol StringConstructor { get; }

    // `interface Math` and `declare var Math: Math`, merged.
    public Symbol Math { get; }

    // `declare var Number: NumberConstructor` (merged with `interface Number`).
    public Symbol Number { get; }

    // Number.EPSILON and the rest, Number.isInteger and the rest.
    public Symbol NumberConstructor { get; }
    public Symbol NumberConversion { get; }
    public Symbol BigInt { get; }
    public Symbol BigIntConstructor { get; }

    public Symbol ParseInt { get; }

    private readonly Symbol[] uriFunctions;

    public Symbol ParseFloat { get; }

    public Symbol IsNaN { get; }

    public Symbol IsFinite { get; }

    public Symbol NaN { get; }

    public Symbol Infinity { get; }

    // The declaring symbol of a library member that has a binding: an interface above, when
    // the member is declared only in the library (a user's interface merged into Array is the
    // program's, and has none).
    public Symbol? OwnerOf(Symbol member) =>
        member.Parent is { } parent && IsBindable(parent) && IsDeclaredHere(member) ? parent : null;

    // Whether a name the program reads is the library's own global (`Math`, `Object`), not a
    // value of the program's.
    public bool IsLibraryGlobal(Symbol symbol) => IsDeclaredHere(symbol);

    private bool IsBindable(Symbol parent) =>
        parent == Date || IsRegexType(parent) || IsByteViewDeclarer(parent) ||
        ReferenceEquals(parent, JsonGlobal) || ReferenceEquals(parent, Promise) || ReferenceEquals(parent, ObjectConstructor) || ReferenceEquals(parent, CollectionSymbols.Instance.MapConstructor) || ReferenceEquals(parent, ArrayConstructor) || ReferenceEquals(parent, PromiseConstructor) || ReferenceEquals(parent, Array) || ReferenceEquals(parent, ReadonlyArray) || ReferenceEquals(parent, TemplateStringsArray) || ReferenceEquals(parent, String) ||
        ReferenceEquals(parent, Number) || ReferenceEquals(parent, BigInt) || ReferenceEquals(parent, BigIntConstructor) || ReferenceEquals(parent, StringConstructor) || ReferenceEquals(parent, Math) || ReferenceEquals(parent, NumberConstructor);

    internal bool IsDeclaredHere(Symbol symbol) =>
        symbol.Declarations is { Count: > 0 } declarations && declarations.All(declaration => GetSourceFileOfNode(declaration) == file);

    private Symbol Global(string name) =>
        file.Locals()?.Get(name) ?? throw new InvalidOperationException($"The new TypeScript compiler's library {ProfileLibrary.FileName} is broken: it declares no '{name}'.");
}
