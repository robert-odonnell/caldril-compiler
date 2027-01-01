namespace Caldril.TypeScript.Frontend.Findings;

// Rules shared by the checker and HIL validation.
internal static partial class Refusals
{
    // Section 2: closed keys.

    public static readonly ProfileRule KeyedWrite = new("keyed-write", Out, "2",
        "A write through a closed key requires every candidate to be writable and the stored value to be assignable to each one.");

    // Section 3: static typing.

    public static readonly ProfileRule MappedAccessKey = new("mapped-access-key", Out, "3",
        "The mapped member type must be determined by the input and its selected key.");

    // Section 3.1: generic function values.

    // Section 4: spread, destructuring, object literals.

    public static readonly ProfileRule WritableFieldViews = new("writable-field-views", Out, "4",
        "Writable fields in two views of one object must have the same checked type.");

    // Section 5: values.

    public static readonly ProfileRule ArithmeticOperand = new("arithmetic-operand", Out, "5",
        "An arithmetic operand is of type 'number'.") { TypeScript = [2356, 2362, 2363, 2365, 18046, 18047, 18048, 18049] };

    // Not stated in the profile.
    public static readonly ProfileRule VoidConditionalBranch = new("void-conditional-branch", Out, "5",
        "The branches of a conditional expression used as a value are not of type 'void'.");

    public static readonly ProfileRule AwaitNonPromise = new("await-non-promise", Out, "5",
        "await of an operand that is not a promise is refused.");

    public static readonly ProfileRule DateWithoutInstant = new("date-without-instant", Out, "5",
        "new Date(), Date.now(), local-time operations, setters, toString, locale methods and Intl are unavailable: pass an explicit instant and use UTC operations.");

    // Not stated in the profile.
    public static readonly ProfileRule JsonDirectCall = new("json-direct-call", Out, "5",
        "JSON.parse and JSON.stringify take one explicit argument in a direct call.") { TypeScript = [2554, 2555] };

    // Not stated in the profile.
    public static readonly ProfileRule JsonStore = new("json-store", Out, "5",
        "A value is stored as JsonValue only when its type is JsonValue or one of its members.");

    // Section 6: library.

    public static readonly ProfileRule DeleteOnKeyedDictionary = new("delete-on-keyed-dictionary", Out, "6",
        "delete is refused on a dictionary type that also names required keys, since a key chosen at run time may be one of them.");

    public static readonly ProfileRule StoredConversionMember = new("stored-conversion-member", Out, "6",
        "Number and String used as values are unary functions: a member is reached through the library's own name.");

    public static readonly ProfileRule StoredStringConversion = new("stored-string-conversion", Out, "6",
        "For a String callback whose identity is unknown, pass x => String(x) at the concrete object type.");

    // Not stated in the profile.
    public static readonly ProfileRule FreshArrayElement = new("fresh-array-element", NotBuilt, "6",
        "A library call that builds a fresh array stores elements of the destination's element type.");

    public static readonly ProfileRule UniqueSymbolDeclaration = new("unique-symbol-declaration", Out, "6",
        "A unique symbol type is declared at file scope: [export] const Name: unique symbol = Symbol();.") { TypeScript = [1330, 1331, 1332, 1333, 1334, 1335] };

    public static readonly ProfileRule SymbolKeyedMember = new("symbol-keyed-member", Out, "6",
        "In a fixed layout, a computed member declaration or selection may use a key that the checker resolves to one represented unique symbol declaration.");

    // Not stated in the profile.
    public static readonly ProfileRule UniqueSymbolAssertion = new("unique-symbol-assertion", Out, "6",
        "'as' does not make one symbol another. Use the 'const' that holds the symbol that is meant.");

    // Section 9: classes and their values.

    // Section 10: class members and representation rules.

    // Not stated in the profile.
    public static readonly ProfileRule ReceiverBeforeSuper = new("receiver-before-super", Out, "10",
        "An argument of super(...) cannot use this or super, directly or in an arrow function.") { TypeScript = [17009, 17011] };

    public static readonly ProfileRule ComputedKeyBeforeInitialization = new("computed-key-before-initialization", Out, "10",
        "A computed member key that reads a later const is refused.");

    // Section 11: object types, unions and generics.

    // Section 12.1: out of the profile.

    public static readonly ProfileRule WritableDictionaryNamedProperty = new("writable-dictionary-named-property", Out, "12.1",
        "In a writable dictionary, a key that is readonly or has another type than an index signature that takes it too; index signatures of which some are readonly; and a write to a named property of a readonly dictionary.");

    public static readonly ProfileRule RejectionReason = new("rejection-reason", Out, "12.1",
        "reject() without a reason, rejection with a primitive or a plain object, and Promise.reject with a missing, primitive or plain-object reason.") { TypeScript = [2345, 2554, 2794] };

    // Section 12.2: not built yet.
}
