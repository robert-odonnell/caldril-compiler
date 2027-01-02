using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-HIL-006(14). Check the selected library operation before the
// implicit conversion or narrowing loses the original operand type.
internal sealed partial class ProfileResults(Checker checker, int level, Func<Symbol, bool> builtin,
    Action<Node, string, string, ProfileRule?> rule, HilProject project)
{
    internal void Visit(Node node)
    {
        CheckIteratorClose(node);
        switch (node.Kind)
        {
            case Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.Constructor when node.BodySlot == null &&
                ImplementationOf(node) is { } body:
                CheckOverloadParameters(node, body);
                break;
            // spec: CMP-HIL-006(14). A callable alone supplies neither a
            // class identity for instanceof nor a record for object spread.
            case Kind.BinaryExpression when node.OperatorTokenSlot?.Kind == Kind.InstanceOfKeyword &&
                Arms(At(node.RightSlot!)).Any(PlainFunction):
                rule(node.RightSlot!, "Using a plain function on the right of instanceof",
                    "Test against a class or use a discriminant property.", Refusals.InstanceofRightOperand);
                break;
            case Kind.SpreadAssignment when !IsAssignmentTarget(node.Parent!) && Arms(At(node.ExpressionSlot!)).Any(Callable):
                rule(node, "Spreading a function into an object",
                    "Copy its known properties explicitly or store the function in a named field.", null);
                break;
            case Kind.ObjectLiteralExpression when !IsAssignmentTarget(node) &&
                checker.IncompatibleDictionaryEntry(node) is { } entry:
                rule(entry, "Writing a dictionary entry that may have an incompatible type",
                    "Use a value that fits every possible key or write the named entry last.", Refusals.DictionaryLiteral);
                break;
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression when IsAssignmentTarget(node) &&
                MemberName(node) is "done" or "value" && Step(node.ExpressionSlot!):
                rule(node, "Writing a result of next()", "Copy done and value into a new object before changing them.",
                    Refusals.GeneratorResultWrite);
                break;
            case Kind.Identifier when IsExpressionNode(node) && !IsDeclarationNameOrImportPropertyName(node) &&
                !IsRightSideOfQualifiedNameOrPropertyAccess(node):
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.ClassExpression:
                if (!IsAssignmentTarget(node)) CallableValue(node);
                break;
            // spec: CMP-HIL-006(14). Async delegation forwards the step's
            // value directly, while the inferred yield type unwraps it.
            case Kind.YieldExpression when node.AsteriskTokenSlot != null && node.ExpressionSlot is { } source &&
                FindAncestor(node.Parent, IsFunctionLikeDeclaration) is { } generator &&
                HasSyntacticModifier(generator, ModifierFlags.Async) && PromisedStep(source):
                rule(source, "Delegating with yield* to an async iterator that yields promises",
                    "Await the value before next() returns it.", Refusals.IteratorProtocol);
                break;
            // spec: CMP-HIL-006(14). The promise of an async function adopts what the function returns, and an async generator
            // waits for what it yields, whatever its type says.
            case Kind.ReturnStatement or Kind.YieldExpression when node.AsteriskTokenSlot == null && node.ExpressionSlot is { } settled &&
                FindAncestor(node.Parent, IsFunctionLikeDeclaration) is { } function && HasSyntacticModifier(function, ModifierFlags.Async):
                CheckAdoption("from an async function", settled, At(settled));
                break;
            case Kind.ArrowFunction when HasSyntacticModifier(node, ModifierFlags.Async) && node.BodySlot is { } body && body.Kind != Kind.Block:
                CheckAdoption("from an async function", body, At(body));
                break;
            case Kind.CallExpression:
                Call(node);
                break;
            case Kind.NewExpression when node.ArgumentsList is { } args && args.Any(a => a.Kind == Kind.SpreadElement):
                Arguments(node, args, checker.GetResolvedSignatureAt(node), null);
                break;
            case Kind.TemplateSpan when node.Parent?.Parent?.Kind != Kind.TaggedTemplateExpression:
                Text(node.ExpressionSlot!, At(node.ExpressionSlot!));
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot?.Kind is Kind.PlusToken or Kind.PlusEqualsToken:
                var left = At(node.LeftSlot!);
                var right = At(node.RightSlot!);
                if ((left.Flags & TypeFlags.StringLike) != 0) Text(node.RightSlot!, right);
                if ((right.Flags & TypeFlags.StringLike) != 0 && node.OperatorTokenSlot.Kind == Kind.PlusToken)
                    Text(node.LeftSlot!, left);
                break;
        }
    }

    private Type At(Node node) => checker.GetTypeAtLocation(node);
    private static IReadOnlyList<Type> Arms(Type type) => (type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type];

    private string? MemberName(Node access)
    {
        if (access.Kind == Kind.PropertyAccessExpression) return access.NameSlot!.Text;
        var key = At(access.ArgumentExpression()!);
        return (key.Flags & TypeFlags.StringLiteral) != 0 ? Checker.GetPropertyNameFromType(key) : null;
    }

    private bool Callable(Type type) => checker.GetSignaturesOfType(type, SignatureKind.Call).Count != 0;

    private bool PlainFunction(Type type) => Callable(type) &&
        checker.GetSignaturesOfType(type, SignatureKind.Construct).Count == 0 &&
        (checker.GetPropertyNameForKnownSymbolName("hasInstance") is not { } key ||
            checker.GetPropertyOfType(type, key) is not { } hook || builtin(hook));

    // spec: CMP-HIL-006(15). Only the iterator operation produces a
    // protected step. A user record with done and value remains writable.
    private bool Step(Node receiver)
    {
        var origin = InitialValue(receiver);
        if (origin.Kind == Kind.AwaitExpression) origin = InitialValue(origin.ExpressionSlot!);
        return origin.Kind == Kind.CallExpression &&
            checker.GetResolvedSignatureAt(origin)?.Declaration is { NameSlot.Text: "next" } method &&
            method.Symbol() is { } operation && builtin(operation);
    }

    private bool PromisedStep(Node source)
    {
        if (checker.GetPropertyNameForKnownSymbolName("asyncIterator") is not { } key) return false;
        foreach (var arm in Arms(At(source)))
        {
            if (checker.GetTypeOfPropertyOfType(arm, key) is not { } hook) continue;
            foreach (var signature in checker.GetSignaturesOfType(checker.GetNonNullableType(hook), SignatureKind.Call))
                if (checker.GetYieldTypeOfAsyncIterator(checker.GetReturnTypeOfSignature(signature)) is { } item &&
                    Arms(item).Any(t => t.Symbol is { Name: "Promise" } symbol && builtin(symbol))) return true;
        }
        return false;
    }

    private Node InitialValue(Node node)
    {
        node = SkipParentheses(node);
        while (node.Kind == Kind.Identifier && checker.GetResolvedSymbol(node) is
            { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } variable } symbol &&
            variable.End <= node.Pos && !checker.IsSymbolAssigned(symbol))
            node = SkipParentheses(initial);
        return node;
    }

    // spec: CMP-HIL-006(14), CMP-HIL-006(18).
    // Count supplied positions, not syntax nodes. A timer passes its captured
    // arguments to the handler, even when the host declaration takes any[].
    private void Arguments(Node call, IReadOnlyList<Node> args, Signature signature, string? timer)
    {
        var position = 0;
        foreach (var arg in args)
        {
            if (arg.Kind != Kind.SpreadElement)
            {
                if (timer != null && !Fits(arg, At(arg))) return;
                position++;
                continue;
            }
            var spread = At(arg.ExpressionSlot!);
            if (Checker.IsTupleType(spread) && spread.TargetTupleType().CombinedFlags == ElementFlags.Required)
            {
                foreach (var item in checker.GetTypeArguments(spread))
                {
                    if (!Fits(arg, item)) return;
                    position++;
                }
                continue;
            }
            if (SkipParentheses(arg.ExpressionSlot!) is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } elements } &&
                elements.All(e => e.Kind != Kind.SpreadElement))
            {
                foreach (var item in elements)
                {
                    if (!Fits(arg, At(item))) return;
                    position++;
                }
                continue;
            }
            var yielded = checker.GetIterationTypesOfIterable(spread, IterationUse.Spread, null).YieldType;
            if (yielded == null || !Fits(arg, yielded)) return;
            // A variable-length spread into a homogeneous rest does not
            // change the target of any following argument.
            if (!checker.HasEffectiveRestParameter(signature) || position < checker.GetParameterCount(signature) - 1)
                return;
        }
        if (timer != null && position < checker.GetMinArgumentCount(signature) &&
            Enumerable.Range(position, checker.GetMinArgumentCount(signature) - position)
                .Any(i => !checker.IsTypeAssignableTo(checker.UndefinedType, checker.GetTypeAtPosition(signature, i))))
            rule(call, $"Omitting a required callback argument in {timer}",
                "Pass every required argument after the delay or make it optional.", Refusals.TimerRegistration);

        bool Fits(Node site, Type item)
        {
            var target = checker.TryGetTypeAtPosition(signature, position);
            if (target == null) return true;
            if (timer != null && !checker.IsTypeAssignableTo(item, target) &&
                !((target.Flags & TypeFlags.TypeParameter) != 0 && signature.TypeParameters?.Contains(target) == true &&
                    (checker.GetBaseConstraintOfType(target) is not { } bound || checker.IsTypeAssignableTo(item, bound))))
            {
                rule(site, $"Passing '{checker.TypeToString(item)}' to a {timer} callback expecting '{checker.TypeToString(target)}'",
                    "Pass values of the callback parameter types after the delay.", Refusals.TimerRegistration);
                return false;
            }
            if ((item.Flags & TypeFlags.TypeParameter) != 0) item = checker.GetBaseConstraintOfType(item) ?? item;
            if (Arms(item).Any(t => IsClass(t) && !checker.IsTypeDerivedFrom(t, target)) &&
                Arms(checker.GetNonNullableType(target)).All(IsClass))
            {
                var wanted = checker.TypeToString(target);
                rule(site, $"Passing an unrelated class as '{wanted}'",
                    $"'{checker.TypeToString(item)}' is not '{wanted}' or a class derived from it. Use a common interface or construct the requested class.",
                    Refusals.NominalClass);
                return false;
            }
            return true;
        }

        static bool IsClass(Type t) => t.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Class) != 0;
    }

    private void Call(Node call)
    {
        var callee = SkipParentheses(call.ExpressionSlot!);
        var args = call.ArgumentsList!;
        if (args.Any(a => a.Kind == Kind.SpreadElement))
            Arguments(call, args, checker.GetResolvedSignatureAt(call), null);
        if (args.Count > 0 && checker.GetResolvedSignatureAt(call)?.Declaration is { NameSlot.Text: "setTimeout" or "setInterval" } api &&
            api.Symbol() is { } timer && builtin(timer) && args is [var handler, ..] && handler.Kind != Kind.SpreadElement)
        {
            var callbacks = checker.GetSignaturesOfType(At(handler), SignatureKind.Call);
            if (callbacks is [var callback] && (args.Count < 2 || args[1].Kind != Kind.SpreadElement))
                Arguments(call, args.Skip(2).ToArray(), callback, timer.Name);
            else if (callbacks.Count == 0 && (At(handler).Flags & TypeFlags.StringLike) != 0)
                rule(handler, $"Registering a string handler with {timer.Name}",
                    "Pass a function as the first argument.", Refusals.TimerRegistration);
        }
        if (args is [var input, ..] && ConvertsText(callee))
            Text(input, At(input));
        if (args.Count != 0) TextCallbacks(call, args);
        if (callee.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression)) return;
        InheritedCall(call, callee.ExpressionSlot!);
        var name = MemberName(callee);
        if (name == "withResolvers" &&
            checker.GetResolvedSignatureAt(call)?.Declaration is { Parent.NameSlot.Text: "PromiseConstructor" } factory &&
            factory.Symbol() is { } methodSymbol && builtin(methodSymbol) &&
            checker.GetTypeOfPropertyOfType(At(call), "promise") is { } task &&
            checker.GetPromisedTypeOfPromise(task) is { } result)
        {
            CheckAdoption($"to Promise.{name}", call, result);
            return;
        }
        if (name is "resolve" or "all" or "allSettled" or "race" or "any" && args is [var first, ..] &&
            checker.GetResolvedSignatureAt(call)?.Declaration is { Parent.NameSlot.Text: "PromiseConstructor" } promise &&
            promise.Symbol() is { } operation && builtin(operation))
        {
            Adoption(name, first);
            return;
        }
        if (name is not ("filter" or "join" or "toString") ||
            checker.GetResolvedSignatureAt(call)?.Declaration is not { Parent.NameSlot.Text: "Array" or "ReadonlyArray" } method ||
            method.Symbol() is not { } symbol || !builtin(symbol)) return;
        if (name == "filter")
        {
            if (level == 4 && args is [var callback, ..]) Filter(callee.ExpressionSlot!, callback);
            return;
        }
        var list = callee.ExpressionSlot!;
        foreach (var arm in Arms(checker.GetNonNullableType(At(list))))
            if (checker.IsArrayOrTupleType(arm))
                foreach (var item in checker.GetTypeArguments(arm))
                    if (Text(list, item)) return;
        if (HasFunctionItem(list)) FunctionText(list);
        else if (ArrayParameter(list) is { } parameter && MayHoldFunction(list)) joined.Add(parameter);
    }

    // A list that a check has narrowed to texts or numbers holds no function, whatever the caller supplied.
    private bool MayHoldFunction(Node list) => Arms(checker.GetNonNullableType(At(list))).Any(arm =>
        !checker.IsArrayOrTupleType(arm) || checker.GetTypeArguments(arm).Any(item => Arms(item).Any(static t => (t.Flags & (
            TypeFlags.StringLike | TypeFlags.NumberLike | TypeFlags.BooleanLike | TypeFlags.BigIntLike | TypeFlags.Null | TypeFlags.Undefined)) == 0)));

    private bool ConvertsText(Node value) => InitialValue(value) is { Kind: Kind.Identifier, Text: "String" } converter &&
        builtin(checker.GetResolvedSymbol(converter));

    // spec: CMP-HIL-006(14). A built-in invoking String as a callback
    // converts the first argument of its instantiated callback signature.
    // A function merely stored as an item is not invoked.
    private void TextCallbacks(Node call, List<Node> args)
    {
        if (checker.GetResolvedSignatureAt(call) is not { Declaration: { } declared } signature ||
            declared.Symbol() is not { } member || !builtin(member)) return;
        var parameters = declared.Parameters();
        if (!parameters.Any(p => p.TypeSlot?.Kind == Kind.FunctionType)) return;
        var inputs = ProfileWrites.ByPosition(checker, args, parameters.Count);
        for (var i = 0; i < Math.Min(inputs.Count, parameters.Count); ++i)
            if (parameters[i].TypeSlot?.Kind == Kind.FunctionType && inputs[i] is { } argument && ConvertsText(argument) &&
                checker.TryGetTypeAtPosition(signature, i) is { } type &&
                checker.GetSignaturesOfType(checker.GetNonNullableType(type), SignatureKind.Call) is [var callback] &&
                checker.TryGetTypeAtPosition(callback, 0) is { } value)
                Text(argument, value);
    }

    // spec: CMP-HIL-006(14). An array parameter alone says nothing
    // about its elements. Follow it to the caller, even through another
    // function or a linked declaration. A reassignment ends that identity.
    private readonly HashSet<Node> joined = [];
    private readonly Dictionary<Node, List<Node>> supplied = [];

    private Node? ArrayParameter(Node value) =>
        InitialValue(value) is { Kind: Kind.Identifier } id && checker.GetResolvedSymbol(id) is
            { ValueDeclaration: { Kind: Kind.Parameter } parameter } symbol && checker.IsFixedReceiver(symbol)
            ? parameter : null;

    internal bool JoinArguments(Node call, Node function)
    {
        if (call.ArgumentsList is not { Count: > 0 } args || function.ParametersList is not { Count: > 0 } parameters)
            return false;
        var inputs = ProfileWrites.ByPosition(checker, args, parameters.Count);
        var found = false;
        for (var i = 0; i < Math.Min(parameters.Count, inputs.Count); ++i)
        {
            var parameter = parameters[i];
            if (parameter.DotDotDotTokenSlot != null || inputs[i] is not { } argument) continue;
            var type = At(parameter);
            if (!checker.IsArrayOrTupleType(checker.GetBaseConstraintOfType(type) ?? type)) continue;
            if (!supplied.TryGetValue(parameter, out var values)) supplied.Add(parameter, values = []);
            values.Add(argument);
            found = true;
        }
        return found;
    }

    internal void ImportJoins(Node declaration, IEnumerable<int> positions)
    {
        var parameters = declaration.Parameters();
        foreach (var index in positions)
            if (index < parameters.Count) joined.Add(parameters[index]);
    }

    internal void Finish()
    {
        var pending = new Queue<Node>(joined);
        while (pending.TryDequeue(out var parameter))
            if (supplied.TryGetValue(parameter, out var values))
                foreach (var argument in values)
                {
                    if (HasFunctionItem(argument)) FunctionText(argument);
                    else if (ArrayParameter(argument) is { } source && joined.Add(source)) pending.Enqueue(source);
                }
    }

    private bool HasFunctionItem(Node array)
    {
        foreach (var arm in Arms(checker.GetNonNullableType(At(array))))
            if (checker.IsArrayOrTupleType(arm) && checker.GetTypeArguments(arm).Any(t => Arms(t).Any(IsFunction))) return true;
        // An intervening branch, call or store can replace an erased item.
        if (array.Kind == Kind.Identifier && Checker.GetFlowNodeOfNode(array)?.Node != checker.GetResolvedSymbol(array).ValueDeclaration)
            return false;
        return InitialValue(array) is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } elements } &&
            elements.Any(e => e.Kind != Kind.SpreadElement && Arms(At(e)).Any(IsFunction));

        bool IsFunction(Type type) => Callable(type) || type.Symbol is { Name: "Function" } symbol && builtin(symbol);
    }

    private void FunctionText(Node site) => rule(site, "Joining an array containing a function",
        "Map the functions to explicit strings before joining.", Refusals.JoinElementText);

    // spec: CMP-HIL-006(14). Adoption examines each input before Awaited
    // unwraps its type. A rejection reason is never adopted.
    private void Adoption(string operation, Node input)
    {
        var type = At(input);
        var item = operation == "resolve" ? type :
            checker.GetIterationTypesOfIterable(type, IterationUse.Spread, null).YieldType;
        if (item != null) CheckAdoption($"to Promise.{operation}", input, item);
    }

    private void CheckAdoption(string way, Node input, Type item)
    {
        foreach (var arm in Arms(item))
        {
            if ((arm.Flags & TypeFlags.Object) == 0 || !checker.IsThenableType(arm) ||
                checker.ImplementsPromiseLike(arm)) continue;
            rule(input, $"Passing a thenable without the PromiseLike signature {way}",
                "Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.", Refusals.PromiseAdoption);
            return;
        }
    }

    // spec: CMP-HIL-006(14). Preserve real tests, including ones more complex
    // than the checker can infer as a predicate. An independent answer
    // cannot establish a narrower type for the first parameter.
    private void Filter(Node list, Node callback)
    {
        if (checker.GetSignaturesOfType(At(callback), SignatureKind.Call) is not [var signature] ||
            checker.GetTypePredicateOfSignature(signature) is not { ParameterIndex: 0, Type: { } target } ||
            signature.Declaration is not { BodySlot: { } body, TypeSlot.Kind: Kind.TypePredicate,
                ParametersList: [{ NameSlot.Kind: Kind.Identifier } parameter, ..] } declaration ||
            checker.IsTypeAssignableTo(checker.GetTypeAtPosition(signature, 0), target) ||
            checker.ShowsPredicate(declaration)) return;
        if (body.Kind == Kind.Block)
        {
            if (body.Statements() is not [{ Kind: Kind.ReturnStatement, ExpressionSlot: { } returned }]) return;
            body = returned;
        }
        if (checker.GetTypeFacts(At(body), TypeFacts.Truthy) == 0 || UsesParameter(body)) return;
        var array = checker.GetNonNullableType(At(list));
        if (checker.IsArrayOrTupleType(array) && checker.GetTypeArguments(array).All(item => checker.IsTypeAssignableTo(item, target))) return;
        rule(callback, "Narrowing filtered elements without testing them",
            "Test the element with typeof, instanceof or a discriminant comparison.", Refusals.FilterUnknownTest);

        bool UsesParameter(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return node.Kind == Kind.Identifier && checker.GetResolvedSymbol(node).ValueDeclaration == parameter ||
                node.Children.Any(UsesParameter);
        }
    }

    // spec: CMP-HIL-006(14). Text conversion supplies no arguments.
    private bool Text(Node site, Type type)
    {
        foreach (var arm in Arms(type))
        {
            if ((arm.Flags & TypeFlags.Object) == 0) continue;
            if (arm.Symbol is { Name: "Map" } map && builtin(map))
                rule(site, "Converting a Map to text", "Format the entries explicitly and join their text.", Refusals.ValueText);
            else if (checker.GetPropertyOfType(arm, "toString") is { } member && !builtin(member) &&
                checker.GetSignaturesOfType(checker.GetTypeOfSymbol(member), SignatureKind.Call) is { Count: > 0 } calls &&
                calls.All(s => checker.GetMinArgumentCount(s) > 0))
                rule(site, "Converting a value whose toString requires an argument to text",
                    "Call toString with its argument before converting or joining.", Refusals.ValueText);
            else continue;
            return true;
        }
        return false;
    }
}
