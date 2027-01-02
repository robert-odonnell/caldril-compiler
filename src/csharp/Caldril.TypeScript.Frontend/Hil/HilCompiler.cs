using System.Collections.Immutable;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Hil;

// From TypeScript sources to the high-level IL (Caldril.Hil). It takes every program TypeScript can read, with the
// library and options it is given, and refuses none: what TypeScript finds wrong is listed with the module.
public static class HilCompiler
{
    // Options for ordinary TypeScript, and not the ones of Caldril's profile.
    public static CompilerOptions Ordinary { get; } = new()
    {
        Module = "ESNext", ModuleDetection = "force", NoEmit = true, AllowImportingTsExtensions = true, Target = "ES2026", Strict = true,
        UseDefineForClassFields = true, Jsx = "react-jsx",
    };

    // What Caldril adds to TypeScript's own global names.
    private const string RillNames = """
        type JsonValue = null | boolean | number | string | JsonValue[] | JsonObject;
        interface JsonObject { [key: string]: JsonValue | undefined; }
        // spec: TS-JSON-001(46). The unary overload can be passed as a
        // callback. An index and the source array supply no JSON options.
        interface JSON { stringify(value: unknown): string; }
        interface RunIsolatedOptions { grants?: readonly string[]; onRequest?: (text: string) => string; heapBytes?: number; units?: number; }
        declare function runIsolated(run: () => string, options?: RunIsolatedOptions): string;
        declare function runIsolated(run: () => Promise<string>, options?: RunIsolatedOptions): string;
        declare function request(text: string): string;
        declare const rillProvisionBrand: unique symbol;
        interface Provision<T> { readonly [rillProvisionBrand]: (service: T) => T; }
        interface SymbolConstructor { <T = never>(description?: string): [T] extends [never] ? symbol : Provision<T>; }
        declare function create<T>(): T;
        declare function provide(token: unknown, provider: unknown): void;
        declare function providers<T>(token: Provision<T>): Providers<T>;
        interface Providers<T> { count(): number; at(index: number): Provider<T>; get(key: ProviderKey): Provider<T>; [Symbol.iterator](): Iterator<Provider<T>>; }
        interface Provider<T> { key(): ProviderKey; create(): T; }
        declare class ProviderKey { private constructor(); static fromText(moduleName: string, digest: string, typeName: string): ProviderKey; moduleName(): string; digest(): string; typeName(): string; equals(other: ProviderKey): boolean; toString(): string; }
        """;

    // `isOwn` says which of the files are the program's. The others only give their types, as a package's do.
    public static Program Script(string file, string text, ImmutableArray<TypeScriptSourceFile> library, ScriptContext context) =>
        Described(file, [new(file, text) { Format = JavaScriptFormat.Script }], library, script: context).Program;

    public static Program Compile(string name, ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<TypeScriptSourceFile> library,
        TypeScriptModuleResolver? resolver = null, CompilerOptions? options = null, Func<string, bool>? isOwn = null, CancellationToken cancellation = default)
    {
        var (program, compare) = Described(name, files, library, resolver, options, isOwn, cancellation: cancellation);
        compare();
        return program;
    }

    // The program with what it was made from, to build it again.
    internal static (Program Program, TypeScriptAnalysis Analysis) Analyzed(string name, ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<TypeScriptSourceFile> library,
        TypeScriptModuleResolver resolver, CompilerOptions options, Func<string, bool> isOwn, CancellationToken cancellation)
    {
        var analysis = Analyze(files, library, resolver, options, cancellation);
        var (program, compare) = Build(analysis, name, options, isOwn, null, cancellation);
        compare();
        return (program, analysis);
    }

    // The program, and what holds it against its source. A test changes the program in between, to see that it is noticed.
    internal static (Program Program, Action Compare) Described(string name, ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<TypeScriptSourceFile> library,
        TypeScriptModuleResolver? resolver = null, CompilerOptions? options = null, Func<string, bool>? isOwn = null, ScriptContext? script = null,
        HilRecording? recording = null, CancellationToken cancellation = default)
    {
        var analysis = Analyze(files, library, resolver, options ?? Ordinary, cancellation);
        return Build(analysis, name, options ?? Ordinary, isOwn, script, cancellation, recording: recording);
    }

    private static TypeScriptAnalysis Analyze(ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<TypeScriptSourceFile> library,
        TypeScriptModuleResolver? resolver, CompilerOptions options, CancellationToken cancellation) =>
        TypeScriptCompiler.Analyze(files, new TypeScriptAnalysisOptions([.. library, new("lib.caldril.d.ts", RillNames)], options, DiagnosticErrorLimit: 100_000,
            QueryAllocationLimit: TypeScriptCompiler.UnlimitedAllocation, SourceAllocationLimit: TypeScriptCompiler.UnlimitedAllocation, ModuleResolver: resolver) { SharesLibrary = true }, cancellation);

    internal static TypeScriptAnalysis Check(ImmutableArray<TypeScriptSourceFile> files, ImmutableArray<TypeScriptSourceFile> library,
        CompilerOptions options, int errorLimit, long allocationLimit, HilProject project, CancellationToken cancellation) =>
        TypeScriptCompiler.Analyze(files, new TypeScriptAnalysisOptions([.. library, new("lib.caldril.d.ts", RillNames)], options,
            DiagnosticErrorLimit: errorLimit, QueryAllocationLimit: allocationLimit, SourceAllocationLimit: allocationLimit)
            { SharesLibrary = true, Project = project }, cancellation);

    // spec: CMP-HIL-003(1)
    internal static (Program Program, Action Compare) Build(TypeScriptAnalysis analysis, string name, CompilerOptions options,
        Func<string, bool>? isOwn, ScriptContext? script, CancellationToken cancellation, HilProject? project = null,
        HilRecording? recording = null, int? rewriteLevel = null, List<HilShapes.ViewCheck>? viewChecks = null)
    {
        // A declaration file says what is there, and has no code.
        SourceFile[] given = [.. analysis.ProjectFiles];
        var builder = new HilBuilder(analysis.Language, [.. given.Where(file => !file.IsDeclarationFile && isOwn?.Invoke(file.FileName) != false)], options, script, cancellation)
        {
            Project = project, Recording = recording, ViewChecks = viewChecks,
            LocalRewrites = (project?.RewriteLevel ?? rewriteLevel) >= 3 ? analysis.NewVariableRepairs() : null,
        };
        builder.DeclaredIntrinsics();
        var program = builder.Build(name);
        builder.Published();
        builder.DebugNames();
        var modules = program.Modules.ToDictionary(static module => module.File);
        foreach (var error in analysis.Diagnostics.Items.Where(static item => item.IsError))
            if (error.Span.Source.Value is > 0 and var source && source <= given.Length && modules.TryGetValue(given[source - 1].FileName, out var module))
                module.Errors.Add(new(error.ExternalCode, error.Message, HilBuilder.At(given[source - 1], error.Span.Start)));
        foreach (var file in given.Where(file => file.Refused is not null && isOwn?.Invoke(file.FileName) != false))
            program.Refused.Add((HilBuilder.At(file, file.Refused!.Span.Start), file.Refused.Message));
        builder.Refuse(program, given);
        if (project?.Link != null) program = project.Combine(program);
        // Reports and the standalone HIL API expose effects. Linking only
        // needs writes at source checks and must not annotate another unit.
        else Effects.Of(program);
        builder.Settle(program);
        return (program, () => builder.Compare(program));
    }
}
