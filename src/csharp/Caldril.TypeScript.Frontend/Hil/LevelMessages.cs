using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal static class LevelMessages
{
    // spec: CMP-HIL-001(2), CMP-HIL-006(3). Keep the alternative with the ban.
    internal static string Explain(Ban ban, Op op, int level)
    {
        var member = (op.Target is Target.Library target ? target.Name : op.Name)?.Split('.')[^1];
        var (what, instead) = Wording();
        if (op.PatternError is { } error && ban.Name is "unsupported regular expression" or "Annex B syntax")
            return $"This regular expression is not in Caldril at level {level}. {error.Message}";
        // For a bad call the two receiver types do not describe the offending argument.
        if (ban.Name != "a method given what it does not take" && op is { Kind: OpKind.View, From.Text: { Length: > 0 and < 120 } source, Name: { Length: > 0 and < 120 } destination })
        {
            var path = op.Path is { Length: > 0 } part ? $" at '{part}'" : "";
            instead = $"The source type is '{source}' and the destination is '{destination}'{path}. {instead}";
        }
        return $"{what} is not in Caldril at level {level}. {instead}";

        (string, string) Wording()
        {
            // A static binding that needs a host lookup also lowers to Import.
            // Type-only imports and re-exports need no runtime lookup here.
            if (op is { Kind: OpKind.Import, Request.Attributes: not null })
                return ("Using import attributes", "Remove the attributes and name a TypeScript module directly.");
            var messages = ban.Messages;
            if (ban.Name == "using an `any`" && op.Kind is OpKind.Binary or OpKind.Unary)
                // spec: CMP-HIL-006(3). Name the operand that needs narrowing.
                return op.Operands.Any(value => value.TypeOf.Kinds.HasFlag(Kinds.Unknown))
                    ? ("Arithmetic on an `unknown` value", "Narrow the value first. Convert strings explicitly and handle bigint separately.")
                    : ("Arithmetic on an unchecked `any`", "Narrow the value first. Convert strings explicitly and handle bigint separately.");
            if (op is { Kind: OpKind.View, At.Form: "NewExpression", From.Text: { } from } &&
                from.Contains("any", StringComparison.Ordinal) && messages.TryGetValue("constructor", out var constructor))
                return constructor;
            if (messages.TryGetValue("form " + op.At.Form, out var form)) return form;
            if (messages.TryGetValue("kind " + op.Kind, out var kind)) return kind;
            if (member != null && (messages.TryGetValue("member " + member, out var use) || messages.TryGetValue("member *", out use)))
                return (use.Description.Replace("{member}", member, StringComparison.Ordinal), use.Instead);
            return (ban.Description, ban.Instead);
        }
    }
}
