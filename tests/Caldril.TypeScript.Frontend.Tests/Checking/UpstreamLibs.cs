using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// The upstream lib .d.ts files (tsc/internal/bundled/libs), read in place from the pinned
// checkout at test time and never copied into this repository. Upstream's .types baselines are
// produced with them, so the checker comparison loads the same set: the default lib for the
// case's target (lib.es2026.full.d.ts unless @target says otherwise) or the @lib list, with
// every `/// <reference lib="..." />` followed, sorted as upstream's file loader sorts them
// (compiler/fileloader.go sortLibs: by the position of the lib's name in tsoptions.LibMap).
//
// Each lib file is parsed, built and bound once per process and shared by every checker: the
// checker keeps its links in its own tables and clones a symbol before merging into it, as
// upstream does, so the bound files are never changed by a check.
//
// What the RDPG grammar or the AST adapter refuses is not hidden. A file the adapter refuses
// as a whole is retried with
// each refused top-level declaration blanked out (replaced by spaces, so positions and lines
// stay the same), and every blanked declaration is recorded in Refusals for the report.
internal static partial class UpstreamLibs
{
    // A blanked declaration is identified by its original file and range.
    // With no bound declaration, there is no proof that a use referred to
    // it. Report it separately, never infer a cause from a spelling.
    public sealed record LibFile(string Name, SourceFile? File, IReadOnlyList<string> Refusals);

    private static readonly ConcurrentDictionary<string, LibFile> Cache = new(StringComparer.Ordinal);

    private static readonly Lazy<List<(string Key, string File)>> LibMap = new(ReadLibMap);

    public static string LibDirectory => Path.Combine(UpstreamCorpus.RootPath, "tsc", "internal", "bundled", "libs");

    [GeneratedRegex(@"\{Key: ""(?<key>[^""]+)"", Value: ""(?<file>lib\.[^""]+\.d\.ts)""\}")]
    private static partial Regex LibMapEntry();

    [GeneratedRegex(@"^///\s*<reference\s+lib=""(?<name>[^""]+)""\s*/>", RegexOptions.Multiline)]
    private static partial Regex LibReference();

    // tsoptions/declarations_generated.go LibMap, read in place: the key order is the sort
    // priority and the values are the file names.
    private static List<(string Key, string File)> ReadLibMap()
    {
        var path = Path.Combine(UpstreamCorpus.RootPath, "tsc", "internal", "tsoptions", "declarations_generated.go");
        var text = File.ReadAllText(path);
        var start = text.IndexOf("var LibMap", StringComparison.Ordinal);
        var end = text.IndexOf("})", start, StringComparison.Ordinal);
        return [.. LibMapEntry().Matches(text[start..end]).Select(static match => (match.Groups["key"].Value, match.Groups["file"].Value))];
    }

    public static string? LibFileNameOf(string libName)
    {
        var key = libName.Trim().ToLowerInvariant();
        foreach (var (entryKey, file) in LibMap.Value)
        {
            if (entryKey == key)
                return file;
        }
        return null;
    }

    // tsoptions targetToLibMap: the default lib for a target (ES2026 when unset).
    public static string DefaultLibFileName(string? target) => (target?.Trim().ToLowerInvariant()) switch
    {
        null or "" or "es2026" => "lib.es2026.full.d.ts",
        "esnext" => "lib.esnext.full.d.ts",
        "es6" or "es2015" => "lib.es6.d.ts",
        "es5" or "es3" => "lib.d.ts",
        var other => File.Exists(Path.Combine(LibDirectory, $"lib.{other}.full.d.ts")) ? $"lib.{other}.full.d.ts" : "lib.d.ts",
    };

    // The lib files of a program, in upstream's order. `libs` is the @lib list, or null for
    // the target's default lib.
    public static List<LibFile> Load(string? target, IReadOnlyList<string>? libs)
    {
        var roots = libs is { Count: > 0 }
            ? libs.Select(LibFileNameOf).Where(static name => name is not null).Select(static name => name!).ToList()
            : [DefaultLibFileName(target)];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var names = new List<string>();
        var work = new Stack<string>(roots.AsEnumerable().Reverse());
        while (work.Count > 0)
        {
            var name = work.Pop();
            if (!seen.Add(name))
                continue;
            var path = Path.Combine(LibDirectory, name);
            if (!File.Exists(path))
                continue;
            names.Add(name);
            var text = File.ReadAllText(path);
            foreach (var reference in LibReference().Matches(text).Reverse())
            {
                if (LibFileNameOf(reference.Groups["name"].Value) is { } referenced)
                    work.Push(referenced);
            }
        }
        var ordered = names.Select((name, index) => (name, index)).OrderBy(pair => Priority(pair.name)).ThenBy(static pair => pair.index).Select(static pair => pair.name);
        return [.. ordered.Select(static name => Cache.GetOrAdd(name, Build))];
    }

