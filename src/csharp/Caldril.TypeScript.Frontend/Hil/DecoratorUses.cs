using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-HIL-006(8). One application step can group several
    // decorators. Keep each source use for diagnostics, including on
    // declarations the profile would otherwise reject during layout.
    internal IEnumerable<Op> DecoratorUses()
    {
        foreach (var entry in layout.Files)
        {
            var file = entry.File;
            if (!file.SourceText.Contains('@')) continue;
            Stack<Node> pending = new();
            pending.Push(file);
            while (pending.TryPop(out var node))
            {
                if (node.Kind == Kind.Decorator)
                {
                    var start = ErrorRanges.GetTokenPosOfNode(node, file);
                    var (line, column) = ErrorRanges.GetLineAndCharacterOfPosition(file, start);
                    yield return new(OpKind.Decorate) { At = new(file.FileName, line + 1, column + 1, start, node.End) };
                }
                foreach (var child in node.Children) pending.Push(child);
            }
        }
    }
}
