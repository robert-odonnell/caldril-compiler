// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/core/nodemodules.go,
// core/compileroptions.go UsesWildcardTypes, checker/checker.go getCannotResolveModuleNameErrorForSpecificModule.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: match exact module names without allocating prefixed variants.
namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public string[]? Types { get; init; }
    public bool UsesWildcardTypes() => Types?.Contains("*", StringComparer.Ordinal) == true;
}

internal sealed partial class Checker
{
    // This decides which diagnostic to report only after module resolution fails.
    // A node: prefix by itself does not identify a built-in.
    private static bool IsNodeCoreModule(string specifier)
    {
        if (specifier is "node:quic" or "node:sea" or "node:sqlite" or "node:test" or "node:test/reporters")
            return true;
        var name = specifier.AsSpan();
        if (name.StartsWith("node:", StringComparison.Ordinal))
            name = name[5..];
        return name is
            "assert" or "assert/strict" or "async_hooks" or "buffer" or "child_process" or "cluster" or
            "console" or "constants" or "crypto" or "dgram" or "diagnostics_channel" or "dns" or
            "dns/promises" or "domain" or "events" or "fs" or "fs/promises" or "http" or "http2" or "https" or
            "inspector" or "inspector/promises" or "module" or "net" or "os" or "path" or "path/posix" or
            "path/win32" or "perf_hooks" or "process" or "punycode" or "querystring" or "readline" or
            "readline/promises" or "repl" or "stream" or "stream/consumers" or "stream/promises" or
            "stream/web" or "string_decoder" or "sys" or "timers" or "timers/promises" or "tls" or
            "trace_events" or "tty" or "url" or "util" or "util/types" or "v8" or "vm" or "wasi" or
            "worker_threads" or "zlib";
    }
}
