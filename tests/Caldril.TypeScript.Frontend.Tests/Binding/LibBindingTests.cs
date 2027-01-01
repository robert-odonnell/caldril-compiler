using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The upstream lib declaration files (tsc/internal/bundled/libs/*.d.ts, read in place from the
// pinned checkout) through the RDPG parser, the adapter and the ported binder: the checker
// port needs the lib bound, and the lib declares namespaces (Intl, WebAssembly, ...).
public sealed class LibBindingTests(ITestOutputHelper output)
{
    [Fact]
    public void TheUpstreamLibDeclarationFilesBind()
    {
        var libs = Path.Combine(UpstreamCorpus.RootPath, "tsc", "internal", "bundled", "libs");
        if (!Directory.Exists(libs))
            Assert.Skip(UpstreamCorpus.MissingMessage);

        var failures = new List<string>();
        var bound = 0;
        var symbols = 0;
        var namespaces = 0;
        foreach (var path in Directory.EnumerateFiles(libs, "*.d.ts").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            var text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
            var diagnostics = new DiagnosticBag(errorLimit: 1000);
            var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
            if (tree is null || diagnostics.HasErrors)
            {
                failures.Add($"{name}: parse error: {diagnostics.Freeze().Items.FirstOrDefault()?.Message}");
                continue;
            }
            try
            {
                var file = AstBuilder.Build(name, text, tree);
                Binder.BindSourceFile(file);
                Assert.True(file.IsDeclarationFile);
                bound++;
                symbols += file.SymbolCount;
                namespaces += SymbolLocator.Preorder(file).Count(static node => node.Kind == Kind.ModuleDeclaration);
            }
            catch (UnsupportedSyntaxException unsupported)
            {
                failures.Add($"{name}: {unsupported.Message}");
            }
        }
        var report = $"Bound {bound} lib files ({symbols} symbols, {namespaces} module declarations); not bound: {failures.Count}\n" + string.Join("\n", failures);
        output.WriteLine(report);
        Assert.True(bound > 0, report);
        Assert.Empty(failures);
    }
}
