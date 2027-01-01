using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Same queries as tsoracle/lookup.go. Each row records the AST index and
// the identities found for value, type, namespace, reference (including
// aliases and export markers), and reference excluding the script globals.
// The remaining columns are AST indices for the value declaration, import,
// export container (both prefix modes) and all value declarations in order.
internal static class BoundLookup
{
    public static object Capture(SourceFile file, List<Node> nodes, Func<Symbol?, int> symbolId, Func<Node?, int> index)
    {
        var resolver = new NameResolver
        {
            Globals = Utilities.IsGlobalSourceFile(file) ? file.Locals() ?? new SymbolTable() : new SymbolTable(),
        };
        var refs = new ReferenceResolver(new ReferenceResolverHooks { ResolveName = resolver.Resolve });
        const SymbolFlags reference = SymbolFlags.Value | SymbolFlags.ExportValue | SymbolFlags.Alias;
        var rows = new List<object[]>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Kind != Kind.Identifier)
                continue;
            int Lookup(SymbolFlags meaning, bool excludeGlobals = false) =>
                symbolId(resolver.Resolve(node, node.Text, meaning, isUse: false, excludeGlobals));

            rows.Add([i, Lookup(SymbolFlags.Value), Lookup(SymbolFlags.Type), Lookup(SymbolFlags.Namespace),
                Lookup(reference), Lookup(reference, excludeGlobals: true),
                index(refs.GetReferencedValueDeclaration(node)), index(refs.GetReferencedImportDeclaration(node)),
                index(refs.GetReferencedExportContainer(node, prefixLocals: false)),
                index(refs.GetReferencedExportContainer(node, prefixLocals: true)),
                refs.GetReferencedValueDeclarations(node).Select(index).ToArray()]);
        }
        return rows;
    }
}
