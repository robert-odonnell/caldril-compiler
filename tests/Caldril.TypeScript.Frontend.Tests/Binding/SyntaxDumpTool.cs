using System.Text;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// A small tool for working on the adapter: with RILL_TS_DUMP=<file.ts> it writes the RDPG
// parse tree and the upstream-shaped AST of that file to <file.ts>.dump. Without the
// variable it does nothing.
public sealed class SyntaxDumpTool
{
    [Fact]
    public void DumpsTheParseTreeAndTheAstOfAFile()
    {
        if (Environment.GetEnvironmentVariable("RILL_TS_DUMP") is not { Length: > 0 } path)
            return;
        var text = File.ReadAllText(path);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var dump = new StringBuilder(tree?.Root.Dump() ?? "(no tree)\n");
        foreach (var diagnostic in diagnostics.Freeze().Items)
            dump.AppendLine(diagnostic.Message);
        if (tree is not null && !diagnostics.HasErrors)
        {
            try
            {
                Write(AstBuilder.Build(Path.GetFileName(path), text, tree), 0, dump);
            }
            catch (UnsupportedSyntaxException unsupported)
            {
                dump.AppendLine(unsupported.Message);
            }
        }
        File.WriteAllText(path + ".dump", dump.ToString());
    }

    private static void Write(Node node, int depth, StringBuilder dump)
    {
        dump.Append(' ', depth * 2).Append(node).Append(' ').Append(node.Flags).AppendLine();
        foreach (var child in node.Children)
            Write(child, depth + 1, dump);
    }
}
