using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // ---- giving values -----------------------------------------------------------------------

    private Operand Assign(Node node, Node target, Node source)
    {
        target = SkipParentheses(target);
        if (target.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression)
        {
            var whole = Value(source);
            TakeApart(target, whole, TypeAt(source));
            return whole;
        }
        return Put(target, _ => Placed(source, Value(source), TypeAt(target)), node);
    }

    // `x += v`: the old value is read, then the new one is worked out, then it is written.
    private Operand Change(Node target, Func<Operand, Operand> next, Node node)
    {
        return Put(SkipParentheses(target), read => next(read()), node);
    }

    private Operand Put(Node target, Func<Func<Operand>, Operand> next, Node node)
    {
        if (Held(target, node) is not var (read, write))
            return Unsupported(node, $"{Op.Invalid}it assigns to {NoPlace(target)}");
        var value = next(read);
        write(value);
        return value;
    }

    // Where a value is to go. The object and the key are worked out here, once, however often the place is read or written.
    // spec: CMP-HIL-012(2)
    private (Func<Operand> Read, Action<Operand> Write)? Held(Node target, Node node)
    {
        var written = target;
        target = WithoutClaims(target);
        // Resolve the reference before the right side, even if it deletes the property.
        if (target.Kind == Kind.Identifier && (InWith(target) ||
            !function.IsStrict && Holder(target) is { } holder && visible.Contains(holder)))
        {
            var variable = SymbolOf(target) is { } found ? VariableOf(found) : null;
            if (variable != null) Use(variable);
            var binding = Emit(new Op(OpKind.Global)
            {
                Detail = "binding", Name = target.Text, Variable = variable, At = At(target),
            }, new("binding", Kinds.Unknown));
            return (() => Claims(written, target, Emit(new Op(variable == null ? OpKind.Global : OpKind.Load)
            {
                Variable = variable, Name = target.Text, Held = binding, At = At(target),
            }, T(TypeAt(target)))), value =>
            {
                if (variable == null || IsFixed(target))
                    Emit(new Op(OpKind.Write) { Held = binding, Operands = [Operand.Globals, value], Name = target.Text,
                        Detail = IsFixed(target) ? "fixed" : "name", IsOpen = true, At = At(node) });
                else
                    Store(variable, value, node, binding);
            });
        }
        if (target.Kind == Kind.Identifier || IsQualified(target))
            return (() => Claims(written, target, Value(target)), value =>
            {
                if (IsFixed(target))
                    Emit(new Op(OpKind.Write) { Operands = [Operand.Globals, value], Name = SourceText(target), Detail = "fixed", At = At(node) });
                else if (NamedBinding(target) is { } symbol && VariableOf(symbol) is { } variable)
                    Store(variable, value, node);
                else
                    Emit(new Op(OpKind.Write) { Operands = [Operand.Globals, value], Name = SourceText(target), Detail = "name", IsOpen = true, At = At(node) });
            });
        if (target.Kind == Kind.PropertyAccessExpression || target.Kind == Kind.ElementAccessExpression && IsNamedMember(target, Kind.SetAccessor))
        {
            var owner = Receiver(target.ExpressionSlot!);
            var (name, symbol) = NamedMember(target);
            if (target.Kind == Kind.ElementAccessExpression && !IsSilent(target.ArgumentExpression()!) && !IsQualifiedName(target.ArgumentExpression()!)) Value(target.ArgumentExpression()!);
            var setters = symbol is null ? [] : Accessors(symbol, Kind.SetAccessor);
            var isSuper = target.ExpressionSlot!.Kind == Kind.SuperKeyword;
            return (() => Claims(written, target, ReadMember(target, owner)), value =>
            {
                if (setters.Count > 0)
                    Emit(new Op(OpKind.WriteAccessor) { Operands = [owner, value], Name = name, Class = target.NameSlot is { } said ? PrivateTo(said) : null, Detail = isSuper ? "super" : null, Relies = Relies.DeclaredMember, Target = new Target.OneOf(name, isSuper ? [.. setters.Select(FunctionOf)] : Same(setters.SelectMany(WithOverrides), WithOverrides(setters[0]))), At = At(node) });
                else
                    Emit(HostMember(new Op(OpKind.Write) { Operands = [owner, value], Name = name, Class = target.NameSlot is { } said ? PrivateTo(said) : null, IsOpen = T(TypeAt(target.ExpressionSlot!)).Kinds.HasFlag(Kinds.Any), Detail = OnSuper(target) ?? OnPrototype(target) ?? (symbol is not null && IsMethod(symbol) ? "method" : null), Relies = name == "length" ? KeepsItems(target, checker.GetNonNullableType(TypeAt(target.ExpressionSlot!)), node is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } ? node.RightSlot : null) : Relies.None, At = At(node) }, symbol));
                tests[SourceText(target)] = past;
            });
        }
        if (target.Kind == Kind.ElementAccessExpression)
        {
            var (owner, key) = (Receiver(target.ExpressionSlot!), Value(target.ArgumentExpression()!));
            // A key conversion can change the home object's prototype.
            var parent = OnSuper(target) == null ? null : Emit(new Op(OpKind.Global)
            {
                Name = "super", Detail = "base", At = At(target),
            }, new("prototype", Kinds.Object | Kinds.Null));
            // The key is made a text when it is first used, and once: `o[k] += 1` reads and writes by the same text.
            return (() => Claims(written, target, ReadElement(target, owner, key = AsKey(key, target.ArgumentExpression()!, owner), parent)), value =>
            {
                var list = checker.GetNonNullableType(TypeAt(target.ExpressionSlot!));
                var write = new Op(OpKind.WriteAt) { Operands = [owner, key, value], Held = parent, Detail = OnSuper(target) ?? OnPrototype(target) ?? MembersApart(target), IsOpen = T(TypeAt(target.ExpressionSlot!)).Kinds.HasFlag(Kinds.Any), Relies = LeavesNoneOut(target, list), At = At(node) };
                CheckViewIndex(write, target, list);
                Emit(write);
                tests[SourceText(target)] = past;
            });
        }
        return null;
    }

    // spec: CMP-HIL-006(15). `this.listeners[k]`, where the object has the keys of T and members of its own:
    // no T fits its type, so it is no object that the caller gave as a T. A link reads this, for it has no
    // types of the function's body. Without the word the object can be a T, whatever the type is named.
    private string? MembersApart(Node target)
    {
        var key = TypeAt(target.ArgumentExpression()!);
        if (key is Checking.TypeParameter) key = checker.GetConstraintOfType(key);
        return key is Checking.IndexType { TargetType: Checking.TypeParameter whole } && !checker.IsTypeAssignableTo(whole, TypeAt(target.ExpressionSlot!))
            ? "apart" : null;
    }

    private static string? OnPrototype(Node target) => SkipParentheses(target.ExpressionSlot!) is { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "prototype" } ? "prototype" : null;

    // What stands where a variable or a member has to be.
    private static string NoPlace(Node target) => WithoutClaims(target).Kind switch
    {
        Kind.CallExpression => "a call", Kind.NumericLiteral or Kind.StringLiteral => "a literal", Kind.ExpressionWithTypeArguments => "a function with type arguments", var other => other.ToString(),
    };

    // `a ??= b`: b is worked out and stored only where a does not do.
    private Operand.Temp AssignWhere(Node node, Node target, Node source, Kind by)
    {
        target = SkipParentheses(target);
        if (Held(target, node) is not var (read, write))
            return Unsupported(node, $"{Op.Invalid}it assigns to {NoPlace(target)}");
        testing++;
        var held = read();
        var test = by == Kind.QuestionQuestionEqualsToken ? AbsentOf(held, node) : AsTruth(held, target);
        testing--;
        Operand Stored()
        {
            var value = Placed(source, Value(source), TypeAt(target));
            write(value);
            return value;
        }
        return by == Kind.BarBarEqualsToken ? Choose(test, () => held, Stored, T(TypeAt(node)), node) : Choose(test, Stored, () => held, T(TypeAt(node)), node);
    }

    // ---- patterns ----------------------------------------------------------------------------

    // `const { a, b: [c], ...rest } = value`
    private void Bind(Node name, Operand value, Type type, TypeRef? bindingType = null)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (name.Kind == Kind.Identifier)
        {
            if (name.Parent?.Symbol() is { } symbol && VariableOf(Inside(Declared(symbol), name), bindingType) is { } variable)
            {
                // spec: CMP-HIL-006(17). A var in a pattern or a loop head is declared too: the ban has to see it.
                DeclareLocal(variable, name);
                if (variable.Kind == VariableKind.Const && GetRootDeclaration(name.Parent) is
                    { Kind: Kind.VariableDeclaration, TypeSlot: null, InitializerSlot: not null })
                    variable.IsInferred = true;
                Store(variable, value, name);
            }
            return;
        }
        var elements = name.ElementsList ?? [];
        if (name.Kind == Kind.ObjectBindingPattern)
        {
            List<(string? Name, Operand? Key)> taken = [];
            There(value, elements is [{ DotDotDotTokenSlot: null } first, ..] && (first.PropertyNameSlot ?? first.NameSlot!).Kind != Kind.ComputedPropertyName, name);
            foreach (var element in elements)
            {
                if (element.DotDotDotTokenSlot is not null)
                {
                    Bind(element.NameSlot!, RestOf(value, taken, element, TypeAt(element.NameSlot!)), TypeAt(element.NameSlot!));
                    continue;
                }
                var key = KeyOf(element.PropertyNameSlot ?? element.NameSlot!);
                if (elements[^1].DotDotDotTokenSlot != null && IsExcludedEntry(element, key.Name, type))
                {
                    // Keep both the key evaluation and the read. Nothing
                    // consumes the value or relies on its presence.
                    taken.Add(key);
                    var ignored = Emit(key.Name is { } field
                        ? new Op(OpKind.Read) { Operands = [value], Name = field, At = At(element) }
                        : new Op(OpKind.ReadAt) { Operands = [value, key.Key!], At = At(element) }, SkippedItem);
                    Bind(element.NameSlot!, ignored, TypeAt(element.NameSlot!), SkippedItem);
                    continue;
                }
                Operand part = Member(value, key, element.NameSlot!, element, taken, type);
                if (element.InitializerSlot is { } initial)
                    part = Default(part, initial, T(TypeAt(element.NameSlot!)));
                Bind(element.NameSlot!, part, TypeAt(element.NameSlot!));
            }
            return;
        }
        Take(value, elements, name, items =>
        {
            foreach (var (element, at) in elements.Select(static (element, at) => (element, at)))
            {
                if (element.NameSlot is null)
                {
                    Emit(new Op(OpKind.ReadAt) { Operands = [items, new Operand.Constant($"{at}", Kinds.Number)], At = At(element) }, SkippedItem);
                    continue;
                }
                var wanted = TypeAt(element.NameSlot);
                var check = element.DotDotDotTokenSlot == null && element.InitializerSlot == null
                    ? Fewer(element.NameSlot, element.Parent!.Parent is { Kind: Kind.VariableDeclaration, InitializerSlot: { } from } ? from : null, type, at)
                    : Relies.None;
                var absent = check.HasFlag(Relies.InRange) && OnlyTested(element);
                if (absent) check &= ~Relies.InRange;
                Operand part = PatternItem(items, type, at, element, element.DotDotDotTokenSlot != null,
                    element.InitializerSlot != null, wanted, check, absent);
                if (element.InitializerSlot is { } initial)
                    part = Default(part, initial, T(TypeAt(element.NameSlot)));
                Bind(element.NameSlot, part, TypeAt(element.NameSlot));
            }
        });
    }

    // spec: CMP-HIL-005(3). A local that only excludes a dictionary
    // entry from a rest does not promise a value of the entry type.
    private bool IsExcludedEntry(Node element, string? key, Type type)
    {
        if (element is not { NameSlot.Kind: Kind.Identifier, InitializerSlot: null } ||
            element.Symbol() is not { } binding || GetRootDeclaration(element) is not
                { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.VariableStatement } statement } root ||
            (GetCombinedNodeFlags(root) & NodeFlags.BlockScoped) == 0 || HasSyntacticModifier(statement, ModifierFlags.Export))
            return false;
        var symbol = Declared(binding);
        if (usedBindings.Contains(symbol) || captured.Contains(symbol)) return false;
        type = checker.GetNonNullableType(type);
        return (key == null || checker.GetPropertyOfType(type, key) == null) &&
            checker.GetIndexInfosOf(type).Any(index => (index.KeyType.Flags & TypeFlags.String) != 0);
    }

    // spec: CMP-HIL-005(1). `const [flag] = list` is `const flag = list[0]`:
    // where every use tests the name, the item can be missing.
    private bool OnlyTested(Node element)
    {
        if (element is not { NameSlot: { Kind: Kind.Identifier } name } || element.Symbol() is not { } binding ||
            GetRootDeclaration(element) is not { Kind: Kind.VariableDeclaration } root ||
            (GetCombinedNodeFlags(root) & NodeFlags.Const) == 0) return false;
        var symbol = Declared(binding);
        return !changed.Contains(symbol) && !captured.Contains(symbol) && UsesOf(symbol, root, name.Text) is { } uses &&
            uses.TrueForAll(use => DealsWithAbsence(use, 1) ||
                Before(use, (test, isTrue) => ShowsPresent(test, isTrue, name.Text), isConstant: true, root) is not null);
    }

    // A list can have fewer items than a pattern names. A tuple has its own, and one with a default is given that.
    private Relies Fewer(Node into, Node? made, Type list, int at) => T(list).IsOpen || !SaysItIsThere(TypeAt(into)) || Has(checker.GetNonNullableType(list), at.ToString(System.Globalization.CultureInfo.InvariantCulture)) || made is not null && LengthOf(made) > at ? Relies.None : Relies.InRange;

    // Takes the items of a list for a pattern, and leaves the rest.
    // spec: TS-PATTERN-017(4). An elision advances the iterator
    // without requiring a particular type for the discarded value.
    private static readonly TypeRef SkippedItem = new("any", Kinds.Any) { Shape = new(() => Caldril.Shapes.Ty.Unknown) };

    private void Take(Operand value, List<Node> elements, Node at, Action<Operand.Temp> take)
    {
        var hasRest = elements.Count > 0 && (elements[^1].DotDotDotTokenSlot is not null || elements[^1].Kind == Kind.SpreadElement);
        var items = new Operand.Temp(++temps, new("items", Kinds.Array));
        var body = In("body", () => take(items));
        Emit(new Op(OpKind.Items) { Operands = [value], Name = hasRest ? "all" : $"first {elements.Count}", Item = items, Regions = [body], Relies = Relies.DeclaredMember, At = At(at) });
    }

    // A pattern of an object throws where there is none, before it does anything else. Reading a member does that by itself.
    private void There(Operand value, bool isRead, Node at)
    {
        if (!isRead) Emit(new Op(OpKind.Unary) { Name = "there", Operands = [value], At = At(at) }, value.TypeOf);
    }

    private Operand.Temp Member(Operand owner, (string? Name, Operand? Key) member, Node name, Node at, List<(string? Name, Operand? Key)> taken, Type from)
    {
        taken.Add(member);
        // spec: TS-PATTERN-010(6). A shorthand assignment keeps
        // the default in a different slot from a binding pattern.
        var required = at.InitializerSlot is null && at.ObjectAssignmentInitializerSlot is null;
        if (member.Name is { } known)
        {
            var symbol = checker.GetPropertyOfType(checker.GetNonNullableType(from), known);
            if (symbol is not null && ReadAccessor(symbol, owner, known, at, T(TypeAt(name)), isSuper: false) is { } ran)
                return ran;
            var wanted = TypeAt(name);
            var assigned = at.Kind == Kind.PropertyAssignment ? at.InitializerSlot : null;
            var snapshot = assigned != null ? TypeAt(assigned) : wanted;
            if (symbol != null && PatternCheck(checker.GetTypeOfSymbol(symbol), snapshot, at) &&
                (required || assigned is { Kind: Kind.Identifier } ||
                    !checker.IsTypeAssignableTo(checker.UndefinedType, checker.GetTypeOfSymbol(symbol))))
                return PatternRead(OpKind.Read, [owner], known, checker.GetTypeOfSymbol(symbol), snapshot, at);
            var read = new Op(OpKind.Read) { Operands = [owner], Name = known, IsOpen = owner.TypeOf.Kinds.HasFlag(Kinds.Any), Relies = symbol is null && !owner.TypeOf.IsOpen && required && SaysItIsThere(TypeAt(name)) ? Relies.KeyPresent : symbol is not null && IsMethod(symbol) && NeedsObject(symbol) ? Relies.HasObject : Relies.None, At = At(at) };
            if (symbol != null) Project?.HostProperty(read, symbol);
            return Emit(read,
                // spec: CMP-HIL-005(4). The default narrows the binding after the method read.
                !required && symbol != null && IsMethod(symbol) && (symbol.Flags & SymbolFlags.Optional) != 0
                    ? T(checker.GetTypeOfSymbol(symbol)) : T(wanted));
        }
        var isThere = (at.PropertyNameSlot ?? at.NameSlot) is not { } key || (MemberName(key) is { } said ? checker.GetPropertyOfType(checker.GetNonNullableType(from), said) is not null : checker.GetIndexInfosOf(checker.GetNonNullableType(from)).Count == 0);
        return Emit(new Op(OpKind.ReadAt) { Operands = [owner, member.Key!], Relies = !isThere && !owner.TypeOf.IsOpen && required && SaysItIsThere(TypeAt(name)) ? Relies.KeyPresent : Relies.None, At = At(at) }, T(TypeAt(name)));
    }

    // spec: CMP-HIL-005(3). Destructuring takes a snapshot. A preceding
    // call can have changed the field even though its carrier is unchanged.
    private bool PatternCheck(Type declared, Type wanted, Node site) =>
        declared != wanted && ArmsOf(wanted).All(t => (t.Flags & TypeFlags.Literal) != 0) &&
        !checker.IsTypeAssignableTo(declared, wanted) && checker.IsTypeAssignableTo(wanted, declared) &&
        !ObservesCopy(site, declared);

    private Operand.Temp PatternItem(Operand items, Type source, int index, Node element, bool rest, bool hasDefault,
        Type wanted, Relies check, bool absent = false)
    {
        var key = new Operand.Constant(rest ? $"{index}..." : $"{index}", Kinds.Number);
        if (!rest && !absent && check == Relies.None && (wanted.Flags & (TypeFlags.Literal | TypeFlags.Union)) != 0 &&
            checker.GetTypeOfDestructuredArrayElement(source, index) is var declared && PatternCheck(declared, wanted, element) &&
            (!hasDefault || Has(source, $"{index}") && !checker.IsTypeAssignableTo(checker.UndefinedType, declared)))
            return PatternRead(OpKind.ReadAt, [items, key], null, declared, wanted, element);
        return Emit(new Op(OpKind.ReadAt) { Operands = [items, key], Relies = check, Detail = absent ? OrAbsent : null, At = At(element) }, T(wanted));
    }

    private Operand.Temp PatternRead(OpKind kind, List<Operand> operands, string? name, Type declared, Type wanted, Node site)
    {
        var read = new Op(kind) { Operands = operands, Name = name, From = T(declared), CheckLiteral = true, Relies = Relies.Unchanged, At = At(site) };
        var result = Emit(read, T(wanted));
        var source = site.Parent?.Parent;
        var receiver = source?.Kind == Kind.VariableDeclaration ? source.InitializerSlot : source?.RightSlot;
        var path = receiver == null || name == null ? null : SourceText(receiver) + "." + name;
        facts.Add((read, past, path == null ? null : tests.GetValueOrDefault(path), [name ?? "[]"], []));
        return result;
    }

    // One place of `[a, o.b = 1] = value`. What the place is part of is worked out before the value is taken, and the
    // value it has where there is none after.
    private void BindAssigned(Node target, Func<Operand> take, Type type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        target = SkipParentheses(target);
        Node? initial = null;
        if (target is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken })
            (target, initial) = (SkipParentheses(target.LeftSlot!), target.RightSlot!);
        var isPattern = target.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression;
        var place = isPattern ? null : Held(target, target);
        var value = take();
        if (!isPattern) CheckPatternView(target, type);
        if (initial is not null)
            value = Default(value, initial, T(TypeAt(target)));
        if (isPattern)
            TakeApart(target, value, initial is null ? type : TypeAt(target));
        else if (place is var (_, write))
            write(value);
        else
            Unsupported(target, $"{Op.Invalid}it assigns to {NoPlace(target)}");
    }

    // spec: CMP-HIL-006(12). A pattern default supplies only the absent
    // case. The element in a shared source still enters the writable slot.
    private void CheckPatternView(Node target, Type source)
    {
        if (Project is not { IsRuntimeLibrary: false } project ||
            target.Kind is not (Kind.ElementAccessExpression or Kind.PropertyAccessExpression or Kind.Identifier) ||
            (source.Flags & (TypeFlags.Object | TypeFlags.Union)) == 0) return;
        var place = TypeAt(target);
        if (source == place || (place.Flags & (TypeFlags.Object | TypeFlags.Union)) == 0) return;
        foreach (var item in ArmsOf(source))
        {
            if ((item.Flags & TypeFlags.Object) == 0 || item == place || !checker.IsTypeAssignableTo(item, place) ||
                item.Symbol?.Declarations is [{ Kind: Kind.ObjectLiteralExpression } literal] &&
                literal.Parent?.Kind is Kind.ArrayLiteralExpression or Kind.PropertyAssignment &&
                FindAncestor(literal, n => n.Kind == Kind.BinaryExpression) is { } assignment &&
                FindAncestor(target, n => n == assignment) != null && Owned(literal) == Caldril.Shapes.Ownership.Whole) continue;
            var accepted = ArmsOf(place).Where(t => checker.IsTypeAssignableTo(item, t)).ToArray();
            var destination = accepted is [var only] ? only : place;
            if (shapes.Doubt(item, destination, Caldril.Shapes.Ownership.Shared, static () => false) is not var (reason, path)) continue;
            // A named record viewed through a dictionary admits writes
            // outside the type of its original fields.
            if (reason != HilShapes.IsWrittenSo && checker.GetIndexInfosOf(destination).Any(index =>
                !index.IsReadonly && (index.KeyType.Flags & TypeFlags.String) != 0 &&
                checker.GetPropertiesOf(item).Any(member => !checker.IsTypeAssignableTo(index.ValueType, checker.GetWriteTypeOfSymbol(member)))))
                reason = HilShapes.CanWrite;
            project.ImplicitViews.Add(new(OpKind.View) { From = T(item), Name = T(place).Text, Detail = reason,
                Path = path, Relies = Relies.ViewHolds, At = At(target) });
        }
    }

    // `[a, o.b] = value`, `({ a, b: [c] } = value)`
    private void TakeApart(Node pattern, Operand value, Type type)
    {
        if (pattern.Kind == Kind.ObjectLiteralExpression)
        {
            List<(string? Name, Operand? Key)> taken = [];
            There(value, pattern.PropertiesList is [{ Kind: Kind.ShorthandPropertyAssignment } or { Kind: Kind.PropertyAssignment, NameSlot.Kind: not Kind.ComputedPropertyName, InitializerSlot.Kind: Kind.Identifier }, ..], pattern);
            foreach (var property in pattern.PropertiesList ?? [])
                if (property.Kind == Kind.SpreadAssignment)
                    BindAssigned(property.ExpressionSlot!, () => RestOf(value, taken, property, TypeAt(property.ExpressionSlot!)), TypeAt(property.ExpressionSlot!));
                else if (property.Kind == Kind.ShorthandPropertyAssignment)
                {
                    CheckPatternView(property.NameSlot!, checker.GetTypeOfDestructuredProperty(type, property.NameSlot!));
                    Put(property.NameSlot!, _ =>
                    {
                        var part = Member(value, KeyOf(property.NameSlot!), property.NameSlot!, property, taken, type);
                        return property.ObjectAssignmentInitializerSlot is { } missing
                            ? Default(part, missing, T(TypeAt(property.NameSlot!))) : part;
                    }, property);
                }
                else if (property.InitializerSlot is null)
                    Unsupported(property, Op.Invalid + "a method or an accessor in a pattern");
                else
                {
                    var key = KeyOf(property.NameSlot!);
                    BindAssigned(property.InitializerSlot, () => Member(value, key, property.NameSlot!, property, taken, type),
                        checker.GetTypeOfDestructuredProperty(type, property.NameSlot!));
                }
            return;
        }
        var elements = pattern.ElementsList ?? [];
        Take(value, elements, pattern, items =>
        {
            foreach (var (element, at) in elements.Select(static (element, at) => (element, at)))
                if (element.Kind == Kind.OmittedExpression)
                    Emit(new Op(OpKind.ReadAt) { Operands = [items, new Operand.Constant($"{at}", Kinds.Number)], At = At(element) }, SkippedItem);
                else
                {
                    var rest = element.Kind == Kind.SpreadElement;
                    var into = rest ? element.ExpressionSlot! : element;
                    var hasDefault = into.Kind == Kind.BinaryExpression;
                    var check = rest || hasDefault ? Relies.None :
                        Fewer(into, pattern.Parent is { Kind: Kind.BinaryExpression, RightSlot: { } from } ? from : null, type, at);
                    // spec: TS-PATTERN-017(4). A nested pattern receives
                    // the original item and opens its own iterator. The
                    // destinations do not convert that item into an array.
                    var item = rest ? TypeAt(into) : checker.GetTypeOfDestructuredArrayElement(type, at);
                    var wanted = into.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression ? item : TypeAt(into);
                    BindAssigned(into, () => PatternItem(items, type, at, element, rest, hasDefault, wanted, check), item);
                }
        });
    }

    // ---- statements --------------------------------------------------------------------------

    private void Statements(IReadOnlyList<Node> statements)
    {
        Scoped(statements.FirstOrDefault(static one => one is { Kind: Kind.VariableStatement, DeclarationListSlot: { } list } && IsUsing(list)), () =>
        {
            Declared(statements);
            foreach (var statement in statements)
                Statement(statement);
        });
    }

    private static bool IsUsing(Node list) => (list.Flags & NodeFlags.BlockScoped) is NodeFlags.Using or NodeFlags.AwaitUsing;

    // A block in which something is held by `using`.
    private void Scoped(Node? held, Action body)
    {
        if (held is null) body();
        else Emit(new Op(OpKind.Scope) { Regions = [In("body", body)], At = At(held) });
    }

    private void Hold(Node list, Variable variable, Node at)
    {
        if (IsUsing(list)) Emit(new Op(OpKind.Using) { Variable = variable, Detail = (list.Flags & NodeFlags.BlockScoped) == NodeFlags.AwaitUsing ? "await" : null, At = At(at) });
    }

    // A function is there from the start of its block, and so is a variable that it is the first value of. Those at the top of
    // a file are there before that, and have no step.
    private void Declared(IEnumerable<Node> statements)
    {
        foreach (var declared in statements.Where(static one => one is { Kind: Kind.FunctionDeclaration, BodySlot: not null }))
        {
            var variable = declared.Symbol() is { } symbol && changed.Contains(Declared(symbol)) ? VariableOf(Declared(symbol)) : null;
            if (variable is null && declared.Parent!.Kind is Kind.SourceFile or Kind.ModuleBlock) continue;
            Emit(new Op(OpKind.Function) { Function = FunctionOf(declared), At = At(declared) });
            if (variable is not null) Store(variable, new Operand.Code(FunctionOf(declared)), declared);
        }
    }

    // Would a var of the same name here conflict with a lexical declaration?
    private static bool CanPublish(Node node)
    {
        var name = node.NameSlot!.Text;
        for (var at = node.Parent; at != null; at = at.Parent)
            if (at.Locals()?.Get(name) is { } local && (local.Flags & (SymbolFlags.BlockScopedVariable | SymbolFlags.Class)) != 0 &&
                at is not { Kind: Kind.CatchClause, VariableDeclarationSlot.NameSlot.Kind: Kind.Identifier }) return false;
        return true;
    }

    private void Statement(Node node)
    {
        cancellation.ThrowIfCancellationRequested();
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool completion = script != null && function.Kind == FunctionKind.Module;
        if (completion && node.Kind is Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement or Kind.ForStatement
            or Kind.ForInStatement or Kind.ForOfStatement or Kind.SwitchStatement or Kind.TryStatement or Kind.WithStatement)
            Emit(new Op(OpKind.Give) { Detail = "statement", Operands = [Operand.Undefined], At = At(node) });
        switch (node.Kind)
        {
            case Kind.VariableStatement:
                if (!HasSyntacticModifier(node, ModifierFlags.Ambient)) Variables(node.DeclarationListSlot!);
                break;
            case Kind.VariableDeclarationList: Variables(node); break;
            case Kind.ExpressionStatement:
                if (completion) Emit(new Op(OpKind.Give) { Detail = "statement", Operands = [Value(node.ExpressionSlot!)], At = At(node) });
                else Dropped(node.ExpressionSlot!);
                if (node == super) filled!();
                break;
            case Kind.Block:
                Scoped(visible.Contains(node) || completion ? node : null, () => Statements(node.Statements()));
                break;
            case Kind.IfStatement:
                var test = Condition(node.ExpressionSlot!);
                Region Then() => In("then", () => Statement(node.StatementSlot!));
                var sides = node.ElseStatementSlot is { } other ? Paths(false, Then, () => In("else", () => Statement(other))) : Paths(true, Then);
                Emit(new Op(OpKind.If) { Operands = [test], Regions = sides, At = At(node) });
                break;
            case Kind.WhileStatement: Loop(node, null, () => Condition(node.ExpressionSlot!), null, testFirst: true); break;
            case Kind.DoStatement: Loop(node, null, () => Condition(node.ExpressionSlot!), null, testFirst: false); break;
            case Kind.ForStatement:
                Scoped(node.InitializerSlot is { Kind: Kind.VariableDeclarationList } held && IsUsing(held) ? held : null, () =>
                {
                    if (node.InitializerSlot is { } first)
                        if (first.Kind == Kind.VariableDeclarationList) Variables(first);
                        else Value(first);
                    Loop(node, null, node.ConditionSlot is { } condition ? () => Condition(condition) : null, node.IncrementorSlot is { } step ? () => Value(step) : null, testFirst: true);
                });
                break;
            case Kind.ForOfStatement or Kind.ForInStatement: ForEach(node); break;
            case Kind.ReturnStatement:
                var around = FindAncestor(node, static at => IsFunctionLikeDeclaration(at));
                var value = node.ExpressionSlot is { } returned ? Placed(returned, Value(returned), around is null ? null : ReturnTypeOf(around)) : null;
                Emit(new Op(OpKind.Return) { Operands = value is null ? [] : [value], At = At(node) });
                break;
            case Kind.ThrowStatement: Emit(new Op(OpKind.Throw) { Operands = [Value(node.ExpressionSlot!)], At = At(node) }); break;
            case Kind.BreakStatement or Kind.ContinueStatement: Leave(node); break;
            case Kind.LabeledStatement: Labelled(node); break;
            case Kind.SwitchStatement: Switch(node); break;
            case Kind.TryStatement: Try(node); break;
            case Kind.FunctionDeclaration:
                if (node.BodySlot is not null)
                {
                    var code = FunctionOf(node);
                    if (completion && !function.IsStrict && !code.IsGenerator && !code.IsAsync && node.Parent is { Kind: not Kind.SourceFile } parent)
                    {
                        if (parent.Kind == Kind.IfStatement)
                            Emit(new Op(OpKind.Function) { Function = code, At = At(node) });
                        if (CanPublish(node)) Emit(new Op(OpKind.Function) { Function = code, Detail = "publish", At = At(node) });
                    }
                }
                break;
            case Kind.ClassDeclaration:
                if (!HasSyntacticModifier(node, ModifierFlags.Ambient)) MakeClass(node);
                break;
            case Kind.EnumDeclaration:
                if (!HasSyntacticModifier(node, ModifierFlags.Ambient)) Emit(new Op(OpKind.Enum)
                    {
                        Name = node.NameSlot!.Text, Space = SpaceOf(Declared(node.Symbol()!)), At = At(node),
                        Parts = [.. node.Children.Where(static child => child.Kind == Kind.EnumMember).Select(member => new Part(PartKind.Member, MemberName(member.NameSlot!), checker.GetEnumMemberValueOf(member) switch
                        {
                            string text => new Operand.Constant(Quoted(text), Kinds.String),
                            { } number => new Operand.Constant(Convert.ToString(number, System.Globalization.CultureInfo.InvariantCulture)!, Kinds.Number),
                            null => member.InitializerSlot is { } worked ? Value(worked) : Operand.Undefined,
                        }))],
                    });
                break;
            case Kind.ModuleDeclaration:
                if (HasSyntacticModifier(node, ModifierFlags.Ambient) || node.BodySlot is not { } inside) break;
                if (node.Symbol() is { } local && Declared(local) is var ns && NamespaceObject(ns))
                {
                    List<Export> exports = [];
                    Inside(node, exports, modules[GetSourceFileOfNode(node)!]);
                    Emit(new Op(OpKind.Object)
                    {
                        Space = SpaceOf(ns), At = At(node),
                        Parts = [.. exports.Where(e => e.Value != null).Select(e => new Part(PartKind.Member, e.Name, e.Value!))],
                    });
                }
                Statement(inside);
                break;
            case Kind.ModuleBlock: Statements(node.Statements()); break;
            // What a module asks for and gives was found before (HilBuilder.Modules.cs).
            case Kind.ImportDeclaration or Kind.ExportDeclaration or Kind.ImportEqualsDeclaration: break;
            case Kind.ExportAssignment: Given(node); break;
            case Kind.DebuggerStatement: Emit(new Op(OpKind.Debugger) { At = At(node) }); break;
            case Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.EmptyStatement or Kind.NamespaceExportDeclaration or Kind.MissingDeclaration: break;
            case Kind.WithStatement:
                var within = Value(node.ExpressionSlot!);
                Emit(new Op(OpKind.With) { Operands = [within], Regions = [In("body", () => Statement(node.StatementSlot!))], IsOpen = true, At = At(node) });
                break;
            default: Emit(new Op(OpKind.Unsupported) { Name = node.Kind.ToString(), IsOpen = true, At = At(node) }); break;
        }
    }

    private void Variables(Node list)
    {
        foreach (var declared in list.DeclarationsList ?? [])
        {
            var name = declared.NameSlot!;
            if (name.Kind != Kind.Identifier)
            {
                Bind(name, declared.InitializerSlot is { } whole ? Value(whole) : Operand.Undefined, TypeAt(name));
                continue;
            }
            if (declared.Symbol() is not { } symbol || VariableOf(Inside(Declared(symbol), declared)) is not { } variable)
            {
                if (declared.InitializerSlot is { } lost)
                    // `var name = 1` in a script, where the runtime has that name: it is one global with two declarations.
                    Emit(new Op(OpKind.Write) { Operands = [Operand.Globals, Value(lost)], Name = name.Text, Detail = "name", IsOpen = true, At = At(declared) });
                continue;
            }
            if (declared.TypeSlot == null && variable.Kind == VariableKind.Const && declared.InitializerSlot != null)
                variable.IsInferred = true;
            asked[declared] = past;
            if (variable.Kind == VariableKind.Const && Project?.NamesProviders(checker, symbol) == true)
            {
                // spec: CMP-TOKEN-003(1). This name has no runtime value.
                // A consumer follows the declaration across a HIL boundary.
                Emit(new Op(OpKind.Declare) { Variable = variable, Detail = "intrinsic", Name = "providers", At = At(declared) });
                continue;
            }
            var value = declared.InitializerSlot is { } initial ? declared.TypeSlot is null ? Value(initial) : Placed(initial, Value(initial), TypeAt(name)) : null;
            // spec: CMP-HIL-005(2,6). Calls in the elements cannot
            // shorten the fresh array before it is made. Retain every
            // subsequent write, including a call through an alias.
            if (variable.Kind == VariableKind.Const && declared.InitializerSlot is { } init &&
                SkipParentheses(init).Kind == Kind.ArrayLiteralExpression)
                asked[declared] = past;
            DeclareLocal(variable, declared);
            if (value is not null)
                Store(variable, value, declared);
            Hold(list, variable, declared);
        }
    }

    private string Label(Node statement) => statement.Parent is { Kind: Kind.LabeledStatement } labelled ? labelled.LabelSlot!.Text : $"L{++labels}";

    private void Loop(Node node, Action? before, Func<Operand>? test, Action? update, bool testFirst)
    {
        var label = Label(node);
        // What one turn does has happened before the next.
        List<Op> turn = [];
        past = new(turn, past);
        List<Region> regions = [];
        Past? left = null;
        void Test()
        {
            if (test is null) return;
            regions.Add(In("test", () => Emit(new Op(OpKind.Give) { Operands = [test()], At = At(node) })));
            left = past;
        }
        if (testFirst) Test();
        leaving.Push((label, node, true));
        regions.Add(In("body", () =>
        {
            before?.Invoke();
            Statement(node.StatementSlot!);
        }));
        leaving.Pop();
        if (update is not null) regions.Add(In("update", update));
        if (!testFirst) Test();
        turn.AddRange(Events(regions));
        // Its test is the last thing that ran, unless something in it leaves.
        past = left is not null && !regions.Exists(region => Program.Walk(region.Body).Any(op => op.Kind == OpKind.Break && op.Name == label)) ? left : new(turn, past);
        Emit(new Op(OpKind.Loop) { Name = label, Regions = regions, At = At(node) });
    }

    // spec: TS-ITERATION-003(26). The checker infers the guaranteed
    // synchronous item. GetAsyncIterator prefers the optional hook when
    // present, so the loop and its inferred binding need both carriers.
    private Type IterationItem(Node declaration, Type inferred)
    {
        if (declaration is not { Kind: Kind.VariableDeclaration, TypeSlot: null, NameSlot.Kind: Kind.Identifier,
                Parent: { Kind: Kind.VariableDeclarationList, Parent: { Kind: Kind.ForOfStatement } loop } } ||
            Checker.GetForOfAwaitModifier(loop) == null ||
            checker.GetPropertyNameForKnownSymbolName("asyncIterator") is not { } key ||
            checker.GetPropertyOfType(TypeAt(loop.ExpressionSlot!), key) is not { } hook ||
            (hook.Flags & SymbolFlags.Optional) == 0) return inferred;
        var method = checker.GetNonNullableType(checker.GetTypeOfSymbol(hook));
        var items = checker.GetSignaturesOfType(method, SignatureKind.Call)
            .Select(s => checker.GetYieldTypeOfAsyncIterator(checker.GetReturnTypeOfSignature(s))).OfType<Type>();
        return checker.GetUnionType([inferred, .. items]);
    }

    private void ForEach(Node node)
    {
        var label = Label(node);
        var iterated = Value(node.ExpressionSlot!);
        var target = node.InitializerSlot!;
        if (target is { Kind: Kind.VariableDeclarationList, DeclarationsList: null or { Count: 0 } })
        {
            Emit(new Op(OpKind.Unsupported) { Name = "a loop without a variable", Operands = [iterated], IsOpen = true, At = At(node) });
            return;
        }
        var place = target.Kind == Kind.VariableDeclarationList ? target.DeclarationsList![0].NameSlot! : target;
        var type = IterationItem(place.Parent!, TypeAt(place));
        var item = new Operand.Temp(++temps, T(type));
        var isAwait = Checker.GetForOfAwaitModifier(node) is not null;
        asked[node] = past;
        List<Op> turn = [];
        past = new(turn, past);
        leaving.Push((label, node, true));
        var body = In("body", () =>
        {
            Scoped(target.Kind == Kind.VariableDeclarationList && IsUsing(target) ? target : null, () =>
            {
                if (target.Kind == Kind.VariableDeclarationList) Bind(place, item, type);
                else BindAssigned(target, () => item, node.Kind == Kind.ForOfStatement
                    ? checker.GetAssignedType(target) : type);
                if (target.Kind == Kind.VariableDeclarationList && place.Parent!.Symbol() is { } symbol && VariableOf(Declared(symbol)) is { } variable) Hold(target, variable, place);
                Statement(node.StatementSlot!);
            });
        });
        leaving.Pop();
        var each = Emit(new Op(OpKind.ForEach)
        {
            Operands = [iterated], Name = node.Kind == Kind.ForInStatement ? "in" : isAwait ? "await of" : "of", Detail = label, Item = item, Regions = [body], At = At(node),
            IsOpen = iterated.TypeOf.Kinds.HasFlag(Kinds.Any), Relies = node.Kind == Kind.ForInStatement ? Relies.AllShown : Relies.DeclaredMember,
        });
        turn.AddRange(Events([body]));
        if (isAwait) turn.Add(each);
    }

    private void Leave(Node node)
    {
        var wanted = node.LabelSlot?.Text;
        var isContinue = node.Kind == Kind.ContinueStatement;
        var to = leaving.FirstOrDefault(at => wanted is not null ? at.Label == wanted : at.IsLoop || !isContinue && at.Statement.Kind == Kind.SwitchStatement);
        // `a: b: for (;;) continue a` goes on with the loop that both name.
        if (isContinue && to is { Label: not null, IsLoop: false, Statement: var loop })
        {
            while (loop is { Kind: Kind.LabeledStatement }) loop = loop.StatementSlot!;
            to = leaving.FirstOrDefault(at => at.IsLoop && at.Statement == loop);
        }
        if (to.Label is null)
            Emit(new Op(OpKind.Unsupported) { Name = Op.Invalid + "it leaves a loop or a label that is not around it", At = At(node) });
        else
            Emit(new Op(isContinue ? OpKind.Continue : OpKind.Break) { Name = to.Label, At = At(node) });
    }

    private void Labelled(Node node)
    {
        var inner = node.StatementSlot!;
        if (inner.Kind is Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement)
        {
            Statement(inner);
            return;
        }
        var label = node.LabelSlot!.Text;
        leaving.Push((label, node, false));
        var body = In("body", () => Statement(inner));
        leaving.Pop();
        Emit(new Op(OpKind.Label) { Name = label, Regions = [body], At = At(node) });
    }

    private void Switch(Node node)
    {
        testing++;
        var value = Value(node.ExpressionSlot!);
        testing--;
        var label = Label(node);
        var clauses = node.Children.FirstOrDefault(static child => child.Kind == Kind.CaseBlock)?.ClausesList ?? [];
        // A case that has to be worked out is worked out when it is asked, after the ones before it.
        leaving.Push((label, node, false));
        List<Region> regions = [];
        // All of its cases are one block.
        Declared(clauses.SelectMany(static clause => clause.Statements()));
        var before = past;
        List<Past> ends = [];
        foreach (var clause in clauses)
        {
            Operand? test = null;
            List<Op>? working = null;
            if (clause.Kind == Kind.CaseClause)
            {
                var region = In("test", () => test = Value(clause.ExpressionSlot!));
                working = region.Body;
            }
            if (working is { Count: > 0 })
                regions.Add(new Region("test", [.. working, new Op(OpKind.Give) { Operands = [test!], At = At(clause) }]));
            // Each case is reached from the start, or from the end of the one before it.
            past = ends.Count == 0 ? before : new([], before, ends[^1]);
            regions.Add(new Region(clause.Kind == Kind.DefaultClause ? "default" : "case", In("case", () =>
            {
                foreach (var statement in clause.Statements()) Statement(statement);
            }).Body, working is { Count: > 0 } ? null : test));
            ends.Add(past);
        }
        past = new([], [before, .. ends]);
        leaving.Pop();
        Emit(new Op(OpKind.Switch) { Operands = [value], Name = label, Regions = regions, At = At(node) });
    }

    private void Try(Node node)
    {
        var before = past;
        List<Region> regions = [In("body", () => Statement(node.BodySlot ?? node.Children[0]))];
        // Any of it can have run when something is thrown.
        past = new(Events(regions), before);
        if (node.CatchClauseSlot is { } caught)
            regions.Add(In("catch", () =>
            {
                if (caught.VariableDeclarationSlot is { } declared)
                {
                    var given = Emit(new Op(OpKind.Global) { Name = "what was thrown", At = At(declared) }, T(TypeAt(declared.NameSlot!)));
                    Bind(declared.NameSlot!, given, TypeAt(declared.NameSlot!));
                }
                Statement(caught.BodySlot ?? caught.Children[^1]);
            }));
        if (node.FinallyBlockSlot is { } last)
        {
            past = new(Events(regions), before);
            regions.Add(In("finally", () => Statement(last)));
        }
        past = new(Events(regions), before);
        Emit(new Op(OpKind.Try) { Regions = regions, At = At(node) });
    }
}
