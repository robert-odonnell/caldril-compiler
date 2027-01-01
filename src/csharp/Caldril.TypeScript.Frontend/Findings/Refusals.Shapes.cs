namespace Caldril.TypeScript.Frontend.Findings;

// Structural views, class nominality, writability and the conversions between object, array,
// collection and dictionary storage (Profiling/Detectors/, ShapeRules.cs and the readonly views).
internal static partial class Refusals
{
    // Structural views (profile §3, R1 to R5).

    public static readonly ProfileRule ReadonlyToWritable = new("readonly-to-writable", Out, "3",
        "A readonly member is never viewed as a writable one (R3).");

    public static readonly ProfileRule IntersectionReadonlyWrite = new("intersection-readonly-write", Out, "3",
        "An intersection member is readonly when any constituent declares it readonly.");

    // Class nominality (profile §3, R1).

    public static readonly ProfileRule NominalClass = new("nominal-class", Out, "3",
        "Structural use of a class type (a lookalike object or unrelated class where a class type is expected): class types are nominal (R1).");

    // What a check finds out about an object must stay true (Profiling/Detectors/LastingGuarantees.cs).

    // Conversions the profile excludes (ProfileConversionRefusal). A structure given to a class
    // is NominalClass, a class object read for its prototype is Prototype and a function given
    // to a property bag is FunctionPropertyBag; the other two are these.

    // Arrays, tuples and collections (profile §3, §4).

    // Not stated in the profile.
    public static readonly ProfileRule TupleWritePosition = new("tuple-write-position", Out, "4",
        "The positions of this tuple have different types, and it is not known which one is written here. Write the position as a number, as in 't[0] = value'.");

    // Dictionaries and records (profile §4, §6).

    public static readonly ProfileRule DictionaryAssertion = new("dictionary-assertion", Out, "6",
        "An assertion must establish the required properties and preserve the dictionary's writable value type.");

    public static readonly ProfileRule DictionaryPredicate = new("dictionary-predicate", Out, "6",
        "A type predicate cannot establish the required properties of a mixed dictionary.");

    public static readonly ProfileRule WritableDictionaryValue = new("writable-dictionary-value", Out, "6",
        "A writable dictionary's value type is invariant.");

    public static readonly ProfileRule FiniteRecordKey = new("finite-record-key", Out, "6",
        "The index of a Record over a finite union of literals must belong to its key set.");

    public static readonly ProfileRule FiniteRecordFieldType = new("finite-record-field-type", Out, "6",
        "Writable aliases of a Record over a finite union of literals keep the exact field type.");

    // Keys and 'in' (profile §2, §11).

    // Not stated in the profile.
    public static readonly ProfileRule CompilerMemberName = new("compiler-member-name", Out, "10",
        "A member name does not start with '<>': the compiler names its own members so.");

    // Unions of object types (profile §11).

    // Assertions, predicates and brands (profile §3, §3.1, §11).

    // Members and constructors.
}
