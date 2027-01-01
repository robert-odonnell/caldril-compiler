using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Findings;

// A finding's identity that survives an edit outside it (the back-half design, section 2.7):
// what reported it (a TypeScript code such as "TS2322" or a profile rule id), the file, the
// declarations around it, the path from the innermost of them to the node it is reported at,
// and its cause. Nothing in it is an ordinal of the finding itself or a line number, so an edit
// in another declaration, or above the finding's declaration, leaves the identity as it was,
// and of two findings of one rule in one function, each keeps its own.
//
// - Container: the enclosing declarations, outermost first, separated by '/'. A named one is
//   `Kind:name`, with `#n` (zero-based) when more than one declaration of that kind and name
//   shares its parent, as overloads do; an anonymous one (an arrow, a function or class
//   expression, a constructor, a static block) is `Kind#n`, n its position among the anonymous
//   declarations of that kind in the same parent. The file itself is "".
// - Anchor: from the container to the node, each step `Kind[i]` with i the child's index among
//   its parent's children; "." when the node is the container itself.
//
// The anchor is the deepest node whose range holds the finding's span. Repairs (stage S8)
// relocate anchors through the edit's own correspondence; this type only names them.
internal readonly record struct FindingIdentity(string Origin, string File, string Container, string Anchor, string Cause)
{
    public override string ToString() => $"{Origin} {File} {(Container.Length == 0 ? "(file)" : Container)} {Anchor} {Cause}";

    // The identity of a finding reported over [start, end) of `file` (the checker's offsets).
    internal static FindingIdentity Of(SourceFile file, int start, int end, string origin, string cause)
    {
        var anchor = AnchorAt(file, start, Math.Max(start, end));
        var container = ContainerOf(anchor);
        return new(origin, file.FileName, PathOf(container), StepsFrom(container, anchor), cause);
    }

    // A finding with no place in a file: its file (or "") and the whole of it.
    internal static FindingIdentity Unplaced(string file, string origin, string cause) => new(origin, file, "", "(whole)", cause);

    private static Node AnchorAt(SourceFile file, int start, int end)
    {
        Node node = file;
        while (true)
        {
            var inner = node.Children.FirstOrDefault(child => child.Pos <= start && end <= child.End && child.Pos < child.End);
            if (inner is null)
                return node;
            node = inner;
        }
    }

    private static bool IsContainer(Node node) => node.Kind is
        Kind.SourceFile or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or Kind.MethodDeclaration or
        Kind.Constructor or Kind.GetAccessor or Kind.SetAccessor or Kind.ClassDeclaration or Kind.ClassExpression or
        Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.EnumDeclaration or Kind.ModuleDeclaration or
        Kind.VariableDeclaration or Kind.PropertyDeclaration or Kind.PropertyAssignment or Kind.ClassStaticBlockDeclaration or
        Kind.MethodSignature or Kind.PropertySignature;

    // The innermost declaration strictly around a node, or the file. A declaration's own name is
    // inside it, so a finding at a function's name has the function as its container.
    private static Node ContainerOf(Node node)
    {
        if (node is SourceFile)
            return node;
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
            if (IsContainer(parent))
                return parent;
        return node;
    }

    private static string? NameOf(Node declaration) =>
        declaration.Name() is { Kind: Kind.Identifier or Kind.PrivateIdentifier or Kind.StringLiteral or Kind.NumericLiteral } name
            ? name.Text : null;

    private static string PathOf(Node container)
    {
        var segments = new List<string>();
        for (var current = container; current is not SourceFile && current.Parent is not null; current = ContainerOf(current))
            segments.Add(Segment(current, ContainerOf(current)));
        segments.Reverse();
        return string.Join("/", segments);
    }

    private static string Segment(Node declaration, Node parent)
    {
        var name = NameOf(declaration);
        var peers = DeclarationsIn(parent).Where(other => other.Kind == declaration.Kind && NameOf(other) == name).ToList();
        var index = peers.FindIndex(other => ReferenceEquals(other, declaration));
        var kind = declaration.Kind.ToString();
        if (name is null)
            return $"{kind}#{index}";
        return peers.Count > 1 ? $"{kind}:{name}#{index}" : $"{kind}:{name}";
    }

    // The declarations whose innermost container is `parent`, in source order.
    private static List<Node> DeclarationsIn(Node parent)
    {
        var found = new List<Node>();
        void Walk(Node node)
        {
            foreach (var child in node.Children)
            {
                if (IsContainer(child))
                    found.Add(child);
                else
                    Walk(child);
            }
        }
        Walk(parent);
        return found;
    }

    private static string StepsFrom(Node container, Node anchor)
    {
        if (ReferenceEquals(container, anchor))
            return ".";
        var steps = new List<string>();
        for (var current = anchor; current is not null && !ReferenceEquals(current, container); current = current.Parent)
            steps.Add($"{current.Kind}[{current.Parent?.Children.IndexOf(current) ?? -1}]");
        steps.Reverse();
        return string.Join("/", steps);
    }
}
