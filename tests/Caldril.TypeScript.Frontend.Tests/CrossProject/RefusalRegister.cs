namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// An entry of the refusal register (design section 7): the cells where a boundary does not
// equal the oracle, B0, and why. A cell matches an entry when its construct, position and
// boundary are listed (or "*") and its outcome has the entry's kind and contains its text. The
// register only shrinks: each migration step names the entries it removes. A cell that differs
// from B0 and matches no entry is a regression.
internal sealed record RegisterEntry(
    string Id,
    string[] Constructs,
    string[] Positions,
    string[] Boundaries,
    string Kind,
    string Contains,
    string Reason,
    string Reference,
    string RetiredBy);

// A tampered library and the message it must produce (design section 7, "Negative cells").
// Until the step that adds the check, a cell records today's behaviour or waits.
internal sealed record NegativeCell(string Id, string Title, string Checked, string Pending);

internal static class RefusalRegister
{
    public static readonly RegisterEntry[] Entries =
    [
        new("generic-overload", ["generic-overload"], ["fn-param"], ["B2", "B3", "B4"], "REFUSED", "exporting a generic overload to a separately compiled project",
            "a generic overload across separately compiled projects", "profile 8.7 \"Function overloads\"", "M5 (4): Overload rows"),
        new("const-literal-union", ["const-literal-union"], ["binding"], ["B2", "B3", "B4"], "REFUSED", "is not assignable to type '\"off\" | \"on\"'",
            "a copy of another project's constant whose type is a union of literals keeps that union, as TypeScript's own declarations make it", "profile 8.7 \"Declarations\"", "nothing: TypeScript does the same between projects; annotate the copy"),
    ];

    public static readonly NegativeCell[] NegativeCells =
    [
        new("other-form", "a use whose form in the contract is not the one its declaration gives", "importer", "checked (ProjectPositionTests.APositionHeldInAnotherFormIsRefusedWhereItIsUsed)"),
        new("old-table", "a library with the named-type table of an older compiler", "importer", "checked (TypeRulesTests.AModuleBuiltWithOtherTypeRulesMustBeRebuilt)"),
        new("no-number", "a library without the number of its type rules", "importer", "checked (TypeRulesTests.AModuleBuiltWithOtherTypeRulesMustBeRebuilt)"),
        new("other-number", "a library built with other type rules", "importer", "checked (TypeRulesTests.AModuleBuiltWithOtherTypeRulesMustBeRebuilt)"),
        new("kind-d-export", "a kind D nominal in an exported position", "producer", "checked (TypeRulesTests.TheProducerRefusesAModulePrivateClassInAnExport)"),
        new("forged-object-holds", "a forged object-holds row whose value disagrees at run time (traps TypeMismatch)", "VM",
            "not built: forging it consistently also needs forged DECLARATIONS text"),
        new("loader-rules", "one tampered image per VM-LOAD-020 rule", "loader", "M6: after G2"),
    ];

    public static RegisterEntry? Match(Cell cell, Outcome outcome) => Entries.FirstOrDefault(entry =>
        (entry.Constructs is ["*"] || entry.Constructs.Contains(cell.Construct.Id)) &&
        (entry.Positions is ["*"] || entry.Positions.Contains(cell.Position.Id)) &&
        entry.Boundaries.Contains(cell.Boundary) &&
        entry.Kind == outcome.Kind &&
        outcome.Detail.Contains(entry.Contains, StringComparison.Ordinal));
}
