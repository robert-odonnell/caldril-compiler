// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/jsx.go:
// getJsxNamespaceAt, getJsxNamespace, getJsxNamespaceContainerForImplicitImport,
// ast/utilities.go: GetJSXImplicitImportBase and GetJSXRuntimeImport, and
// parser/parser.go: extractPragmas (JSX block-comment directives).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: resolve against supplied declarations only. No transform is selected.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public string? Jsx { get; init; }
    public string? JsxFactory { get; init; }
    public string? JsxFragmentFactory { get; init; }
    public string? JsxImportSource { get; init; }
    public string? ReactNamespace { get; init; }
}

internal sealed partial class Checker
{
    private sealed record JsxContext(Symbol? Runtime, string Factory, string FragmentFactory, bool MissingFragmentFactory);

    private readonly Dictionary<SourceFile, JsxContext> jsxContexts = [];
    private readonly Dictionary<Node, Symbol?> jsxNamespaces = [];

    private Symbol? GetJsxNamespaceAt(Node location)
    {
        if (jsxNamespaces.TryGetValue(location, out var cached))
            return cached;
        var context = GetJsxContextAt(location);

        // The runtime import is file-local, but the classic JSX factory may
        // be shadowed, so resolve its namespace within the tag's own scope.
        var factory = location.Kind == Kind.JsxOpeningFragment ? context.FragmentFactory : context.Factory;
        var container = context.Runtime ?? ResolveName(location, factory, SymbolFlags.Namespace, null, false, false);
        if (ResolveSymbol(container) is { } owner && owner != unknownSymbol &&
            ResolveSymbol(GetSymbol(GetExportsOfSymbol(owner), "JSX", SymbolFlags.Namespace)) is { } candidate &&
            candidate != unknownSymbol)
            return jsxNamespaces[location] = candidate;
        var global = ResolveSymbol(GetGlobalSymbol("JSX", SymbolFlags.Namespace));
        return jsxNamespaces[location] = global != unknownSymbol ? global : null;
    }

    private JsxContext GetJsxContextAt(Node location)
    {
        var file = GetSourceFileOfNode(location);
        return jsxContexts.TryGetValue(file, out var context) ? context : jsxContexts[file] = GetJsxContext(file);
    }

    private JsxContext GetJsxContext(SourceFile file)
    {
        var defaultFactory = compilerOptions.JsxFactory ?? compilerOptions.ReactNamespace ?? "React";
        var factory = defaultFactory;
        var explicitFactory = !string.IsNullOrEmpty(compilerOptions.JsxFactory);
        var fragment = compilerOptions.JsxFragmentFactory;
        var source = compilerOptions.JsxImportSource;
        string? runtime = null;
        foreach (var (name, value) in JsxPragmas(file.SourceText))
            switch (name)
            {
                case "jsx": factory = value; explicitFactory = true; break;
                case "jsxfrag": fragment = value; break;
                case "jsximportsource": source = value; break;
                case "jsxruntime": runtime = value; break;
            }

        Symbol? container = null;
        var automatic = runtime != "classic" &&
            (runtime == "automatic" || !string.IsNullOrEmpty(source) || compilerOptions.Jsx is "react-jsx" or "react-jsxdev");
        if (automatic)
        {
            var package = string.IsNullOrEmpty(source) ? "react" : source;
            var path = package + (compilerOptions.Jsx == "react-jsxdev" ? "/jsx-dev-runtime" : "/jsx-runtime");
            // Like the upstream program's synthesized import, the specifier
            // has a source-file owner but no occurrence in the user's tree.
            var specifier = new Node(Kind.StringLiteral, -1, -1) { Text = path, Parent = file };
            container = GetMergedSymbol(ResolveSymbol(ResolveImportModule(specifier, reportErrors: false)));
            if (container is null || container == unknownSymbol)
            {
                container = null;
                if (FirstJsxTag(file) is { } first)
                    Error(first, Diagnostic.MissingJsxRuntime, path);
            }
        }
        return new JsxContext(container, RootName(factory), RootName(fragment ?? defaultFactory),
            explicitFactory && string.IsNullOrEmpty(fragment));

        static string RootName(string name) => name.IndexOf('.') is var dot && dot >= 0 ? name[..dot] : name;
    }

    private static Node? FirstJsxTag(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind is Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxOpeningFragment)
            return node;
        foreach (var child in node.Children)
            if (FirstJsxTag(child) is { } first)
                return first;
        return null;
    }

    // Only leading block comments participate. The first @-token on a line
    // consumes the rest of that line, even when it is an unrelated directive.
    internal static List<(string, string)> JsxPragmas(string text)
    {
        var result = new List<(string, string)>();
        var prefix = text.AsSpan(0, SkipTriviaAt(text, 0));
        while (prefix.IndexOf('/') is var slash && slash >= 0 && slash + 1 < prefix.Length)
        {
            prefix = prefix[(slash + 1)..];
            if (prefix[0] == '/')
            {
                var end = prefix.IndexOfAny("\r\n\u2028\u2029");
                if (end < 0)
                    break;
                prefix = prefix[end..];
                continue;
            }
            var close = prefix.IndexOf("*/", StringComparison.Ordinal);
            if (close < 0)
                break;
            foreach (var line in prefix[..close].EnumerateLines())
            {
                var rest = line;
                while (rest.IndexOf('@') is var at && at >= 0)
                {
                    rest = rest[(at + 1)..];
                    var name = Word(rest);
                    if (name.IsEmpty)
                        continue;
                    var value = Word(rest[name.Length..].TrimStart());
                    if (!value.IsEmpty && name.StartsWith("jsx", StringComparison.OrdinalIgnoreCase))
                        result.Add((name.ToString().ToLowerInvariant(), value.ToString()));
                    break;
                }
            }
            prefix = prefix[(close + 2)..];
        }
        return result;

        static ReadOnlySpan<char> Word(ReadOnlySpan<char> value)
        {
            var i = 0;
            while (i < value.Length && !char.IsWhiteSpace(value[i]))
                i++;
            return value[..i];
        }
    }
}
