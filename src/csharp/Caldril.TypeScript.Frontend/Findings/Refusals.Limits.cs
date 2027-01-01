namespace Caldril.TypeScript.Frontend.Findings;

// The compilation's limits (CMP-DRIVER-008(3), RDPG-RECOVERY-017 and RDPG-RECOVERY-020): a program past one is refused with
// the kind Limit and produces no module. Their section is the specification clause that sets them.
internal static partial class Refusals
{
    public static readonly ProfileRule ParserNesting = new("parser-nesting", Limit, "RDPG-RECOVERY-017(1)",
        "Parser nesting is bounded at 512 open nodes and guard trial parses, and by the compiler's execution stack.");

    public static readonly ProfileRule ParserWork = new("parser-work", Limit, "RDPG-RECOVERY-020(2)",
        "The work a parse may do is bounded, at the runtime's default for the source's size.");

    public static readonly ProfileRule CompilationLimit = new("compilation-limit", Limit, "CMP-DRIVER-008(3)",
        "A compilation is bounded by the total source size, the error cap and its allocation budget.");

    public static readonly ProfileRule ImportDiscoveryLimit = new("import-discovery-limit", Limit, "CMP-DRIVER-008(3)",
        "Discovering a program's imports is bounded by the compilation's allocation budget.");

    public static readonly ProfileRule StageLimit = new("stage-limit", Limit, "CMP-DRIVER-008(3)",
        "A stage that reaches a compilation limit cannot represent the program, and the compilation produces no module.");

    public static readonly ProfileRule TypeExpansionLimit = new("type-expansion-limit", Limit, "CMP-DRIVER-008(3)",
        "The type system's work and depth limits bound the expansion of a type.");

    public static readonly ProfileRule SourceLimit = new("source-limit", Limit, "CMP-DRIVER-008(3)",
        "In an analysis, a source that reaches its own allocation budget, the parser's nesting or work limit or a checker type limit is refused, and the other sources are still analysed.");

    public static readonly ProfileRule CheckerLimit = new("checker-limit", Limit, "CMP-DRIVER-008(3)",
        "The checker's work and depth limits apply to every compilation: a type that reaches one is refused.");
}