    // The live comparison receives the native program's ordered file list.
    // Preserve its selection exactly, including the empty list for noLib.
    internal static SourceFile LoadExact(string name)
    {
        if (!name.StartsWith("lib.", StringComparison.Ordinal) || !name.EndsWith(".d.ts", StringComparison.Ordinal) ||
            name.Contains('/') || name.Contains('\\'))
            throw new InvalidDataException($"Expected a bundled library basename, got '{name}'.");
        var library = Cache.GetOrAdd(name, Build);
        if (library.File is null || library.Refusals.Count != 0)
            throw new InvalidDataException($"Incomplete library {name}: {string.Join(", ", library.Refusals)}");
        return library.File;
    }

    private static int Priority(string fileName)
    {
        if (fileName is "lib.d.ts" or "lib.es6.d.ts")
            return 0;
        var name = fileName["lib.".Length..^".d.ts".Length];
        var keys = LibMap.Value;
        for (var index = 0; index < keys.Count; index++)
        {
            if (keys[index].Key == name)
                return index + 1;
        }
        return keys.Count + 2;
    }

    private static LibFile Build(string name)
    {
        var text = File.ReadAllText(Path.Combine(LibDirectory, name)).Replace("\r\n", "\n", StringComparison.Ordinal);
        var refusals = new List<string>();
        var file = TryBuild(name, text, out var failure);
        if (file is null)
        {
            // Retry with each refused top-level statement blanked out.
            var builder = new StringBuilder(text);
            foreach (var (start, end) in TopLevelStatements(text))
            {
                var chunk = text[start..end];
                if (TryBuild(name, chunk, out var chunkFailure) is not null)
                    continue;
                var firstLine = chunk.Split('\n')[0].Trim();
                refusals.Add($"[{start},{end}) {chunkFailure}: {firstLine}");
                for (var index = start; index < end; index++)
                {
                    if (builder[index] != '\n')
                        builder[index] = ' ';
                }
            }
            file = TryBuild(name, builder.ToString(), out failure);
            if (file is null)
            {
                refusals.Add("file dropped: " + failure);
                return new LibFile(name, null, refusals);
            }
        }
        file.IsDeclarationFile = true;
        MarkAmbient(file);
        // A binder exception fails the comparison, even on a library file.
        Binder.BindSourceFile(file);
        return new LibFile(name, file, refusals);
    }

    private static SourceFile? TryBuild(string name, string text, out string failure)
    {
        failure = "";
        var diagnostics = new DiagnosticBag(errorLimit: 1000);
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        if (tree is null || diagnostics.HasErrors)
        {
            failure = "parse error in our grammar (" + diagnostics.Freeze().Items.FirstOrDefault()?.Message + ")";
            return null;
        }
        try
        {
            return AstBuilder.Build(name, text, tree);
        }
        catch (UnsupportedSyntaxException unsupported)
        {
            failure = unsupported.Detail ?? "adapter does not build " + unsupported.Rule;
            return null;
        }
    }

    // The top-level statements of a declaration file, by a small scanner: a statement ends at
    // a `;` outside braces, or at a closing brace back at depth 0 that the next token does not
    // continue (a line starting with a letter, a comment or the end of the text).
    private static IEnumerable<(int Start, int End)> TopLevelStatements(string text)
    {
        var index = SkipTrivia(text, 0);
        while (index < text.Length)
        {
            var start = index;
            var depth = 0;
            var end = text.Length;
            for (; index < text.Length; index++)
            {
                var c = text[index];
                if (c == '/' && index + 1 < text.Length && text[index + 1] == '/')
                {
                    var newline = text.IndexOf('\n', index);
                    index = newline < 0 ? text.Length - 1 : newline;
                    continue;
                }
                if (c == '/' && index + 1 < text.Length && text[index + 1] == '*')
                {
                    var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                    index = close < 0 ? text.Length - 1 : close + 1;
                    continue;
                }
                if (c is '"' or '\'' or '`')
                {
                    for (index++; index < text.Length && text[index] != c; index++)
                    {
                        if (text[index] == '\\')
                            index++;
                    }
                    continue;
                }
                if (c is '{' or '(' or '[')
                {
                    depth++;
                }
                else if (c is '}' or ')' or ']')
                {
                    depth--;
                    if (depth == 0 && c == '}')
                    {
                        var next = SkipTrivia(text, index + 1);
                        if (next >= text.Length || char.IsAsciiLetter(text[next]) || text[next] == '@')
                        {
                            end = index + 1;
                            break;
                        }
                    }
                }
                else if (c == ';' && depth == 0)
                {
                    end = index + 1;
                    break;
                }
            }
            yield return (start, Math.Min(end, text.Length));
            index = SkipTrivia(text, Math.Min(end, text.Length));
        }
    }

    private static int SkipTrivia(string text, int index)
    {
        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                index++;
            }
            else if (text[index] == '/' && index + 1 < text.Length && text[index + 1] == '/')
            {
                var newline = text.IndexOf('\n', index);
                index = newline < 0 ? text.Length : newline + 1;
            }
            else if (text[index] == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = close < 0 ? text.Length : close + 2;
            }
            else
            {
                break;
            }
        }
        return index;
    }

    // Upstream's parser sets NodeFlags.Ambient on every node of a declaration file.
    private static void MarkAmbient(Node node)
    {
        node.Flags |= NodeFlags.Ambient;
        foreach (var child in node.Children)
            MarkAmbient(child);
    }
}
