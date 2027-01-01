namespace Caldril.TypeScript.Frontend.Findings;

// The language surface, statements, operators, modules and namespaces, globalThis and the
// library's fixed objects: including checks on ambient library bindings.
internal static partial class Refusals
{
    public static readonly ProfileRule DeclareOnValue = new("declare-on-value", Out, "2",
        "declare on a value: only source files and linked modules provide values.") { TypeScript = [1031, 1038] };

    public static readonly ProfileRule With = new("with", Out, "2",
        "with.") { TypeScript = [1101, 1300, 2410] };

    public static readonly ProfileRule Decorators = new("decorators", Out, "2",
        "Decorators (they rewrite a class or member as it is defined).") { TypeScript = [1206, 1249] };

    public static readonly ProfileRule ComputedBase = new("computed-base", Out, "2",
        "A base computed by a call (extends mixin(Base)).");

    // Not stated in the profile.
    public static readonly ProfileRule ConstructorResult = new("constructor-result", Out, "10",
        "return with a value other than this in a constructor, which replaces the object new created.");

    public static readonly ProfileRule ThrowNonClassObject = new("throw-non-class-object", Out, "2",
        "Throwing anything but an object of a class: throw \"text\", an array, an object literal or a function is refused where it is thrown.");

    public static readonly ProfileRule InvalidTemplateEscape = new("invalid-template-escape", Out, "2",
        "Invalid escapes in a template piece.");

    public static readonly ProfileRule ReservedWordName = new("reserved-word-name", Out, "2",
        "await and yield as names.") { TypeScript = [1212, 1213, 1214, 1262, 1359] };

    public static readonly ProfileRule LineSeparators = new("line-separators", Out, "2",
        "U+2028 and U+2029 as line terminators (characters only inside strings and templates).");

    public static readonly ProfileRule NextLine = new("next-line", Out, "2",
        "NEXT LINE (U+0085) as white space.");

    // Not stated in the profile.
    public static readonly ProfileRule EscapedKeywordName = new("escaped-keyword-name", Out, "2",
        "A reserved word spelled with Unicode escapes as a property name.");

    // Not stated in the profile.
    public static readonly ProfileRule Jsx = new("jsx", Out, "2",
        "JSX elements: they require a rendering runtime.");

    // Not stated in the profile: TypeScript's own grammar error (TS1197), kept at the profile gate.
    public static readonly ProfileRule CatchVariableInitializer = new("catch-variable-initializer", Out, "2",
        "A catch clause variable with an initializer.");

    // Not stated in the profile: TypeScript's own grammar error (TS1123), kept at the profile gate.
    public static readonly ProfileRule EmptyForDeclarationList = new("empty-for-declaration-list", Out, "2",
        "An empty variable declaration list in a for…in or for…of head.");

    // Not stated in the profile.
    public static readonly ProfileRule InstantiationExpression = new("instantiation-expression", NotBuilt, "3",
        "Type arguments without a call (f<T>) for a stored generic function, a class or a function of another project.");

    // Section 5, values.
    public static readonly ProfileRule BooleanOperands = new("boolean-operands", Out, "5",
        "if, while, for, !, &&, || and ?: take a boolean, or a value that is always true in JavaScript when it is there, and then test presence; a type with \"\", 0, 0n or false in it is refused.");

    public static readonly ProfileRule AbsentComparison = new("absent-comparison", Out, "5",
        "A strict comparison with null or undefined needs a value whose type includes that absent value.");

    public static readonly ProfileRule ArrayIndexKey = new("array-index-key", Out, "5",
        "An array or typed array is indexed by a number: a string key, the text of a position included, is refused.");

    public static readonly ProfileRule StringIndexKey = new("string-index-key", Out, "5",
        "A string is indexed by a numeric code-point position.");

    // Section 6, the library.
    public static readonly ProfileRule LiteralCaseMapping = new("literal-case-mapping", Out, "6",
        "Uppercase, Lowercase, Capitalize or Uncapitalize of a literal that TypeScript maps otherwise than the runtime, whose Unicode version is newer.");

    public static readonly ProfileRule StatefulRegex = new("stateful-regex", Out, "6",
        "test and exec are refused for a pattern with g or y, where JavaScript would continue from the last call.");

    // Out of the profile: a search does work proportional to the pattern times the text (INTRINSIC-012(3)),
    // and matching with backreferences has no such bound.
    public static readonly ProfileRule RegexBackreference = new("regex-backreference", Out, "6",
        "A regular expression literal with a backreference or a numeric escape.");

    public static readonly ProfileRule ReplacementGroup = new("replacement-group", Out, "6",
        "A replacement string names only groups that its pattern has: $<name> of another would drop the text.");

