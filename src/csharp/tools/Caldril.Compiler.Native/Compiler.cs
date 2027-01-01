using System.Globalization;
using System.Text;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend;

namespace Caldril.Embedding;

// The declarations and runtime are immutable. Each call owns its input, object, link
// and result. No service instance or access grant enters the compiler.
internal static class Compiler
{
    internal const int MaxSourceBytes = 1024 * 1024;
    internal const int MaxBindingsBytes = 256 * 1024;
    internal const string Entry = "guest.ts.main";
    private const int DiagnosticLimit = 16;

    private static Stream Resource(string key) =>
        typeof(Compiler).Assembly.GetManifestResourceStream(key) ?? throw new InvalidDataException(key);

    private static byte[] Read(string key)
    {
        using var input = Resource(key);
        using var buffer = new MemoryStream(checked((int)input.Length));
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    private sealed class Profile
    {
        internal TypeScriptLibrary Runtime { get; } = TypeScriptLibrary.Read(Read("runtime"));
        internal TypeScriptLevel[] Levels { get; }

        // spec: CMP-HIL-001(5)
        internal Profile()
        {
            var files = Declarations.Unpack(Read("typescript.pack"));
            using var trees = Resource("typescript.trees");
            ParsedSources.ReadLibrary(trees, files, Declarations.Expected);
            Levels = [new(2, files), new(3, files), new(4, files)];
        }
    }

    private static readonly Lazy<Profile> Shared = new(static () => new Profile());

    internal static void Initialize() => _ = Shared.Value;

    // spec: CMP-DRIVER-008(2), CMP-DRIVER-008(3), CMP-DRIVER-008(4)
    internal static (Status Status, ReadOnlyMemory<byte> Bytes) Compile(string source, string bindings,
        int level, bool script, long maxAllocatedBytes, CancellationToken token)
    {
        var profile = Shared.Value;
        token.ThrowIfCancellationRequested();
        var compiler = new TypeScriptProgramCompiler(new(profile.Runtime)
        {
            Level = profile.Levels[level - 2],
            Limits = new(MaxSourceBytes + MaxBindingsBytes, DiagnosticLimit, maxAllocatedBytes),
        });
        TypeScriptProgramInput input = new("Guest", bindings.Length == 0
            ? [new("guest.ts", source)]
            : [new("guest.ts", source), new("host.ts", bindings)], script ? "guest.ts" : null);
        var built = script
            ? compiler.Compile(input, token)
            : compiler.CompileHost(input, "Embedded", [Entry], token);
        token.ThrowIfCancellationRequested();
        if (built.Outcome == TypeScriptProgramOutcome.Succeeded)
            return (Status.Ok, built.Module);

        var status = built.Outcome switch
        {
            TypeScriptProgramOutcome.LimitExceeded => Status.Limit,
            TypeScriptProgramOutcome.Cancelled => Status.Cancelled,
            _ => Status.Refused,
        };
        var errors = built.Diagnostics.Take(DiagnosticLimit).Select(static d =>
            string.Create(CultureInfo.InvariantCulture, $"{d.Path}({d.Line},{d.Column}) {d.PublishedCode} {d.Message}"));
        var text = string.Join("\n", errors);
        return (status, Encoding.UTF8.GetBytes(text.Length == 0 ? built.Outcome.ToString() : text));
    }
}
