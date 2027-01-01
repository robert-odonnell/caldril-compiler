// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/core/compileroptions.go: the
// options statement and declaration checking read (AllowUnreachableCode, AllowUnusedLabels,
// NoImplicitReturns, NoImplicitOverride, NoFallthroughCasesInSwitch, NoUnusedLocals,
// NoUnusedParameters, AlwaysStrict, PreserveConstEnums, IsolatedModules, VerbatimModuleSyntax,
// Target, NoLib), GetIsolatedModules, ShouldPreserveConstEnums, GetEmitScriptTarget,
// ScriptTarget.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Tristates are nullable booleans; the target is kept as the text
// of the `target` option and read through GetEmitScriptTarget.

namespace Caldril.TypeScript.Frontend.Checking;

internal enum ScriptTarget
{
    None = 0,
    ES5 = 1,
    ES2015 = 2,
    ES2016 = 3,
    ES2017 = 4,
    ES2018 = 5,
    ES2019 = 6,
    ES2020 = 7,
    ES2021 = 8,
    ES2022 = 9,
    ES2023 = 10,
    ES2024 = 11,
    ES2025 = 12,
    ES2026 = 13,
    ESNext = 99,
    JSON = 100,
    Latest = ESNext,
    LatestStandard = ES2026,
}

public sealed partial record CompilerOptions
{
    public bool? AllowUnreachableCode { get; init; }
    public bool? AllowUnusedLabels { get; init; }
    public bool? NoImplicitReturns { get; init; }
    public bool? NoImplicitOverride { get; init; }
    public bool? NoFallthroughCasesInSwitch { get; init; }
    public bool? NoUnusedLocals { get; init; }
    public bool? NoUnusedParameters { get; init; }
    public bool? AlwaysStrict { get; init; }
    public bool? PreserveConstEnums { get; init; }
    public bool? IsolatedModules { get; init; }
    public bool? VerbatimModuleSyntax { get; init; }
    public bool? UseDefineForClassFields { get; init; }
    public bool NoLib { get; init; }
    public string? Target { get; init; }

    public bool GetIsolatedModules() => IsolatedModules == true || VerbatimModuleSyntax == true;
    public bool ShouldPreserveConstEnums() => PreserveConstEnums == true || GetIsolatedModules();

    // GetEmitScriptTarget: the target option, or ScriptTargetLatestStandard.
    internal ScriptTarget GetEmitScriptTarget() => Target?.Trim().ToLowerInvariant() switch
    {
        "es5" => ScriptTarget.ES5,
        "es6" or "es2015" => ScriptTarget.ES2015,
        "es2016" => ScriptTarget.ES2016,
        "es2017" => ScriptTarget.ES2017,
        "es2018" => ScriptTarget.ES2018,
        "es2019" => ScriptTarget.ES2019,
        "es2020" => ScriptTarget.ES2020,
        "es2021" => ScriptTarget.ES2021,
        "es2022" => ScriptTarget.ES2022,
        "es2023" => ScriptTarget.ES2023,
        "es2024" => ScriptTarget.ES2024,
        "es2025" => ScriptTarget.ES2025,
        "es2026" => ScriptTarget.ES2026,
        "esnext" => ScriptTarget.ESNext,
        _ => ScriptTarget.LatestStandard,
    };
}
