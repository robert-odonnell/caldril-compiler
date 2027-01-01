namespace Caldril.TypeScript.Frontend.Findings;

// Declarations, classes and their members, captures and initialization, and the value rules
// the profile checks on expressions (Profiling/Detectors/).
internal static partial class Refusals
{
    // Functions and function values.

    // spec: CMP-HIL-014(10)
    public static readonly ProfileRule OverloadedConstructorValue = new("overloaded-constructor-value", Out, "12.2",
        "A constructor value used through a signature that can pass arguments accepted by none of its declared overloads.");

    public static readonly ProfileRule ThisArgument = new("this-argument", Out, "2.1",
        "A thisArg that the callback does not take: a function has no this, and a method value keeps the object it was read from.");

    // spec: CMP-HIL-010, CMP-HIL-012
    public static readonly ProfileRule ErasedCallback = new("erased-callback", Out, "10",
        "A callback must accept the inputs promised by its stored signature.");

    public static readonly ProfileRule OverloadImplementation = new("overload-implementation", Out, "12.1",
        "An implementation must accept each overload's arguments and keep writes within the types allowed by that overload.");

    // Exporting to separately compiled projects.

    // Classes and their members.

    // Static members.

    public static readonly ProfileRule InheritedStaticConstructor = new("inherited-static-constructor", Out, "9",
        "An inherited static member receives the selected class's constructor only when it is accessible and callable through the declaring class's construct signature.");

    public static readonly ProfileRule StaticReceiverRebinding = new("static-receiver-rebinding", Out, "12.1",
        "An inherited static call cannot use a subclass as the receiver of a private static field on its base.");

    // Captures and initialization.

    public static readonly ProfileRule SkippedAssignment = new("skipped-assignment", Out, "3",
        "A variable or field left unassigned where a condition skips the right side of a '??', or a pattern skips a default, which TypeScript does not see.");

    public static readonly ProfileRule UntypedArrayRead = new("untyped-array-read", Out, "3",
        "A list that begins as [] without a type is not read as a list that leaves out what a function, or another name of it, stores in it.");

    // Values and operators.

    // Not stated in the profile.
    public static readonly ProfileRule VoidSwitch = new("void-switch", Out, "5",
        "A switch value of type void.");

    public static readonly ProfileRule CaseClauseDeclaration = new("case-clause-declaration", Out, "2",
        "A let, const or function declared directly in a case clause used in another clause.");

    public static readonly ProfileRule UnaryPlus = new("unary-plus", Out, "5",
        "Unary + of a value that may be something else than a string, a number or a boolean.");

    public static readonly ProfileRule Comparison = new("comparison", Out, "5",
        "<, <=, > and >= compare two numbers, two strings, or bigints, and nothing else.");

    // Not stated in the profile.
    public static readonly ProfileRule InstanceofRightOperand = new("instanceof-right-operand", Out, "12.1",
        "The right operand of instanceof cannot be a plain function.");

    public static readonly ProfileRule LoneSurrogate = new("lone-surrogate", Out, "5",
        "A lone surrogate in a string: a string is a sequence of Unicode code points, held as UTF-8.");

    // Assertions.

    // Unions.

    public static readonly ProfileRule UnionWrite = new("union-write", Out, "12.1",
        "A write through an unnarrowed union must fit every possible receiver.");

    // using declarations.

    // Arrays.

    public static readonly ProfileRule WritableArrayCovariance = new("writable-array-covariance", Out, "3",
        "Writable array covariance (Dog[] used as Animal[]) is refused for writable arrays and writable tuples.");
}
