// Ported from microsoft/TypeScript 502a981, tsc/internal/compiler/program.go
// (canIncludeBindAndCheckDiagnostics, getBindAndCheckDiagnosticsWithChecker,
// plainJSErrors) and ast/utilities.go (IsPlainJSFile, IsCheckJSEnabledForFile).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: C# comparison host only. Retain the unfiltered rows for audit.
using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

internal static partial class NativeProgram
{
    // Missing checkJs means plain JS. An explicit false skips checking, and
    // the last leading single-line pragma overrides either project setting.
    private static bool? JavaScriptChecking(string text, JsonElement settings)
    {
        var start = text.StartsWith("#!", StringComparison.Ordinal) ? text.AsSpan().IndexOfAny("\r\n\u2028\u2029") : 0;
        if (start >= 0 && ProgramDiagnostics.LeadingCheckDirective(text, start) is { } directive)
            return directive;
        return settings.TryGetProperty("checkJs", out var option) && option.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? option.GetBoolean() : null;
    }

    // Plain JavaScript publishes a subset of the bind and check errors
    // before processing @ts-ignore and @ts-expect-error. The TS and checked
    // JS paths continue through ProgramDiagnostics.
    private static void AddPlainJsDiagnostics(Checker checker, SourceFile file,
        List<CheckerDiagnostic> raw, List<CheckerDiagnostic> published)
    {
        foreach (var error in file.BindDiagnostics.Concat(checker.GetDiagnostics(file)))
        {
            raw.Add(error);
            if (PlainJsErrors.Contains(error.Code) && !(checker.NoEmit && error.SkippedOnNoEmit))
                published.Add(error);
        }
    }

    // In the same order as plainJSErrors at this pin, including codes the
    // C# checker does not yet implement. This policy applies only to JS.
    private static readonly HashSet<int> PlainJsErrors =
    [
        // Binder errors
        2451, 2528, 2753, 2752, 1262, 1214, 1359, 18012, 1102, 1210, 1215, 1100, 1344, 1101,
        // Grammar errors
        1105, 1116, 1211, 1248, 1171, 1104, 1115, 1113, 1258, 18117, 1255, 1182, 1054, 2501,
        2566, 1186, 2462, 1048, 1014, 1013, 18041, 1053, 1049, 18111, 1474, 1193, 1473, 1191,
        1162, 1325, 2803, 2492, 1197, 18036, 1174, 18006, 1312, 1114, 1450, 18038, 17000,
        17001, 18007, 2633, 1107, 1200, 1184, 18112, 1091, 1188, 18114, 18016, 1451, 18013,
        18115, 18113, 1358, 1106, 1189, 1190, 1009, 1123, 5076, 1005, 18061, 17012, 1097, 1030,
        1089, 1044, 1090, 1031, 1042, 1029, 1156, 1155, 1172, 2480, 1368, 1341, 1308, 2852, 1111,
        // Type errors
        2839,
    ];
}
