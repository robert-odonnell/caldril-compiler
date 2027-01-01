using System.Text.Json;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // conformance/esDecorators/esDecorators-contextualTypes.ts. The checker
    // synthesizes getter and setter target signatures even when the library
    // omits the decorator protocols.
    [Fact]
    public async Task MissingDecoratorGlobalsStillReachTheProfile()
    {
        const string text = """
            @((t, c) => {})
            class C {
                @((t, c) => {}) static f() {}
                @((t, c) => {}) static get x() { return 1; }
                @((t, c) => {}) static set x(value) {}
                @((t, c) => {}) get #a() { return 1; }
                @((t, c) => {}) set #a(value) {}
                @((t, c) => {}) accessor y = 1;
                @((t, c) => {}) z = 1;
            }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        string[] globals = [
            "ClassAccessorDecoratorContext", "ClassAccessorDecoratorResult", "ClassAccessorDecoratorTarget",
            "ClassDecoratorContext", "ClassFieldDecoratorContext", "ClassGetterDecoratorContext",
            "ClassMethodDecoratorContext", "ClassSetterDecoratorContext",
        ];
        var messages = globals.Select(name => $"Cannot find global type '{name}'.");
        Assert.All(analysis.Diagnostics.Items, error => Assert.Equal("TS2318", error.ExternalCode));
        Assert.Equal(messages, analysis.Diagnostics.Items.Select(error => error.Message).Order(StringComparer.Ordinal));

        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Equal("refused", report.Outcome);
        Assert.False(report.EnteredLowering);
        // spec: CMP-HIL-006(8). Standard declarations supply all eight contexts.
        Assert.Empty(report.CheckerErrors!);
        Assert.Equal(8, report.Diagnostics.Length);
        Assert.All(report.Diagnostics, d =>
        {
            Assert.Equal(nameof(DiagnosticRefusal.OutOfProfile), d.Refusal);
            Assert.StartsWith("Applying a decorator is not in Caldril at level 4.", d.Message, StringComparison.Ordinal);
            Assert.Equal('@', text[d.Start]);
        });
    }
}
