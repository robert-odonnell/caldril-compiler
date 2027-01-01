global using System.Globalization;
global using System.Numerics;
global using Caldril.Storage;
global using Obj = Caldril.Storage.ObjectRef;
global using Key = Caldril.Shapes.Key;
global using A = Caldril.Storage.Attributes;
global using static System.Globalization.CultureInfo;
using System.Runtime.ExceptionServices;

namespace Caldril.Hil.Run;

// Nothing limits steps and memory unless the caller does. Too deep a recursion is a RangeError, which a program can catch.
public sealed record Limits(long Steps = long.MaxValue, int Depth = 10_000, long Bytes = long.MaxValue, int Seconds = int.MaxValue);
// Thrown is the name of the constructor of what the program threw and did not catch.
public sealed record Result(string? Error, Place? At, string? Thrown = null);

// Hosts can provide a clock, a seed and non-code modules. Ordinary runs keep the virtual clock.
public sealed record Host(Func<double>? Now = null, string? BindingsGlobal = null, IReadOnlyDictionary<string, byte[]>? DataModules = null,
    Func<string, ScriptContext, Program>? Compile = null, bool CanBlock = true, IReadOnlySet<string>? ModuleSources = null)
{
    public ulong Seed { get; init; } = 42;
}

public static class Runner
{
    // The conformance host already supplies a worker with a stack for deep calls.
    public static Result RunOnCurrentThread(Program program, TextWriter output, Limits limits, IReadOnlyList<string> entries, Host host) =>
        new Machine(program, output, limits, host).Run(entries);

    public static Result Run(Program program, TextWriter output, Limits? limits = null, string? entry = null, IReadOnlyList<string>? entries = null, Host? host = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(output);
        // A thread of its own, for the stack that a deep recursion takes.
        Result? result = null;
        ExceptionDispatchInfo? failed = null;
        var thread = new Thread(() =>
        {
            try { result = new Machine(program, output, limits ?? new(), host).Run(entries ?? (entry == null ? null : [entry])); }
            catch (Exception ex) { failed = ExceptionDispatchInfo.Capture(ex); }
        }, 1 << 30);
        thread.Start();
        thread.Join();
        failed?.Throw();
        return result!;
    }
}

internal sealed partial class Machine(Program program, TextWriter output, Limits limits, Host? host)
{
    private static readonly object U = Caldril.Shapes.Special.Undefined;
    private static readonly object Early = new();
    private readonly Store store = new();
    private Dictionary<string, Obj> prototypes => realm.Prototypes;
    private Obj global { get => realm.Global; set => realm.Global = value; }
    private Obj? htmlDda { get => realm.HtmlDda; set => realm.HtmlDda = value; }
    private long steps;
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private int depth;
    private readonly long start = GC.GetAllocatedBytesForCurrentThread();
    private Place at;
    private sealed class Stop(string reason) : Exception(reason);
    private sealed class Thrown(object? value, Place place) : Exception
    {
        internal object? Value => value;
        internal Place Place => place;
    }
    // Only a native callback needs to cross from a completion to an exception.
    private readonly record struct Completion(OpKind Kind, object? Value, string? Label = null, Place Place = default)
    {
        internal bool Abrupt => Kind != OpKind.Give;
        internal bool Throws => Kind == OpKind.Throw;
        internal object? Unwrap() => Throws ? throw new Thrown(Value, Place) : Value;
        internal bool Targets(OpKind kind, string? label) => Kind == kind && (Label == null || Label == label);
    }
    private static Completion Normal(object? value) => new(OpKind.Give, value);
    private static Completion Failure(Thrown e) => new(OpKind.Throw, e.Value, Place: e.Place);

    private void Tick(long bytes = 0)
    {
        if (group?.Closing == true) throw new Stop("Agent stopped");
        if (++steps > limits.Steps) throw new Stop("Step limit");
        if ((steps & 1023) == 0 && clock.Elapsed.TotalSeconds > limits.Seconds) throw new Stop("Time limit");
        if (bytes > limits.Bytes - (GC.GetAllocatedBytesForCurrentThread() - start)) throw new Stop("Allocation limit");
    }

    // Runs the files named, in that order, with what they ask for; without any, all.
    // spec: CMP-HIL-027(2)
    internal Result Run(IReadOnlyList<string>? entries)
    {
        try
        {
            Library();
            ClassNames();
            if (host?.BindingsGlobal is { } bindingsGlobal)
                Data(global, bindingsGlobal, HostBindings());
            foreach (var m in program.Modules)
                modules[m.File] = new(m.Start, null) { This = m.IsScript ? global : U, Statement = inbox == null ? null : new(U) };
            foreach (var module in program.Modules) if (!module.IsScript) Link(module);
            foreach (var file in entries ?? program.Modules.Select(static module => module.File))
            {
                var task = LoadModule(file);
                if (!task.IsCompleted) Drain();
                if (!task.IsCompleted) throw new Stop("Unsettled top-level await");
                var end = task.GetAwaiter().GetResult();
                if (end.Throws) return Uncaught(end.Value, end.Place);
            }
            Drain();
            return new(null, null);
        }
        catch (Thrown ex) { return Uncaught(ex.Value, ex.Place); }
        catch (Stop ex) { return new(ex.Message, at); }
        finally { if (inbox == null) group?.Close(); }
    }

    private Result Uncaught(object? value, Place place)
    {
        try
        {
            var name = value is Obj o && Get(o, "constructor") is Obj maker && maker.Own("name")?.Value is string called ? called : "a value";
            return new("Uncaught " + (value is Obj thrown && !errors.ContainsKey(thrown) && name != "Object" ? name + " " : "") + Display(value), place, name);
        }
        catch (Stop stopped) { return new(stopped.Message, at); }
        // What it threw throws when it is looked at.
        catch (Thrown) { return new("Uncaught", place, "a value"); }
    }

    private readonly ObjectTable<Place> errorSites = new();
    private readonly ObjectTable<string> errors = new();
    private Obj Error(string name, string? message)
    {
        var o = Create(name);
        if (message != null) Data(o, "message", message);
        errorSites[o] = at;
        errors[o] = name + (string.IsNullOrEmpty(message) ? "" : ": " + message);
        return o;
    }
    private Thrown Fail(string message, string name = "TypeError") => new(Error(name, message), at);
}
