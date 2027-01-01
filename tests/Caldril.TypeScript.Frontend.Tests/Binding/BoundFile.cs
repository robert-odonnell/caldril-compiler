using System.Globalization;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Match tsoracle/binding.go. Identity is part of the result: two otherwise
// equal symbols pointing at the same declaration must not silently coalesce.
// Use a single numbering for AST attachments, tables and resolver answers.
internal static class BoundFile
{
    public static object Capture(SourceFile file)
    {
        Binder.BindSourceFile(file);
        var nodes = new List<Node>();
        var indices = new Dictionary<Node, int>();
        var pending = new Stack<Node>();
        pending.Push(file);
        while (pending.TryPop(out var node))
        {
            indices.Add(node, nodes.Count);
            nodes.Add(node);
            for (var i = node.Children.Count - 1; i >= 0; i--)
                pending.Push(node.Children[i]);
        }

        int Index(Node? node) => node is null ? -1 : indices[node];
        var ids = new Dictionary<Symbol, int>();
        var symbols = new List<Symbol>();
        int Id(Symbol? symbol)
        {
            if (symbol is null)
                return -1;
            if (ids.TryGetValue(symbol, out var id))
                return id;
            id = symbols.Count;
            ids.Add(symbol, id);
            symbols.Add(symbol);
            return id;
        }

        // Replace an allocation ID only when it names the correct owner.
        object Name(Symbol symbol, string name)
        {
            if (!name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal))
                return Text(name);
            if (name.StartsWith(InternalSymbolName.Prefix + "#", StringComparison.Ordinal) &&
                symbol.Declarations is [var first, ..] && Utilities.GetContainingClass(first)?.Symbol() is { } owner)
            {
                var prefix = Binder.GetSymbolNameForPrivateIdentifier(owner, "");
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                    return new object[] { "private", Id(owner), Text(name[prefix.Length..]) };
            }
            if (symbol.Declarations is [{ ModuleAttributesSlot: { } attributes }, ..])
            {
                var suffix = attributes.Id.ToString(CultureInfo.InvariantCulture);
                if (name.EndsWith("pattern@" + suffix, StringComparison.Ordinal))
                    return new object[] { "pattern", Index(attributes), Text(name[1..^suffix.Length]) };
            }
            return new object[] { "internal", Text(name[1..]) };
        }

        List<object[]> Table(SymbolTable? table)
        {
            var result = new List<object[]>();
            if (table is not null)
                foreach (var (key, value) in table.All())
                    result.Add([Name(value, key), Id(value)]);
            return result;
        }

        var bindings = new List<object[]>(nodes.Count);
        foreach (var node in nodes)
            bindings.Add([(uint)node.Flags, Id(node.Symbol()), Id(node.LocalSymbol()), Index(node.NextContainer), Table(node.Locals())]);
        var globals = Table(file.GlobalExports);
        var patterns = new List<object[]>();
        foreach (var pattern in file.PatternAmbientModules)
            patterns.Add([Text(pattern.Pattern.Text), pattern.Pattern.StarIndex, Id(pattern.Symbol)]);
        var lookup = BoundLookup.Capture(file, nodes, Id, Index);
        var rows = new List<object[]>();
        // Tables can expose additional symbols, e.g. an implicit prototype.
        for (var i = 0; i < symbols.Count; i++)
        {
            var s = symbols[i];
            rows.Add([Name(s, s.Name), (uint)s.Flags, s.Declarations?.Select(Index).ToArray() ?? [], Index(s.ValueDeclaration),
                Id(s.Parent), Id(s.ExportSymbol), Table(s.Members), Table(s.Exports)]);
        }

        return new
        {
            count = file.SymbolCount, external = Index(file.ExternalModuleIndicator), globals, patterns,
            nodes = bindings, symbols = rows, lookup, flow = BoundFlow.Capture(nodes, indices),
            diagnostics = Diagnostics(file.BindDiagnostics),
        };
    }

    private static List<object[]> Diagnostics(List<CheckerDiagnostic>? diagnostics)
    {
        var result = new List<object[]>();
        if (diagnostics is not null)
            foreach (var d in diagnostics)
                result.Add([d.Code, d.Pos, d.End, Text(d.Message), Diagnostics(d.RelatedInformation), (int)d.Category, Diagnostics(d.MessageChain)]);
        return result;
    }

    // The native scanner preserves isolated UTF-16 surrogates in JS strings.
    // Use the same fallback as the syntax comparison for those values.
    private static object Text(string text)
    {
        for (var i = 0; i < text.Length; i++)
            if (char.IsSurrogate(text[i]))
            {
                if (!char.IsSurrogatePair(text, i))
                    return text.Select(static ch => (int)ch).ToArray();
                i++;
            }
        return text;
    }
}
