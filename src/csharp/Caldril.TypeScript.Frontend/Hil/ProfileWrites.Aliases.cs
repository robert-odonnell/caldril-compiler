using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class ProfileWrites
{
    // spec: CMP-HIL-006(13). Follow the array itself through expressions and
    // parameter bindings. Taking an item or making a copy ends the alias.
    private bool Kept(Node value, List<Node> visiting)
    {
        while (value.Parent is { } parent)
        {
            switch (parent.Kind)
            {
                case Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.AsExpression or
                    Kind.TypeAssertionExpression or Kind.SatisfiesExpression:
                case Kind.ConditionalExpression when value != parent.ConditionSlot:
                case Kind.BinaryExpression when parent.OperatorTokenSlot?.Kind is Kind.QuestionQuestionToken or
                    Kind.BarBarToken or Kind.AmpersandAmpersandToken:
                    value = parent;
                    continue;
                case Kind.VariableDeclaration:
                    if (parent.NameSlot is not { Kind: Kind.Identifier } local) return false;
                    // A local temporary used only inside the callee need not escape.
                    if (visiting.Count == 0 || parent.Symbol() is not { } binding || checker.IsSymbolAssigned(binding) ||
                        FindAncestor(parent, IsFunctionLikeDeclaration)?.BodySlot is not { } body) return true;
                    return KeepsBinding(body, local, binding, visiting);
                case Kind.BinaryExpression: return parent.OperatorTokenSlot?.Kind == Kind.EqualsToken && parent.RightSlot == value;
                case Kind.ShorthandPropertyAssignment or Kind.PropertyAssignment or Kind.ArrayLiteralExpression: return true;
                case Kind.ArrowFunction or Kind.ReturnStatement:
                    if (visiting.Count == 0) return true;
                    var result = visiting[^1];
                    return Kept(result, [.. visiting.Take(visiting.Count - 1)]);
                case Kind.CallExpression or Kind.NewExpression:
                    if (parent.ArgumentsList is not { } given || given.IndexOf(value) < 0 ||
                        checker.GetResolvedSignatureAt(parent)?.Declaration is not { } callee) return false;
                    if (callee.BodySlot != null) return KeepsParameter(parent, callee, given.IndexOf(value), visiting);
                    return (callee.Parent?.NameSlot?.Text, callee.NameSlot?.Text) is
                        ("Map" or "WeakMap", "set") or ("Set" or "WeakSet", "add") or ("Array", "push" or "unshift");
                case Kind.PropertyAccessExpression or Kind.ElementAccessExpression when parent.ExpressionSlot == value &&
                    parent.Parent is { Kind: Kind.CallExpression } call && call.ExpressionSlot == parent:
                    if (Key(parent) is "sort" or "reverse" or "copyWithin" or "fill")
                    {
                        value = call;
                        continue;
                    }
                    if (call.ArgumentsList is not [var callback, ..] ||
                        checker.GetResolvedSignatureAt(call)?.Declaration?.Parent?.NameSlot?.Text is not ("Array" or "ReadonlyArray"))
                        return false;
                    var at = Key(parent) switch
                    {
                        "forEach" or "every" or "some" or "filter" or "map" or "flatMap" or
                            "find" or "findIndex" or "findLast" or "findLastIndex" => 2,
                        "reduce" or "reduceRight" => 3,
                        _ => -1,
                    };
                    return at >= 0 && checker.GetSignaturesOfType(At(callback), SignatureKind.Call)
                        .Any(s => s.Declaration is { BodySlot: not null } fn && KeepsParameter(call, fn, at, visiting));
                default: return false;
            }
        }
        return false;
    }

    private bool KeepsParameter(Node call, Node fn, int index, List<Node> visiting)
    {
        var args = fn.Parameters();
        if (index >= args.Count || args[index].NameSlot is not { Kind: Kind.Identifier } name ||
            args[index].Symbol() is not { } symbol || visiting.Contains(call)) return false;
        visiting.Add(call);
        try
        {
            return args[index].ModifiersList is { Count: > 0 } && fn.Kind == Kind.Constructor ||
                KeepsBinding(fn.BodySlot!, name, symbol, visiting);
        }
        finally { visiting.Remove(call); }
    }

    private bool KeepsBinding(Node body, Node name, Symbol symbol, List<Node> visiting)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var pending = new Stack<Node>([body]);
        while (pending.TryPop(out var node))
        {
            if (node == name.Parent) continue;
            if (node.Kind == Kind.Identifier && node.Text == name.Text && !IsDeclarationNameOrImportPropertyName(node) &&
                checker.GetResolvedSymbol(node) == symbol &&
                (body.Parent?.AsteriskTokenSlot != null || HasSyntacticModifier(body.Parent!, ModifierFlags.Async) &&
                    AfterAwait(body, node) || Kept(node, visiting))) return true;
            foreach (var child in node.Children) pending.Push(child);
        }
        return false;
    }

    // spec: CMP-HIL-006(13). A generator starts on next(). An async
    // body borrows synchronously only up to its first suspension.
    private static bool AfterAwait(Node body, Node use)
    {
        // The next turn of a loop comes after every await in it.
        var end = use.Pos;
        for (var at = use; at != body && at.Parent is { } up; at = up)
            if (at.Kind is Kind.ForStatement or Kind.ForOfStatement or Kind.ForInStatement or Kind.WhileStatement or Kind.DoStatement)
                end = at.End;
        var pending = new Stack<Node>([body]);
        while (pending.TryPop(out var n))
        {
            if (n.Pos >= end || n != body && IsFunctionLikeDeclaration(n)) continue;
            if (n.Kind == Kind.AwaitExpression && n.End <= end ||
                n.Kind == Kind.ForOfStatement && n.Children.Any(static child => child.Kind == Kind.AwaitKeyword)) return true;
            foreach (var child in n.Children) pending.Push(child);
        }
        return false;
    }

    // The array of a rest parameter is made for the call. Nothing outside sees
    // a store in it, unless the result or another parameter has its type.
    private bool IsOwnRest(Node owner, Node body)
    {
        if (At(owner) is not TypeParameter type || HilBuilder.WithoutClaims(owner) is not { Kind: Kind.Identifier } name ||
            Origin(name) is not { Kind: Kind.Parameter, DotDotDotTokenSlot: not null } rest || rest.Parent != body) return false;
        return !Names(checker.GetReturnTypeOfSignature(checker.GetSignatureFromDeclaration(body))) &&
            body.ParametersList!.All(p => p == rest || p.Symbol() is { } symbol && !Names(checker.GetTypeOfSymbol(symbol)));

        bool Names(Type shown) => checker.InstantiateType(shown, TypeMapper.NewTypeMapper([type], [checker.NeverType])) != shown;
    }

    // With a key the destination is an object. Without a key it is
    // already the element type of a separate collection.
    private sealed record Write(Node Body, Type Destination, Type? Key, Type Value, Node? Index, Node? Input,
        Type? ProjectedFrom = null, ParameterWrites.Selection Selected = ParameterWrites.Selection.None,
        ParameterWrites.SpreadItem? Spread = null);
    private readonly List<Write> genericWrites = [];
    private readonly HashSet<Node> imported = [];

    // A value of type T[K] can only be passed to a callback selected by
    // K if the value fits for each possible key. With a union K, taking
    // an unrelated member of that union would lose the correlation.
    internal void SelectedCall(Node call)
    {
        if (call.ArgumentsList is not { Count: > 0 } args) return;
        var callee = Fixed(call.ExpressionSlot!);
        var selected = ParameterWrites.Selection.Callback;
        var range = (Start: 0, Count: int.MaxValue);
        if (callee.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression &&
            ParameterWrites.Elements(Key(callee)) is { } elements &&
            Fixed(callee.ExpressionSlot!) is { Kind: Kind.ElementAccessExpression } list &&
            checker.GetResolvedSignatureAt(call)?.Declaration?.Symbol() is { Parent.Name: "Array" } method && builtin(method))
        {
            selected = ParameterWrites.Selection.Element;
            range = elements;
            callee = list;
        }
        if (callee.Kind == Kind.ElementAccessExpression && callee.ArgumentExpression() is { } key &&
            FindAncestor(call, IsFunctionLikeDeclaration) is { } body)
            foreach (var argument in ParameterWrites.Selected(Arguments(checker, args), range))
                SelectedArgument(body, key, argument.Value, selected, argument.Spread);

        Node Fixed(Node source)
        {
            var value = HilBuilder.WithoutClaims(source);
            return value.Kind == Kind.Identifier && Origin(value) is { InitializerSlot: { } initial } local &&
                local.Symbol() is { } binding && checker.IsFixedReceiver(binding) ? HilBuilder.WithoutClaims(initial) : value;
        }
    }

    // spec: TS-PATTERN-012(14). Formal positions count the supplied
    // values, including callbacks passed in or after a spread.
    internal static IReadOnlyList<Node?> ByPosition(Checker checker, List<Node> args, int count) =>
        args.Any(a => a.Kind == Kind.SpreadElement)
            ? ParameterWrites.ByPosition(Arguments(checker, args)).Take(count).ToArray()
            : args;

    private static IEnumerable<ParameterWrites.Argument<Node>> Arguments(Checker checker, IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.Kind != Kind.SpreadElement)
            {
                yield return new(node);
                continue;
            }
            var spread = SpreadSource(checker, HilBuilder.WithoutClaims(node.ExpressionSlot!));
            if (spread is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } items })
            {
                foreach (var item in Arguments(checker, items)) yield return item;
                continue;
            }
            var type = checker.GetTypeAtLocation(spread);
            int? width = Checker.IsTupleType(type) && type.Target() is TupleType tuple &&
                (tuple.CombinedFlags & ElementFlags.NonRequired) == 0 ? tuple.FixedLength : null;
            foreach (var item in ParameterWrites.Expand(spread, width)) yield return item;
        }
    }

    // spec: CMP-HIL-006(15). A local array used only for spreading still
    // carries the origins of its items. A const binding alone says nothing
    // about later writes, including through another name.
    private static Node SpreadSource(Checker checker, Node source)
    {
        if (source.Kind != Kind.Identifier || checker.GetResolvedSymbol(source) is not
            { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } declaration } symbol ||
            !checker.IsFixedReceiver(symbol) || declaration.End > source.Pos ||
            HilBuilder.WithoutClaims(initial) is not { Kind: Kind.ArrayLiteralExpression } literal ||
            declaration.Parent?.Parent is not { Kind: Kind.VariableStatement, Parent: { Kind: Kind.Block or Kind.SourceFile } scope } statement ||
            HasSyntacticModifier(statement, ModifierFlags.Export)) return source;
        var pending = new Stack<Node>([scope]);
        while (pending.TryPop(out var node))
        {
            if (node.Kind == Kind.Identifier && node != declaration.NameSlot && node.Text == source.Text &&
                checker.GetResolvedSymbol(node) == symbol)
            {
                var parent = node.Parent;
                while (parent?.Kind == Kind.ParenthesizedExpression) parent = parent.Parent;
                if (parent?.Kind != Kind.SpreadElement) return source;
            }
            foreach (var child in node.Children) pending.Push(child);
        }
        return literal;
    }

    private void SelectedArgument(Node body, Node key, Node argument, ParameterWrites.Selection selection,
        ParameterWrites.SpreadItem? spread, bool fromReceiver = false)
    {
        if (level != 4 && selection == ParameterWrites.Selection.Callback) return;
        var value = Supplied(fromReceiver ? checker.GetIndexedAccessType(At(argument), At(key)) : At(argument), spread);
        if (value is IndexedAccessType { IndexType: TypeParameter } selected && selected.IndexType == At(key))
            genericWrites.Add(new(body, selected.ObjectType, selected.IndexType, selected, key, fromReceiver ? null : argument,
                Selected: selection, Spread: spread));
    }

    private Type? Supplied(Type type, ParameterWrites.SpreadItem? spread)
    {
        if (spread == null) return type;
        if (spread.Value.Position is { } position && Checker.IsTupleType(type))
            return checker.GetTypeArguments(type).ElementAtOrDefault(position);
        return checker.GetIterationTypesOfIterable(type, IterationUse.Spread, null).YieldType;
    }

    // Use the importing checker's types. Both named functions and
    // const function values can forward to other functions in the graph.
    // spec: CMP-HIL-006(12,15). A homomorphic mapped parameter can
    // narrow the same writable member as a direct type parameter.
    private bool GenericReceiver(Type receiver) =>
        receiver is TypeParameter { IsThisType: false } || checker.IsGenericMappedType(receiver);

    internal void Import(Node declaration, Caldril.Hil.Operand operand, ParameterWrites linkedStores)
    {
        if (!imported.Add(declaration) || linkedStores.FunctionOf(operand) is not { } function) return;
        var parameters = declaration.Parameters();
        foreach (var store in linkedStores.Of(function))
        {
            if (store.Selected != ParameterWrites.Selection.None)
            {
                if (Parameter(store.Key) is not { } selector) continue;
                if (Parameter(store.Value.Direct) is { } argument)
                    SelectedArgument(declaration, selector, argument, store.Selected, store.Spread);
                else if (Parameter(store.Object) is { } sequenceOwner)
                    SelectedArgument(declaration, selector, sequenceOwner, store.Selected, new ParameterWrites.SpreadItem(null), fromReceiver: true);
                continue;
            }
            // spec: CMP-HIL-006(15). A member of the class or a variable around the function has no
            // argument in the call. The key is one of `keyof T`, so what is written is a T.
            var elsewhere = store.Object == ParameterWrites.Elsewhere;
            Type receiver;
            if (elsewhere)
            {
                if (Parameter(store.Key) is not { } selecting || KeyedBy(At(selecting), Parameter(store.Value.Direct)) is not { } keyed) continue;
                receiver = keyed;
            }
            else receiver = Parameter(store.Object) is { } destination ? At(destination) : throw Indirect();
            if ((store.Member != null || store.Nested) && !GenericReceiver(receiver)) continue;
            var index = Parameter(store.Key);
            var selectorType = store.Member != null ? checker.GetStringLiteralType(store.Member)
                : index != null ? At(index) : store.Nested ? checker.GetIndexType(receiver) : throw Indirect();
            var value = store.Value;
            Type? projection = null;
            Type stored;
            if (value.Literal is { } literal) stored = literal.Kinds switch
            {
                Caldril.Hil.Kinds.String => checker.GetStringLiteralType(HilBuilder.Unescaped(literal.Text)),
                Caldril.Hil.Kinds.Number => checker.GetNumberLiteralType(JsNumber.FromString(literal.Text)),
                Caldril.Hil.Kinds.BigInt => checker.GetBigIntLiteralType(JsNumber.ParsePseudoBigInt(literal.Text, false)),
                Caldril.Hil.Kinds.Boolean => checker.BooleanType.Types().Single(t => Checker.GetBooleanLiteralValue(t) == (literal.Text == "true")),
                Caldril.Hil.Kinds.Null => checker.NullType,
                Caldril.Hil.Kinds.Undefined => checker.UndefinedType,
                _ => throw Indirect(),
            };
            else if (value.Computed == Caldril.Hil.Kinds.Number) stored = checker.NumberType;
            else if (value.Computed == Caldril.Hil.Kinds.BigInt) stored = checker.BigintType;
            else if (Parameter(value.Parameter) is not { } source)
            {
                if (!elsewhere && !store.Nested) throw Indirect();
                // The library checked the value. A readonly member stays closed to it.
                stored = checker.NeverType;
            }
            else if (value.Index == null) stored = At(source);
            else if (Parameter(value.Index.Value) is { } key)
            {
                stored = checker.GetIndexedAccessType(At(source), At(key));
                if (key == index) projection = At(source);
            }
            else throw Indirect();
            genericWrites.Add(new(declaration, receiver, selectorType, stored, index, Parameter(value.Direct), projection));
        }

        Type? KeyedBy(Type key, Node? input) =>
            input != null && At(input) is IndexedAccessType { IndexType: TypeParameter index } given && index == key ? given.ObjectType
                : key is TypeParameter && checker.GetConstraintOfType(key) is IndexType { TargetType: var target } ? target : null;
        SourceRefusal Indirect() => new(declaration, $"Cannot check the indirect generic write in '{function.Name}' across a HIL link.");
        Node? Parameter(int i) => i >= 0 && i < parameters.Count ? parameters[i].NameSlot : null;
    }

    // spec: CMP-HIL-006(12,15). Instantiate the store, including the
    // receiver substitution, at each call. If the receiver is still open
    // the caller inherits the obligation, even across several wrappers.
    private void CheckInstantiations(IEnumerable<Node> files)
    {
        var calls = new List<(Node Call, Signature Signature)>();
        var pending = new Stack<Node>(files);
        while (pending.TryPop(out var call))
        {
            foreach (var child in call.Children) pending.Push(child);
            if (call.Kind is Kind.CallExpression or Kind.NewExpression &&
                checker.GetResolvedSignatureAt(call) is { Declaration: not null } signature)
                calls.Add((call, signature));
        }
        var callers = calls.ToLookup(c => c.Signature.Declaration!);
        // A typed const alias introduces its own type parameters. Recover
        // the selected key and value by parameter position, as at a link.
        foreach (var group in callers)
        {
            var signature = group.Key;
            if (signature is not { Kind: Kind.FunctionType, Parent: { Kind: Kind.VariableDeclaration,
                    InitializerSlot: { } initial } alias } || alias.Symbol() is not { } binding ||
                !checker.IsFixedReceiver(binding) ||
                checker.GetSignaturesOfType(At(initial), SignatureKind.Call) is not [{ Declaration: { } body }] ||
                body == signature) continue;
            var parameters = signature.Parameters();
            foreach (var write in genericWrites.Where(w => w.Body == body && w.Selected != ParameterWrites.Selection.None).ToArray())
                if (Alias(write.Index) is { } index && Alias(write.Input) is { } input)
                    SelectedArgument(signature, index, input, write.Selected, write.Spread);

            Node? Alias(Node? value)
            {
                if (value is not { Kind: Kind.Identifier } || Origin(value) is not { Kind: Kind.Parameter } parameter) return null;
                var at = body.ParametersList?.IndexOf(parameter) ?? -1;
                return at >= 0 && at < parameters.Count ? parameters[at].NameSlot : null;
            }
        }
        // A recursive caller can rebuild a fresh indexed type on each
        // turn. Visit each function once per forwarding path.
        var queue = new Queue<(Write Write, HashSet<Node> Path)>();
        foreach (var initial in genericWrites) queue.Enqueue((initial, [initial.Body]));
        var visited = new HashSet<Write>();
        while (queue.TryDequeue(out var entry))
        {
            var (write, path) = entry;
            if (!visited.Add(write)) continue;
            // spec: CMP-HIL-006(15). A function inside a generic function writes through the T of
            // that one: `make(row)` gives a setter for the row. Its own key can be any of `keyof T`.
            if (write.Key is { } selects && write.Destination is TypeParameter { IsThisType: false } made && DeclaredBy(made) is { } maker &&
                maker != write.Body && !path.Contains(maker) && FindAncestor(write.Body.Parent, n => n == maker) != null)
            {
                var ownKey = selects is TypeParameter chosen && DeclaredBy(chosen) != maker;
                queue.Enqueue((ownKey ? new(maker, made, checker.GetIndexType(made), checker.NeverType, null, null)
                    : write with { Body = maker }, [.. path, maker]));
                continue;
            }
            foreach (var (call, signature) in callers[write.Body])
            {
                var owner = Apply(write.Destination, signature);
                var index = Argument(write.Index, write.Body, call);
                var key = index != null && Arms(At(index)).All(t => (t.Flags & TypeFlags.StringOrNumberLiteral) != 0)
                    ? At(index) : write.Key == null ? null : Apply(write.Key, signature);
                var input = Argument(write.Input, write.Body, call);
                var value = Apply(write.Value, signature);
                var projection = write.ProjectedFrom is { } source ? Apply(source, signature) : null;
                if (GenericReceiver(owner) ||
                    (key == null ? owner is IndexedAccessType : checker.IsGenericIndexType(key)))
                {
                    if (FindAncestor(call, IsFunctionLikeDeclaration) is { } outer && !path.Contains(outer))
                        queue.Enqueue((new(outer, owner, key, value, index, input, projection, write.Selected, write.Spread), [.. path, outer]));
                    continue;
                }
                if (key == null)
                {
                    if (!checker.IsTypeAssignableTo(value, owner) && !(input != null && Fits(input, owner)))
                        rule(call, "Storing an unrelated value as an element of the type argument",
                            "Use a value from the array or declare the wider element type.", Refusals.WritableFieldViews);
                    continue;
                }
                foreach (var arm in Arms(owner))
                    if (!CheckArm(arm)) break;

                bool CheckArm(Type arm)
                {
                    foreach (var k in Arms(key))
                    {
                        var literal = (k.Flags & TypeFlags.StringOrNumberLiteral) != 0;
                        var name = literal ? Checker.GetPropertyNameFromType(k) : null;
                        var field = name == null ? null : checker.GetPropertyOfType(arm, name);
                        var info = field == null ? checker.GetApplicableIndexInfo(arm, k) : null;
                        var slot = field == null ? info?.ValueType : write.Selected != ParameterWrites.Selection.None
                            ? checker.GetTypeOfSymbol(field) : checker.GetWriteTypeOfSymbol(field);
                        // `f([])` infers `never[]`. The empty literal holds what the constraint says.
                        if (slot == null || field == null && (slot.Flags & TypeFlags.Never) != 0 && checker.IsArrayType(arm)) continue;
                        if (write.Selected == ParameterWrites.Selection.None && (field != null ? checker.IsReadonlySymbol(field) : info!.IsReadonly))
                        {
                            if (field != null && write.Index != null)
                                rule(call, $"Writing readonly member '{field.Name}' through a generic key",
                                    "Select one writable key and pass a value of that member's type.", Refusals.KeyedWrite);
                            else
                                rule(call, "Treating a readonly member as writable", "Make a writable copy first.", Refusals.ReadonlyToWritable);
                            return false;
                        }
                        if (checker.IsTypeAssignableTo(value, slot) || input != null && Fits(input, slot, write.Spread)) continue;
                        // Compare a keyed copy member by member. Projecting
                        // both sides to their unions loses the common key.
                        if (name != null && projection != null &&
                            checker.GetTypeOfPropertyOfType(projection, name) is { } selected &&
                            checker.IsTypeAssignableTo(selected, slot)) continue;
                        if (name != null && input != null && index != null &&
                            HilBuilder.WithoutClaims(index) is { Kind: Kind.Identifier } givenKey &&
                            SameKeyValue(input, checker.GetResolvedSymbol(givenKey), name, signature) is { } given &&
                            Supplied(given, write.Spread) is { } item && checker.IsTypeAssignableTo(item, slot)) continue;
                        if (name != null && write.Input != null && write.Index is { Kind: Kind.Identifier } selector &&
                            SameKeyValue(write.Input, checker.GetResolvedSymbol(selector), name, signature) is { } held &&
                            Supplied(held, write.Spread) is { } from)
                        {
                            if (!checker.IsTypeAssignableTo(checker.UndefinedType, value))
                                from = checker.GetNonUndefinedType(from);
                            if (checker.IsTypeAssignableTo(from, slot)) continue;
                        }
                        if (write.Selected == ParameterWrites.Selection.Callback)
                            rule(call, "Calling a member through a key with different argument types",
                                "Select one key or pass the value selected by that same key.", Refusals.MappedAccessKey);
                        else if (write.Index != null)
                            rule(call, "Writing through a key with different member types",
                                "Select one writable key and pass a value of that member's type.", Refusals.KeyedWrite);
                        else
                            rule(call, "Writing or deleting a field through an incompatible type",
                                $"The slot holds '{checker.TypeToString(slot)}'. The value '{checker.TypeToString(value)}' fits only in what the type parameter asks for, where it can be written. Write through the original type or make a separate copy.",
                                Refusals.WritableFieldViews);
                        return false;
                    }
                    return true;
                }
            }
        }

        static Node? DeclaredBy(TypeParameter type) =>
            type.Symbol?.Declarations is [{ Parent: { } by }, ..] && IsFunctionLikeDeclaration(by) ? by : null;

        // Preserve a shared selector through a projection or a call on
        // the selected value. Distinct keys can never use this proof.
        Type? SameKeyValue(Node input, Symbol selector, string key, Signature signature)
        {
            var read = HilBuilder.WithoutClaims(input);
            if (read.Kind == Kind.Identifier && Origin(read) is { InitializerSlot: { } initial } local &&
                local.Symbol() is { } binding && checker.IsFixedReceiver(binding))
                read = HilBuilder.WithoutClaims(initial);
            if (read.Kind == Kind.ElementAccessExpression &&
                HilBuilder.WithoutClaims(read.ArgumentExpression()!) is { Kind: Kind.Identifier } other &&
                checker.GetResolvedSymbol(other) == selector &&
                (checker.IsFixedReceiver(selector) || !checker.IsSymbolAssigned(selector)))
                return checker.GetTypeOfPropertyOfType(Apply(Present(read.ExpressionSlot!), signature), key);
            // A choice between values of the one key has the type of that key.
            if (read is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken })
                return Both(checker.GetNonNullableType, read.LeftSlot!, read.RightSlot!);
            if (read.Kind == Kind.ConditionalExpression)
                return Both(static type => type, read.WhenTrueSlot!, read.WhenFalseSlot!);
            // `clone(from[k])`: a result of the type parameter that only these arguments fill.
            if (read.Kind == Kind.CallExpression && read.ArgumentsList is { Count: > 0 } given &&
                checker.GetResolvedSignatureAt(read)?.Declaration is { ParametersList: { } takes } called &&
                checker.GetSignatureFromDeclaration(called) is { } open &&
                checker.GetReturnTypeOfSignature(open) is TypeParameter { IsThisType: false } filled &&
                open.TypeParameters?.Contains(filled) == true)
            {
                Type? all = null;
                for (var i = 0; i < given.Count; ++i)
                {
                    if (given[i].Kind == Kind.SpreadElement || i >= takes.Count || takes[i].DotDotDotTokenSlot != null) return null;
                    var wanted = checker.TryGetTypeAtPosition(open, i);
                    if (wanted != filled)
                    {
                        // Another way in, such as `U[]` or `() => U`, proves nothing about the key.
                        if (wanted == null || checker.InstantiateType(wanted, TypeMapper.NewTypeMapper([filled], [checker.NeverType])) != wanted) return null;
                        continue;
                    }
                    if (SameKeyValue(given[i], selector, key, signature) is not { } one) return null;
                    all = all == null ? one : checker.GetUnionType([all, one]);
                }
                return all;
            }
            if (read.Kind is not (Kind.CallExpression or Kind.PropertyAccessExpression) ||
                SameKeyValue(read.ExpressionSlot!, selector, key, signature) is not { } source) return null;
            // A missing member short-circuits the rest of an optional
            // chain. Keep that possibility on the corresponding result.
            var optional = IsOptionalChain(read) && checker.GetNonNullableType(source) != source;
            if (optional) source = checker.GetNonNullableType(source);
            var result = read.Kind == Kind.PropertyAccessExpression
                ? checker.GetTypeOfPropertyOfType(source, read.NameSlot!.Text)
                : checker.GetSignaturesOfType(source, SignatureKind.Call) is [var fn] &&
                    fn.TypeParameters is not { Count: > 0 } ? checker.GetReturnTypeOfSignature(fn) : null;
            return optional && result != null ? checker.GetUnionType([result, checker.UndefinedType]) : result;

            Type? Both(Func<Type, Type> first, Node left, Node right) =>
                SameKeyValue(left, selector, key, signature) is { } l && SameKeyValue(right, selector, key, signature) is { } r
                    ? checker.GetUnionType([first(l), r]) : null;
        }

        Node? Argument(Node? node, Node declaration, Node call)
        {
            if (node == null || HilBuilder.WithoutClaims(node) is not { Kind: Kind.Identifier } id ||
                Origin(id) is not { Kind: Kind.Parameter, DotDotDotTokenSlot: null, InitializerSlot: null } parameter ||
                parameter.Parent != declaration || checker.IsSymbolAssigned(parameter.Symbol()!) ||
                call.ArgumentsList is not { } args) return null;
            int position = declaration.ParametersList!.IndexOf(parameter);
            if (position < 0) return null;
            return ByPosition(checker, args, position + 1).ElementAtOrDefault(position);
        }

        bool Fits(Node input, Type slot, ParameterWrites.SpreadItem? spread = null) =>
            Supplied(At(input), spread) is { } supplied && checker.IsTypeAssignableTo(supplied, slot) ||
            spread == null && SkipParentheses(input) is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } elements } &&
            checker.GetElementTypeOfArrayType(slot) is { } element &&
            elements.All(e => e.Kind is not (Kind.SpreadElement or Kind.OmittedExpression) &&
                checker.IsTypeAssignableTo(At(e), element));

        Type Apply(Type type, Signature current) => current.Target is { } target && current.Mapper is { } mapper
            ? checker.InstantiateType(Apply(type, target), mapper)! : type;
    }
}
