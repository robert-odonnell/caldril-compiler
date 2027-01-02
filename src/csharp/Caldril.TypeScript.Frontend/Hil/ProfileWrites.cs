using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-HIL-006(13). Check the actual write against each type of the storage.
internal sealed partial class ProfileWrites(Checker checker, int level, Func<Symbol, bool> builtin, Action<Node, string, string, ProfileRule?> rule,
    Action<Node, Node, Type> requireAnnotation)
{
    internal void Visit(Node node)
    {
        if (level == 4 && node.Kind == Kind.SpreadElement) Spread(node);
        if (node.Kind == Kind.Identifier && (node.Parent?.Kind == Kind.ShorthandPropertyAssignment ||
            IsExpressionNode(node) && !IsDeclarationNameOrImportPropertyName(node) && !IsRightSideOfQualifiedNameOrPropertyAccess(node)) &&
            checker.GetResolvedSymbol(node).ValueDeclaration is { Kind: Kind.VariableDeclaration, TypeSlot: null,
                InitializerSlot: { } initial } variable && SkipParentheses(initial) is { Kind: Kind.ArrayLiteralExpression, ElementsList.Count: 0 } &&
            variable.Symbol() is { } symbol && checker.IsAutoArray(checker.GetTypeOfSymbol(symbol)))
            Evolving(variable).Uses.Add(node);

        if (node.Kind == Kind.CallExpression && node.ArgumentsList is { Count: > 0 } given &&
            checker.GetResolvedSignatureAt(node)?.Declaration is { BodySlot: not null } called && IsFunctionLikeDeclaration(called))
        {
            fieldCalls.Add((called, node));
            if (called.Kind == Kind.FunctionDeclaration && SkipParentheses(node.ExpressionSlot!).Kind == Kind.Identifier)
            {
                var parameters = called.Parameters();
                for (var i = 0; i < Math.Min(parameters.Count, given.Count) && given[i].Kind != Kind.SpreadElement; i++)
                    if (parameters[i].DotDotDotTokenSlot == null && SkipParentheses(given[i]) is { Kind: Kind.Identifier } argument &&
                        checker.IsArrayType(Present(argument)) && Origin(argument) is { Kind: Kind.Parameter } origin)
                        forwarded.Add((parameters[i], origin, argument));
            }
        }

        if (node.Kind == Kind.CallExpression && SkipParentheses(node.ExpressionSlot!) is
            { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } method)
        {
            var name = Key(method);
            // spec: CMP-HIL-006(12). T[number] is the element of the
            // caller's array. The bound alone does not establish membership.
            if (name is "set" or "add" or "push" or "unshift" or "splice" or "fill" &&
                checker.GetResolvedSignatureAt(node) is { Declaration: { } methodDeclaration } signature &&
                methodDeclaration.Symbol() is { } member && builtin(member) && node.ArgumentsList is { } inputs)
                for (int i = 0; i < inputs.Count && inputs[i].Kind != Kind.SpreadElement; ++i)
                    ElementWrite(checker.TryGetTypeAtPosition(signature, i), inputs[i]);
            if (name is not ("push" or "unshift" or "splice" or "fill" or "sort" or "reverse" or "copyWithin")) return;
            var list = method.ExpressionSlot!;
            var typeOfList = Present(list);
            if (name is "fill" or "sort" or "reverse" or "copyWithin")
                foreach (var arm in Arms(typeOfList).Where(MixedTuple)) TupleMethod(node, arm, name);
            if (name == "push" && (typeOfList.Flags & TypeFlags.TypeParameter) != 0)
                typeOfList = checker.GetBaseConstraintOfType(typeOfList) ?? typeOfList;
            if (!checker.IsArrayOrTupleType(typeOfList) || name is "sort" or "reverse" or "copyWithin") return;
            var args = node.ArgumentsList!;
            var minimumAdded = 0;
            foreach (var item in name == "splice" ? args.Skip(2) : name == "fill" ? args.Take(1) : args)
            {
                var type = item.Kind == Kind.SpreadElement
                    ? checker.GetIterationTypesOfIterable(At(item.ExpressionSlot!), IterationUse.Spread, null).YieldType
                    : At(item);
                if (type == null) continue;
                if (name == "push" && Checker.IsTupleType(typeOfList) &&
                    typeOfList.Target() is TupleType { ElementInfos: [.., { Flags: ElementFlags.Rest }] } tuple &&
                    checker.GetTypeArguments(typeOfList).Skip(Math.Min(tuple.MinLength + minimumAdded, tuple.FixedLength))
                        .Any(slot => !checker.IsTypeAssignableTo(type, slot)))
                {
                    rule(node, "Array.push on a tuple with incompatible position types",
                        "Append a value of the rest element type or make a wider array copy.", Refusals.TupleWritePosition);
                    return;
                }
                if (item.Kind != Kind.SpreadElement) minimumAdded++;
                Store(list, item, type);
            }
        }
        if (node.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression)) return;
        var target = node;
        while (target.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression
            or Kind.SatisfiesExpression or Kind.NonNullExpression } outer) target = outer;
        if (GetAssignmentTarget(target) is not { } assignment) return;
        var owner = node.ExpressionSlot!;
        var typeOfOwner = checker.EvolvingReceiver(SkipParentheses(owner)) ?? Present(owner);
        var value = assignment is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken or
            Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken or Kind.QuestionQuestionEqualsToken }
            ? At(assignment.RightSlot!) : At(node);
        // A target in a pattern is given one part of what the pattern reads.
        var inPattern = assignment.Kind == Kind.BinaryExpression && assignment.LeftSlot != target;
        if (inPattern) value = checker.GetAssignedType(target);
        // spec: CMP-HIL-006(12). An assertion on the reference does not change the slot.
        if (SkipParentheses(target) is { Kind: Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression } asserted &&
            SelectedMembers(node, typeOfOwner).FirstOrDefault(checker.IsReadonlySymbol) is { } field && !(owner.Kind == Kind.ThisKeyword &&
                FindAncestor(node.Parent, IsFunctionLikeDeclaration)?.Kind == Kind.Constructor))
        {
            rule(asserted, $"Writing readonly member '{field.Name}' through an assertion",
                "Initialize the member in its constructor or change a writable copy.", Refusals.ProfileAssignability);
            return;
        }
        if (assignment.Kind is Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression)
        {
            value = At(assignment);
            // spec: CMP-HIL-006(15). ++ and -- store the arithmetic result, not the old literal.
            if (SelectedMembers(node, typeOfOwner).Any(member =>
                checker.GetWriteTypeOfSymbol(member) is var slot && Arms(slot).All(t =>
                    (t.Flags & (TypeFlags.NumberLiteral | TypeFlags.BigIntLiteral)) != 0) && !checker.IsTypeAssignableTo(value, slot)))
            {
                rule(node, "Updating a member outside its declared literal types",
                    "The result has to fit each of them. Test the value first and assign an allowed literal.", Refusals.KeyedWrite);
                return;
            }
        }
        var index = node.Kind == Kind.ElementAccessExpression ? node.ArgumentExpression() : null;
        var assigned = !inPattern && assignment is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken }
            ? assignment.RightSlot : null;
        if ((GenericReceiver(At(owner)) ||
            index != null && checker.IsGenericIndexType(At(index))) &&
            FindAncestor(node.Parent, IsFunctionLikeDeclaration) is { } body && !IsOwnRest(owner, body))
            genericWrites.Add(new(body, At(owner), index == null ? checker.GetStringLiteralType(node.NameSlot!.Text) : At(index),
                value, index, assigned));
        else if (Key(node) is { } nameOfField && !checker.IsArrayOrTupleType(typeOfOwner))
            RecordField(owner, new(nameOfField), value, assigned);
        if (index != null && checker.IsArrayOrTupleType(typeOfOwner))
        {
            if (assignment is { Kind: Kind.BinaryExpression, RightSlot: { } input } && assignment.LeftSlot == target)
                ElementWrite(checker.GetElementTypeOfArrayType(typeOfOwner), input);
            Store(owner, node, value);
        }
        if (node.Kind == Kind.ElementAccessExpression)
            foreach (var arm in Arms(typeOfOwner).Where(MixedTuple)) TupleWrite(node, arm, value);
        foreach (var arm in Arms(typeOfOwner))
            if (NamedWrite(node, arm, value)) return;
        if ((typeOfOwner.Flags & TypeFlags.Union) != 0)
        {
            if (index != null && Arms(At(index)).Any(k =>
                ((k.Flags & TypeFlags.NumberLike) != 0 || (k.Flags & TypeFlags.StringLiteral) != 0 &&
                    JsNumber.IsNumericLiteralName(Checker.GetPropertyNameFromType(k))) &&
                typeOfOwner.Types().All(t => checker.GetApplicableIndexInfo(t, k) != null) &&
                typeOfOwner.Types().Any(t => !checker.IsTypeAssignableTo(value, checker.GetApplicableIndexInfo(t, k)!.ValueType))))
                rule(node, $"Writing an element through the unnarrowed union '{checker.TypeToString(typeOfOwner)}'",
                    "Narrow the receiver first or write a value that fits every member.", Refusals.UnionWrite);
            else if (Key(node) is { } key)
                UnionWrite(node, typeOfOwner, key, value);
        }
    }

    // spec: CMP-HIL-006(15). A string index can select a narrower named
    // slot. Intersecting it with a writable declaration cannot remove readonly.
    private bool NamedWrite(Node site, Type owner, Type value)
    {
        if ((owner.Flags & TypeFlags.Intersection) != 0 && Key(site) is { } name &&
            owner.Types().Any(t => checker.GetPropertyOfType(t, name) is { } p && checker.IsReadonlySymbol(p)))
        {
            rule(site, $"Writing '{name}', which is readonly in one of the intersected types",
                "Make a writable copy before changing this member.", Refusals.IntersectionReadonlyWrite);
            return true;
        }
        if (site.Kind != Kind.ElementAccessExpression || checker.IsArrayOrTupleType(owner) ||
            !checker.GetIndexInfosOf(owner).Any(i => (i.KeyType.Flags & TypeFlags.String) != 0)) return false;
        var key = At(site.ArgumentExpression()!);
        foreach (var member in checker.GetPropertiesOf(owner))
        {
            if (!checker.IsTypeAssignableTo(checker.GetStringLiteralType(member.Name), key) ||
                !checker.IsReadonlySymbol(member) && checker.IsTypeAssignableTo(value, checker.GetWriteTypeOfSymbol(member))) continue;
            rule(site, $"Writing by a key that can select the protected member '{member.Name}'",
                "Use a known writable key and a value allowed by that member, or store the dictionary separately.",
                Refusals.WritableDictionaryNamedProperty);
            return true;
        }
        return false;
    }

    private Type At(Node node) => checker.GetTypeAtLocation(node);
    private Type Present(Node node) => checker.GetNonNullableType(At(node));
    private static IReadOnlyList<Type> Arms(Type type) => (type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type];

    private IEnumerable<Symbol> SelectedMembers(Node access, Type owner)
    {
        foreach (var arm in Arms(owner))
        {
            if (access.Kind == Kind.PropertyAccessExpression)
            {
                if (checker.GetPropertyOfType(arm, access.NameSlot!.Text) is { } member) yield return member;
                continue;
            }
            foreach (var key in Arms(At(access.ArgumentExpression()!)))
                if ((key.Flags & TypeFlags.StringOrNumberLiteral) != 0 &&
                    checker.GetPropertyOfType(arm, Checker.GetPropertyNameFromType(key)) is { } selected)
                    yield return selected;
        }
    }

    private string? Key(Node access)
    {
        if (access.Kind == Kind.PropertyAccessExpression) return access.NameSlot!.Text;
        var key = At(access.ArgumentExpression()!);
        return (key.Flags & TypeFlags.StringOrNumberLiteral) != 0 ? Checker.GetPropertyNameFromType(key) : null;
    }

    // Follow a local alias only while it still denotes its initializer.
    private Node? Origin(Node owner)
    {
        while (true)
        {
            var symbol = checker.GetResolvedSymbol(owner);
            if (symbol.ValueDeclaration is not { } declaration) return null;
            if (checker.IsSymbolAssigned(symbol))
                for (var flow = Checker.GetFlowNodeOfNode(owner); flow != null; flow = flow.Antecedent)
                    if ((flow.Flags & FlowFlags.Assignment) != 0 && flow.Node is { Kind: Kind.Identifier } target &&
                        checker.GetResolvedSymbol(target) == symbol)
                        return null;
            if (declaration is not { Kind: Kind.VariableDeclaration, InitializerSlot: { } init } ||
                HilBuilder.WithoutClaims(init) is not { Kind: Kind.Identifier } alias ||
                checker.GetResolvedSymbol(alias).ValueDeclaration is not { } earlier || earlier.Pos >= declaration.Pos)
                return declaration;
            owner = alias;
        }
    }

    private readonly List<(Node Parameter, Node Origin, Node Argument)> forwarded = [];
    private readonly List<(Node Parameter, Node Site, Type Value)> stores = [];

    // spec: CMP-HIL-006(12). An indexed store and a method argument
    // have the same proof obligation for the caller's element type.
    private void ElementWrite(Type? destination, Node input)
    {
        if (destination is IndexedAccessType { ObjectType: { Flags: TypeFlags.TypeParameter },
                IndexType.Flags: TypeFlags.Number } item &&
            item.ObjectType.Symbol?.Declarations is [{ Parent: { } fn }] && IsFunctionLikeDeclaration(fn) &&
            At(input) != item && !Checker.IsElementOf(input, t => t == item.ObjectType, At, checker.GetResolvedSymbol,
                s => checker.IsFixedReceiver(s) || s.ValueDeclaration?.Kind == Kind.VariableDeclaration && !checker.IsSymbolAssigned(s)))
            genericWrites.Add(new(fn, item, null, At(input), null, input));
    }

    private void Store(Node owner, Node site, Type value)
    {
        owner = HilBuilder.WithoutClaims(owner);
        if (owner.Kind != Kind.Identifier || Origin(owner) is not { } declaration) return;
        if (declaration is { Kind: Kind.VariableDeclaration, TypeSlot: null, InitializerSlot: { } literal } &&
            SkipParentheses(literal) is { Kind: Kind.ArrayLiteralExpression, ElementsList.Count: 0 })
            Evolving(declaration).Writes.Add((site, checker.GetBaseTypeOfLiteralType(value)));
        if (declaration.Kind == Kind.Parameter)
            stores.Add((declaration, site, value));
    }

    internal void Finish(IEnumerable<Node> files)
    {
        CheckFieldAliases();
        if (genericWrites.Count != 0) CheckInstantiations(files);
        CheckEvolvingArrays();
        var callers = forwarded.ToLookup(edge => edge.Parameter);
        foreach (var (parameter, site, value) in stores)
        {
            CheckOverloads(parameter, site, value);
            foreach (var edge in callers[parameter])
                CheckOverloads(edge.Origin, edge.Argument, value);
        }
    }

    // An overload can lend the body a narrower array. Reading its length or
    // writing an element accepted by every such overload preserves the promise.
    private void CheckOverloads(Node declaration, Node site, Type value)
    {
        if (declaration.Parent is not { BodySlot: not null } body ||
            body.Symbol()?.Declarations is not { Count: > 1 } declarations) return;
        var position = body.ParametersList!.IndexOf(declaration);
        if (position < 0 || declaration.DotDotDotTokenSlot != null) return;
        foreach (var overload in declarations)
        {
            if (overload.Kind != body.Kind || overload.BodySlot != null ||
                checker.GetSignatureFromDeclarationOf(overload) is not { } signature ||
                checker.TryGetTypeAtPosition(signature, position) is not { } parameter) continue;
            foreach (var list in Arms(parameter))
                if (checker.IsArrayType(list) && !checker.IsReadonlyArrayType(list) &&
                    !checker.IsTypeIdenticalTo(list, At(declaration)) &&
                    checker.GetTypeArguments(list) is [var item] && !checker.IsTypeAssignableTo(value, item))
                {
                    rule(site, $"Writing '{checker.TypeToString(value)}' into the overload's '{checker.TypeToString(list)}'",
                        "Write an element accepted by every overload or make a wider copy first.", Refusals.OverloadImplementation);
                    return;
                }
        }
    }

    // Use the narrowed receiver and each setter's input, not the union read type.
    private void UnionWrite(Node site, Type owner, string key, Type value)
    {
        var members = owner.Types().Select(t => checker.GetPropertyOfType(t, key)).ToList();
        if (members.Contains(null)) return;
        var slots = members.Select(m => checker.GetWriteTypeOfSymbol(m!)).ToList();
        if (slots.All(t => checker.IsTypeIdenticalTo(t, slots[0])) || slots.All(t => checker.IsTypeAssignableTo(value, t))) return;
        rule(site, $"Writing member '{key}' through the unnarrowed union '{checker.TypeToString(owner)}'",
            "Narrow the receiver first or write a value that fits every member.", Refusals.UnionWrite);
    }

    private sealed class EvolvingArray
    {
        internal List<Node> Uses { get; } = [];
        internal List<(Node Site, Type Value)> Writes { get; } = [];
    }

    private readonly Dictionary<Node, EvolvingArray> arrays = [];
    private EvolvingArray Evolving(Node variable) =>
        arrays.TryGetValue(variable, out var known) ? known : arrays[variable] = new();

    // An alias keeps the element type at the point it was made. A write in a
    // closure does not contribute to the enclosing function's evolving type.
    private void CheckEvolvingArrays()
    {
        foreach (var (variable, array) in arrays)
        {
            if (array.Writes.Count == 0) continue;
            var function = FindAncestor(variable, IsFunctionLikeDeclaration);
            bool Captured(Node use) => FindAncestor(use, IsFunctionLikeDeclaration) != function;
            var captured = array.Writes.Where(w => Captured(w.Site)).ToList();
            var local = array.Writes.Where(w => !Captured(w.Site)).Select(w => w.Value).ToList();
            if (captured.Count != 0 && local.Count != 0 && checker.GetUnionType(local) is var localType &&
                captured.Any(w => !checker.IsTypeAssignableTo(w.Value, localType)))
            {
                RequireAnnotation(variable.NameSlot!);
                continue;
            }
            foreach (var use in array.Uses)
            {
                if (!checker.IsArrayType(At(use)) || checker.GetTypeArguments(At(use)) is not [var item] ||
                    array.Writes.All(w => checker.IsTypeAssignableTo(w.Value, item))) continue;
                if (!Captured(use) && captured.All(w => checker.IsTypeAssignableTo(w.Value, item)) &&
                    !Kept(use, [])) continue;
                RequireAnnotation(use);
                break;
            }

            void RequireAnnotation(Node site)
            {
                // Include writes through aliases. Only the original binding gets
                // the annotation, even if the incompatible write was captured.
                var item = checker.GetUnionType([.. array.Writes.Select(w => w.Value)]);
                requireAnnotation(variable.NameSlot!, site, checker.CreateArrayType(item));
            }
        }
    }

    // spec: CMP-HIL-006(13). A tuple's element union loses the type of each position.
    private bool MixedTuple(Type type) => Checker.IsTupleType(type) && checker.GetTypeArguments(type) is { Count: > 1 } slots &&
        slots.Skip(1).Any(slot => !checker.IsTypeIdenticalTo(slot, slots[0]));

    private void TupleWrite(Node access, Type tuple, Type value)
    {
        var key = At(access.ArgumentExpression()!);
        if (Arms(key).All(t => (t.Flags & TypeFlags.StringOrNumberLiteral) != 0) ||
            checker.GetTypeArguments(tuple).All(slot => checker.IsTypeAssignableTo(value, slot))) return;
        rule(access, "Writing through an index that can select incompatible tuple positions",
            "Write a known position such as t[0], or use an array with one element type.", Refusals.TupleWritePosition);
    }

    private void TupleMethod(Node call, Type tuple, string method)
    {
        var slots = checker.GetTypeArguments(tuple);
        var args = call.ArgumentsList!;
        // For fixed tuples the literal bounds can prove that only compatible
        // positions are touched. Missing bounds have their array defaults.
        if (method == "fill" && args.Count > 0 && slots.All(t => checker.IsTypeAssignableTo(At(args[0]), t))) return;
        if (tuple.Target() is TupleType { CombinedFlags: ElementFlags.Required })
        {
            if (method == "reverse" && slots.SequenceEqual(slots.Reverse())) return;
            if (method == "fill" && args.Count > 0 && Index(1, 0) is int start && Index(2, slots.Count) is int end &&
                slots.Skip(start).Take(end - start).All(t => checker.IsTypeAssignableTo(At(args[0]), t))) return;
            if (method == "copyWithin" && Index(0, 0) is int dest && Index(1, 0) is int source && Index(2, slots.Count) is int limit &&
                slots.Skip(source).Take(limit - source).Zip(slots.Skip(dest)).All(pair => checker.IsTypeIdenticalTo(pair.First, pair.Second))) return;
        }
        rule(call, $"Array.{method} on a tuple with incompatible position types",
            method switch
            {
                "reverse" => "Use toReversed() to make a copy.",
                "sort" => "Use toSorted() to make a copy.",
                _ => "Write each position separately or make an array copy with [...tuple].",
            }, Refusals.TupleWritePosition);

        int? Index(int at, int fallback)
        {
            if (at >= args.Count) return fallback;
            if (At(args[at]) is not LiteralType { Value: double index } || !double.IsInteger(index)) return null;
            return (int)Math.Clamp(index < 0 ? slots.Count + index : index, 0, slots.Count);
        }
    }

    // spec: CMP-HIL-006(13). At level 4 a spread has to meet the same check
    // as passing an unchecked element to the destination directly.
    private void Spread(Node spread)
    {
        var parent = spread.Parent!;
        var source = At(spread.ExpressionSlot!);
        if ((source.Flags & TypeFlags.Any) == 0 && !Arms(source).Any(arm =>
            checker.IsArrayType(arm) && checker.GetTypeArguments(arm) is [var element] && (element.Flags & TypeFlags.Any) != 0)) return;
        var target = parent.Kind switch
        {
            Kind.CallExpression or Kind.NewExpression when checker.GetResolvedSignatureAt(parent) is { } signature =>
                checker.TryGetTypeAtPosition(signature, parent.ArgumentsList!.IndexOf(spread)),
            Kind.ArrayLiteralExpression when !IsAssignmentTarget(parent) => checker.GetContextualTypeOf(spread),
            _ => null,
        };
        if (target != null && (target.Flags & TypeFlags.AnyOrUnknown) == 0)
            rule(spread, $"Spreading unchecked elements into '{checker.TypeToString(target)}'",
                "Check each element first and spread a typed copy.", null);
    }
}
