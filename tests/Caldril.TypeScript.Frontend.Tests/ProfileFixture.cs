using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Profile unit tests use the same checked-program boundary as compilation.
internal static class ProfileFixture
{
    // The refusals that need no types, for a file that no checker has read.
    internal static void CheckSyntax(SourceId id, string text, SyntaxTree tree, SourceFile file, DiagnosticBag diagnostics)
    {
        DeclarationSyntax.Check(tree, file, (start, length, message, rule) =>
            diagnostics.Report(Caldril.Diagnostics.Diagnostic.Error(DiagnosticCode.TypeCheckError,
                new(id, start, length), message).Refused(rule)));
    }

    internal static CheckedProgram Project(SourceFile file) => Project([file]);

    internal static CheckedProgram Project(IReadOnlyList<SourceFile> files, Action<Checker>? beforeCheck = null)
    {
        var supplied = files.ToDictionary(static f => f.FileName, StringComparer.Ordinal);
        var language = new Checker([ProfileLibrary.Instance.File, .. files], CompilerOptions.Profile,
            moduleHost: new(specifier => SuppliedModules.Resolve(supplied, specifier))) { StopOnTypeLimit = true };
        beforeCheck?.Invoke(language);
        return new CheckedProgram(language, files).Complete();
    }
}
