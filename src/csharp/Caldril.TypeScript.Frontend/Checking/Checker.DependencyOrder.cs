// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/compiler/
// filesparser.go: getProcessedFiles, collectFiles.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: visit the supplied roots iteratively. No file discovery or output ordering.
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // TypeScript visits the dependencies of the first root before checking
    // the root itself. In a cycle this determines which declaration first
    // re-enters a lazy query (e.g. TS2716 on a circular parameter default).
    // Keep the public file list, diagnostic order and link order untouched.
    internal IReadOnlyList<SourceFile> InDependencyOrder(IReadOnlyList<SourceFile> roots)
    {
        if (roots.Count < 2)
            return roots;

        var pending = new Stack<(SourceFile File, bool Expanded)>();
        var remaining = new HashSet<SourceFile>(roots, ReferenceEqualityComparer.Instance);
        var ordered = new List<SourceFile>(roots.Count);
        var dependencies = new List<SourceFile>();
        foreach (var root in roots)
        {
            pending.Push((root, false));
            while (pending.TryPop(out var entry))
            {
                ThrowIfCancellationRequested();
                var file = entry.File;
                if (entry.Expanded)
                {
                    ordered.Add(file);
                    continue;
                }
                if (!remaining.Remove(file))
                    continue;
                pending.Push((file, true));
                dependencies.Clear();
                foreach (var literal in ModuleReferences(file))
                {
                    var target = ModuleResolver?.Invoke(literal);
                    if (target is not null && remaining.Contains(target))
                        dependencies.Add(target);
                }
                // Push in reverse so the first written dependency is visited
                // first. Mark on entry, since siblings may depend on each other.
                for (var i = dependencies.Count - 1; i >= 0; i--)
                    pending.Push((dependencies[i], false));
            }
        }
        return ordered;
    }
}
