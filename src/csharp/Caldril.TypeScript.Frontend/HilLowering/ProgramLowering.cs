using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

// A form of the HIL that this lowering does not make instructions for yet, in words that count alike.
public sealed class NotYetException(string what) : Exception(what);

// From the HIL to the typed program that the back end makes a module of. The HIL says what happens; here every value gets the storage
// that its type asks for. A program is made whole or not at all: what is not built yet is named, and nothing runs in its place.
public sealed partial class ProgramLowering
{
    private readonly Program program;
    private readonly ReachableModules reachable;
    // What the lowering makes by itself, such as a reader of any object, belongs to no function of the source.
    private readonly Function helpers;
    private Hil.HilProject? project;
    private readonly Dictionary<Function, IrType> resultsOf = [];
    private readonly List<IrExportedClass> publishedClasses = [];
    private readonly RuntimeLibrary library;
    private readonly List<IrFunction?> functions = [];
    private readonly List<IrClass> classes = [];
    private readonly record struct Entry(Function Function, Class? Through, bool OptionalResult);
    private readonly Dictionary<Entry, int> indexOf = [];
    private readonly Queue<Entry> pending = new();
    private readonly ImmutableArray<ModuleTypeReference>.Builder authority = ImmutableArray.CreateBuilder<ModuleTypeReference>();
    private readonly SortedDictionary<string, int> notYet = new(StringComparer.Ordinal);

    private ProgramLowering(Program whole, ReachableModules reachable, Hil.HilUnit runtimeUnit)
    {
        program = reachable.Program;
        this.reachable = reachable;
        this.runtimeUnit = runtimeUnit;
        helpers = whole.Modules[0].Start;
        foreach (var c in whole.Modules.SelectMany(m => m.Classes)) byName.Add(c.Name, c);
        library = new RuntimeLibrary(Reserve, (index, made) => functions[index] = made)
        {
            HelperUsed = RecordHelperSource,
            LocalExport = RuntimeCall,
            CapabilityType = CapabilityType, DefineClass = CollectionClass,
            ConstructType = ConstructType, ContainsParameter = ContainsParameter,
        };
    }

    private bool sharedOutcome;

    // spec: RMOD-ORIGINS-001. An IR helper used only at one source file is
    // part of that file. A helper shared by different files remains global.
    // Observe each use, since the first request alone does not establish ownership.
    private readonly Dictionary<int, string?> helperSources = [];
    private void RecordHelperSource(int index)
    {
        var file = current.At.File;
        if (!helperSources.TryAdd(index, file) && helperSources[index] != file)
            helperSources[index] = null;
    }

