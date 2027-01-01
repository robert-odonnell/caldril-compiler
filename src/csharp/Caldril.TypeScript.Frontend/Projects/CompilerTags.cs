using Caldril.TypeScript.Frontend.Findings;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Projects;

// Declarations carry the facts the checker needs before linking HIL bodies.
// Reserve the names at the source boundary, including the older spellings.
internal static class CompilerTags
{
    public static MarkerTag ReceiverNone { get; } = new("receiver", "none");
    public static MarkerTag ClassAlias { get; } = new("classAlias", "");

    public static MarkerTag Literal { get; } = new("literal", "");

    // spec: CMP-HIL-004(4). Each tag belongs to one published signature.
    public static MarkerTag RestImplementation { get; } = new("restImplementation", "");
    public static MarkerTag ResultProved { get; } = new("resultProved", "");
    public static MarkerTag PredicateProved { get; } = new("predicateProved", "");

    public static MarkerTag Overload { get; } = new("overload", "");

    public static MarkerTag ReadonlyMethod { get; } = new("readonlyMethod", "");

    // The writer qualifies a hidden type with its file when an inferred
    // type in another file needs it.
    public const string HiddenExport = "<>";

    public const string KeptArrays = "keepsArray";
    public const string RegexFlags = "regexFlags";

    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        ClassAlias.Name, KeptArrays, RegexFlags, Literal.Name, ReadonlyMethod.Name, Overload.Name,
        RestImplementation.Name, ResultProved.Name, PredicateProved.Name,
        // A legacy tag in source still gets the same refusal. None carries
        // information between HIL units.
        "typeOnlyField", "inert", "readsArray", "measures", "memberUses", "jsonKeys", "parameters", "copies", "enumKeys",
    };

    // Whether the static member's body, whichever of its overloads this declaration is, leaves
    // its receiver alone.
    public static bool IgnoresReceiver(Node member) =>
        HasSyntacticModifier(member, ModifierFlags.Static) && member.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor &&
        AstQueries.Implementation(member.Symbol(), member) is { } implementation &&
        !AstQueries.UsesThis(implementation);

    public static bool Has(Node declaration, MarkerTag tag) => MarkerTags.Documented(declaration).Contains(tag);

    public static bool KeepsArray(Symbol parameter)
    {
        if (parameter.Declarations is not [{ Parent: { } owner }] || (owner.Flags & NodeFlags.Ambient) == 0)
            return false;
        var written = owner.Kind == Kind.FunctionType ? FindAncestor(owner, static node => node.Kind == Kind.VariableStatement) : owner;
        return written is not null && MarkerTags.Documented(written).Any(tag => tag.Name == KeptArrays && tag.Text.Split(' ').Contains(parameter.Name));
    }

    // The inferred function type of this binding carries its initializer's type parameters.
    internal static Node? GenericInitializer(Node declaration) =>
        declaration.Kind == Kind.VariableDeclaration && AstQueries.IsConstant(declaration) && declaration.Type() is null &&
        declaration.Initializer() is { } initializer && SkipParentheses(initializer) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } held &&
        held.TypeParameters().Count > 0 ? held : null;

    public static string? RegexFlagsOf(Node variable) =>
        variable is { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.VariableStatement } statement } &&
        (variable.Flags & NodeFlags.Ambient) != 0
            ? MarkerTags.Documented(statement).FirstOrDefault(static tag => tag.Name == RegexFlags)?.Text : null;

    public static void Check(ProjectLayout layout, SourceSpans spans, DiagnosticBag diagnostics)
    {
        foreach (var file in layout.Files)
        {
            if (file.File.SourceText.Contains("@" + ReadonlyMethod.Name, StringComparison.Ordinal))
                Methods(file.File);
            foreach (var specifier in file.File.Statements().SelectMany(static statement =>
                         statement.ImportClauseSlot?.NamedBindingsSlot?.ElementsList ?? statement.ExportClauseSlot?.ElementsList ?? []))
                foreach (var name in (Node?[])[specifier.PropertyName(), specifier.Name()])
                    if (name is { Kind: Kind.StringLiteral } && name.Text.StartsWith(HiddenExport, StringComparison.Ordinal))
                        spans.Error(diagnostics, name, $"Use another name than '{name.Text}': only the compiler writes a name that begins with '{HiddenExport}', in a library's declarations, for a type that the library does not export.",
                            Refusals.CompilerWrittenTag);
        }

        foreach (var file in layout.Files)
        foreach (var statement in Declarations(file.File.Statements()))
        {
            Refuse(statement);
            if (statement.Kind == Kind.ClassDeclaration)
                foreach (var member in statement.Members())
                    Refuse(member);
        }

        static IEnumerable<Node> Declarations(IEnumerable<Node> statements) =>
            statements.SelectMany(static statement => statement is { Kind: Kind.ModuleDeclaration } && statement.Body() is { } body
                ? Declarations(body.Kind == Kind.ModuleDeclaration ? [body] : body.Statements()) : [statement]);

        void Methods(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind is Kind.MethodSignature)
                Refuse(node);
            foreach (var child in node.Children)
                Methods(child);
        }

        void Refuse(Node declaration)
        {
            foreach (var tag in MarkerTags.Documented(declaration))
                if (tag == ReceiverNone || Reserved.Contains(tag.Name))
                    spans.Error(diagnostics, declaration, $"Remove the tag '@{(tag.Name + " " + tag.Text).TrimEnd()}'. This name is reserved for compiler-generated declarations.",
                        Refusals.CompilerWrittenTag);
        }
    }
}
