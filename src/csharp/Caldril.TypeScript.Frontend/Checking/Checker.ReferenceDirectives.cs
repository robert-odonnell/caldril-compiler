// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/parser/parser.go:
// extractPragmas and processPragmasIntoFields, compiler/filesparser.go and
// compiler/fileloader.go: getSourceFileFromReference, resolveTripleslashPathReference,
// resolveTypeReferenceDirectives, and module/resolver.go: resolveTypeReferenceDirective.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: the project has already been supplied. Report unresolved references at
// their values without discovering files, adding imports or changing the profile.
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public bool NoResolve { get; init; }
    public bool? AllowJs { get; init; }
    public bool? CheckJs { get; init; }
}

internal sealed partial class Checker
{
    private readonly Func<SourceFile, string, bool, bool>? resolvesTypeReference;
    private Dictionary<string, SourceFile>? referenceFiles;

    private void CheckReferenceDirectives(SourceFile file)
    {
        if (compilerOptions.NoResolve)
            return;
        var text = file.SourceText;
        var start = 0;
        if (text.StartsWith("#!", StringComparison.Ordinal))
        {
            start = text.AsSpan().IndexOfAny("\r\n\u2028\u2029");
            if (start < 0)
                return;
        }
        var end = SkipTriviaAt(text, start);
        while (start < end)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var slash = text.IndexOf('/', start, end - start);
            if (slash < 0 || slash + 1 >= end)
                return;
            if (text[slash + 1] == '*')
            {
                var close = text.IndexOf("*/", slash + 2, StringComparison.Ordinal);
                if (close < 0)
                    return;
                start = close + 2;
                continue;
            }
            var line = text.AsSpan(slash, end - slash);
            var length = line.IndexOfAny("\r\n\u2028\u2029");
            if (length >= 0)
                line = line[..length];
            if (line.StartsWith("///", StringComparison.Ordinal))
                CheckReferenceComment(file, line[3..], slash + line.Length);
            start = slash + line.Length;
        }
    }

    private void CheckReferenceComment(SourceFile file, ReadOnlySpan<char> line, int end)
    {
        line = line.TrimStart(" \t");
        if (!line.StartsWith("<reference", StringComparison.OrdinalIgnoreCase) ||
            line.Length > 10 && (char.IsAsciiLetter(line[10]) || line[10] == '-'))
            return;
        line = line[10..];
        var path = (Start: -1, End: -1);
        var types = path;
        bool? import = null;
        var noDefaultLib = false;
        var lib = false;
        while (!line.IsEmpty)
        {
            line = line.TrimStart(" \t");
            var n = 0;
            while (n < line.Length && (char.IsAsciiLetter(line[n]) || line[n] == '-'))
                n++;
            var key = line[..n];
            line = line[n..].TrimStart(" \t");
            if (key.IsEmpty || line.IsEmpty || line[0] != '=')
                break;
            line = line[1..].TrimStart(" \t");
            if (line.IsEmpty || line[0] is not ('\'' or '"'))
                break;
            var valueLength = line[1..].IndexOf(line[0]);
            if (valueLength < 0)
                break;
            var value = line.Slice(1, valueLength);
            var start = end - line.Length + 1;
            if (key.Equals("types", StringComparison.OrdinalIgnoreCase))
                types = (start, start + valueLength);
            else if (key.Equals("path", StringComparison.OrdinalIgnoreCase))
                path = (start, start + valueLength);
            else if (key.Equals("lib", StringComparison.OrdinalIgnoreCase))
                lib = true;
            else if (key.Equals("no-default-lib", StringComparison.OrdinalIgnoreCase))
                noDefaultLib = value is "true";
            else if (key.Equals("resolution-mode", StringComparison.OrdinalIgnoreCase))
                import = value switch { "import" => true, "require" => false, _ => null };
            line = line[(valueLength + 2)..];
        }
        if (noDefaultLib)
            return;
        if (types.Start >= 0)
        {
            var name = file.SourceText[types.Start..types.End];
            var mode = import ?? ImpliedEsmFormat(file) ?? !IsNodeModuleKind;
            if (!(resolvesTypeReference?.Invoke(file, name, mode) ?? HasTypeReference(file, name)))
                diagnostics.Add(CheckerDiagnostic.Create(file, types.Start, types.End, Diagnostic.MissingReferencedTypes, name));
        }
        else if (!lib && path.Start >= 0)
            CheckPathReference(file, path.Start, path.End);
    }

    private Dictionary<string, SourceFile> ReferenceFiles
    {
        get
        {
            if (referenceFiles is null)
            {
                referenceFiles = new(StringComparer.Ordinal);
                foreach (var file in files)
                    referenceFiles.TryAdd(ReferencePath("", file.FileName.Replace('\\', '/')), file);
            }
            return referenceFiles;
        }
    }

    private static string ReferencePath(string from, string path)
    {
        if (!path.StartsWith('/') && path is not [_, ':', '/', ..])
            path = from[..(from.LastIndexOf('/') + 1)] + path;
        var result = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part == ".." && result.Count != 0 && result[^1] != "..")
                result.RemoveAt(result.Count - 1);
            else if (part is not ("" or ".") && (part != ".." || !path.StartsWith('/')))
                result.Add(part);
        }
        return (path.StartsWith('/') ? "/" : "") + string.Join('/', result);
    }

    private bool HasTypeReference(SourceFile file, string name)
    {
        var from = file.FileName.Replace('\\', '/');
        if (name.StartsWith("./", StringComparison.Ordinal) || name.StartsWith("../", StringComparison.Ordinal) || name.StartsWith('/'))
            return HasDeclaration(ReferencePath(from, name));
        var slash = name.IndexOf('/');
        var typed = name.StartsWith('@') && slash > 1 ? name[1..slash] + "__" + name[(slash + 1)..] : name;
        for (var end = from.LastIndexOf('/'); ; end = from.AsSpan(0, end).LastIndexOf('/'))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var root = from[..(end + 1)] + "node_modules/";
            if (HasDeclaration(root + "@types/" + typed) || HasDeclaration(root + name))
                return true;
            if (end < 0)
                return false;
        }

        bool HasDeclaration(string stem) =>
            ReferenceFiles.GetValueOrDefault(stem)?.IsDeclarationFile == true ||
            ReferenceFiles.ContainsKey(stem + ".d.ts") || ReferenceFiles.ContainsKey(stem + "/index.d.ts");
    }

    private void CheckPathReference(SourceFile file, int start, int end)
    {
        var name = file.SourceText[start..end].Replace('\\', '/');
        if (name.StartsWith("//", StringComparison.Ordinal) || name == "/??" || name.StartsWith("/??/", StringComparison.Ordinal))
        {
            diagnostics.Add(CheckerDiagnostic.Create(file, start, end, Diagnostic.NetworkReference, name));
            return;
        }
        var key = ReferencePath(file.FileName.Replace('\\', '/'), name);
        var js = compilerOptions.AllowJs ?? compilerOptions.CheckJs == true;
        var extensions = js
            ? "'.ts', '.tsx', '.d.ts', '.js', '.jsx', '.cts', '.d.cts', '.cjs', '.mts', '.d.mts', '.mjs'"
            : "'.ts', '.tsx', '.d.ts', '.cts', '.d.cts', '.mts', '.d.mts'";
        var extension = Path.GetExtension(key);
        SourceFile? target;
        if (extension.Length == 0)
        {
            target = ReferenceFiles.GetValueOrDefault(key + ".ts") ?? ReferenceFiles.GetValueOrDefault(key + ".tsx") ??
                ReferenceFiles.GetValueOrDefault(key + ".d.ts");
            if (js)
                target ??= ReferenceFiles.GetValueOrDefault(key + ".js") ?? ReferenceFiles.GetValueOrDefault(key + ".jsx");
            if (target is null)
                Report(Diagnostic.UnresolvedReference);
        }
        else
        {
            var script = extension is ".js" or ".jsx" or ".cjs" or ".mjs";
            if (extension is not (".ts" or ".tsx" or ".mts" or ".cts") && !(script && js) &&
                !(extension == ".json" && compilerOptions.GetResolveJsonModule()))
            {
                Report(script ? Diagnostic.JavaScriptReference : Diagnostic.BadReferenceExtension);
                return;
            }
            target = ReferenceFiles.GetValueOrDefault(key);
            if (target is null)
                Report(Diagnostic.MissingReferencedFile);
        }
        if (target == file)
            Report(Diagnostic.SelfReference);

        void Report(Diagnostic message) =>
            diagnostics.Add(CheckerDiagnostic.Create(file, start, end, message, name, extensions));
    }
}