    private void NameHelpers(ImmutableArray<ModuleOrigin> origins)
    {
        if (origins.IsEmpty || helperSources.Count == 0) return;
        var scopes = origins.SelectMany(origin => origin.Files.Select(file => origin.Identity.Value + "/" + file))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (index, file) in helperSources)
            if (file != null && scopes.Contains(file) &&
                functions[index] is { Kind: IrFunctionKind.Free } helper && helper.Namespace.IsDefaultOrEmpty)
                functions[index] = helper with { Namespace = [file] };
    }

    // spec: CMP-SOURCE-005(7). The API for already constructed HIL uses the
    // same checked runtime object and the same local entries as a source project.
    public static (ExecutableProgram? Program, IReadOnlyDictionary<string, int> NotYet) Lower(Program program, string entry, TypeScriptLibrary runtime) =>
        Lower(program, entry, runtime, null);

    internal static (ExecutableProgram? Program, IReadOnlyDictionary<string, int> NotYet) Lower(
        Program program, string entry, TypeScriptLibrary runtime, StorageRecording? recording)
    {
        ArgumentNullException.ThrowIfNull(program);
        var unit = Hil.HilLink.Create(runtime, [], program.Name).Runtime!;
        return LowerLinked(program with { Modules = [.. unit.Code.Modules, .. program.Modules] }, entry, unit, null, recording);
    }

    internal static (ExecutableProgram? Program, IReadOnlyDictionary<string, int> NotYet) Lower(Program program, string? entry, Hil.HilProject project,
        StorageRecording? recording = null) =>
        LowerLinked(program, entry, project.RuntimeUnit ?? throw new InvalidOperationException("Missing runtime HIL."), project, recording);

    private static (ExecutableProgram? Program, IReadOnlyDictionary<string, int> NotYet) LowerLinked(Program program, string? entry,
        Hil.HilUnit runtime, Hil.HilProject? project, StorageRecording? recording = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        var reachable = new ReachableModules(program, runtime.Files);
        Action<ProgramLowering>? shared = null;
        var lowering = Begin();
        var made = Run();
        if (made != null) recording?.Accept(lowering.recording!);
        if ((made == null || lowering.sharedOutcome) && (lowering.sharedSlots != null || lowering.comparedSlots != null || lowering.sharedTables != null))
        {
            // spec: CMP-HIL-009(3). Only conflicting storage needs
            // another pass. Bound work even for growing generic types.
            HashSet<Caldril.Shapes.Ty> items = [];
            var callbacks = new CallbackSlots();
            var checkedForm = made;
            Dictionary<Caldril.Shapes.Ty, TableSlots> tables = [];
            for (int pass = 0; pass < 4 && (made == null || lowering.sharedOutcome); pass++)
            {
                var listsChanged = lowering.ShareLists(items);
                var tablesChanged = lowering.ShareTables(tables);
                var callbacksChanged = lowering.ShareCallbacks(callbacks);
                if (!listsChanged && !tablesChanged && !callbacksChanged) break;
                if (listsChanged) lowering.recording?.Changes.Add("List elements");
                if (callbacksChanged) lowering.recording?.Changes.Add("Callback signatures");
                TypeScriptCompiler.RepeatLowering(program.Name);
                shared = next =>
                {
                    next.boxedItems.UnionWith(items);
                    next.checkedInputs.UnionWith(callbacks.Inputs);
                    next.callbackSlots = callbacks;
                    next.tableSlots = tables;
                    next.itemViews.UnionWith(callbacks.Records);
                };
                lowering = Begin();
                made = Run();
                if (made == null) continue;
                recording?.Accept(lowering.recording!);
                checkedForm = made;
            }
            // A pass can fail because shared slots reach one more list. The next pass shares that one too.
            // Keep the last form that checks its values at run time if no pass settles them all.
            if (made == null && checkedForm != null)
            {
                TypeScriptCompiler.KeepConflict(program.Name);
                return (checkedForm, new Dictionary<string, int>());
            }
            if (made != null && lowering.sharedOutcome) TypeScriptCompiler.KeepConflict(program.Name);
        }
        if (project != null && lowering.locations != null)
            foreach (var (key, op) in lowering.locations) project.Missing.TryAdd(key, op);
        return (made, lowering.notYet);

        ProgramLowering Begin()
        {
            var next = new ProgramLowering(program, reachable, runtime) { project = project };
            shared?.Invoke(next);
            if (recording != null) next.RecordPass(recording);
            return next;
        }

        // Each start includes at least one more file, so this ends.
        ExecutableProgram? Run()
        {
            while (true)
                try { return lowering.Timed(entry); }
                catch (UnplannedModuleException missed)
                {
                    TypeScriptCompiler.PlanAgain(program.Name, missed.File, lowering.current.Op);
                    recording?.Discard(lowering.recording!);
                    reachable.Include(missed.File);
                    lowering = Begin();
                }
        }
    }

    private readonly LoweringTimes? times = TypeScriptCompiler.TimesLowering ? new() : null;
    private readonly Random? order = TypeScriptCompiler.DiscoveryOrder.Value is { } seed ? new(seed) : null;

    private ExecutableProgram? Timed(string? entry)
    {
        if (times == null) return Whole(entry);
        var from = System.Diagnostics.Stopwatch.GetTimestamp();
        try { return Whole(entry); }
        finally
        {
            times.Whole = System.Diagnostics.Stopwatch.GetElapsedTime(from);
            times.Functions = program.Functions.Count();
            times.Lowered = indexOf.Count;
            TypeScriptCompiler.TimeLowering(program.Name, times);
        }
    }

    // The next piece of work. Every order has to make a program that does the same.
    private bool Next<T>(Queue<T> work, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T item)
    {
        if (order != null)
            for (var skipped = work.Count == 0 ? 0 : order.Next(work.Count); skipped > 0; skipped--) work.Enqueue(work.Dequeue());
        return work.TryDequeue(out item);
    }

    private T[] Ordered<T>(IEnumerable<T> found)
    {
        T[] all = [.. found];
        order?.Shuffle(all);
        return all;
    }

    // spec: CMP-HIL-007(5)
    // spec: CMP-HIL-024(1)
    private ExecutableProgram? Whole(string? entry)
    {
        var from = System.Diagnostics.Stopwatch.GetTimestamp();
        try { PlanContainers(); }
        catch (Caldril.Shapes.Pause) { Lacks("a type that keeps growing"); return null; }
        FindClassAliases();
        FindNamespaces();
        FindClosures();
        FindLibraryAliases();
        if (times != null) times.Plan = System.Diagnostics.Stopwatch.GetElapsedTime(from);
        PrepareTemplates();
        var main = Reserve();
        var state = classes.Count;
        classes.Add(null!);
        try
        {
            PrepareNatives();
            if (project?.CheckingBodies == true)
            {
                // Root every local definition while checking the library.
                // None of this IR is emitted or used as a client's layout.
                foreach (var module in program.Modules.TakeLast(project.OwnFileCount))
                {
                    foreach (var type in module.Classes)
                        try { ClassIndex(type); }
                        catch (NotYetException missing)
                        {
                            // spec: CMP-HIL-001(2). Collect independent failures to
                            // resolve a base. Never continue through a partial layout.
                            Lacks(missing.Message, classSites.GetValueOrDefault(type, module.Start.At));
                            if (classes.Skip(state + 1).Contains(null!)) return null;
                        }
                    foreach (var function in module.Functions) IndexOf(function);
                }
                if (notYet.Count != 0) return null;
            }
            else PrepareExports();
        }
        catch (NotYetException missing) { Lacks(missing.Message); return null; }
        catch (Caldril.Shapes.Pause) { Lacks("a type that keeps growing"); return null; }
        List<IrStatement> body;
        try { body = Starts(entry); }
        catch (NotYetException missing) { Lacks(missing.Message); return null; }
        functions[main] = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, entry == null ? [] : [.. body]);
        // Building a witness can require an ordinary function, including a
        // helper in the runtime object. Process those edges on the same
        // worklist as calls in source. A witness is installed only once.
        IrExports? exports;
        do
        {
            from = System.Diagnostics.Stopwatch.GetTimestamp();
            while (pending.Count > 0 || classWork.Count > 0 || notYet.Count == 0 && NeedsKeys())
                try
                {
                    current = default;
                    if (Next(pending, out var item))
                    {
                        current = (item.Function.At, null);
                        functions[indexOf[item]] = new FunctionLowering(this, item.Function, item.Through, item.OptionalResult).Lower();
                    }
                    else if (Next(classWork, out var request))
                        InstallClassEntry(request.Class, request.Request, request.View);
                    else CompleteKeys();
                }
                catch (Caldril.Shapes.Pause) { Lacks("a type that keeps growing"); }
                catch (NotYetException missing) { Lacks(missing.Message); if (classes.Skip(1).Contains(null!)) return null; }
                // An export of the runtime that takes something else than it is given here is a fault of this lowering.
                catch (Exception fault) when (fault is ArgumentException or InvalidOperationException) { Lacks("fault: " + fault.Message.Split('\n')[0]); }
            if (times != null) (times.Bodies, times.Rounds) = (times.Bodies + System.Diagnostics.Stopwatch.GetElapsedTime(from), times.Rounds + 1);
            from = System.Diagnostics.Stopwatch.GetTimestamp();
            if (notYet.Count > 0) return null;
            try
            {
                current = default;
                foreach (var (use, id) in iteratorReaders)
                    functions[id] = new FunctionLowering(this, helpers).OpenSourceReader(use);
                if (openJoin is { } join)
                    functions[join] = new FunctionLowering(this, helpers).JoinReader();
                OpenReaders();
                CountReaders();
                CompleteNativeMaps();
                // JSON and iterator callbacks can contribute computed keys.
                if (keyRequestsChanged) CompleteKeys();
                PropertyReaders();
                Conform();
                PublishThen();
                CompleteTests();
                TableEntries();
                InstanceConstructors();
            }
            catch (Caldril.Shapes.Pause) { Lacks("a type that keeps growing"); return null; }
            catch (NotYetException missing) { Lacks(missing.Message); return null; }
            if (times != null) times.Complete += System.Diagnostics.Stopwatch.GetElapsedTime(from);
        } while (pending.Count != 0 || classWork.Count != 0 || NeedsKeys() || HasUnmatched || HasUntested);
        try
        {
            current = default;
            InheritProviderInterfaces();
            CompositionWitnesses();
            exports = project?.CheckingBodies == true ? null : Publish();
            FunctionProperties();
            if (jsonReader != null || displays.Count > 0) DescribeData();
            foreach (var id in literals.Concat(indices.Values))
            {
                var layout = classes[id];
                if (layout.Access != LayoutAccess.None)
                    classes[id] = layout with { Fields = [.. layout.Fields.Select(f => f with { LookupMember = true })] };
            }
            if (pending.Count != 0) throw new NotYetException("a witness with an unresolved dependency");
        }
        catch (Caldril.Shapes.Pause) { Lacks("a type that keeps growing"); return null; }
        catch (NotYetException missing) { Lacks(missing.Message); return null; }
        CloseSlots();
        var kept = new IrLocal(0, "state", IrType.Of(state));
        List<IrStatement> setup = [];
        var names = ModuleNames(kept, setup);
        IrModuleInitialization? initialization = null;
        // spec: VM-LOAD-018(1). A stateless executable needs no
        // publication. Remove only the last class so no index changes.
        if (entry != null && project?.Debug != true &&
            fields.Count == 0 && classes.Count == state + 1 && runtimeStarts.Count == 0)
            classes.RemoveAt(state);
        else
        {
            classes[state] = new IrClass("<>state", null, [.. fields], []);
            var supplied = initial.Select(value => value.Field).ToHashSet();
            var initializer = functions.Count;
            functions.Add(new IrFunction("<init>", IrFunctionKind.Free, null, 0, [kept], IrType.Void,
            [
                Set(kept, new IrExpression.InitializeObject(state, [.. initial, .. fields.Select(static (field, at) => (field, at)).Where(one => one.field.Type == IrType.String && !supplied.Contains(one.at)).Select(static one => new IrFieldValue(one.at, Text("")))])),
                .. setup,
                Do(Intrinsic(IntrinsicId.ModuleStatePublish, IrType.Of(state), Get(kept))),
                .. runtimeStarts,
                .. entry == null ? body : [],
                new IrStatement.Return(null),
            ]));
            initialization = new IrModuleInitialization(initializer, state, false, "", []);
        }
        var origins = project?.Origins(ReachedRuntimeFiles) ?? [];
        NameHelpers(origins);
        return new ExecutableProgram(OutputIdentity, [], [.. classes], [.. functions.Select(static made => made!)], [.. signatures])
        {
            Templates = [.. templates],
            ModuleVariables = names,
            Origins = origins,
            NativeImports = [.. nativeImports],
            NativeInterfaceBases = [.. nativeBases.Values],
            NativeWitnessClasses = [.. nativeWitnesses, .. nativeObjects ? literals : []],
            Interfaces = [.. serviceInterfaces], Provisions = [.. registrations],
            ProvisionReferences = [.. registrations.Select(entry => entry.Token).DistinctBy(token => token.Identity)],
            Tokens = [.. project?.Symbols ?? []],
            Exports = RuntimeExports(exports),
            InterfaceTemplates = capability == null ? [] : [new(capability, [new(GenericParameterOwnerKind.Type, 0)], [], [])],
            ForeignTypes = [.. project?.Foreign ?? []],
            ConstructedTypes = [.. applications],
            ErrorCode = errors.TryGetValue("Error", out var error) ? new IrErrorCode(classes[error].Namespace, "Error", error) : IrErrorCode.Default,
            UsesTypeScriptTaskRuntime = tasks, Shapes = [.. views], AuthorityTypes = authority.ToImmutable(), DefinitelyAssignsLocals = false,
            Initialization = initialization,
        };
    }

    // spec: CMP-HIL-001(2). Tools still count failures by reason.
    // The compiler also needs the innermost source operation for each one.
    private (Place At, Op? Op) current;
    private Dictionary<(Place At, string Reason), Op?>? locations;

    // spec: CMP-HIL-006(5)
    private void Lacks(string what, Place? at = null)
    {
        notYet[what] = notYet.GetValueOrDefault(what) + 1;
        if (project != null) (locations ??= []).TryAdd((at ?? current.At, what), current.Op);
    }

    private int Reserve()
    {
        functions.Add(null);
        return functions.Count - 1;
    }

    private int IndexOf(Function function) => IndexOf(function, null);

    // The class a static method was reached through is its this, including in an inherited method.
    private int IndexOf(Function function, Class? through, bool optionalResult = false)
    {
        var key = new Entry(function, through, optionalResult);
        if (indexOf.TryGetValue(key, out var known)) return known;
        reachable.Reach(function.File);
        pending.Enqueue(key);
        recording?.Reached.Add((function, current.Op));
        return indexOf[key] = Reserve();
    }

    // Each module after those that it asks for, as they run.
    private List<Module> InOrder(string? entry)
    {
        var byFile = program.Modules.ToDictionary(static module => module.File, StringComparer.Ordinal);
        List<Module> order = [];
        HashSet<string> seen = [];
        if (project != null)
            foreach (var provider in project.Providers) Visit(provider.Code.File);
        if (project?.CheckingBodies == true)
            foreach (var module in program.Modules.TakeLast(project.OwnFileCount)) Visit(module.File);
        else if (entry != null) Visit(entry);
        else if (project?.IsHost == true)
            foreach (var file in project.HostFiles) Visit(file);
        return project?.Link == null ? order : [.. project.Ordered(order)];

        void Visit(string file, Request? from = null)
        {
            if (!seen.Add(file)) return;
            if (runtimeFiles.TryGetValue(file, out var runtimeFile))
            {
                ReachRuntime(runtimeFile);
                return;
            }
            // spec: CMP-HIL-026(2). A dependency starts at the import that reached it.
            if (from != null && project != null)
                importSpans[file] = project.Span(project.ImportSites.GetValueOrDefault(from));
            foreach (var request in byFile[file].Requests)
                if (request.File is { } asked && byFile.ContainsKey(asked)) Visit(asked, request);
                else Lacks($"the external module {request.Specifier}",
                    project?.ImportSites.GetValueOrDefault(request) ?? byFile[file].Start.At);
            order.Add(byFile[file]);
        }
    }

    // ---- what modules keep -------------------------------------------------------------------

    // A variable of a module that its functions use is a field of the one object that an isolate has for all of them, and beside it
    // whether it has a value yet.
    private readonly List<IrField> fields = [];
    private readonly Dictionary<Variable, (int Value, int IsThere)> kept = [];

    private int InitialField(string name, IrExpression value)
    {
        var slot = fields.Count;
        fields.Add(new(name, value.Type));
        initial.Add(new(slot, value));
        return slot;
    }

    private IrExpression.GetField WeakTable(ref int? slot, string name)
    {
        slot ??= InitialField(name, RuntimeLibrary.NewWeakTable());
        return new(State, slot.Value, IrType.Object);
    }

    private static IrExpression State => Intrinsic(IntrinsicId.ModuleState, IrType.Of(0));

    private (int Value, int IsThere) Kept(Variable variable)
    {
        if (kept.TryGetValue(variable, out var known)) return known;
        fields.Add(new IrField($"{variable.Owner.File}.{variable.Name}", CallbackStorage(variable)));
        fields.Add(new IrField($"{variable.Owner.File}.{variable.Name}?", IrType.Boolean));
        return kept[variable] = (fields.Count - 2, fields.Count - 1);
    }

    // ---- the runtime -------------------------------------------------------------------------

    private IrType CapabilityType(string member, string service)
    {
        var index = RuntimeClass("authority.ts", new(service, null, [], []));
        var scope = new ModuleNamespace(classes[index].Namespace);
        capability ??= new(OutputIdentity, scope, "Capability", 1);
        var granted = new ModuleTypeIdentity.Nominal(OutputIdentity, scope, service, 0);
        var reference = TokenDefinition.TypeOf(capability, new ModuleTypeReference.Closed(new(granted, ModuleNullability.Oblivious)));
        var key = TypeContractFingerprintBuilder.EncodeReference(reference);
        for (var at = 0; at < authority.Count; at++)
            if (TypeContractFingerprintBuilder.EncodeReference(authority[at]) == key) return IrType.CapabilityOf(at);
        authority.Add(reference);
        return IrType.CapabilityOf(authority.Count - 1);
    }
}
