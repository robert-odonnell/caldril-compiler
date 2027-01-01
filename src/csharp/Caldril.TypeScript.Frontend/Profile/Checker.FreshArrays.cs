// The arrays an expression makes, and the storage each takes where it goes (03-profile.md
// sections 3 and 6). Nothing else refers to a new array, so it can be built at its destination's
// element type: a literal, `map` with its callback's results, `Promise.all`'s joined array.
// Lowering builds them so, and the profile's relation reads the type they are stored at.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal string? ProfileArrayMethod(Node call)
    {
        if (!call.IsCall || GetResolvedSignatureAt(call).Declaration is not { } member ||
            member.Symbol() is not { } symbol)
            return null;
        // spec: CMP-HIL-004(5). Level checks use the ordinary library's array declarations.
        if (GetMergedSymbol(member.Parent?.Symbol()) is { } declared &&
            (declared == globalArrayType.Symbol || declared == globalReadonlyArrayType.Symbol) &&
            IsSourceFileDefaultLibrary(GetSourceFileOfNode(member)!))
            return member.Name()?.Text;
        var runtime = RuntimeSymbols.Instance;
        var owner = runtime.OwnerOf(symbol);
        return owner == runtime.Array || owner == runtime.ReadonlyArray ? member.Name()?.Text : null;
    }

    // Match the declarations of the built-ins. A user call of the same name can return shared storage.
    internal bool IsFreshArrayProducer(Node expression)
    {
        using var walk = TypeWalk.Enter(expression, expression);
        expression = SkipPassing(expression);
        if (expression.Kind == Kind.ArrayLiteralExpression)
            return true;
        if (expression.Kind == Kind.AwaitExpression)
            return IsPromiseAllCall(SkipParentheses(expression.Expression()!));
        if (expression.Kind is not (Kind.CallExpression or Kind.TaggedTemplateExpression or Kind.NewExpression) ||
            (expression.Flags & NodeFlags.OptionalChain) != 0 ||
            GetResolvedSignatureAt(expression).Declaration is not { } declaration)
            return false;

        var runtime = RuntimeSymbols.Instance;
        var callee = SkipParentheses(expression.Expression()!);
        if (expression.Kind == Kind.NewExpression)
            return declaration.Parent?.Symbol() == runtime.ArrayConstructor && IsProfileArrayGlobal(callee, "Array");
        if (ArrayCallReceiver(expression) is not { } source || declaration.Symbol() is not { } symbol ||
            ProfileCallSymbol(callee) is not { } bound ||
            (bound != symbol && (GetRootSymbols(bound) is not [var root] || root != symbol)))
            return false;
        var owner = runtime.OwnerOf(symbol);
        var name = declaration.Name()?.Text;
        if (owner == runtime.Array || owner == runtime.ReadonlyArray)
        {
            if (name is "map" or "filter" or "slice" or "concat" or "flat" or "flatMap" or
                "toSorted" or "toReversed" or "toSpliced" or "with" or "splice")
                return true;
            return IsArrayReceiverMutation(name) && ArrayCallReceiver(expression) is { } receiver && IsFreshArrayProducer(receiver);
        }
        if (owner == runtime.ArrayConstructor)
            return name is ("from" or "of") && IsProfileArrayGlobal(source, "Array");
        if (owner == runtime.String)
            return name == "split";
        if (owner == runtime.ObjectConstructor)
            return name is ("keys" or "values" or "entries") && IsProfileArrayGlobal(source, "Object");
        return false;
    }

    // Profile section 6. The joined array exists only in the task, so its one await owns it.
    private bool IsPromiseAllCall(Node expression) =>
        expression.Kind == Kind.CallExpression && (expression.Flags & NodeFlags.OptionalChain) == 0 &&
        ArrayCallReceiver(expression) is { } receiver && IsProfileArrayGlobal(receiver, "Promise") &&
        GetResolvedSignatureAt(expression).Declaration is { } declaration && declaration.Name()?.Text == "all" &&
        declaration.Symbol() is { } symbol && RuntimeSymbols.Instance.OwnerOf(symbol) == RuntimeSymbols.Instance.PromiseConstructor;

    private Symbol? ProfileCallSymbol(Node expression)
    {
        var site = SkipParentheses(expression);
        if (site.Kind == Kind.ElementAccessExpression)
            site = SkipParentheses(site.ArgumentExpression()!);
        return GetSymbolAtLocation(site, ignoreErrors: true);
    }

    private bool IsProfileArrayGlobal(Node node, string name) =>
        ProfileCallSymbol(node) is { } symbol && symbol.Name == name && RuntimeSymbols.Instance.IsLibraryGlobal(symbol);

    private static bool IsArrayReceiverMutation(string? name) => name is "sort" or "reverse" or "fill" or "copyWithin";

    private static Node? ArrayCallReceiver(Node call) => SkipParentheses(call.Expression()!) switch
    {
        { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } access => access.Expression(),
        _ => null,
    };

    internal Type? ContextualArrayMutationReceiver(Node receiver)
    {
        var value = ProfileOutsideParentheses(receiver);
        if (value.Parent is not { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } access ||
            access.Expression() != value ||
            ProfileOutsideParentheses(access).Parent is not { IsCall: true } call ||
            ArrayCallReceiver(call) != value || !IsArrayReceiverMutation(ProfileArrayMethod(call)))
            return null;
        return ContextualFreshArrayCall(call, GetTypeAtLocation(call));
    }

    internal Type? ContextualFreshArrayCall(Node call, Type source)
    {
        using var walk = TypeWalk.Enter(source, call);
        if (!(IsArrayType(source) || call.Kind == Kind.AwaitExpression && IsTupleType(source)) ||
            call.Kind is not (Kind.CallExpression or Kind.TaggedTemplateExpression or Kind.NewExpression or Kind.AwaitExpression) ||
            ProfileOutsideParentheses(call).Parent is { Kind: Kind.SatisfiesExpression } || !IsFreshArrayProducer(call) ||
            (ContextualArrayMutationReceiver(call) ?? ContextualMapValue(call) ?? StorageContextOf(call)) is not { } context)
            return null;
        var buildsResult = call.Kind != Kind.AwaitExpression && ContextualMapper(call) is { } mapper && HasFreshMapperReturn(mapper);
        return ProfileArrayAllocation(source, context, buildsResult);
    }

    private Type? ProfileArrayAllocation(Type source, Type context, bool buildsResult = false)
    {
        var candidates = (context.Flags & TypeFlags.Union) != 0 ? context.Types() : [context];
        var compatible = candidates.Where(target => IsArrayType(target) && IsTypeAssignableTo(source, target) &&
            (buildsResult || IsTypeProfileAssignableTo(ProfileElementTypeOf(source), ProfileElementTypeOf(target)))).ToArray();
        return compatible.Contains(source) ? source : compatible is [var only] ? only : null;
    }

    // The callback's return expressions can build their own storage at the
    // destination. Lowering checks each return and each store in that storage.
    private Node? ContextualMapper(Node call) =>
        call.TypeArguments().Count == 0 && call.ArgumentsList is [var argument] &&
        SkipParentheses(argument) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } mapper &&
        mapper.Type() is null && ProfileArrayMethod(call) == "map" ? mapper : null;

    private static bool HasFreshMapperReturn(Node mapper) => mapper.Body() is { } body &&
        (body.Kind == Kind.Block ? ReturnedExpressions(body).Any(BuildsLiteral) : BuildsLiteral(body));

    private static bool BuildsLiteral(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var expression = SkipParentheses(node);
        return expression.Kind switch
        {
            Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression => true,
            Kind.ConditionalExpression => BuildsLiteral(expression.WhenTrueSlot!) || BuildsLiteral(expression.WhenFalseSlot!),
            _ => false,
        };
    }

    // The expression that gives a value: `satisfies` passes its operand on, as parentheses do.
    private static Node SkipPassing(Node node)
    {
        while (PassesOn(node))
            node = node.Expression()!;
        return node;
    }

    private static Node ProfileOutsideParentheses(Node node)
    {
        while (node.Parent is { } outer && PassesOn(outer))
            node = outer;
        return node;
    }

    internal Type? ContextualMapResult(Node function)
    {
        if (ProfileOutsideParentheses(function).Parent is not { Kind: Kind.CallExpression } call ||
            ContextualMapper(call) != function || ContextualFreshArrayCall(call, GetTypeAtLocation(call)) is not { } array)
            return null;
        return GetTypeArguments(array)[0];
    }

    // A contextual array result can supply the mapper's result even when
    // TypeScript inferred a narrower return from the callback body.
    internal Type? ContextualMapValue(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var value = ProfileOutsideParentheses(expression);
        return value.Parent switch
        {
            { Kind: Kind.ArrowFunction } function when function.Body() == value => ContextualMapResult(function),
            { Kind: Kind.ReturnStatement } statement when FindAncestor(statement.Parent, IsFunctionLike) is { } function => ContextualMapResult(function),
            { Kind: Kind.ConditionalExpression } branch when branch.ConditionSlot != value => ContextualMapValue(branch),
            { Kind: Kind.PropertyAssignment, Parent: { Kind: Kind.ObjectLiteralExpression } obj } property
                when property.Name() is { Kind: Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral } key &&
                    ContextualMapValue(obj) is { } context => IsProfileJsonMember(context) ? context :
                        GetTypeOfPropertyOfContextualType(context, key.Text),
            { Kind: Kind.ArrayLiteralExpression } array when ContextualMapValue(array) is { } context =>
                IsProfileJsonMember(context) ? context : GetIndexTypeOfType(GetNonNullableType(context), NumberType),
            _ => null,
        };
    }

    // Re-relate only the storage built by this expression. In particular, a
    // fresh property initializer can allocate at its slot inside a fresh object.
    internal Type ProfileArrayAllocations(Node expression, Type source)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        expression = SkipPassing(expression);
        if (ContextualFreshArrayCall(expression, source) is { } array)
            return array;
        if (DestinationType(expression) is { } made)
            return IsReferenceToType(source, getGlobalPromiseType()) ? made : GetPromisedTypeOfPromise(made) ?? made;
        if (BuiltTaskStorage(expression) is { } joined)
            // Where an async function returns the task, what is related is its value.
            return IsReferenceToType(source, getGlobalPromiseType()) ? joined : GetPromisedTypeOfPromise(joined) ?? joined;
        if (expression.Kind is Kind.ArrowFunction or Kind.FunctionExpression &&
            (GetFunctionFlags(expression) & (FunctionFlags.Async | FunctionFlags.Generator)) == 0 &&
            ContextualMapResult(expression) is { } result && GetSingleCallOrConstructSignature(source) is { } signature)
        {
            // The argument is built with the destination result slot. Its actual
            // return expressions are related separately (Profiling/Detectors/ProfileRelationDetector.cs).
            var mapper = CloneSignature(signature);
            mapper.ResolvedReturnType = result;
            return GetOrCreateTypeFromSignature(mapper);
        }
        if (expression.Kind == Kind.ArrayLiteralExpression && IsArrayType(source))
        {
            var literal = source;
            if (expression.ElementsList is { Count: > 0 } elements &&
                elements.All(element => element.Kind is not (Kind.SpreadElement or Kind.OmittedExpression)))
            {
                var changed = false;
                var allocated = new List<Type>(elements.Count);
                foreach (var element in elements)
                {
                    var original = GetTypeAtLocation(element);
                    var stored = ProfileArrayAllocations(element, original);
                    allocated.Add(stored);
                    changed |= stored != original;
                }
                if (changed)
                    literal = CreateArrayLiteralType(CreateArrayTypeEx(GetUnionType(allocated), IsReadonlyArrayType(source)));
            }
            return ContextualMapValue(expression) is { } context
                ? ProfileArrayAllocation(literal, context) ?? literal : literal;
        }
        if (expression.Kind != Kind.ObjectLiteralExpression || !IsObjectLiteralType(source))
            return source;
        var replacements = new Dictionary<string, Symbol>(StringComparer.Ordinal);
        var properties = GetPropertiesOfObjectType(source);
        foreach (var property in expression.PropertiesList ?? [])
        {
            if (property.Kind == Kind.SpreadAssignment)
            {
                // A subsequent spread may replace any of the preceding initializers.
                replacements.Clear();
                continue;
            }
            if (property.Kind == Kind.MethodDeclaration && property.Symbol() is { } method && DestinationResult(property) is { } returned &&
                GetPropertyOfType(source, method.Name) is { } declared && GetSingleCallSignature(GetTypeOfSymbol(declared)) is { } called)
            {
                var built = CloneSignature(called);
                built.ResolvedReturnType = returned;
                replacements[declared.Name] = CreateSymbolWithType(declared, GetOrCreateTypeFromSignature(built));
            }
            if (property is { Kind: Kind.PropertyAssignment } && property.Symbol() is { } symbol &&
                GetPropertyOfType(source, symbol.Name) is { } member && property.Initializer() is { } initializer)
            {
                var original = GetTypeOfSymbol(member);
                var allocated = ProfileArrayAllocations(initializer, original);
                if (allocated != original)
                    replacements[member.Name] = CreateSymbolWithType(member, allocated);
            }
        }
        if (replacements.Count == 0)
            return source;
        var members = new SymbolTable();
        foreach (var property in properties)
            members.Set(property.Name, replacements.GetValueOrDefault(property.Name, property));
        var resolved = ResolveStructuredTypeMembers(source);
        var adjusted = NewAnonymousType(source.Symbol, members, [.. resolved.CallSignatures()], [.. resolved.ConstructSignatures()], [.. resolved.GetIndexInfos()]);
        adjusted.ObjectFlags |= source.ObjectFlags;
        return adjusted;
    }

    // The expressions a function body's own `return` statements return (not a nested function's).
    internal static List<Node> ReturnedExpressions(Node body)
    {
        var expressions = new List<Node>();
        Visit(body);
        return expressions;

        void Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.ReturnStatement && node.Expression() is { } expression)
                expressions.Add(expression);
            if (IsFunctionLike(node) || node.Kind is Kind.ClassDeclaration or Kind.ClassExpression)
                return;
            foreach (var child in node.Children)
                Visit(child);
        }
    }
}
