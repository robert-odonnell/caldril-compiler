// Ported in part from microsoft/TypeScript 502a981, tsc/internal/checker/emitsupport.go
// and transformers/declarations/transform.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: reproduce the enum queries for directly visible declarations without writing declarations.

using System.Globalization;
using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Host a single configured fixture. The native harness supplies the virtual
// file system, library order and options. No expected diagnostics, types or
// symbol targets participate in constructing the C# program.
internal static partial class NativeProgram
{
    internal static object Check(JsonElement config)
    {
        var settings = config.GetProperty("options");
        var options = settings.Deserialize<CompilerOptions>(JsonSerializerOptions.Web) ?? new();
        var libraries = config.GetProperty("libs").EnumerateArray()
            .Select(static entry => UpstreamLibs.LoadExact(entry.GetString()!)).ToArray();
        var sources = new List<SourceFile>();
        var skipped = new HashSet<SourceFile>();
        var plainJs = new HashSet<SourceFile>();
        var failures = new Dictionary<SourceFile, string>();
        var syntax = new List<object[]>();
        var otherSources = new List<string>();
        foreach (var input in config.GetProperty("files").EnumerateArray())
        {
            var path = input.GetProperty("path").GetString()!;
            var text = input.GetProperty("text").GetString()!;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".ts" or ".tsx" or ".mts" or ".cts"))
                otherSources.Add(path);

