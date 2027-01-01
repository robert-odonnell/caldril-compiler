namespace Caldril.TypeScript.Frontend.Findings;

// Modules and projects (profile sections 6 "Tokens", 8.3 to 8.7): other TypeScript
// projects, initialization order, composition and providers.
internal static partial class Refusals
{
    public static readonly ProfileRule CompilerWrittenTag = new("compiler-written-tag", Out, "8.7",
        "A '@receiver none', '@classAlias' or '@inert' tag in a source file: only the compiler writes them, in a library's declarations.");

    public static readonly ProfileRule DeclaredIntrinsicRole = new("declared-intrinsic-role", Out, "8.6",
        "A class or interface whose '@intrinsic role(Name)' tag names no role TypeScript can declare, or whose shape is not the role's.");

    public static readonly ProfileRule DeclaredIntrinsicFunction = new("declared-intrinsic-function", Out, "8.6",
        "A 'declare function' whose '@intrinsic name' tag names no intrinsic TypeScript can declare, whose signature is not the intrinsic's, or that is used other than by a call.");

    // Section 6, the provider API.
    public static readonly ProfileRule ProviderTypeHeritage = new("provider-type-heritage", Out, "6",
        "A class that extends or implements Providers, Provider or ProviderKey.") { TypeScript = [2675] };

    public static readonly ProfileRule ProvidersFunctionValue = new("providers-function-value", Out, "6",
        "The function 'providers' as a value other than of a constant that names it (its argument is the name of a provision token).");

    public static readonly ProfileRule CompositionEligibility = new("composition-eligibility", Out, "8.6",
        "A known ineligible class at an unconditional top-level composition call is refused (RILL0350).");

    public static readonly ProfileRule ComposesTag = new("composes-tag", Out, "8.6",
        "The tag @composes names the parameter of a function declaration that takes a generator, whose interface has one method and at most one readonly property.");

    public static readonly ProfileRule ComposedInterfaceClass = new("composed-interface-class", Out, "8.6",
        "A class that declares a composed interface conforms to it, and is closed: a generic class has no verdict.");

    // Section 8.7, other TypeScript projects.
    public static readonly ProfileRule UndescribedDeclaration = new("undescribed-declaration", NotBuilt, "8.7",
        "A declaration or class member the library cannot describe to another project yet.");

    public static readonly ProfileRule PublishedEnumMemberValue = new("published-enum-member-value", Out, "8.7",
        "An enum member without a finite constant value cannot be described to another project.");

    public static readonly ProfileRule PublishedInferredType = new("published-inferred-type", NotBuilt, "8.7",
        "An inferred annotation that does not resolve back to the same checked type: the diagnostic asks for an explicit type.");

    // Not stated in the profile.
    public static readonly ProfileRule PublishedNumericMemberKey = new("published-numeric-member-key", NotBuilt, "8.7",
        "A computed numeric member key that is not finite cannot be published.");

    public static readonly ProfileRule AmbiguousModule = new("ambiguous-module", Out, "8.1",
        "A specifier names one file: it does not fit two files that are listed, or a file of two libraries.");

    public static readonly ProfileRule EffectfulFilesInCycle = new("effectful-files-in-cycle", Out, "8.4",
        "Two effectful files on one cycle of value imports.");

    public static readonly ProfileRule UnorderedEffectfulFiles = new("unordered-effectful-files", Out, "8.4",
        "Two effectful files neither of which imports the other, directly or not.");

    public static readonly ProfileRule UnreachedEffectfulFile = new("unreached-effectful-file", Out, "8.4",
        "The program file must import every effectful file of the project, directly or not.");

    public static readonly ProfileRule ReservedFilePath = new("reserved-file-path", Out, "RMOD-SECTIONS-009(1)",
        "A library's file whose path begins with <, which marks the compiler's own declarations records.");

    // Section 6, "Tokens".
    public static readonly ProfileRule TokenAnnotation = new("token-annotation", Out, "6",
        "A provision token declaration without its explicit annotation Provision<T>.");

    public static readonly ProfileRule ProvisionTokenInterface = new("provision-token-interface", Out, "6",
        "A provision token's T must be a closed, non-generic interface with members, whose own project declares a token for it.");

    public static readonly ProfileRule ProvisionTokenUse = new("provision-token-use", Out, "6",
        "A provision token names a declaration and is no value: only provide and providers take it.");

    public static readonly ProfileRule ProvideDeclaration = new("provide-declaration", Out, "6",
        "provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no arguments, provided once, in an inert file.");

    public static readonly ProfileRule ProvidersArgument = new("providers-argument", Out, "6",
        "The argument of providers(Token) must name the provision declaration.");
}
