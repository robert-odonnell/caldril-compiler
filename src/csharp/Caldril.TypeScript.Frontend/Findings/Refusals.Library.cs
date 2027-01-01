namespace Caldril.TypeScript.Frontend.Findings;

// The library's rules (profile section 6), its collections, iteration and generators
// (sections 2, 4, 5 and 10), and the profile's assignability relation (section 3).
internal static partial class Refusals
{
    // Assignability.

    public static readonly ProfileRule ProfileAssignability = new("profile-assignability", Out, "3",
        "The profile's assignability relation refuses what only TypeScript accepts: bivariant method parameters, writable array and tuple covariance, and a number as a numeric enum's value.");

    public static readonly ProfileRule FilterNever = new("filter-never", Out, "3",
        "A filter whose predicate narrows the element type to never is refused: no element could pass it.");

    // Isolates.

    public static readonly ProfileRule IsolatedFunction = new("isolated-function", Out, "6",
        "runIsolated takes an arrow function or function expression written at the call, which captures only strings, numbers and booleans and assigns none of them.");

    public static readonly ProfileRule IsolatedOptions = new("isolated-options", Out, "6",
        "runIsolated's options are an object literal written at the call, whose properties are named without computed keys, methods or spreads.");

    // Arrays and collections.

    public static readonly ProfileRule ArrayHole = new("array-hole", Out, "5",
        "Arrays are dense (no holes), so an array literal with a hole ([1, , 3]) is refused.");

    public static readonly ProfileRule ArrayLengthGrowth = new("array-length-growth", Out, "5",
        "A longer length is refused: a.length += n and a.length++ at compile time, each saying to append with push.");

    public static readonly ProfileRule UnwrittenArraySlot = new("unwritten-array-slot", Out, "6",
        "A slot of new Array<T>(n) holds no value until it is written. Where T has no absent value, the array is filled where it is made: new Array<T>(n).fill(value).");

    // Not stated in the profile.
    public static readonly ProfileRule FilterUnknownTest = new("filter-unknown-test", Out, "12.1",
        "A filter that narrows the element type must check the elements it retains.");

    // Not stated in the profile.
    public static readonly ProfileRule DictionaryLiteral = new("dictionary-literal", Out, "12.1",
        "A computed dictionary entry has to fit every key that the expression may select.");

    public static readonly ProfileRule WeakCollectionKey = new("weak-collection-key", Out, "6",
        "A WeakMap or WeakSet key is a non-null object, function or array, compared by identity; a primitive, string or nullable key type is refused.");

    // Destructuring.

    public static readonly ProfileRule DestructuringComputedKey = new("destructuring-computed-key", Out, "2",
        "A computed key in a destructuring pattern (const { [k]: v } = o) is a constant: its type is one string or number.") { TypeScript = [18064] };

    // Iteration and generators.

    public static readonly ProfileRule IterableIdentity = new("iterable-identity", Out, "6",
        "An Iterable<T> or an Iterator<T> may hold an object made to iterate its source, so nothing that would tell the two apart is asked of it: identity, instanceof, 'in', Array.isArray, an assertion, or conversion to unknown or object.");

    public static readonly ProfileRule MethodIdentity = new("method-identity", Out, "10",
        "A method that is read is a function bound to its object, so a method of one object is not compared with the same method of another.");

    public static readonly ProfileRule IteratorProtocol = new("iterator-protocol", Out, "12.1",
        "An iterator must accept the arguments used by its consumer on early exit and return values at the required await depth.");

    public static readonly ProfileRule GeneratorYieldInFinally = new("generator-yield-in-finally", NotBuilt, "10",
        "A yield or yield* in the generator's own finally is refused because a pending exception would lose its original raise site.");

    public static readonly ProfileRule GeneratorRethrowAfterYield = new("generator-rethrow-after-yield", NotBuilt, "10",
        "A lexical rethrow of an unassigned catch binding is refused when yield or yield* can separate it from the catch that bound it (VM-TRAP-008).");

    // Not stated in the profile (RMOD-TEMPLATE-007(1), Lowerer.BoundMethods.cs).
    public static readonly ProfileRule ExportedGenericOverride = new("exported-generic-override", NotBuilt, "8.7",
        "An overridden method of an exported class with a base class or type parameters has at most sixteen type parameters of its own, and its overrides declare object types with a type parameter where it does.");

    // Library functions and values.

    public static readonly ProfileRule LibraryFunctionValue = new("library-function-value", NotBuilt, "6",
        "Other library functions are called where named: write an arrow that selects the intended arguments.");

    public static readonly ProfileRule JoinElementText = new("join-element-text", Out, "10",
        "An element of join calls the toString() that its static type declares or inherits, accessible and callable with no arguments.");

    public static readonly ProfileRule ReplacementDirective = new("replacement-directive", NotBuilt, "6",
        "Replacement directives ($$, $&, dollar-backtick and $') are refused for a literal and throw RangeError in a computed replacement.");

    // Not stated in the profile.
    public static readonly ProfileRule JsonStringify = new("json-stringify", Out, "5",
        "JSON.stringify refuses a call that could return undefined, require a user serialization hook, or lose JSON-visible properties or their order.");

    public static readonly ProfileRule TimerRegistration = new("timer-registration", Out, "12.1",
        "A timer takes a callable handler and supplies arguments accepted by that handler.");

    // Tasks.
}
