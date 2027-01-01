namespace Caldril.TypeScript.Frontend.Ast;

// A tagged template calls its tag with the strings array and each substitution. These are
// questions about the tree as it was parsed and checked: nothing rewrites it. The implicit
// strings-array argument is no node of the tree. Lowering/TaggedCallPlan.cs supplies it.
internal partial class Node
{
    internal bool IsCall => Kind is Kind.CallExpression or Kind.TaggedTemplateExpression;

    // The template of a tagged template, whose text is the call's first argument and not a string.
    internal bool IsTagTemplate => Kind is Kind.TemplateExpression or Kind.NoSubstitutionTemplateLiteral &&
        Parent?.TemplateSlotNode == this;

    // A substitution that a tag receives as an argument, and is not converted to text.
    internal bool IsTagSpan => Kind == Kind.TemplateSpan && Parent!.IsTagTemplate;

    // The parent of an expression, or for a tagged template's substitution the call that takes it.
    internal Node? ArgumentOwner => Parent is { IsTagSpan: true } span ? span.Parent!.Parent : Parent;

    // A tagged template's substitutions, in the order they are written and evaluated.
    internal IEnumerable<Node> TagSubstitutions() => TemplateSlotNode!.Children
        .Where(static child => child.Kind == Kind.TemplateSpan).Select(static span => span.Expression()!);
}