    public static readonly ProfileRule FlatDepth = new("flat-depth", Out, "6",
        "An explicit depth of flat must have a statically known nonnegative integer value.");

    public static readonly ProfileRule SortWithoutComparator = new("sort-without-comparator", Out, "6",
        "Without a comparator, sort() orders strings by Unicode code point; other element types pass an explicit comparator.");

    public static readonly ProfileRule ConsolePrinting = new("console-printing", NotBuilt, "6",
        "A value without a representation, a map of the native host and an object whose toString() cannot be called have no text, also inside another value.");

    public static readonly ProfileRule ResizableArrayBuffer = new("resizable-array-buffer", Out, "6",
        "A buffer cannot be resized: ArrayBuffer is a fixed number of bytes.");

    public static readonly ProfileRule DictionaryEnumeration = new("dictionary-enumeration", Out, "6",
        "Object.keys, Object.values and Object.entries of anything but a dictionary or an object with declared members and no methods.");

    public static readonly ProfileRule DictionaryOwnership = new("dictionary-ownership", Out, "6",
        "Object.hasOwn takes a dictionary, or a const that holds an object literal and that nothing else holds: another object can have more members than its type names.");

    public static readonly ProfileRule SymbolOutsideDeclaration = new("symbol-outside-declaration", Out, "6",
        "Every use of Symbol outside the declaration of a symbol or a provision token and the fixed method-key forms.");

    // Not stated in the profile; CMP-TOKEN-004(2).
    public static readonly ProfileRule ProvideAtTopLevel = new("provide-at-top-level", Out, "6",
        "provide is only a top-level declaration.");

    public static readonly ProfileRule GlobalThisMember = new("global-this-member", Out, "6",
        "globalThis selects a declared global or a declared member of one, by a literal name, and only reads it.");

    public static readonly ProfileRule GlobalThisUse = new("global-this-use", Out, "6",
        "globalThis is available only for static selection and type queries: as an object value, by dynamic lookup or through optional chaining it is refused.");

    public static readonly ProfileRule LibraryBindingWrite = new("library-binding-write", Out, "6",
        "The library's bindings are read-only, by their names and through globalThis.");

    public static readonly ProfileRule GlobalThisTokenOperations = new("global-this-token-operations", Out, "6",
        "Symbol and provider operations require their declared names directly, not through globalThis.");

    public static readonly ProfileRule DynamicImport = new("dynamic-import", Out, "8.2",
        "Dynamic import() and import.meta.") { TypeScript = [1326, 1450] };

    public static readonly ProfileRule TripleSlash = new("triple-slash", Out, "8.2",
        "Triple-slash directives.");

    public static readonly ProfileRule ImportAttributes = new("import-attributes", Out, "8.2",
        "Import attributes (with { type: ... }): nothing selects another kind of module.") { TypeScript = [1454] };

    public static readonly ProfileRule ImportPhases = new("import-phases", Out, "8.2",
        "Import phases (import defer, import source).") { TypeScript = [18058, 18059, 18111, 18112, 18117] };

    // Not stated in the profile, which states the members 8.3 builds.
    public static readonly ProfileRule NamespaceBuiltInMember = new("namespace-built-in-member", Out, "8.3",
        "A namespace export named like a property its object already owns or inherits a setter for: assigning it creates no field.");

    public static readonly ProfileRule InterfaceClassMerge = new("interface-class-merge", Out, "10",
        "An interface with a class's name: merging an interface into a class would declare fields or methods that no instance stores or implements.");

    public static readonly ProfileRule ValueText = new("value-text", Out, "10",
        "A text conversion calls the toString() the value's type declares: a type that declares none, an array, a function, a Map, a Set and a promise have no text.");

    // Not stated in the profile.
    public static readonly ProfileRule GeneratorResultWrite = new("generator-result-write", Out, "12.1",
        "The fields of a generator result are read only.");

    // Section 12.1, out of the profile.
    public static readonly ProfileRule AmbientNamespaceValues = new("ambient-namespace-values", Out, "12.1",
        "Ambient namespaces and quoted module declarations (declare module \"m\") that supply or augment values.") { TypeScript = [1234] };

    public static readonly ProfileRule LibraryGlobalAugmentation = new("library-global-augmentation", Out, "12.1",
        "A global augmentation published by a library.");

    // Section 12.2, not built yet.
    public static readonly ProfileRule InferConditionalConstraint = new("infer-conditional-constraint", NotBuilt, "12.2",
        "infer U extends C in a conditional type, where the constraint C is itself a conditional type.");
}
