using Caldril.TypeScript.Frontend.Findings;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // A child runs only the unconditional initializers of a library.
    // Compute the roots from the checked bodies, including after decoding.
    private readonly HashSet<Function> deferred = [];

    internal bool VerifyStarts(Program unit, HilLink link)
    {
        if (IsRuntimeLibrary) return !Effectful;
        var start = new Startup(this, link);
        foreach (var module in unit.Modules)
            if (start.FirstEffect(module.Start) != null) deferred.Add(module.Start);
        return Effectful == (deferred.Count != 0);
    }

    // spec: CMP-HIL-013(7), CMP-HIL-024(2). A file that relies on a deferred
    // initializer must itself wait. Walk the reverse edges so cycles agree.
    internal HashSet<string> DeferredStarts(List<Module> modules)
    {
        var skipped = new HashSet<string>(StringComparer.Ordinal);
        var dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            var owner = sources.TryGetValue(module.File, out var id) && origins.TryGetValue(id, out var origin)
                ? origin.Owner : this;
            if (owner.deferred.Contains(module.Start)) skipped.Add(module.File);
            foreach (var request in module.Requests)
                if (request.File is { } dependency)
                {
                    if (!dependents.TryGetValue(dependency, out var users))
                        dependents.Add(dependency, users = []);
                    users.Add(module.File);
                }
        }
        var pending = new Stack<string>(skipped);
        while (pending.TryPop(out var next))
            if (dependents.TryGetValue(next, out var users))
                foreach (var file in users)
                    if (skipped.Add(file)) pending.Push(file);
        return skipped;
    }

    // spec: CMP-TOKEN-004(3). An object owns its own start functions. The
    // objects it imports have separate initializers, even after linking.
    internal void CheckStarts(Program own, Func<Place, SourceSpan> span, DiagnosticBag errors)
    {
        if (IsRuntimeLibrary) return;
        var start = new Startup(this);
        if (project.MainFile is { } root)
        {
            // A single file needs no import ordering, but a startup call
            // can still read a binding whose declaration has yet to run.
            var single = own.Modules.Count == 1 && LocalProviders.Count == 0 &&
                !own.Modules[0].Requests.Any(request => request.File == root);
            if (RewriteLevel == 4 || !single) start.CheckFirstValues(own, root);
            if (single) return;
        }
        var effects = new List<(Module Module, Op Effect)>();
        foreach (var module in own.Modules)
            if (start.FirstEffect(module.Start) is { } op)
                effects.Add((module, op));
        Effectful = effects.Count != 0;
        if (!Effectful) return;
        if (CheckingBodies)
            foreach (var (module, _) in effects) deferred.Add(module.Start);
        var effect = Where(effects[0].Module, effects[0].Effect);
        foreach (var (_, _, at) in LocalProviders)
        {
            errors.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, span(at),
                $"A file with 'provide' does nothing else when it is loaded, and this one does: {effect}. Move that into a function (CMP-TOKEN-004(3)).")
                .Refused(Refusals.ProvideDeclaration));
        }

        // A program must reach each effect and order any pair of them by
        // value imports. Type-only imports leave no request in the HIL.
        if (project.MainFile is not { } entry) return;
        var files = own.Modules.ToDictionary(m => m.File, StringComparer.Ordinal);
        var reached = Reach(entry);
        var ordered = new List<(Module Module, Op Effect, HashSet<string> Reached)>();
        foreach (var (module, op) in effects.OrderBy(item => item.Module.File, StringComparer.Ordinal))
        {
            if (module.File == entry) continue;
            if (!reached.Contains(module.File))
            {
                errors.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, span(op.At),
                    $"'{module.File}' does something when it is loaded, but the program '{entry}' does not import it, directly or not, so nothing says when. {Where(module, op)}.")
                    .Refused(Refusals.UnreachedEffectfulFile) with { Fixes = [Importing(entry, module.File)] });
                continue;
            }
            var uses = Reach(module.File);
            foreach (var (other, previous, imports) in ordered)
            {
                CompilationBudget.Checkpoint();
                var cycle = uses.Contains(other.File);
                if (cycle != imports.Contains(module.File)) continue;
                var why = cycle ? "import each other" : "neither imports the other";
                var diagnostic = Diagnostic.Error(DiagnosticCode.TypeCheckError, span(op.At),
                    $"'{other.File}' and '{module.File}' both do something when they are loaded, and {why}, directly or not, so nothing says which goes first. {Where(other, previous)}. {Where(module, op)}.")
                    .Refused(cycle ? Refusals.EffectfulFilesInCycle : Refusals.UnorderedEffectfulFiles);
                errors.Report(cycle ? diagnostic : diagnostic with { Fixes = [Importing(module.File, other.File)] });
            }
            ordered.Add((module, op, uses));
        }

        HashSet<string> Reach(string name)
        {
            HashSet<string> visited = new(StringComparer.Ordinal);
            Stack<string> pending = new();
            pending.Push(name);
            while (pending.TryPop(out var next))
                if (visited.Add(next) && files.TryGetValue(next, out var file))
                    foreach (var request in file.Requests)
                        if (request.File is { } dependency)
                            pending.Push(dependency);
            return visited;
        }

        string Where(Module module, Op op)
        {
            var source = layout.Files.First(file => file.File.FileName == module.File);
            var at = op.At;
            var what = at.Start >= 0 && at.End > at.Start && at.End <= source.Text.Length
                ? source.Text[at.Start..Math.Min(at.End, at.Start + 120)] : op.Kind.ToString();
            return $"{source.Path}:{at.Line}:{at.Column}: {what}";
        }

        DiagnosticFix Importing(string from, string to)
        {
            var file = layout.Files.First(item => item.Path == from);
            var literal = ProjectDeclarations.StringLiteral(ModuleResolution.RelativeSpecifier(from, to));
            var end = new SourceSpan(new SourceId(file.Index + 1), file.Text.Length, 0);
            return new($"Write 'import {literal};' in '{from}'.", [new(end, $"\nimport {literal};\n")]) { Name = RepairNames.SideEffectImport };
        }
    }

    // Follow checked call targets, including those in other objects. Do not
    // trust a declaration comment as a proof of what a body does. A recursive
    // or open call cannot be proved to finish without effects.
    private sealed class Startup(HilProject owner, HilLink? imports = null)
    {
        private readonly Dictionary<Function, bool> inert = [];
        private readonly Dictionary<(Variable Binding, bool Aliases), Function?> closures = [];
        private readonly HashSet<Op> earlyCalls = [];

        // spec: CMP-HIL-013(3,4), CMP-HIL-024(2). Check reads in startup
        // order. Mark the call that can read a pending binding, since the
        // same body can also be called after initialization.
        internal void CheckFirstValues(Program program, string entry)
        {
            // Ordinary calls retain their runtime checks and debug sites.
            // The level-four rewrite also checks the calls it can introduce.
            bool checkCalls = owner.RewriteLevel == 4;
            var files = program.Modules.ToDictionary(m => m.File, StringComparer.Ordinal);
            HashSet<Variable> pending = [];
            // A direct constructor target carries the qualified HIL name
            // even when the class has no fields or constructor body.
            var classes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var module in program.Modules)
                foreach (var op in module.Start.Body)
                    if (op is { Kind: OpKind.Declare, Variable: { Kind: VariableKind.Const or VariableKind.Let } binding })
                        pending.Add(binding);
                    else if (op is { Kind: OpKind.Class, Class: { } declared }) classes.Add(declared.Name);
            var started = new HashSet<string>(StringComparer.Ordinal);
            HashSet<(Function Body, int Supplied, bool Iterating)> safe = [];
            Dictionary<(Function Owner, Operand Value), Function> iterators = [];
            foreach (var (_, code, _) in owner.LocalProviders) Start(code.File);
            Start(entry);

            void Start(string file)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                if (!started.Add(file) || !files.TryGetValue(file, out var module)) return;
                foreach (var request in module.Requests)
                    if (request.File is { } dependency) Start(dependency);
                foreach (var op in Program.Walk(module.Start.Body))
                {
                    CompilationBudget.Checkpoint();
                    if (pending.Count == 0 && classes.Count == 0) break;
                    if (op.Kind == OpKind.Declare && op.Variable != null) pending.Remove(op.Variable);
                    if (op.Kind == OpKind.Class && op.Class != null) classes.Remove(op.Class.Name);
                    if (Early(op)) op.Relies |= Relies.FirstValue;
                    if (CallsEarly(module.Start, op))
                    {
                        earlyCalls.Add(op);
                        if (checkCalls) op.Relies |= Relies.FirstValue;
                    }
                }
            }

            // A namespace object installs getters. Its member operands
            // name bindings to read later, not values read at construction.
            bool Early(Op op) => op is not { Kind: OpKind.Object, Space.Kind: SpaceKind.Namespace } && (
                op is { Kind: OpKind.Load, Variable: { } binding } && pending.Contains(binding) ||
                checkCalls && op is { Kind: OpKind.New, Target: Target.OneOf constructor } && classes.Contains(constructor.Method) ||
                op.Uses.Any(value => value is Operand.Named name && pending.Contains(name.Variable) ||
                    value is Operand.Made type && classes.Contains(type.Class.Name)));

            bool CallsEarly(Function scope, Op op)
            {
                if (iterators.Count != 0 && IteratesEarly(scope, op)) return true;
                var callee = op.Target switch
                {
                    Target.One one => one.Function,
                    Target.OneOf { Functions: [var method], And: null } when op.Kind == OpKind.Call => method,
                    Target.Value { Held: Operand.Code code } => code.Function,
                    Target.Value { Held: Operand.Named named } => Closure(named.Variable, checkCalls),
                    _ => null,
                };
                if (callee != null)
                {
                    if (checkCalls && callee.IsGenerator && op.Result != null) iterators[(scope, op.Result)] = callee;
                    return ReadsEarly(callee, op);
                }
                return op.Target is Target.OneOf many && many.Functions.Any(body => ReadsEarly(body)) ||
                    Mapper(op) is { } map && ReadsEarly(map);
            }

            // A generator's body starts at a consumer. Temporaries are
            // local to a function, but a captured const keeps its owner.
            bool IteratesEarly(Function scope, Op op)
            {
                Function? Iterator(Operand value) => iterators.GetValueOrDefault(
                    (value is Operand.Named name ? name.Variable.Owner : scope, value));
                bool Consumes(Operand input) => Iterator(input) is { } body && ReadsEarly(body, iterating: true);

                if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } alias, Operands: [var source] } &&
                    Iterator(source) is { } generator)
                    iterators[(alias.Owner, new Operand.Named(alias))] = generator;
                if (op.Operands is [var receiver, ..] && op is
                    { Kind: OpKind.ForEach, Name: "of" or "await of" } or { Kind: OpKind.Items or OpKind.YieldAll } or
                    { Target: Target.Library { Name: "Generator.next" or "AsyncGenerator.next" or "IterableIterator.next" } } &&
                    Consumes(receiver)) return true;
                if (op is { Target: Target.Library { Name: "Array.from" or "Set" or "Map" },
                    Parts: [{ Kind: PartKind.Item, Value: var input }, ..] } && Consumes(input)) return true;
                if (op.Kind is OpKind.Array or OpKind.Call or OpKind.New)
                    foreach (var part in op.Parts)
                        if (part.Kind == PartKind.Spread && Consumes(part.Value)) return true;
                return false;
            }

            bool ReadsEarly(Function function, Op? call = null, bool iterating = false)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                if (!files.ContainsKey(function.File)) return false;
                // A safe call with a supplied argument says nothing about
                // a later call that runs the parameter's default.
                int supplied = 0;
                if (checkCalls && function.ParameterSteps != 0 && call is { Kind: OpKind.Call })
                    foreach (var part in call.Parts)
                    {
                        if (supplied == function.Parameters.Count || part.Kind != PartKind.Item ||
                            part.Value.TypeOf.May(Kinds.Undefined)) break;
                        ++supplied;
                    }
                var visit = (function, supplied, iterating);
                if (!safe.Add(visit)) return false;
                // Constructing an iterator only runs the parameter steps.
                var steps = iterating ? function.Body.Skip(function.ParameterSteps) :
                    checkCalls && function.IsGenerator ? function.Body.Take(function.ParameterSteps) : function.Body;
                if (supplied != 0)
                    steps = steps.Where((op, i) => !UnusedDefault(function, supplied, op, i));
                foreach (var op in Program.Walk(steps))
                {
                    CompilationBudget.Checkpoint();
                    if (!Early(op) && !CallsEarly(function, op)) continue;
                    safe.Remove(visit);
                    return true;
                }
                return false;
            }

            // HilBuilder.Default emits "missing parameter" followed by
            // a choice between the initializer and that same parameter.
            static bool UnusedDefault(Function function, int supplied, Op op, int i) =>
                i > 0 && i < function.ParameterSteps &&
                op is { Kind: OpKind.If, Operands: [var test], Regions: [_, { Body: [{ Kind: OpKind.Give, Operands: [var given] }] }] } &&
                function.Body[i - 1] is { Kind: OpKind.Missing, Operands: [Operand.Named parameter], Result: { } missing } &&
                test == missing && given == parameter && !parameter.Variable.Changes &&
                function.Parameters.IndexOf(parameter.Variable) is >= 0 and var slot && slot < supplied;
        }

        internal Op? FirstEffect(Function body)
        {
            Op? previous = null;
            foreach (var op in Program.Walk(body.Body))
            {
                CompilationBudget.Checkpoint();
                if (earlyCalls.Contains(op) || HasEffect(body, op, previous)) return op;
                previous = op;
            }
            return null;
        }

        private bool Pure(Function body)
        {
            if (body.IsAsync || body.IsGenerator) return false;
            if (inert.TryGetValue(body, out var known)) return known;
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            inert.Add(body, false);
            return inert[body] = FirstEffect(body) == null;
        }

        private Function? Closure(Variable variable, bool aliases = false)
        {
            if (variable.Kind != VariableKind.Const) return null;
            var key = (variable, aliases);
            if (closures.TryGetValue(key, out var known)) return known;
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            closures[key] = null;
            var operations = variable.Owner.Body;
            foreach (var op in operations)
                if (op.Kind == OpKind.Store && op.Variable == variable && op.Operands is [var value])
                    return closures[key] = value switch
                    {
                        Operand.Code code => code.Function,
                        Operand.Named name when aliases => Closure(name.Variable, aliases),
                        Operand.Temp temp => operations.FirstOrDefault(item => item.Kind == OpKind.Function && item.Result == temp)?.Function,
                        _ => null,
                    };
            return null;
        }

        private static bool ReadsMutableStatic(Function body, Op op)
        {
            var type = op.Operands[0] switch
            {
                Operand.Made made => made.Class,
                Operand.Named { Variable.Kind: VariableKind.This } when body.IsStatic => body.Class,
                _ => null,
            };
            if (type == null) return false;
            HashSet<Class> visited = [];
            while (type != null && visited.Add(type))
            {
                foreach (var field in type.Fields)
                    if (field.IsStatic && (op.Name == null || field.Name == op.Name) && !field.IsReadonly)
                        return true;
                type = (type.Base as Operand.Made)?.Class;
            }
            return false;
        }

        private bool HasEffect(Function body, Op op, Op? previous) => op.Kind switch
        {
            // The prologue stores a parameter's default in its own
            // binding. The expression computing it is checked separately.
            OpKind.Store when op.Variable is { Kind: VariableKind.Parameter, Changes: false } parameter &&
                parameter.Owner == body && body.Body.Take(body.ParameterSteps).Contains(op) => false,
            OpKind.Store => previous?.Kind != OpKind.Declare || previous.Variable != op.Variable || op.Variable?.Owner != body,
            OpKind.Load => op.Variable is { Kind: VariableKind.Let or VariableKind.Var } variable && variable.Owner != body,
            OpKind.Read or OpKind.ReadAt => ReadsMutableStatic(body, op),
            OpKind.Write or OpKind.WriteAt => op.Detail is not ("define" or "first") &&
                !(body.Kind == FunctionKind.Constructor && op.Operands[0] is Operand.Named { Variable.Kind: VariableKind.This }),
            OpKind.Class => op.Target != null && !PureCall(op),
            OpKind.Call or OpKind.New or OpKind.CallSuper or OpKind.CallTagged => !PureCall(op),
            OpKind.ReadAccessor or OpKind.WriteAccessor or OpKind.Delete or OpKind.Decorate or OpKind.Isolate or
                OpKind.Await or OpKind.Yield or OpKind.YieldAll or OpKind.Throw or OpKind.Loop or OpKind.ForEach or
                OpKind.Using or OpKind.With or OpKind.Debugger or OpKind.Unsupported => true,
            OpKind.Import => op.Request == null,
            _ => false,
        };

        // Only the declared array operation and a directly supplied
        // function give both analyses a known callback body to inspect.
        private static Function? Mapper(Op op) =>
            op.Target is Target.Library { Name: "Array.map" or "ReadonlyArray.map" } &&
            op.Parts is [{ Kind: PartKind.Item, Value: Operand.Code { Function.IsDeclared: false } code }] ? code.Function : null;

        private bool PureCall(Op op) => op.Target switch
        {
            Target.One one => Pure(one.Function),
            Target.OneOf { And: null } set => (set.Functions.Count != 0 || op.Kind == OpKind.New) && set.Functions.All(Pure),
            Target.Value { Held: Operand.Code code } => Pure(code.Function),
            Target.Value { Held: Operand.Named named } => Closure(named.Variable) is { } function && Pure(function),
            Target.Package package => owner.NativeCalls.TryGetValue(package, out var native) ? native.IsFactory :
                imports?.Libraries.Any(unit => unit.Project.NativeCalls.TryGetValue(package, out var call) && call.IsFactory) == true,
            Target.Library { Name: "provide" or "Symbol" } => true,
            Target.Library { Name: "Map" or "Set" or "WeakMap" or "WeakSet" } => op.Kind == OpKind.New && op.Parts.Count == 0,
            Target.Library { Name: "Error" or "TypeError" or "RangeError" or "SyntaxError" or "URIError" } =>
                op.Parts.Count == 0 || op.Parts is [{ Kind: PartKind.Item } message] && message.Value.TypeOf.Only(Kinds.Primitive),
            Target.Library when Mapper(op) is { } map => Pure(map),
            Target.Library { Name: "String" } => op.Parts.All(part => part.Value.TypeOf.Only(Kinds.Primitive)),
            Target.Library call => call.Name.StartsWith("Math.", StringComparison.Ordinal) && call.Name is not ("Math.random" or "Math.sumPrecise"),
            _ => false,
        };
    }
}