            // Recover separately, so a syntax error in a virtual dependency
            // never prevents checking the remaining sources of this fixture.
            var bag = new DiagnosticBag(errorLimit: 10000);
            // The fixture host can also identify modules from package metadata.
            // Apply this before parsing so that ambiguous top-level await uses
            // the same module context as binding and checking.
            var parseOptions = Enabled(input, "external") ? options with { ModuleDetection = "force" } : options;
            var parsed = ParsedSources.ParseForAnalysis([new(path, text)], bag, parseOptions);
            var source = parsed.Files[0];
            foreach (var error in bag.Freeze().Items)
            {
                var code = error.ExternalCode is ['T', 'S', .. var digits] &&
                    int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
                syntax.Add([path, code, error.Span.Start, error.Span.End]);
                if (source.EndOfFileToken is null)
                    failures.TryAdd(source, $"{error.Code}: {error.Message}");
            }
            // skip encodes the host's file policy (including ts-nocheck).
            if (Enabled(input, "skip") || Enabled(settings, "noCheck") ||
                source.IsDeclarationFile && Enabled(settings, "skipLibCheck"))
                skipped.Add(source);
            else if (extension is ".js" or ".jsx" or ".cjs" or ".mjs")
            {
                var checkJs = JavaScriptChecking(text, settings);
                if (checkJs == false)
                    skipped.Add(source);
                else if (checkJs is null)
                    plainJs.Add(source);
            }
            parsed.Bind();
            sources.Add(source);
        }

        var modules = new Modules(sources, settings, config, options.GetModuleResolutionKind());
        Checker CreateChecker()
        {
            var instance = new Checker([.. libraries, .. sources], options, moduleHost: new(modules.Resolve, modules.PackageJsonType, modules.PackageSpecifier,
                modules.UncheckedJavaScript, modules.RelativeFileExists, modules.ResolvesTypeReference));
            instance.MergeModuleAugmentations();
            return instance;
        }

        // tsc/internal/testutil/harnessutil/harnessutil.go getCheckerDiagnostics.
        // In isolated mode each semantic diagnostics request gets its own
        // checker, separate from the one used for declaration diagnostics.
        var checker = CreateChecker();
        var order = config.TryGetProperty("checkOrder", out var value) ? value.GetString() : null;
        var checkedFiles = sources.Where(file => !skipped.Contains(file) && !failures.ContainsKey(file)).ToList();
        var errors = new List<CheckerDiagnostic>();
        var rawPlainJs = new List<CheckerDiagnostic>();
        void AddFileDiagnostics(Checker current, SourceFile file)
        {
            if (plainJs.Contains(file))
                AddPlainJsDiagnostics(current, file, rawPlainJs, errors);
            else
                errors.AddRange(ProgramDiagnostics.GetSemanticDiagnostics(current, file));
        }
        if (order is "typesfirst" or "editorfirst")
        {
            for (var i = checkedFiles.Count - 1; i >= 0; i--)
            {
                if (order == "editorfirst")
                    NativeFacts.QueryEditor(checker, checkedFiles[i]);
                else
                    NativeFacts.QueryNodes(checker, checkedFiles[i]);
            }
        }
        if (order == "reverse")
            checkedFiles.Reverse();
        foreach (var file in checkedFiles)
        {
            var current = order == "isolated" ? CreateChecker() : checker;
            current.GetDiagnostics(file);
            if (order == "isolated")
            {
                AddFileDiagnostics(current, file);
                errors.AddRange(current.GetGlobalDiagnostics());
            }
        }
        if (order != "isolated")
        {
            foreach (var file in checkedFiles)
                AddFileDiagnostics(checker, file);
            if (checker.Files.Count != 0)
                errors.AddRange(checker.GetGlobalDiagnostics());
        }
        var diagnostics = DiagnosticRows(errors);

        // harnessutil.go calls GetDeclarationDiagnostics on the baseline
        // program even in isolated mode, before querying any .types sites.
        if (order == "isolated" && (Enabled(settings, "declaration") || Enabled(settings, "composite")))
        {
            foreach (var source in sources)
            {
                if (failures.ContainsKey(source) || source.IsDeclarationFile ||
                    source.FileName.Contains("/node_modules/", StringComparison.Ordinal) ||
                    Enabled(settings, "stripInternal") && source.SourceText.Contains("@internal", StringComparison.Ordinal))
                    continue;
                QueryVisibleEnumValues(checker, source);
            }
        }

        // Read in fixture order while emitting files in program order.
        var files = new object[sources.Count];
        var indices = Enumerable.Range(0, sources.Count);
        if (order == "isolated" && config.TryGetProperty("inputOrder", out var inputOrder))
        {
            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var path in inputOrder.EnumerateArray())
                positions.TryAdd(path.GetString()!, positions.Count);
            indices = indices.OrderBy(i => positions.GetValueOrDefault(sources[i].FileName, int.MaxValue));
        }
        foreach (var i in indices)
        {
            var file = sources[i];
            files[i] = failures.TryGetValue(file, out var error)
                ? new { path = file.FileName, error }
                : new { path = file.FileName, facts = NativeFacts.Capture(checker, file, syntax.Count + diagnostics.Count > 0) };
        }
        if (plainJs.Count == 0)
            return new { files, diagnostics, syntax, otherSources };
        return new { files, diagnostics, syntax, otherSources, rawPlainJsDiagnostics = DiagnosticRows(rawPlainJs) };
    }

    private static List<object[]> DiagnosticRows(List<CheckerDiagnostic> errors)
    {
        var result = new List<object[]>();
        foreach (var error in ProgramDiagnostics.SortAndDeduplicateDiagnostics(errors))
            result.Add([error.File?.FileName ?? "", error.Code, error.File is null ? 0 : error.Pos,
                error.File is null ? 0 : error.End]);
        return result;
    }

    // transformEnumDeclaration asks for values before the type of the enum.
    // A computed initializer can recursively request that type. Restrict the
    // walk to directly visible declarations (determineIfDeclarationIsVisible).
    // This host cannot discover late visibility via other emitted types.
    private static void QueryVisibleEnumValues(Checker checker, Node container)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var implicitExport = Utilities.IsGlobalSourceFile(container) ||
            container.Kind == Kind.ModuleBlock && (container.Flags & NodeFlags.Ambient) != 0;
        foreach (var statement in container.Statements())
        {
            if (statement.Kind is not (Kind.EnumDeclaration or Kind.ModuleDeclaration))
                continue;
            if (!implicitExport && !Utilities.IsExternalModuleAugmentation(statement) &&
                (Utilities.GetCombinedModifierFlags(statement) & ModifierFlags.Export) == 0)
                continue;
            if (statement.Kind == Kind.EnumDeclaration)
            {
                foreach (var member in statement.Members())
                    _ = checker.GetEnumMemberValueOf(member);
                continue;
            }
            var body = statement.Body();
            while (body is { Kind: Kind.ModuleDeclaration })
                body = body.Body(); // dotted namespace
            if (body is { Kind: Kind.ModuleBlock })
                QueryVisibleEnumValues(checker, body);
        }
    }

    private static bool Enabled(JsonElement input, string key) =>
        input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
}
