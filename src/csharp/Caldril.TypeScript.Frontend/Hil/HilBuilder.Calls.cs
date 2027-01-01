using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Findings;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Function = Caldril.Hil.Function;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    private Operand.Temp Call(Node node)
    {
        var callee = SkipParentheses(node.ExpressionSlot!);
        if (callee.Kind == Kind.SuperKeyword)
            return Emit(new Op(OpKind.CallSuper) { Parts = Arguments(node), Target = SuperOf(node), At = At(node) }, TypeRef.Nothing);
        if (callee.Kind == Kind.ImportKeyword || callee is { Kind: Kind.MetaProperty, OperatorKind: Kind.ImportKeyword, NameSlot.Text: "defer" or "source" })
            return Emit(new Op(OpKind.Import)
            {
                Detail = callee.NameSlot?.Text,
                Operands = [.. (node.ArgumentsList ?? []).Select(Value)], At = At(node),
                Space = node.ArgumentsList is [{ Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral } specifier, ..] && checker.ModuleResolver?.Invoke(specifier) is { } file && own.Contains(file) ? modules[file].Space : null,
            }, T(TypeAt(node)));
        // `o.m!(x)` and `(o.m as F)(x)` call m of o, with o as its `this`: what the program says of the type is not there when it runs.
        var member = WithoutClaims(callee);
        if (member.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression) || IsQualified(member))
            return CallOf(node, callee, null);
        if (!IsOptionalChain(member))
            return Receiver(member.ExpressionSlot!) is var receiver && member == callee ? CallOf(node, member, receiver) : CallOf(node, member, receiver, Claims(callee, member, FunctionOf(member, receiver)));
        // `(o?.m)(x)`: the brackets end the chain, and m still has o.
        var owner = Link(member.ExpressionSlot!, static value => value);
        var held = Choose(AbsentOf(owner, member), static () => Operand.Undefined, () => FunctionOf(member, owner), T(TypeAt(member)), member);
        return CallOf(node, member, owner, Claims(callee, member, held));
    }

    // The module that `require("x")` gives in a CommonJS module, where the name is that module's own.
    private Space? Required(Node node, Node callee) => callee is { Kind: Kind.Identifier, Text: "require" } && modules[GetSourceFileOfNode(node)!].IsCommonJs && (SymbolOf(callee) is not { } symbol || !IsOwn(symbol)) &&
        node.ArgumentsList is [{ Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral } specifier] && checker.ModuleResolver?.Invoke(specifier) is { } file && own.Contains(file) ? modules[file].Space : null;

    // Whether `a.b` names a function of a namespace or an import, and not a member of an object. In `(await import("x")).b`
    // something has to run before there is a b.
    private bool OnRuntimeNamespace(Node access) => access.Kind == Kind.PropertyAccessExpression &&
        SymbolOf(SkipParentheses(access.ExpressionSlot!)) is { } owner && RuntimeNamespace(owner);

    // spec: CMP-HIL-012(3), CMP-HIL-013(4). Reading and calling a
    // named binding use the same lookup regardless of the spelling.
    // A computed key still has to run before the arguments.
    private static bool FixedMember(Node node) => node.Kind == Kind.PropertyAccessExpression ||
        node.Kind == Kind.ElementAccessExpression && SkipParentheses(node.ArgumentExpression()!).Kind is
            Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral;

    private bool IsQualified(Node access) => FixedMember(access) && IsInNamespace(access, SkipParentheses(access.ExpressionSlot!));

    private Symbol? NamedBinding(Node access) =>
        access.Kind == Kind.ElementAccessExpression && FixedMember(access)
            ? NamedMember(access).Symbol is { } binding ? Declared(binding) : null
            : SymbolOf(access);

    // A namespace can be laid over a class, a function or an enum, and has only what is declared in it: `Side.of()`, and not
    // `Side.Left` or `Side.toString()`.
    // `globalThis` is an object like others: what it is not known to have is a member that can be missing.
    private bool IsInNamespace(Node access, Node owner) =>
        Project != null && IsNamed(owner) && Projects.NativeStatics.Called(access, StaticMember) != null ||
        HostImport(owner) == null && (owner is not { Kind: Kind.Identifier, Text: "globalThis" } || SymbolOf(access) is { } known && IsLibrary(known)) && IsNamed(owner) && SymbolOf(owner) is { } container && (container.Flags & (SymbolFlags.ValueModule | SymbolFlags.NamespaceModule)) != 0 && (container.Flags & SymbolFlags.Variable) == 0 && !RuntimeNamespace(container) &&
        ((container.Flags & (SymbolFlags.Class | SymbolFlags.Function | SymbolFlags.Enum)) == 0 || NamedBinding(access) is { } member && (member.Flags & (SymbolFlags.Variable | SymbolFlags.Function | SymbolFlags.Class | SymbolFlags.Enum | SymbolFlags.ValueModule)) != 0);

    // spec: CMP-HIL-009(3). `const load: () => Promise<string[]> = async () => []` makes the list that its
    // place asks for. By itself it would promise a `never[]`, and the task keeps the item slots it is made with.
    private Type? EmptyAtPlace(Node function, Signature signature)
    {
        if (function.TypeSlot != null || function.AsteriskTokenSlot != null || !HasSyntacticModifier(function, ModifierFlags.Async) ||
            function.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression or Kind.MethodDeclaration) ||
            checker.GetPromisedTypeOfPromise(checker.GetReturnTypeOfSignature(signature)) is not { } made || !checker.IsArrayType(made) ||
            (checker.GetElementTypeOfArrayType(made)!.Flags & TypeFlags.Never) == 0 ||
            checker.GetContextualSignature(function) is not { } place) return null;
        var wanted = checker.GetReturnTypeOfSignature(place);
        return checker.GetPromisedTypeOfPromise(wanted) is { } list && (list.Flags & TypeFlags.AnyOrUnknown) == 0 &&
            // Where a call still infers its type arguments, the place says T and not what T is.
            !(checker.CouldContainTypeVariables(wanted) && FindAncestor(function.Parent, n => n.Kind is Kind.CallExpression or Kind.NewExpression) != null)
            ? wanted : null;
    }

    // spec: CMP-HIL-006(16). Each fresh producer uses the same
    // storage, including the unselected branch and a callback result.
    private void SupplyPlace(Node argument, Type destination)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        argument = SkipParentheses(argument);
        if (argument.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression)
        {
            storage.ArgumentPlaces[argument] = destination;
            // spec: CMP-HIL-009(3). Reserve nested fresh arrays at the field's
            // proved element type. Never relabel an existing array.
            foreach (var property in argument.PropertiesList ?? [])
                if (property is { Kind: Kind.PropertyAssignment, NameSlot.Kind: Kind.Identifier,
                        InitializerSlot: { } value } &&
                    checker.GetTypeOfPropertyOfType(destination, property.NameSlot.Text) is { } field)
                    SupplyPlace(value, field);
        }
        else if (argument.Kind == Kind.ConditionalExpression)
        {
            SupplyPlace(argument.WhenTrueSlot!, destination);
            SupplyPlace(argument.WhenFalseSlot!, destination);
        }
        else if (argument.Kind == Kind.ArrowFunction && argument.BodySlot is { Kind: not Kind.Block } body &&
            checker.GetSignaturesOfType(destination, SignatureKind.Call) is [var signature])
            SupplyPlace(body, checker.GetReturnTypeOfSignature(signature));
    }

    // spec: CMP-HIL-012(3)
    private Operand.Temp CallOf(Node node, Node callee, Operand? receiver, Operand? held = null)
    {
        var (target, relies) = receiver is null ? Plain(node, callee, ref held) : Method(callee, receiver);
        if (Project != null && target is Target.Library { Name: "providers" or "provide" } service)
            return ServiceCall(node, service);
        if (target is Target.Library { Name: "runIsolated" or "globalThis.runIsolated" })
            return Isolate(node);
        if (receiver is not null)
            held ??= Taken(callee, receiver, target, node.ArgumentsList ?? []);
        var instance = FreshInstance(node);
        if (instance != null)
            foreach (var (argument, index) in node.ArgumentsList!.Select((arg, at) => (arg, at)))
                if (ParameterType(instance, index) is { } destination)
                    SupplyPlace(argument, destination);
        var parts = instance == null ? Arguments(node) : ArgumentItems(node, instance);
        var fields = FieldCopy(node, target, ref relies);
        if (Direct(node)) function.HasDirectEval = true;
        var type = instance == null ? TypeAt(node) : checker.GetReturnTypeOfSignature(instance);
        // A selector returning T[K] can reveal that its result is an
        // unbound method only after this call fixes both T and K.
        if (type.Symbol is { } member && IsMethod(member) &&
            checker.GetResolvedSignatureAt(node)?.Target is { } generic &&
            checker.GetReturnTypeOfSignature(generic) is IndexedAccessType)
            relies |= Taken(node, member);
        var starts = target is Target.One { Function.IsAsync: true, Function.IsGenerator: false } || target is Target.OneOf { Functions: { Count: > 0 } many } && many.All(static f => f.IsAsync && !f.IsGenerator);
        // spec: CMP-HIL-020(1). An async return adopts a task supplied as T.
        // At an immediate await the only observable result is its settled value.
        if (starts && SkipOuter(node).Parent?.Kind == Kind.AwaitExpression &&
            checker.GetPromisedTypeOfPromise(type) is { } item && checker.GetPromisedTypeOfPromise(item) != null &&
            checker.GetAwaitedType(item) is { } settled)
            type = checker.CreatePromiseType(settled);
        var returned = fields == "fresh assignment" ? FreshCopyType(node, type) : T(type);
        // spec: TS-ARRAY-009(4). Negative depths flatten zero
        // levels. The library's recursive type cannot index a negative
        // literal, even when a const supplies it.
        if (target is Target.Library { Name: "Array.flat" or "ReadonlyArray.flat" } &&
            node.ArgumentsList is [var depth] && TypeAt(depth) is { } levels &&
            (levels.Flags & TypeFlags.NumberLiteral) != 0 && levels.AsLiteralType().Value is double n && n < 0 &&
            callee.ExpressionSlot is { } source && checker.GetElementTypeOfArrayType(TypeAt(source)) is { } element)
            returned = T(checker.CreateArrayType(element));
        var promisedByCall = ByItsWord(node, target, ref returned);
        if (promisedByCall.HasFlag(Relies.PredicateHolds) && checker.GetResolvedSignature(node, CheckMode.Normal) is { } resolved &&
            checker.GetTypePredicateOfSignature(resolved) is { Type: { } promised, ParameterIndex: var at } &&
            returned.Only(Kinds.Boolean | Kinds.Undefined))
        {
            // spec: CMP-HIL-005(3,8). A union keeps the element types but loses which
            // tuple position each describes. A carrier check cannot prove this refinement.
            if (Project != null && at >= 0 && node.ArgumentsList is { } args && at < args.Count &&
                ((promised.Flags & TypeFlags.Union) != 0 && promised.Types().Any(Checker.IsTupleType) ||
                 Checker.IsTupleType(promised) && TypeAt(args[at]) is var input &&
                 (input.Flags & TypeFlags.Union) != 0 && input.Types().Count(checker.IsArrayOrTupleType) > 1))
                Project.Missing.TryAdd((At(node), "Caldril cannot yet check tuple positions in a union type predicate. Check the individual elements with typeof instead."), null);
            // spec: TS-ASSIGN-006(2). A normal return from an assertion promises the target.
            var assertion = returned.Only(Kinds.Undefined);
            returned = returned with { Shape = new(() => new HilShapes.Predicate(at, storage.Of(promised), assertion)) };
        }
        // spec: TS-ARRAY-013(6). Array(n) has the same holes as new Array(n).
        if (target is Target.Library { Name: "Array" }) promisedByCall |= HasItems(node);
        var library = ByTheLibrary(target, node);
        // spec: CMP-HIL-005(1,3). A return to unknown does not rely
        // on stringify producing text. Carry absence through the call.
        if (library == Relies.LibraryHolds && target is Target.Library { Name: "JSON.stringify" } &&
            SkipOuterParentheses(node).Parent?.Kind == Kind.ReturnStatement &&
            function.Result.Only(Kinds.Unknown) && function.Result.Shape?.Value == Caldril.Shapes.Ty.Unknown)
        {
            library = Relies.None;
            returned = new("string | undefined", Kinds.String | Kinds.Undefined)
            {
                Shape = new(() => Caldril.Shapes.Ty.Or(Caldril.Shapes.Ty.String, Caldril.Shapes.Ty.Undefined)),
            };
        }
        var made = Emit(new Op(OpKind.Call)
        {
            PatternError = PatternError(node, target),
            Operands = receiver is null ? [] : [receiver], Name = receiver is null ? null : callee.NameSlot?.Text ?? CallKey(callee.ArgumentExpression()!) ?? $"[{SourceText(callee.ArgumentExpression()!)}]",
            Class = receiver is null || callee.NameSlot is not { } called ? null : PrivateTo(called), Target = target, Held = target is Target.Value ? null : held, Parts = parts, Space = Required(node, callee), Relies = relies | promisedByCall | library | ShowsItsEntries(target, node) | (receiver is null ? Relies.None : KeepsLength(target, callee)), IsOpen = target is Target.Open, StartsFiber = starts && !IsAwaited(node), At = At(node),
            RunsLater = target is Target.Library { Name: "setTimeout" or "setInterval" or "setImmediate" or "queueMicrotask" or "requestAnimationFrame" or "Promise.then" or "Promise.catch" or "Promise.finally" or "EventTarget.addEventListener" or "Window.addEventListener" or "Document.addEventListener" or "HTMLElement.addEventListener" },
            Detail = fields ?? (Direct(node) ? "direct eval" : callee.ExpressionSlot?.Kind == Kind.SuperKeyword ? "super" : SkipOuter(node).Parent is { Kind: Kind.ExpressionStatement or Kind.VoidExpression } left && type.Symbol is { Name: "Promise" } promise && IsLibrary(promise)
                ? target is Target.Library { Name: "Promise.catch" } or Target.Library { Name: "Promise.then" } && node.ArgumentsList is { Count: > 1 } ? "dropped, and its failure is dealt with" : left.Kind == Kind.VoidExpression ? "dropped with void" : "dropped" : null),
        }, returned);
        // spec: CMP-HIL-005(1,9). An instantiated result of unknown
        // accepts absence. The erased shape alone cannot distinguish
        // that from a still-open type parameter at a forwarding call.
        if (target is Target.One && (type.Flags & TypeFlags.Unknown) != 0 &&
            checker.GetResolvedSignatureAt(node)?.Target?.TypeParameters is { Count: > 0 })
            ops[^1].Detail ??= OrAbsent;
        if (target is Target.One or Target.OneOf && NarrowedArgument(node) is { } narrowed)
            ops[^1].Detail ??= narrowed;
        if (Project != null && target is not Target.Library)
            CheckStructuralArguments(node, ops[^1]);
        if (promisedByCall.HasFlag(Relies.PredicateHolds) && target is Target.Package &&
            (testing > 0 || SkipOuter(node).Parent?.Kind == Kind.VariableDeclaration))
            importedTests.Add((function, ops[^1]));
        // `isCircle(s)` says what s is after it has run.
        if (testing > 0 && checker.GetResolvedSignature(node, CheckMode.Normal) is { } signature && checker.GetTypePredicateOfSignature(signature) is not null)
            foreach (var argument in node.ArgumentsList ?? [])
                tests[SourceText(argument)] = past;
        return made;
    }

    // The function of `o.m(a, b)`, read from o before a and b are worked out: either could put another in its place, and
    // reading it can run code. The call takes it itself only where it is known which one it is and nothing runs in between.
    private Operand? Taken(Node callee, Operand receiver, Target target, IEnumerable<Node> between)
    {
        if (target is Target.Library or Target.OneOf && between.All(IsSilent))
        {
            if (callee.Kind == Kind.PropertyAccessExpression) return null;
            var key = callee.ArgumentExpression()!;
            if (KeyText(key) != null) return null;
            // spec: CMP-HIL-012(3,4). A literal-backed const still has a first read.
            if (ConstantMethodName(key) != null)
            {
                Value(key);
                return null;
            }
        }
        return FunctionOf(callee, receiver);
    }

    private Operand FunctionOf(Node member, Operand owner)
    {
        // `if (o.m(x))` tests what m gives, and not m.
        var was = testing;
        testing = 0;
        var held = Whole(member) ?? (member.Kind == Kind.PropertyAccessExpression ? ReadMember(member, owner) : ReadElement(member, owner, Value(member.ArgumentExpression()!)));
        testing = was;
        return held;
    }

    private static bool IsAwaited(Node node)
    {
        var outer = SkipOuter(node);
        return outer.Parent is { Kind: Kind.AwaitExpression } || outer.Parent is { Kind: Kind.ReturnStatement or Kind.ArrowFunction };
    }

    private Symbol? StaticMember(Node name) => SymbolOf(
        name.Parent is { Kind: Kind.PropertyAccessExpression } access && access.NameSlot == name ? access : name);

    private (Target, Relies) Plain(Node node, Node callee, ref Operand? held)
    {
        if (Project != null && Projects.NativeStatics.Called(callee, StaticMember) is { } native)
            return (Project.HostMethod(native.Owner, native.Method, true), Relies.None);
        // `undefined()` and `globalThis()` are no functions, and throw when they are reached.
        if (callee.Kind == Kind.ThisKeyword || callee is { Kind: Kind.Identifier, Text: "undefined" or "globalThis" })
            return (new Target.Value(held = Value(callee)), Relies.None);
        if (NamedBinding(callee) is { } symbol)
        {
            if (Project?.NamesProviders(checker, symbol) == true)
                return (new Target.Library("providers"), Relies.FixedGlobal);
            if (Project?.Link != null && Projects.NativeStatics.IsFactory(symbol))
            {
                if (node.TypeArgumentsList is not [_] || node.ArgumentsList is not [] ||
                    TypeAt(node).Symbol is not { } root || !Projects.NativeInterface.Is(root))
                    throw new SourceRefusal(node, "Call 'create<T>()' with one native interface as T.", Findings.Refusals.NativeCreate);
                return (Project.NativeCall(root, "", node, false), Relies.None);
            }
            if (declared.TryGetValue(symbol, out var row))
                return (IntrinsicTarget(symbol, row), Relies.None);
            if (Code(symbol) is Operand.Code code)
                return (new Target.One(code.Function), Relies.None);
            // `const f = () => ...` is always that function.
            if (!changed.Contains(symbol) && symbol.ValueDeclaration is { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } && SkipParentheses(initial) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } made &&
                own.Contains(GetSourceFileOfNode(made)!) && VariableOf(symbol) is { Kind: VariableKind.Const } constant)
            {
                // spec: CMP-HIL-012, CMP-HIL-024. Read before evaluating arguments, including the initialization check.
                if (Project != null && constant.Owner.Kind == FunctionKind.Module && made.Kind == Kind.ArrowFunction &&
                    made.TypeParameters().Count == 0)
                    return (new Target.Value(held ?? Value(callee)), Relies.None);
                return (new Target.One(FunctionOf(made)), Relies.None);
            }
            if (IsLibrary(symbol))
                return (new Target.Library(IsQualified(callee) ? SourceText(callee) : symbol.Name), Relies.FixedGlobal);
            if (VariableOf(symbol) is null && !IsOwn(symbol))
                return (new Target.Package(PackageOf(symbol, callee) ?? "?", symbol.Name), Relies.None);
        }
        else if (ImportedFrom(callee) is { } from)
        {
            // `styled("div")(...)`: what the package gave is called, and it has to be asked for first.
            if (!IsNamed(callee)) held ??= Value(callee);
            return (new Target.Package(from, SourceText(callee)), Relies.None);
        }
        held ??= Value(callee);
        return T(TypeAt(callee)).Kinds.HasFlag(Kinds.Any) ? (new Target.Open(), Relies.None) : (new Target.Value(held), Relies.None);
    }

    // `string[] | readonly string[]` has each method from both declarations of the one library class.
    private static string? SharedHolder(List<Symbol> roots)
    {
        const string Readonly = "Readonly";
        var names = roots.Select(static root => root.Parent?.Name).Distinct().ToArray();
        return names is [{ } only] ? only :
            names is [{ } first, { } second] && (first == Readonly + second || second == Readonly + first) ? first.Length > second.Length ? first : second : null;
    }

    private (Target, Relies) Method(Node callee, Operand receiver)
    {
        var owner = checker.GetNonNullableType(TypeAt(callee.ExpressionSlot!));
        if (ImportedFrom(callee) is { } from && T(owner).Kinds.HasFlag(Kinds.Any))
            return (new Target.Package(from, callee.NameSlot?.Text ?? "[key]"), Relies.None);
        if (MemberOf(callee, owner) is not { } symbol || T(owner).Kinds.HasFlag(Kinds.Any))
            return T(TypeAt(callee)).Kinds.HasFlag(Kinds.Any) ? (new Target.Open(), Relies.None) : (new Target.Through($"{T(owner).Text}[key]"), Relies.None);
        if (Project != null && owner.Symbol is { } host && Projects.NativeInterface.Is(host) &&
            (symbol.ValueDeclaration ?? Projects.NativeInterface.Member(host, symbol.Name)) is
                { Kind: Kind.MethodSignature, Parent: { Kind: Kind.InterfaceDeclaration } declaration } method &&
            Projects.NativeInterface.Is(declaration.Symbol()))
            return (Project.HostMethod(host, method, false), Relies.None);
        var roots = Roots(symbol).ToList();
        var isSuper = callee.ExpressionSlot!.Kind == Kind.SuperKeyword;
        if (roots.TrueForAll(IsLibrary))
        {
            // spec: TS-STATIC-010(6). A mapped type takes the member's
            // signature from the library. Its value comes from the object.
            if ((owner.ObjectFlags & ObjectFlags.Mapped) != 0 && receiver.TypeOf.Shape?.Value is not HilShapes.Builtin)
                return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
            var holder = symbol.Parent?.Name is { } parent && !parent.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal) ? parent :
                SharedHolder(roots) ?? T(owner).Text;
            // Each resolver record holds its own pair of settlement closures.
            if (holder == "PromiseWithResolvers")
                return (new Target.Through($"{holder}.{Written(symbol)}"), Relies.None);
            // `DateConstructor` is how the library declares `Date` itself.
            if (holder.Length > 11 && holder.EndsWith("Constructor", StringComparison.Ordinal))
                holder = holder[..^11];
            var isGlobal = SkipParentheses(callee.ExpressionSlot!) is { Kind: Kind.Identifier } name && Named(name) is { } named && IsLibrary(named);
            // `class Stack extends Array` with a `push` of its own: any array can be one.
            if (!isGlobal && !isSuper && roots.Exists(root => root.Parent is { } made && Derived(made).Any(below => below.Members().Any(member => member.NameSlot is { } own && MemberName(own) == Written(symbol)))))
                return (new Target.Through($"{holder}.{Written(symbol)}"), Relies.None);
            return (new Target.Library($"{holder}.{Written(symbol)}"), isGlobal ? Relies.FixedGlobal : Relies.DeclaredMember);
        }
        // spec: TS-ASSIGN-025(12), TS-FUNCTION-012(4). Mapped names
        // and tuple positions can be synthesized without a declaration.
        if (roots.TrueForAll(static root => Declarations(root).Count == 0))
            return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
        // spec: TS-LINK-007(3). An imported interface method belongs to
        // the checked receiver view, including its own type parameters.
        if (Project != null && !roots.Exists(IsOwn) &&
            roots.SelectMany(static root => Declarations(root)).All(static d =>
                d is { Kind: Kind.MethodSignature, Parent.Kind: Kind.InterfaceDeclaration } && d.TypeParameters().Count != 0))
            return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
        // spec: CMP-TOKEN-003, CMP-HIL-011. Use the published service view, not a free function import.
        if (owner.Symbol is { } contract && serviceInterfaces.Contains(contract) &&
            roots.All(root => root.Parent == contract && root.ValueDeclaration?.Kind == Kind.MethodSignature))
            return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
        // spec: CMP-HIL-011, TS-LINK-007. A linked record owns its method and callback slots.
        if (Project != null && owner.Symbol is { } record && roots.All(root => root.Parent == record &&
            root.ValueDeclaration is { Kind: Kind.MethodSignature or Kind.PropertySignature,
                Parent: { Kind: Kind.InterfaceDeclaration, Parent: SourceFile file } contractDeclaration } &&
            contractDeclaration.TypeParameters().Count == 0 && Project.IsLinked(file)))
            return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
        if (!roots.Exists(IsOwn) && !(Project?.Link != null && roots.Any(root => Declarations(root).Any(Project.FromContract))))
            return (new Target.Package(PackageOf(roots[0], callee) ?? "?", symbol.Name), Relies.None);
        // The program puts another function there itself.
        if (roots.Exists(changed.Contains))
            return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
        List<Function> candidates = [];
        IReadOnlyList<Function>? whole = null;
        foreach (var declared in roots.SelectMany(static root => Declarations(root)))
            switch (declared.Kind)
            {
                case Kind.MethodDeclaration when IsClassLike(declared.Parent!) && (declared.BodySlot is not null ||
                    HasSyntacticModifier(declared, ModifierFlags.Abstract) || ImportedMember(declared) != null):
                    whole = isSuper ? [FunctionOf(declared)] : WithOverrides(declared);
                    candidates.AddRange(whole);
                    break;
                case Kind.MethodDeclaration when IsClassLike(declared.Parent!): break;   // an overload
                case Kind.MethodDeclaration when IsThatObject(callee.ExpressionSlot, declared.Parent!): candidates.Add(FunctionOf(declared)); break;
                case Kind.PropertyAssignment when IsThatObject(callee.ExpressionSlot, declared.Parent!) && declared.InitializerSlot is { } given && SkipParentheses(given) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } made:
                    candidates.Add(FunctionOf(made));
                    break;
                default: return (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None);
            }
        return candidates.Count == 0 ? (new Target.Through($"{T(owner).Text}.{Written(symbol)}"), Relies.None) : (new Target.OneOf(Written(symbol), Same(candidates, whole)), Relies.DeclaredMember);
    }

    // The functions of several members, or the list of the one that has them all.
    private static IReadOnlyList<Function> Same(IEnumerable<Function> found, IReadOnlyList<Function>? whole) => found.Distinct().ToList() is var all && whole is not null && all.Count == whole.Count ? whole : all;

    // Whether the name is of a constant that is this very object. The type of an object literal says only what some object
    // is like, and others of that type have functions of their own.
    private bool IsThatObject(Node owner, Node literal) => SkipParentheses(owner) is { Kind: Kind.Identifier } name && Named(name) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } } symbol &&
        !changed.Contains(symbol) && VariableOf(symbol) is { Kind: VariableKind.Const } && WithoutClaims(initial) == literal;

    // Whether the program gives it another value. `(x as any) = 1` does so too.
    internal static bool IsTarget(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression or Kind.NonNullExpression } around) node = around;
        return IsAssignmentTarget(node);
    }

    internal static Node WithoutClaims(Node node)
    {
        while (node.Kind is Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression or Kind.NonNullExpression) node = node.ExpressionSlot!;
        return node;
    }

    // Only a literal initializer proves the key. A literal assertion or
    // a flow narrowing on its own would bypass the real property read.
    private string? ConstantMethodName(Node key) =>
        SkipParentheses(key).Kind == Kind.Identifier && (TypeAt(key).Flags & TypeFlags.StringLiteral) != 0 &&
        TypeAt(key).AsLiteralType().Value is string name && IsName(name) && IsCertain(key, name) ? name : null;

    private string? CallKey(Node key) => KeyText(key) ?? ConstantMethodName(key);

    // The member that `a.b`, `a["b"]` or `a[Symbol.iterator]` names.
    private Symbol? MemberOf(Node access, Type owner)
    {
        if (access.Kind == Kind.PropertyAccessExpression)
            return SymbolOf(access);
        var key = SkipParentheses(access.ArgumentExpression()!);
        return (TypeAt(key).Flags & TypeFlags.UniqueESSymbol) != 0 ? checker.GetPropertyOfType(owner, TypeAt(key).AsUniqueESSymbolType().Name) : key.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral ? checker.GetPropertyOfType(owner, key.Text) :
            ConstantMethodName(key) is { } name ? checker.GetPropertyOfType(owner, name) : null;
    }

    // Whether it is only a name, so that nothing runs to reach what it names. A variable of the program is no such name, for it
    // holds a value: `const z = await import("x")` and then `z.core`.
    private bool IsNamed(Node node) => SkipParentheses(node) is var inner && (inner.Kind == Kind.PropertyAccessExpression ? IsNamed(inner.ExpressionSlot!)
        : inner.Kind == Kind.Identifier && (Named(inner) is not { } symbol || IsLibrary(symbol) || Project != null && Projects.NativeStatics.Statement(symbol) != null || (symbol.Flags & SymbolFlags.Variable) == 0 || (symbol.Flags & (SymbolFlags.ValueModule | SymbolFlags.Enum | SymbolFlags.Class | SymbolFlags.Function)) != 0));

    // A class's member, and those that take its place in the classes derived from it.
    // Every call of one has the same list: there can be thousands in it, and thousands of calls.
    private readonly Dictionary<Node, IReadOnlyList<Function>> overridden = [];
    private IReadOnlyList<Function> WithOverrides(Node member) => overridden.TryGetValue(member, out var known) ? known : overridden[member] = [.. Overriding(member).Select(FunctionOf).Distinct()];

    private static bool CanOverride(Node member) => !HasSyntacticModifier(member, ModifierFlags.Static | ModifierFlags.Private) &&
        member.NameSlot?.Kind != Kind.PrivateIdentifier;

    private List<Node> Overriding(Node member)
    {
        List<Node> found = member.BodySlot is null && ImportedMember(member) == null ? [] : [member];
        if (member.Parent is not { } @class || !IsClassLike(@class) || !CanOverride(member) || member.NameSlot is null || MemberName(member.NameSlot) is not { } name)
            return found;
        if (@class.Symbol() is { } symbol)
            foreach (var one in Derived(symbol))
                found.AddRange(one.Members().Where(other => other.Kind == member.Kind && other.BodySlot is not null && other.NameSlot is { } own && MemberName(own) == name));
        return found;
    }

    // The classes of the program that extend a class, or one that extends it.
    private IEnumerable<Node> Derived(Symbol @class)
    {
        var seen = new HashSet<Node>();
        var todo = new Stack<Symbol>([checker.GetExportSymbolOfSymbol(@class)]);
        while (todo.TryPop(out var at))
            foreach (var one in (derived.GetValueOrDefault(at) ?? []).Where(seen.Add))
            {
                yield return one;
                if (one.Symbol() is { } symbol) todo.Push(checker.GetExportSymbolOfSymbol(symbol));
            }
    }

    // What a class extends was settled when the class was made, and is not worked out again for each object.
    private Target? SuperOf(Node node) => FindAncestor(node, IsClassLike) is { } @class && Extended(@class) is { } extends ? Constructed(extends, new Operand.Outside($"what {ClassOf(@class).Name} extends")) : null;

    private Node? ClassNamed(Node callee) => callee.Kind != Kind.ThisKeyword && SymbolOf(callee) is { } symbol && (symbol.Flags & SymbolFlags.Class) != 0 && !changed.Contains(symbol) && !IsPromised(symbol) ? Declarations(symbol).FirstOrDefault(node => IsClassLike(node) &&
            (own.Contains(GetSourceFileOfNode(node)!) || Project?.Definition(symbol) is Operand.Made)) : null;

    private Target Constructed(Node callee, Operand? held = null)
    {
        callee = SkipParentheses(callee);
        if (callee is { Kind: Kind.Identifier, Text: "undefined" or "globalThis" })
            return new Target.Value(held ?? Value(callee));
        if (ClassNamed(callee) is { } declared)
        {
            var (code, and) = Constructors(declared);
            return new Target.OneOf(ClassOf(declared).Name, code, and);
        }
        // `new o.parts.Kind()` finds the class in an object, whoever declared the type of it.
        var isMember = callee.Kind == Kind.PropertyAccessExpression && !IsQualified(callee) && !(ImportedFrom(callee) is not null && IsNamed(callee));
        if (callee.Kind != Kind.ThisKeyword && !isMember && SymbolOf(callee) is { } symbol)
        {
            if (IsLibrary(symbol))
                return new Target.Library(IsQualified(callee) ? SourceText(callee) : symbol.Name);
            if (VariableOf(symbol) is null && !IsOwn(symbol))
                return new Target.Package(PackageOf(symbol, callee) ?? "?", symbol.Name);
        }
        else if (!isMember && IsNamed(callee) && ImportedFrom(callee) is { } from)
            return new Target.Package(from, SourceText(callee));
        return T(TypeAt(callee)).Kinds.HasFlag(Kinds.Any) ? new Target.Open() : new Target.Value(held ?? Value(callee));
    }

    // The code that runs for `new C()`: the fields and the constructor of each class of the chain that is part of the program.
    private (List<Function> Code, string? And) Constructors(Node @class)
    {
        List<Function> found = [];
        // TypeScript lets a class that extends itself pass on with an error, and going round it has no end.
        HashSet<Node> seen = [];
        for (var at = @class; at is not null && seen.Add(at);)
        {
            if (Project?.ContractModule(GetSourceFileOfNode(at)) is { } module)
            {
                var type = ClassOf(at);
                found.AddRange(module.Functions.Where(f => f.Class == type && f.Kind is FunctionKind.Constructor or FunctionKind.Fields));
            }
            else if (HasCode(at, false))
                found.Add(MemberCode(at, false));
            if (at.Members().FirstOrDefault(static member => member.Kind == Kind.Constructor && member.BodySlot is not null) is { } own)
                found.Add(FunctionOf(own));
            if (Extended(at) is not { } extends)
                break;
            if (ClassNamed(SkipParentheses(extends)) is { } next)
                at = next;
            else
                return (found, SymbolOf(extends) is { } symbol && IsLibrary(symbol) ? null : $"what {ClassOf(at).Name} extends");
        }
        return (found, null);
    }

    private Operand.Temp New(Node node)
    {
        var callee = SkipParentheses(node.ExpressionSlot!);
        var target = Constructed(callee);
        // Which class it is matters where one is made each time the code around it runs.
        Operand[] made = target is Target.Value { Held: var held } ? [held] : ClassNamed(callee) is { } named && (IsMadeAnew(named) || !IsNamed(callee) || OnRuntimeNamespace(callee)) || target is Target.Open || target is Target.Package && callee.Kind == Kind.PropertyAccessExpression && !IsQualified(callee) ? [Value(callee)] : [];
        return Emit(new Op(OpKind.New) { PatternError = PatternError(node, target), Detail = target is Target.Library { Name: "Array" } ? DenseInitialization(node) : null, Operands = made, Target = target, Parts = Arguments(node), IsOpen = target is Target.Open, Relies = (target is Target.Library ? Relies.FixedGlobal : Relies.None) | HasItems(node) | Finished(ClassNamed(callee)), At = At(node) }, T(TypeAt(node)));
    }

    private Operand.Temp Tagged(Node node)
    {
        var written = SkipParentheses(node.ExpressionSlot!);
        var tag = WithoutClaims(written) is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } member && !IsQualified(member) ? member : written;
        var receiver = tag.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && !IsQualified(tag) ? Receiver(tag.ExpressionSlot!) : null;
        Operand? held = null;
        var (target, relies) = receiver is null ? Plain(node, tag, ref held) : Method(tag, receiver);
        if (receiver is not null)
            held = tag != written ? Claims(written, tag, FunctionOf(tag, receiver)) : Taken(tag, receiver, target, node.TemplateSlotNode is { Kind: Kind.TemplateExpression } template ? template.Children.Skip(1).Select(static span => span.ExpressionSlot!) : []);
        return Emit(new Op(OpKind.CallTagged)
        {
            Operands = receiver is null ? [] : [receiver], Name = receiver is null ? null : tag.NameSlot?.Text ?? ConstantMethodName(tag.ArgumentExpression()!) ?? $"[{SourceText(tag.ArgumentExpression()!)}]", Class = receiver is null || tag.NameSlot is not { } called ? null : PrivateTo(called), Target = target, Held = target is Target.Value ? null : held, Relies = relies, IsOpen = target is Target.Open, At = At(node),
            Parts = Tagging(node.TemplateSlotNode!),
        }, T(TypeAt(node)));
    }

    private List<Part> Arguments(Node node)
    {
        var parameters = checker.GetResolvedSignature(node, CheckMode.Normal) is { } signature ? signature : null;
        return ArgumentItems(node, parameters);
    }

    // The library writes to no argument but the first of `Object.assign` and the like, and keeps one only where the
    // parameter is of a type parameter, or of an array of them.
    private bool IsOnlyRead(Signature signature, int at)
    {
        if (signature.Declaration is not { } declared || !LibraryDeclaration(declared))
            return false;
        var parameters = declared.Parameters();
        return parameters.Count > 0 && parameters[Math.Min(at, parameters.Count - 1)].TypeSlot is { } type && !Keeps(type);

        static bool Keeps(Node type) => type.Kind switch
        {
            Kind.TypeReference => type.TypeArguments() is { Count: > 0 } arguments ? type.Children[0] is not { Text: "ArrayLike" } && arguments.Any(Keeps) : type.Children[0] is { Text: { Length: 1 } },
            Kind.ArrayType or Kind.TupleType or Kind.TypeOperator or Kind.ParenthesizedType => type.Children.Any(Keeps),
            Kind.UnionType => type.Children.Any(Keeps),
            _ => false,
        };
    }

    private Type? ParameterType(Signature signature, int at)
    {
        var count = signature.Parameters.Count;
        if (signature.HasRestParameter() && at >= count - 1)
            return checker.GetTypeOfSymbol(signature.Parameters[^1]) is var rest && checker.IsArrayType(rest) ? checker.GetTypeArguments(rest)[0] : null;
        // One with a value of its own can be given undefined.
        return at >= count ? null : signature.Parameters[at] is { ValueDeclaration: { Kind: Kind.Parameter, InitializerSlot: not null } } filled ? checker.GetOptionalType(checker.GetTypeOfSymbol(filled), false) : checker.GetTypeOfSymbol(signature.Parameters[at]);
    }

    // runIsolated(f, { grants, heapBytes, units }): what f captures crosses into the isolate as a copy.
    private Operand.Temp Isolate(Node node)
    {
        var arguments = node.ArgumentsList ?? [];
        // spec: CMP-HIL-013(7). The child receives a copy of the run
        // closure. The request handler, if supplied, stays in the caller.
        if (Project != null && arguments.Count != 0 &&
            SkipParentheses(arguments[0]).Kind is not (Kind.ArrowFunction or Kind.FunctionExpression))
            throw new SourceRefusal(arguments[0], "Write the function directly in runIsolated, as in runIsolated(() => text).",
                Refusals.IsolatedFunction);
        var code = arguments.Count > 0 ? Value(arguments[0]) : Operand.Undefined;
        // The options are worked out like any argument. What they say as written is shown with the isolate, for that is where it matters.
        List<Operand> worked = [.. arguments.Skip(1).Select(Value)];
        List<string> given = [];
        if (arguments.Count > 1 && SkipParentheses(arguments[1]) is { Kind: Kind.ObjectLiteralExpression } options)
            foreach (var option in options.PropertiesList ?? [])
            {
                if (Project != null)
                {
                    if (option.Kind is not (Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment) ||
                        option.NameSlot is not { Kind: Kind.Identifier or Kind.StringLiteral } name)
                        throw new SourceRefusal(option, "Write the isolate options as named properties without a spread or computed key.",
                            Refusals.IsolatedOptions);
                    if (name.Text == "onRequest" && !SaysItIsThere(TypeAt(option.InitializerSlot ?? name)))
                        throw new SourceRefusal(option, "Give onRequest a function or omit the property. Check for undefined before the call.",
                            Refusals.IsolatedOptions);
                }
                given.Add(SourceText(option));
            }
        else if (Project != null && arguments.Count > 1)
            throw new SourceRefusal(arguments[1], "Write the options as an object literal directly in runIsolated.",
                Refusals.IsolatedOptions);
        else if (arguments.Count > 1)
            given.Add(SourceText(arguments[1]));
        return Emit(new Op(OpKind.Isolate) { Operands = worked, Target = code is Operand.Code c ? new Target.One(c.Function) : new Target.Value(code), Detail = given.Count == 0 ? "grants none" : string.Join(", ", given), At = At(node) }, T(TypeAt(node)));
    }
}
