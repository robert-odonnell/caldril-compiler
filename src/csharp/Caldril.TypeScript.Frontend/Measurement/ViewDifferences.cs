using System.Collections.Immutable;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Measurement;

// Where the second checker of a program that has one (CheckedProgram.ProfileChecker) and the language
// checker answer differently (the back-half design,
// section 1.6, measured before the S1 difference check exists): over every node of the
// program's own files that the profile check or lowering asked the view about, the two
// checkers are asked
// - the type at the node (an expression's type, a reference's flow type, a declaration's type);
// - for a call, construction, tagged template or decorator, the resolved signature: which
//   declaration (the overload) and its instantiated text (the substitution of its type
//   parameters);
// - for an expression, its contextual type.
//
// A type difference is classed by the union members' text: "wider" where every member of the
// language's type is a member of the view's (the view's is a wider representation of what the
// language type admits: the case 1.6 can explain as representation-only once the checker's
// relation confirms it), "narrower" for the reverse, "error" where either is the error type,
// and "other". A signature difference is "overload" (another declaration) or "instantiation".
// Only "wider" is a candidate for explanation; the rest is what 1.6 refuses.
internal static class ViewDifferences
{
    private const int TextLimit = 160;

    internal static (ImmutableArray<ViewDifference> Differences, int Compared) Measure(Checker language, Checker view,
        IReadOnlyList<SourceFile> sources, IReadOnlyCollection<Node> asked)
    {
        var order = new Dictionary<SourceFile, int>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < sources.Count; index++)
            order[sources[index]] = index;
        var nodes = asked.Select(node => (Node: node, File: FileOf(node)))
            .Where(entry => entry.Node is not SourceFile && entry.File is not null && order.ContainsKey(entry.File))
            .OrderBy(entry => order[entry.File!]).ThenBy(entry => entry.Node.Pos).ThenBy(entry => entry.Node.End)
            .ThenBy(entry => (int)entry.Node.Kind).ToList();

        var differences = ImmutableArray.CreateBuilder<ViewDifference>();
        foreach (var (node, file) in nodes)
        {
            void Add(string kind, string languageText, string viewText, string @class)
            {
                differences.Add(new ViewDifference(kind, file!.FileName, node.Pos, node.End, node.Kind.ToString(),
                    Clip(languageText), Clip(viewText), @class));
            }

            if (Ask(() => language.GetTypeAtLocation(node)) is { } languageType && Ask(() => view.GetTypeAtLocation(node)) is { } viewType)
            {
                var (languageText, viewText) = (Text(language, languageType), Text(view, viewType));
                if (languageText != viewText)
                    Add("type", languageText, viewText, Classify(language, languageType, view, viewType));
            }
            if (node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.Decorator &&
                Ask(() => language.GetResolvedSignatureAt(node)) is { } languageSignature &&
                Ask(() => view.GetResolvedSignatureAt(node)) is { } viewSignature)
            {
                var (languageText, viewText) = (language.SignatureToString(languageSignature), view.SignatureToString(viewSignature));
                if (!ReferenceEquals(languageSignature.Declaration, viewSignature.Declaration))
                    Add("signature", languageText, viewText, "overload");
                else if (languageText != viewText)
                    Add("signature", languageText, viewText, "instantiation");
            }
            if (Utilities.IsExpressionNode(node))
            {
                var languageContext = Ask(() => language.GetContextualTypeOf(node));
                var viewContext = Ask(() => view.GetContextualTypeOf(node));
                var (languageText, viewText) = (languageContext is null ? "(none)" : Text(language, languageContext),
                    viewContext is null ? "(none)" : Text(view, viewContext));
                if (languageText != viewText)
                    Add("contextual", languageText, viewText, languageContext is null || viewContext is null ? "other" :
                        Classify(language, languageContext, view, viewContext));
            }
        }
        return (differences.ToImmutable(), nodes.Count);
    }

    // A question one checker cannot answer about a node is no answer, not a difference.
    private static T? Ask<T>(Func<T?> question) where T : class
    {
        try
        {
            return question();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static string Text(Checker checker, CheckerType type) => Ask(() => checker.TypeToString(type)) ?? "(unprintable)";

    private static string Classify(Checker language, CheckerType languageType, Checker view, CheckerType viewType)
    {
        if (language.IsErrorTypeOf(languageType) || view.IsErrorTypeOf(viewType))
            return "error";
        var languageMembers = Members(language, languageType);
        var viewMembers = Members(view, viewType);
        return languageMembers.IsSubsetOf(viewMembers) ? "wider" : viewMembers.IsSubsetOf(languageMembers) ? "narrower" : "other";
    }

    private static HashSet<string> Members(Checker checker, CheckerType type) =>
        (type.Flags & TypeFlags.Union) != 0 ? [.. type.Types().Select(member => Text(checker, member))] : [Text(checker, type)];

    private static SourceFile? FileOf(Node node)
    {
        for (Node? current = node; current is not null; current = current.Parent)
            if (current is SourceFile file)
                return file;
        return null;
    }

    private static string Clip(string text)
    {
        var flat = text.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        return flat.Length <= TextLimit ? flat : flat[..TextLimit] + "...";
    }
}

// One question the two checkers answer differently: its kind (type, signature, contextual), the
// node (its file, the checker's offsets and its syntax kind), both answers and the class.
internal sealed record ViewDifference(string Kind, string File, int Start, int End, string NodeKind,
    string Language, string View, string Class);
