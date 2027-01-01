using System.Diagnostics.CodeAnalysis;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Library;

// The profile's library declarations (lib.profile.d.ts, embedded in this assembly), as the
// compiler gives them to the checker in place of upstream's lib files
// (phase-3/12a-checker-backed-seam.md section 2). The file is parsed, built and bound once
// per process, as a declaration file, and shared by every compilation: the checker keeps
// its links in its own tables and never changes a bound file, as the test harness's
// UpstreamLibs relies on for upstream's libs.
//
// The library names the profile's primitives that lowering binds directly to the VM
// (today `console` and its methods, and `Error`); lowering recognises them by these symbols, never by
// name, so a user declaration called `console` is never mistaken for the library's.
internal sealed class ProfileLibrary
{
    public const string FileName = "lib.profile.d.ts";

    private const string ResourceName = "Caldril.TypeScript.Frontend.Library.lib.profile.d.ts";

    private static readonly Lazy<ProfileLibrary> Shared = SharedTable(Load);

    private ProfileLibrary(SourceFile file)
    {
        File = file;
        Console = file.Locals()?.Get("console") ?? throw Broken("it declares no 'console'");
        var consoleInterface = file.Locals()?.Get("Console") ?? throw Broken("it declares no 'Console'");
        ConsoleLog = consoleInterface.Members?.Get("log") ?? throw Broken("'Console' has no 'log'");
        ConsoleError = consoleInterface.Members?.Get("error") ?? throw Broken("'Console' has no 'error'");
        Provide = file.Locals()?.Get("provide") ?? throw Broken("it declares no 'provide'");
        Create = file.Locals()?.Get("create") ?? throw Broken("it declares no 'create'");
        Error = file.Locals()?.Get("Error") ?? throw Broken("it declares no 'Error'");
        ErrorMessage = Error.Members?.Get("message") ?? throw Broken("'Error' has no 'message'");
        ErrorName = Error.Members?.Get("name") ?? throw Broken("'Error' has no 'name'");
        RangeError = file.Locals()?.Get("RangeError") ?? throw Broken("it declares no 'RangeError'");
        TypeError = file.Locals()?.Get("TypeError") ?? throw Broken("it declares no 'TypeError'");
        SuppressedError = file.Locals()?.Get("SuppressedError") ?? throw Broken("it declares no 'SuppressedError'");
        AggregateError = file.Locals()?.Get("AggregateError") ?? throw Broken("it declares no AggregateError");
        SyntaxError = file.Locals()?.Get("SyntaxError") ?? throw Broken("it declares no 'SyntaxError'");
        URIError = file.Locals()?.Get("URIError") ?? throw Broken("it declares no 'URIError'");
    }

    public static ProfileLibrary Instance => Shared.Value;

    // Publish only complete immutable tables. A failed initialization must be
    // retried by the next caller, including in a long-lived browser process.
    // Lazy<T> asks trimming to keep T's parameterless constructor; say the same here.
    internal static Lazy<T> SharedTable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>(Func<T> load) =>
        new(load, LazyThreadSafetyMode.PublicationOnly);

    // These compiler inputs are independent of any individual source budget.
    internal static void Initialize()
    {
        _ = Instance;
        _ = RuntimeSymbols.Instance;
        _ = CollectionSymbols.Instance;
    }

    // The bound declaration file, the checker's first file.
    public SourceFile File { get; }

    // `declare const console: Console` and the methods of `interface Console`.
    public Symbol Console { get; }

    public Symbol ConsoleLog { get; }

    public Symbol ConsoleError { get; }

    public Symbol Provide { get; }

    // `create<T>()`, the root handle of a native interface (Projects/NativeStatics.cs).
    public Symbol Create { get; }

    // `declare class Error` and its members (phase-3/15-lowering-exceptions-and-statements.md).
    public Symbol Error { get; }

    public Symbol ErrorMessage { get; }

    public Symbol ErrorName { get; }

    // `declare class RangeError extends Error` and `TypeError`: the runtime library's failures.
    public Symbol RangeError { get; }

    public Symbol TypeError { get; }

    public Symbol AggregateError { get; }

    public Symbol SyntaxError { get; }
    public Symbol URIError { get; }
    public Symbol SuppressedError { get; }

    // Whether the library declares it at the top level, with a value.
    public bool IsDeclared(Symbol symbol) => (symbol.Flags & SymbolFlags.Value) != 0 && File.Locals()?.Get(symbol.Name) == symbol;

    // Error or one of its library subclasses.
    public bool IsErrorClass(Symbol symbol) =>
        ReferenceEquals(symbol, Error) || ReferenceEquals(symbol, RangeError) || ReferenceEquals(symbol, TypeError) || ReferenceEquals(symbol, SyntaxError) || ReferenceEquals(symbol, URIError) || ReferenceEquals(symbol, SuppressedError) || ReferenceEquals(symbol, AggregateError);

    public static string Text()
    {
        using var stream = typeof(ProfileLibrary).Assembly.GetManifestResourceStream(ResourceName) ??
            throw new InvalidOperationException($"The new TypeScript compiler's library '{ResourceName}' is not embedded in {typeof(ProfileLibrary).Assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    // A library the compiler cannot read or bind is a build defect, not a user error: it
    // throws, and no program is compiled against a partial library.
    private static ProfileLibrary Load()
    {
        var text = Text();
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(0), text, diagnostics);
        if (tree is null || diagnostics.HasErrors)
            throw Broken("it does not parse: " + diagnostics.Freeze().Items.FirstOrDefault()?.Message);
        SourceFile file;
        try
        {
            // The .d.ts name makes the adapter mark it a declaration file, ambient throughout.
            file = AstBuilder.Build(FileName, text, tree);
            if (DeclarationSyntax.DeclarationProblem(tree, file) is { } syntaxProblem)
                throw Broken(syntaxProblem);
        }
        catch (UnsupportedSyntaxException refused)
        {
            throw Broken("the AST adapter refuses it: " + refused.Message);
        }
        Binder.BindSourceFile(file);
        if (file.BindDiagnostics.Count != 0)
            throw Broken("it does not bind: " + file.BindDiagnostics[0].Message);
        return new ProfileLibrary(file);
    }

    private static InvalidOperationException Broken(string why) =>
        new($"The new TypeScript compiler's library {FileName} is broken: {why}.");
}
