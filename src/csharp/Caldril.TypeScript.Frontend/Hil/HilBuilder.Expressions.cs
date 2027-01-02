using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Function = Caldril.Hil.Function;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Ownership = Caldril.Shapes.Ownership;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-009(2)
    private Operand Value(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // spec: CMP-HIL-005(6). The value of i++ is the index before
        // the increment. Retain the writes leading up to that instant.
        if (testing > 0 || node is { Kind: Kind.PostfixUnaryExpression, OperatorKind: Kind.PlusPlusToken,
                ExpressionSlot.Kind: Kind.Identifier }) asked[node] = past;
        if (IsOptionalChain(node))
            return Link(node, static value => value);
        switch (node.Kind)
        {
            case Kind.ParenthesizedExpression or Kind.SatisfiesExpression or Kind.PartiallyEmittedExpression or Kind.ExpressionWithTypeArguments:
                return Value(node.ExpressionSlot!);
            case Kind.NumericLiteral: return new Operand.Constant(node.Text, Kinds.Number);
            case Kind.BigIntLiteral: return new Operand.Constant(node.Text.EndsWith('n') ? node.Text : node.Text + "n", Kinds.BigInt);
            case Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral: return new Operand.Constant(Quoted(node.Text), Kinds.String);
            case Kind.TrueKeyword or Kind.FalseKeyword: return new Operand.Constant(node.Kind == Kind.TrueKeyword ? "true" : "false", Kinds.Boolean);
            case Kind.NullKeyword: return new Operand.Constant("null", Kinds.Null);
            case Kind.OmittedExpression: return Operand.Undefined;
            case Kind.Identifier: return Name(node);
            case Kind.ThisKeyword: return Handed(node);
            case Kind.RegularExpressionLiteral: return PatternLiteral(node);
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression: return Access(node);
            case Kind.CallExpression: return Call(node);
            case Kind.NewExpression: return New(node);
            case Kind.TaggedTemplateExpression: return Tagged(node);
            case Kind.TemplateExpression: return Template(node);
            case Kind.BinaryExpression: return Binary(node);
            case Kind.PrefixUnaryExpression: return Prefix(node);
            case Kind.PostfixUnaryExpression: return Count(node, node.ExpressionSlot!, node.OperatorKind == Kind.PlusPlusToken ? "+" : "-", old: true);
            case Kind.ConditionalExpression: return Choose(Condition(node.ConditionSlot!), () => Value(node.WhenTrueSlot!), () => Value(node.WhenFalseSlot!), T(TypeAt(node)), node);
            case Kind.ObjectLiteralExpression: return ObjectOf(node);
            case Kind.ArrayLiteralExpression:
                // The fresh array has no other owner. Its context gives even an empty array its item type.
                var arrayType = T(TypeAt(node));
                // spec: TS-PATTERN-002(18). In an assignment pattern the
                // contextual tuple describes the destinations after defaulting.
                // Keep the source item type until the undefined test.
                if (storage.ArrayContext(node) is { } context && !HasAssignmentDefault(node))
                    arrayType = arrayType with { Shape = new(() => storage.Of(context)) };
                return Emit(new Op(OpKind.Array) { Parts = Items(node.ElementsList ?? []), At = At(node) }, arrayType);
            case Kind.FunctionExpression or Kind.ArrowFunction: return FunctionValue(node);
            case Kind.ClassExpression: return MakeClass(node);
            case Kind.AsExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression: return Claimed(node);
            case Kind.AwaitExpression:
                if (!function.IsAsync && function.Kind != FunctionKind.Module) return Unsupported(node, Op.Invalid + "`await` outside an async function", Value(node.ExpressionSlot!));
                return Emit(new Op(OpKind.Await) { Operands = [Value(node.ExpressionSlot!)], At = At(node) }, T(TypeAt(node)));
            case Kind.YieldExpression:
                if (!function.IsGenerator) return Unsupported(node, Op.Invalid + "`yield` outside a generator");
                return Emit(new Op(node.AsteriskTokenSlot is null ? OpKind.Yield : OpKind.YieldAll) { Operands = [node.ExpressionSlot is { } yielded ? Value(yielded) : Operand.Undefined], At = At(node) }, T(TypeAt(node)));
            case Kind.TypeOfExpression:
                testing++;
                var typed = Value(node.ExpressionSlot!);
                testing--;
                // Any other use of a name that nobody has throws.
                if (WithoutClaims(node.ExpressionSlot!).Kind == Kind.Identifier && ops is [.., { Kind: OpKind.Global } name] && name.Result == typed) name.Detail = IfThere;
                return Emit(new Op(OpKind.TypeOf) { Operands = [typed], At = At(node) }, T(TypeAt(node)));
            case Kind.VoidExpression: Dropped(node.ExpressionSlot!); return Operand.Undefined;
            case Kind.DeleteExpression: return Delete(node);
            case Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment: return Element(node);
            case Kind.MetaProperty:
                return Emit(new Op(OpKind.Global) { Name = node.OperatorKind == Kind.ImportKeyword ? "import." + node.NameSlot!.Text : "new.target", At = At(node) }, T(TypeAt(node)));
            case Kind.SuperKeyword: return This(node);
            case Kind.SpreadElement: return Value(node.ExpressionSlot!);
            case Kind.PrivateIdentifier: return Unsupported(node, Op.Invalid + "a private name on its own");
            default: return Unsupported(node, node.Kind.ToString());
        }
    }

    private bool HasAssignmentDefault(Node array)
    {
        if (array.Parent is not { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken,
                LeftSlot: { Kind: Kind.ArrayLiteralExpression, ElementsList: { } targets } } assignment ||
            assignment.RightSlot != array) return false;
        return targets.Zip(array.ElementsList ?? []).Any(pair =>
            pair.First is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } &&
            pair.Second.Kind != Kind.OmittedExpression && T(TypeAt(pair.Second)).May(Kinds.Undefined));
    }

    // Half of a pair is no character and a text can have one all the same: it is written `\uD800`, which a JSON writer would lose.
    internal static string Unescaped(string written)
    {
        var text = new System.Text.StringBuilder();
        for (var at = 1; at < written.Length - 1; at++)
        {
            if (written[at] != '\\') { text.Append(written[at]); continue; }
            var escape = written[++at];
            if (escape == 'u') { text.Append((char)int.Parse(written.AsSpan(at + 1, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture)); at += 4; }
            else text.Append(escape switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => escape });
        }
        return text.ToString();
    }

    internal static string Quoted(string text)
    {
        var alone = Enumerable.Range(0, text.Length).Where(at => char.IsHighSurrogate(text[at]) ? at + 1 == text.Length || !char.IsLowSurrogate(text[at + 1]) : char.IsLowSurrogate(text[at]) && (at == 0 || !char.IsHighSurrogate(text[at - 1]))).ToList();
        if (alone.Count == 0) return "\"" + Relaxed.Encode(text) + "\"";
        var written = new System.Text.StringBuilder("\"");
        var from = 0;
        foreach (var at in alone.Append(text.Length))
        {
            written.Append(Relaxed.Encode(text[from..at]));
            if (at < text.Length) written.Append("\\u").Append(((int)text[at]).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            from = at + 1;
        }
        return written.Append('"').ToString();
    }
    private static readonly System.Text.Encodings.Web.JavaScriptEncoder Relaxed = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

    // ---- names -------------------------------------------------------------------------------

    private Operand Name(Node node)
    {
        if (node.Text == "undefined")
            return Operand.Undefined;
        if (HostImport(node) is { } binding)
        {
            var statement = FindAncestor(binding, static n => n.Kind == Kind.ImportDeclaration)!;
            var request = Ask(modules[GetSourceFileOfNode(node)!], statement.ModuleSpecifierSlot!);
            var name = binding.Kind switch
            {
                Kind.NamespaceImport => "*", Kind.ImportClause => "default", _ => (binding.PropertyNameSlot ?? binding.NameSlot!).Text
            };
            return Emit(new Op(OpKind.Import) { Request = request, Name = name, At = At(node) }, T(TypeAt(node)));
        }
        if (OfCommonJs(node) is { } given)
            return given;
        if (InnerClass(node) is { } inner)
            return new Operand.Made(ClassOf(inner));
        if (Named(node) is not { } symbol)
        {
            if (ImportedFrom(node) is { } from)
                return Emit(new Op(OpKind.Global) { Name = $"{from}#{node.Text}", At = At(node) }, T(TypeAt(node)));
            return node.Text == "arguments" ? Emit(new Op(OpKind.Global) { Name = "arguments", At = At(node) }, T(TypeAt(node)))
                : Emit(new Op(OpKind.Global) { Name = node.Text, IsOpen = true, Relies = Relies.FixedGlobal, At = At(node) }, T(TypeAt(node)));
        }
        if (declared.ContainsKey(symbol))
            throw new SourceRefusal(node, $"The intrinsic '{symbol.Name}' can only be called directly.");
        if (Code(symbol) is { } code)
            return code;
        if (VariableOf(symbol) is { } variable)
            return Read(variable, node);
        if (SpaceOf(symbol) is { } space)
            return new Operand.Whole(space);
        var package = IsLibrary(symbol) || IsPromised(symbol) ? null : PackageOf(symbol, node);
        var read = HostMember(new Op(OpKind.Global) { Name = package is null ? symbol.Name : $"{package}#{symbol.Name}",
            Relies = package is null && node.Text != "arguments" ? Relies.FixedGlobal : Relies.None, At = At(node) }, symbol);
        return Emit(read, T(TypeAt(node)));
    }

    // Inside a class its name is the class, whatever the program does to the variable outside: `C = null` there throws, and leaves both.
    private Node? InnerClass(Node name) => FindAncestor(name.Parent, at => IsClassLike(at) && at.NameSlot is { } own && own.Text == name.Text && own != name) is { } around && RulesOf(around) is null &&
        checker.GetResolvedSymbol(name) is { } meant && (around.Symbol() == meant || Declarations(meant).Contains(around)) && !IsMadeAnew(around) ? around : null;

    // What an import of a CommonJS file of JavaScript brings. What such a file gives is known when it has run, and by no declaration.
    private Operand? OfCommonJs(Node node)
    {
        if (checker.GetSymbolAtLocationOf(node) is not { } symbol || Declarations(symbol).FirstOrDefault(static one => one.Kind is Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport) is not { } brought ||
            FindAncestor(brought, static one => one.Kind == Kind.ImportDeclaration) is not { ModuleSpecifierSlot: { } specifier } || checker.ModuleResolver?.Invoke(specifier) is not { Format: JavaScriptFormat.CommonJs } file || !own.Contains(file)) return null;
        var space = modules[file].Space;
        if (brought.Kind == Kind.NamespaceImport) return new Operand.Whole(space, true);
        var name = brought.Kind == Kind.ImportClause ? "default" : (brought.PropertyNameSlot ?? brought.NameSlot!).Text;
        return name == "default" ? new Operand.Whole(space) : Emit(new Op(OpKind.Read) { Operands = [new Operand.Whole(space, true)], Name = name, IsOpen = true, At = At(node) }, T(TypeAt(node)));
    }

    private const string IfThere = "if there is one";

    // A function or class that its name always means.
    private Operand? Code(Symbol symbol)
    {
        if (Project?.Definition(symbol) is Operand.Code or Operand.Made) return Project.Definition(symbol);
        if (changed.Contains(symbol) || IsPromised(symbol))
            return null;
        if ((symbol.Flags & SymbolFlags.Function) != 0 && Body(symbol) is { } declared)
            return new Operand.Code(FunctionOf(declared));
        if ((symbol.Flags & SymbolFlags.Class) != 0 && Declarations(symbol).FirstOrDefault(node => IsClassLike(node) && own.Contains(GetSourceFileOfNode(node)!)) is { } @class && !IsMadeAnew(@class))
            return new Operand.Made(ClassOf(@class));
        return null;
    }

    private Node? Body(Symbol symbol)
    {
        var bodies = Declarations(symbol).Where(node => IsFunctionLikeDeclaration(node) && node.BodySlot is not null && own.Contains(GetSourceFileOfNode(node)!));
        // A later declaration of the same function wins during instantiation.
        return bodies.LastOrDefault();
    }

    private static bool InWith(Node node) => FindAncestor(node, static n => n.Kind == Kind.WithStatement) != null;

    // The value of a variable, at the type a test has shown it to have.
    private Operand Read(Variable variable, Node node)
    {
        var named = Use(variable);
        var type = TypeAt(node);
        var seen = T(type);
        var isNarrower = !Same(type, node);
        // spec: CMP-HIL-005(4,9)
        if (declaredAs.TryGetValue(variable, out var binds) && HoldsMissing(binds) is not Kinds.None and var missing)
        {
            isNarrower = (type.Flags & TypeFlags.Never) == 0 && !DealsWithAbsence(node, 0, missing);
            if (!isNarrower) seen = variable.Type;
        }
        // spec: CMP-HIL-005(3). A skipped operand can invalidate a
        // refinement even of an immutable parameter. Do not cache this use.
        // A name for a null that may have changed since proves no more than the null did.
        if (isNarrower && (SkippedTest(node, type) || !variable.Changes && Named(node) is { } held && (Checker.MayKeep(TypeOf(held)) || checker.ReliesOnDoubt(held, node, type))))
            return Emit(new Op(variable.Changes ? OpKind.Load : OpKind.Narrow)
            {
                Variable = variable.Changes ? variable : null, Operands = variable.Changes ? [] : [named],
                From = variable.Type, CheckLiteral = true, Relies = Relies.Unchanged | Unassigned(variable, node), At = At(node),
            }, seen);
        // Even a constant may be supplied by a getter in a with object.
        if (variable.Changes || InWith(node))
        {
            // spec: TS-ASSIGN-016(5). A closure that only reads
            // the inferred local cannot invalidate its owner's assignment.
            var stale = isNarrower && variable.IsCaptured && (variable.Owner != function ||
                variable.Kind != VariableKind.Let || variable.Type.Kinds != Kinds.Any ||
                Named(node) is not { } binding || writtenByCapture.Contains(binding));
            var whole = stale && Named(node) is { } changing && TakesDeclared(node, TypeOf(changing));
            if (whole) (stale, isNarrower) = (false, false);
            var load = new Op(OpKind.Load) { Variable = variable, From = isNarrower ? variable.Type : null, Relies = (stale ? Relies.Unchanged : Relies.None) | Unassigned(variable, node), At = At(node) };
            var value = Emit(load, isNarrower ? seen : variable.Type);
            Tested(load, node, whole);
            return value;
        }
        if (!isNarrower && Unassigned(variable, node) != Relies.None)
            return Emit(new Op(OpKind.Claim) { Operands = [named], From = seen, Detail = "finished", Relies = Relies.FirstValue, At = At(node) }, seen);
        if (!isNarrower)
        {
            // spec: CMP-HIL-026(2). A direct binding read has no Load step.
            if (variable.Owner != function && Project?.Span(At(node)) is { } span)
                Project.Reads.Add(named, span);
            return named;
        }
        return narrowed.TryGetValue((variable, type), out var known) ? known : narrowed[(variable, type)] = Emit(new Op(OpKind.Narrow) { Operands = [named], From = variable.Type, At = At(node) }, seen);
    }

    // spec: TS-ASSIGN-016(5). Any accepts every assignment.
    // It does not prove that an evolving variable still has that type.
    private bool Same(Type type, Node node) => Checker.IsKept(type) || Named(node) is { } symbol && TypeOf(symbol) is var declared &&
        (declared == type || ((declared.Flags & TypeFlags.Any) != 0
            ? (type.Flags & TypeFlags.Any) != 0 : checker.IsTypeAssignableTo(declared, type)));

    // spec: CMP-HIL-005(4). Whether the use works for all that the variable or field is declared to hold. Nothing then relies
    // on an earlier test. A variable, a join or a literal passes the narrower type on, so its later uses would rely on it.
    private bool TakesDeclared(Node read, Type declared)
    {
        // What can be absent is read as it is already, and checked where the use needs more (CMP-HIL-005(5)).
        if ((declared.Flags & (TypeFlags.Any | TypeFlags.TypeParameter)) != 0 || T(declared).May(Kinds.Absent)) return false;
        var use = SkipOuterParentheses(read);
        var parent = use.Parent!;
        var endsHere = parent.Kind switch
        {
            Kind.TemplateSpan or Kind.TypeOfExpression or Kind.VoidExpression or Kind.ExpressionStatement or Kind.ReturnStatement or
                Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement or Kind.ForStatement or Kind.PrefixUnaryExpression => true,
            Kind.CallExpression or Kind.NewExpression => parent.ExpressionSlot != use,
            Kind.ConditionalExpression => parent.ConditionSlot == use,
            Kind.BinaryExpression => parent.OperatorTokenSlot!.Kind is Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken or
                Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken or Kind.LessThanToken or Kind.LessThanEqualsToken or
                Kind.GreaterThanToken or Kind.GreaterThanEqualsToken or Kind.PlusToken or Kind.MinusToken or Kind.AsteriskToken or
                Kind.SlashToken or Kind.PercentToken,
            _ => false,
        };
        return endsHere && checker.SuitsItsUse(use, declared);
    }

    private bool SkippedTest(Node read, Type type) =>
        GetSourceFileOfNode(read)!.HasSkippedOperands &&
        ArmsOf(type).All(t => (t.Flags & (TypeFlags.Literal | TypeFlags.Null | TypeFlags.Undefined | TypeFlags.Never)) != 0) &&
        checker.SkippedPaths(read, Checker.GetControlFlowContainer(read), read.FlowNodeData()?.EntryFlow, 0).Any() &&
        checker.UnprovenRead(read) is { } held && !checker.IsTypeAssignableTo(held, type) &&
        (SkipOuter(read).Parent is { Kind: Kind.VariableDeclaration, TypeSlot: null, NameSlot.Kind: Kind.Identifier } copy &&
            copy.Symbol() is { } symbol && !checker.IsTypeAssignableTo(held, TypeOf(symbol))
                ? !ObservesCopy(copy, held) : !checker.SuitsItsUse(read, held));

    // spec: CMP-HIL-005(3). An inferred local can just carry the
    // original literal to a comparison or a consumer accepting every arm.
    private bool ObservesCopy(Node binding, Type held)
    {
        var declaration = binding.Kind == Kind.BindingElement ? binding.Parent?.Parent : binding;
        return declaration is { Kind: Kind.VariableDeclaration, TypeSlot: null } &&
            binding.NameSlot is { Kind: Kind.Identifier } name && binding.Symbol() is { } symbol &&
            !changed.Contains(Declared(symbol)) && UsesOf(Declared(symbol), declaration, name.Text) is { } uses &&
            uses.All(TakesOriginal);

        bool TakesOriginal(Node use)
        {
            var parent = SkipOuterParentheses(use).Parent;
            if (parent is { Kind: Kind.CallExpression, ArgumentsList: { } args } &&
                args.IndexOf(SkipOuterParentheses(use)) is >= 0 and var position &&
                !args.Take(position).Any(a => a.Kind == Kind.SpreadElement) &&
                checker.TryGetTypeAtPosition(checker.GetResolvedSignatureAt(parent), position) is { } parameter)
                return checker.IsTypeAssignableTo(held, parameter);
            // A second default consumes either absence before the result is used.
            if (parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken } &&
                parent.LeftSlot == SkipOuterParentheses(use) && T(held).Only(Kinds.Absent)) return true;
            return parent?.Kind is Kind.TypeOfExpression or Kind.BinaryExpression && checker.SuitsItsUse(use, held);
        }
    }

    // What is used is what an earlier test found; what is tested now is what a later use has.
    private void Tested(Op op, Node path, bool whole = false)
    {
        if (op.Relies.HasFlag(Relies.Unchanged))
        {
            if (SkippedTest(path, TypeAt(path))) op.CheckLiteral = true;
            else Doubted(op, path);
        }
        if (testing > 0)
        {
            var name = SourceText(SkipParentheses(path));
            if (whole) wholeTests[name] = (past, wholeTests.TryGetValue(name, out var last) && last.At == tests.GetValueOrDefault(name) ? last.Before : tests.GetValueOrDefault(name));
            tests[name] = past;
        }
    }

    // ---- members -----------------------------------------------------------------------------

    private Operand Access(Node node)
    {
        if (Whole(node) is { } whole)
            return whole;
        var receiver = Receiver(node.ExpressionSlot!);
        return node.Kind == Kind.PropertyAccessExpression ? ReadMember(node, receiver) : ReadElement(node, receiver, Value(node.ArgumentExpression()!));
    }

    // What a member is taken from. A name of the library is only a name there.
    // spec: CMP-HIL-022(1). Numeric globals are values used as
    // receivers, with the same prototype methods as local numbers.
    private Operand Receiver(Node node) => SkipParentheses(node) is { Kind: Kind.Identifier } name &&
        Named(name) is { } symbol && IsLibrary(symbol) && (symbol.Flags & SymbolFlags.Variable) != 0 &&
        (TypeAt(name).Flags & TypeFlags.NumberLike) == 0 ? new Operand.Outside(name.Text) : Value(node);

    // `Color.Red`, `Math.PI`, `ns.value`: a name of something that is no object of the program.
    private Operand? Whole(Node node)
    {
        if (!FixedMember(node)) return null;
        var owner = SkipParentheses(node.ExpressionSlot!);
        if (!IsNamed(owner) || SymbolOf(owner) is not { } container)
            return null;
        // spec: TS-LIBRARY-010(4). A static key names the same
        // global even with parentheses or an escaped spelling.
        if (container == checker.GlobalThisSymbol && NamedMember(node) is (var global, { } binding) && IsLibrary(binding))
            return Emit(new Op(OpKind.Global) { Name = "globalThis." + global, At = At(node) }, T(TypeAt(node)));
        if ((container.Flags & SymbolFlags.Enum) != 0 && SymbolOf(node.Kind == Kind.PropertyAccessExpression ? node : node.ArgumentExpression()!) is { ValueDeclaration: { Kind: Kind.EnumMember } member } && checker.GetEnumMemberValueOf(member) is { } constant)
        {
            // spec: TS-MODULE-014(21). A constant enum value still
            // evaluates its receiver when reached through a live namespace.
            if (OnRuntimeNamespace(owner)) Value(owner);
            return constant is string text ? new Operand.Constant(Quoted(text), Kinds.String) : new Operand.Constant(Convert.ToString(constant, System.Globalization.CultureInfo.InvariantCulture)!, Kinds.Number);
        }
        if (IsInNamespace(node, owner) && NamedMember(node).Symbol is { } bindingMember)
        {
            // spec: CMP-HIL-013(4). Both spellings of a named namespace
            // access read the live binding, including during initialization.
            var inside = Declared(bindingMember);
            // spec: TS-MODULE-014(21). An exported function can
            // also own a namespace. Resolve the live prefix first.
            if (OnRuntimeNamespace(owner)) Value(owner);
            if (Code(inside) is { } code)
                return code;
            if (VariableOf(inside) is { } variable)
            {
                // spec: CMP-HIL-013(4). A namespace can read
                // its own file before the binding's initializer. Keep the same
                // checked module slot that an import from another file uses.
                if (Project != null && variable.Owner == function && function.Kind == FunctionKind.Module &&
                    inside.ValueDeclaration is { } declaration && declaration.End > node.Pos)
                    variable.IsCaptured = true;
                return Read(variable, node);
            }
            if (SpaceOf(inside) is { } space)
                return new Operand.Whole(space);
            // spec: TS-MODULE-014(30). The namespace spelling names
            // the same published binding as a direct import.
            return Emit(HostMember(new Op(OpKind.Global) { Name = $"{(IsLibrary(inside) || IsPromised(inside) ? "" : (PackageOf(inside, node) ?? "?") + "#")}{SourceText(node)}", At = At(node) }, inside), T(TypeAt(node)));
        }
        if (IsLibrary(container) && (container.Flags & SymbolFlags.Variable) != 0 && owner.Kind == Kind.Identifier && NamedMember(node).Symbol is { } property && IsLibrary(property) && (property.Flags & SymbolFlags.Accessor) == 0)
        {
            var name = owner.Text + "." + NamedMember(node).Name;
            var type = T(TypeAt(node));
            // spec: TS-LIBRARY-012(2). The contextual signature fixes the
            // generic combinator's input and fulfillment type when read.
            if (name is "Promise.race" or "Promise.allSettled" or "Promise.any" or "Promise.all" &&
                checker.GetContextualTypeOf(node) is { } context)
                type = type with { Shape = new(() => storage.Of(context)) };
            return Emit(new Op(OpKind.Global) { Name = name, Relies = Relies.FixedGlobal | Taken(node, property), At = At(node) }, type);
        }
        return null;
    }

    // `super.x` looks for x from the class above on, whatever is known of that class, and `this` is the object it is for.
    private static string? OnSuper(Node access) => access.ExpressionSlot!.Kind == Kind.SuperKeyword ? "super" : null;

    private Operand.Temp ReadMember(Node node, Operand receiver)
    {
        var (name, symbol) = NamedMember(node);
        var type = TypeAt(node);
        var owner = TypeAt(node.ExpressionSlot!);
        if (T(owner).Kinds.HasFlag(Kinds.Any) || symbol is null || shapes.IsCaptureTable(owner))
            return Emit(Settled(new Op(OpKind.Read) { Operands = [receiver], Name = name, Class = node.NameSlot is { } told ? PrivateTo(told) : null, Detail = OnSuper(node), IsOpen = T(owner).Kinds.HasFlag(Kinds.Any), At = At(node), Relies = symbol is null && !T(owner).Kinds.HasFlag(Kinds.Any) && !T(type).May(Kinds.Undefined) ? Relies.KeyPresent : Relies.None }, node), T(type));
        if (ReadAccessor(symbol, receiver, name, node, T(type), node.ExpressionSlot!.Kind == Kind.SuperKeyword) is { } ran)
            return ran;
        var declared = checker.GetTypeOfSymbol(symbol);
        var isNarrower = type != declared && !Checker.IsKept(type) && !checker.IsTypeAssignableTo(declared, type);
        var relies = isNarrower && (!checker.IsReadonlySymbol(symbol) || Checker.MayKeep(declared) || SkippedTest(node, type)) ? Relies.Unchanged : Relies.None;
        // spec: CMP-HIL-004(7), CMP-HIL-014(1). A fixed allocation may
        // implement a method that is optional on the base type. If the
        // implementation itself supplies the requested type, no earlier
        // presence check is needed.
        if (relies == Relies.Unchanged && IsMethod(symbol) && FixedMethod(node, symbol) is { } method &&
            checker.IsTypeAssignableTo(checker.GetTypeOfSymbol(method.Member), type))
            relies = Relies.None;
        var whole = relies == Relies.Unchanged && !IsMethod(symbol) && !SkippedTest(node, type) && TakesDeclared(node, declared);
        if (whole) (relies, isNarrower, type) = (Relies.None, false, declared);
        var read = new Op(OpKind.Read)
        {
            Operands = [receiver], Name = name, Class = node.NameSlot is { } said ? PrivateTo(said) : null, From = isNarrower ? T(declared) : null, Relies = relies | Taken(node, symbol) | TooEarly(node, symbol), At = At(node),
            Detail = OnSuper(node) ?? (IsMethod(symbol) ? "method" : null),
        };
        var value = Emit(HostMember(read, symbol), T(type));
        Tested(read, node, whole);
        return value;
    }

    // A member that a class of the program declares as an accessor. `super.x` runs the one of the class above, whatever
    // the object's own class has.
    private Operand.Temp? ReadAccessor(Symbol symbol, Operand receiver, string name, Node at, TypeRef type, bool isSuper)
    {
        var getters = Accessors(symbol, Kind.GetAccessor);
        return getters.Count == 0 ? null : Emit(new Op(OpKind.ReadAccessor) { Operands = [receiver], Name = name, Class = at.NameSlot is { } said ? PrivateTo(said) : null, Detail = isSuper ? "super" : null, Relies = Relies.DeclaredMember, Target = new Target.OneOf(name, isSuper ? [.. getters.Select(FunctionOf)] : Same(getters.SelectMany(WithOverrides), WithOverrides(getters[0]))), At = At(at) }, type);
    }

    // The name of `a.b`, `a["b"]` and `a[Symbol.iterator]`, and what is known of the member.
    // Whether a text can stand as a name: one that begins with [ is a symbol of the library, and one that begins with # is private.
    private static bool IsName(string text) => text is not ['[' or '#', ..];

    private (string Name, Symbol? Symbol) NamedMember(Node access) => access.Kind == Kind.PropertyAccessExpression ? (access.NameSlot!.Text, SymbolOf(access))
        : (CallKey(access.ArgumentExpression()!) ?? $"[{SourceText(access.ArgumentExpression()!)}]", MemberOf(access, checker.GetNonNullableType(TypeAt(access.ExpressionSlot!))));

    // The name that `a[k]` reads, where it is written out: a text, a number as a text, or a symbol of the library.
    private string? KeyText(Node key) => SkipParentheses(key) switch
    {
        { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral } text => IsName(text.Text) ? text.Text : null,
        var symbol => IsQualifiedName(symbol) && SourceText(symbol) is var written && written.StartsWith("Symbol.", StringComparison.Ordinal) ? $"[{written}]" : null,
    };

    // Whether `a[k]` is as good as `a.b`: k is written out, or it is a symbol for an accessor.
    private bool IsNamedMember(Node access, Kind accessor) => access.Kind == Kind.PropertyAccessExpression ||
        NamedMember(access).Symbol is { } symbol &&
        KeyText(access.ArgumentExpression()!) is not null && (access.ArgumentExpression()!.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral || Accessors(symbol, accessor).Count > 0);

    private List<Node> Accessors(Symbol symbol, Kind kind) => [.. Roots(symbol).SelectMany(static root => Declarations(root)).Where(node => node.Kind == kind && (node.BodySlot is not null && own.Contains(GetSourceFileOfNode(node)!) || ImportedMember(node) != null)).Distinct()];

    private readonly Dictionary<Symbol, IReadOnlyList<Symbol>> rootsOf = [];
    private IReadOnlyList<Symbol> Roots(Symbol symbol) => rootsOf.TryGetValue(symbol, out var known) ? known : rootsOf[symbol] = [.. checker.GetDistinctRootSymbols(symbol).Select(checker.GetExportSymbolOfSymbol).Distinct()];

    private static bool IsMethod(Symbol symbol) => Declarations(symbol).Any(static node => node.Kind is Kind.MethodDeclaration or Kind.MethodSignature);

    private Operand.Temp ReadElement(Node node, Operand receiver, Operand key, Operand? parent = null)
    {
        var type = TypeAt(node);
        var owner = T(TypeAt(node.ExpressionSlot!));
        if (IsNamedMember(node, Kind.GetAccessor) ||
            ConstantMethodName(node.ArgumentExpression()!) != null && NamedMember(node).Symbol is { } field &&
                (IsMethod(field) || (field.Flags & SymbolFlags.Property) != 0))
            return ReadMember(node, receiver);
        if (key.TypeOf.Only(Kinds.String) && (type.Flags & (TypeFlags.Object | TypeFlags.Union)) != 0)
            CheckDictionaryView(node, checker.GetNonNullableType(type));
        var relies = owner.Kinds.HasFlag(Kinds.Any) || !SaysItIsThere(type) ? Relies.None
            : owner.Only(Kinds.Array | Kinds.String) || key.TypeOf.Only(Kinds.Number) && !owner.Only(Kinds.Object) ? InRange(node, receiver, key)
            : checker.GetIndexInfosOf(checker.GetNonNullableType(TypeAt(node.ExpressionSlot!))).Count > 0 ? key.TypeOf.Only(Kinds.Number) ? InRange(node, receiver, key) : Relies.KeyPresent : Relies.None;
        // A test of `a[i]` holds for its next use, and then the position was there.
        var item = InRange(node, receiver, key) == Relies.None ? null : checker.GetIndexInfosOf(checker.GetNonNullableType(TypeAt(node.ExpressionSlot!))).FirstOrDefault(static info => (info.KeyType.Flags & (TypeFlags.NumberLike | TypeFlags.StringLike)) != 0)?.ValueType;
        // What stands at a place of a tuple is of the type of that place.
        var isNarrower = item is not null && !(key is Operand.Constant && Checker.IsTupleType(checker.GetNonNullableType(TypeAt(node.ExpressionSlot!)))) && (T(type).Kinds & Kinds.Any) == 0 && type != item && !Checker.IsKept(type) && !checker.IsTypeAssignableTo(item, type);
        var read = new Op(OpKind.ReadAt) { Operands = [receiver, key], Held = parent, Detail = OnSuper(node), IsOpen = owner.Kinds.HasFlag(Kinds.Any), From = isNarrower ? T(item!) : null, Relies = isNarrower ? relies & ~Relies.InRange & ~Relies.KeyPresent | Relies.Unchanged : relies, At = At(node) };
        var value = Emit(Settled(read, node), T(type));
        Tested(read, node);
        return value;
    }

    // A tuple's own position is always there.
    private Relies InRange(Node node, Operand receiver, Operand key) =>
        key is Operand.Constant { Text: var place } && (Has(checker.GetNonNullableType(TypeAt(node.ExpressionSlot!)), place) || MappedPosition(node, place)) ? Relies.None : Relies.InRange;

    // spec: CMP-HIL-005(3). A dense literal mapped by an arrow that cannot
    // reach its receiver has that many results until the first possible write.
    private bool MappedPosition(Node access, string position) =>
        access.ExpressionSlot is { Kind: Kind.Identifier } use &&
        Named(use)?.ValueDeclaration is { Kind: Kind.VariableDeclaration, InitializerSlot: { Kind: Kind.CallExpression,
            ExpressionSlot: { Kind: Kind.PropertyAccessExpression, ExpressionSlot: { Kind: Kind.ArrayLiteralExpression,
                ElementsList: { } elements } } method, ArgumentsList: [{ Kind: Kind.ArrowFunction } arrow] } call } &&
        SymbolOf(method) is { Name: "map", Parent.Name: "Array" } map && IsLibrary(map) &&
        !Roots(map).Any(changed.Contains) && Unexposed(use) != null && FreshInstance(call) != null &&
        arrow.Parameters().Count <= 2 && arrow.Parameters().All(p => p.DotDotDotTokenSlot == null) &&
        elements.TrueForAll(item => item.Kind is not (Kind.SpreadElement or Kind.OmittedExpression)) &&
        uint.TryParse(position, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n < elements.Count;

    // Whether the type itself names the position: that of a tuple, or the whole match of a regular expression.
    private bool Has(Type list, string position) => checker.GetPropertyOfType(list, position) is { } own && (own.Flags & SymbolFlags.Optional) == 0;

    private Operand.Temp Delete(Node node)
    {
        // `delete (o.x as any)` and `delete o.x!` delete it too.
        var target = WithoutClaims(node.ExpressionSlot!);
        // `delete a?.b` leaves everything as it is where there is no a, and says true.
        if (IsOptionalChain(target) && target.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
        {
            var gone = Link(target.ExpressionSlot!, owner => When(target, owner, held => Emit(new Op(OpKind.Delete)
            {
                Operands = target.Kind == Kind.PropertyAccessExpression ? [held] : [held, Value(target.ArgumentExpression()!)], Name = target.Kind == Kind.PropertyAccessExpression ? target.NameSlot!.Text : null, At = At(node),
            }, TypeRef.Boolean)));
            return Choose(Emit(new Op(OpKind.Missing) { Operands = [gone], At = At(node) }, TypeRef.Boolean), static () => new Operand.Constant("true", Kinds.Boolean), () => gone, TypeRef.Boolean, node);
        }
        if (target.Kind == Kind.PropertyAccessExpression)
            return Emit(new Op(OpKind.Delete) { Operands = [Value(target.ExpressionSlot!)], Name = target.NameSlot!.Text, Detail = OnSuper(target), At = At(node) }, TypeRef.Boolean);
        if (target.Kind == Kind.ElementAccessExpression)
            return Emit(new Op(OpKind.Delete) { Operands = [Value(target.ExpressionSlot!), Value(target.ArgumentExpression()!)], Detail = OnSuper(target), At = At(node) }, TypeRef.Boolean);
        // A name of a variable stays, and one of the runtime's goes. Anything else is worked out, and nothing is deleted.
        if (target.Kind == Kind.Identifier)
            return Emit(new Op(OpKind.Delete) { Operands = [new Operand.Outside("names")], Name = target.Text, At = At(node) }, TypeRef.Boolean);
        Value(target);
        return Emit(new Op(OpKind.Unary) { Name = "!", Operands = [new Operand.Constant("false", Kinds.Boolean)], At = At(node) }, TypeRef.Boolean);
    }

    // ---- optional chains ---------------------------------------------------------------------

    // `a?.b.c(d)`: what follows a `?.` runs only where the value before it is there, and the whole is undefined otherwise.
    private Operand Link(Node node, Func<Operand, Operand> then)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind == Kind.NonNullExpression && IsOptionalChain(node))
            return Link(node.ExpressionSlot!, value => then(Claimed(node, value)));
        if (!IsOptionalChain(node))
            return then(Value(node));
        if (node.Kind != Kind.CallExpression)
            return Link(node.ExpressionSlot!, owner => When(node, owner, held => then(node.Kind == Kind.PropertyAccessExpression ? ReadMember(node, held) : ReadElement(node, held, Value(node.ArgumentExpression()!)))));
        var callee = SkipParentheses(node.ExpressionSlot!);
        if (WithoutClaims(callee) is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } member && !IsQualified(member))
            return Link(member.ExpressionSlot!, owner => When(member, owner, held =>
            {
                if (node.QuestionDotTokenSlot is null && member == callee)
                    return then(CallOf(node, member, held));
                var found = Claims(callee, member, FunctionOf(member, held));
                return When(node, found, _ => then(CallOf(node, member, held, found)));
            }));
        return node.QuestionDotTokenSlot is null ? then(CallOf(node, callee, null)) : When(node, Value(callee), held => then(CallOf(node, callee, null, held)));
    }

    private Operand When(Node node, Operand value, Func<Operand, Operand> there)
    {
        if (node.QuestionDotTokenSlot is null)
            return there(value);
        var absent = Emit(new Op(OpKind.Absent) { Operands = [value], At = At(node) }, TypeRef.Boolean);
        return Choose(absent, static () => Operand.Undefined, () => there(value), T(TypeAt(Outermost(node))), node);
    }

    private static Node Outermost(Node node)
    {
        while (node.Parent is { } parent && parent.ExpressionSlot == node && (IsOptionalChain(parent) || parent.Kind == Kind.NonNullExpression))
            node = parent;
        return node;
    }

    // ---- operators ---------------------------------------------------------------------------

    // Whether the value counts as true.
    private Operand Condition(Node node)
    {
        testing++;
        var value = ConditionOf(node);
        testing--;
        return value;
    }

    private Operand ConditionOf(Node node)
    {
        var inner = SkipParentheses(node);
        if (inner is { Kind: Kind.PrefixUnaryExpression, OperatorKind: Kind.ExclamationToken })
            return Emit(new Op(OpKind.Unary) { Name = "!", Operands = [ConditionOf(inner.ExpressionSlot!)], At = At(inner) }, TypeRef.Boolean);
        if (inner is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.AmpersandAmpersandToken or Kind.BarBarToken })
        {
            var left = ConditionOf(inner.LeftSlot!);
            return inner.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken
                ? Choose(left, () => ConditionOf(inner.RightSlot!), static () => new Operand.Constant("false", Kinds.Boolean), TypeRef.Boolean, inner)
                : Choose(left, static () => new Operand.Constant("true", Kinds.Boolean), () => ConditionOf(inner.RightSlot!), TypeRef.Boolean, inner);
        }
        return AsTruth(Value(node), node);
    }

    private Operand AsTruth(Operand value, Node node) => value.TypeOf.Only(Kinds.Boolean) ? value
        : Emit(new Op(OpKind.Truth) { Operands = [value], From = value.TypeOf, At = At(node) }, TypeRef.Boolean);

    private Operand Prefix(Node node)
    {
        if (node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken)
            return Count(node, node.ExpressionSlot!, node.OperatorKind == Kind.PlusPlusToken ? "+" : "-", old: false);
        if (node.OperatorKind == Kind.ExclamationToken)
        {
            testing++;
            var negated = Emit(new Op(OpKind.Unary) { Name = "!", Operands = [ConditionOf(node.ExpressionSlot!)], At = At(node) }, TypeRef.Boolean);
            testing--;
            return negated;
        }
        var operand = Value(node.ExpressionSlot!);
        var name = node.OperatorKind switch { Kind.MinusToken => "-", Kind.PlusToken => "+", _ => "~" };
        if (operand is Operand.Constant { Kinds: Kinds.Number } constant && name == "-" && !constant.Text.StartsWith('-'))
            return new Operand.Constant("-" + constant.Text, Kinds.Number);
        return Emit(new Op(OpKind.Unary) { Name = name, Operands = [operand], IsOpen = operand.TypeOf.Kinds.HasFlag(Kinds.Any), Relies = Conversion(operand), At = At(node) }, T(TypeAt(node)));
    }

    // An object where a text or a number is wanted. Its class's own `toString` or `valueOf` is called, and that is a
    // call like any other. Without one the text is "[object Object]", or what an array or the library makes of itself.
    private Operand Plainly(Operand value, Node node, bool isText)
    {
        var type = TypeAt(node);
        if ((value.TypeOf.Kinds & Kinds.Held) == 0 || (type.Flags & TypeFlags.Object) == 0 || checker.GetPropertiesOf(type).Any(static symbol => symbol.Name.Contains("toPrimitive", StringComparison.Ordinal)))
            return value;
        return (isText ? Own("toString") : Own("valueOf") ?? Own("toString")) is not { } chosen ? value : Emit(new Op(OpKind.Call)
        {
            Operands = [value], Name = chosen.NameSlot!.Text, Detail = "conversion", Target = new Target.OneOf(chosen.NameSlot.Text, WithOverrides(chosen)), Relies = Relies.DeclaredMember, At = At(node),
        }, checker.GetSignatureFromDeclarationOf(chosen) is { } signature ? T(checker.GetReturnTypeOfSignature(signature)) : TypeRef.Textual);

        Node? Own(string name) => checker.GetPropertyOfType(type, name) is { } symbol ? Roots(symbol).SelectMany(static root => Declarations(root)).FirstOrDefault(at => at.Kind == Kind.MethodDeclaration && at.BodySlot is not null && own.Contains(GetSourceFileOfNode(at)!)) : null;
    }

    private static Relies Conversion(params Operand[] operands) => operands.Any(static operand => (operand.TypeOf.Kinds & Kinds.Held) != 0) ? Relies.Converts : Relies.None;

    private Operand Count(Node node, Node target, string sign, bool old)
    {
        Operand? before = null;
        // `x++` is worth the old value as a number, and x can hold anything. Where nobody asks for that the sum makes one of it.
        var isAsked = old && node.Parent is { } parent && parent.Kind != Kind.ExpressionStatement && !(parent.Kind == Kind.ForStatement && node != parent.ConditionSlot);
        var after = Change(target, held =>
        {
            before = isAsked ? Emit(new Op(OpKind.Unary) { Name = "numeric", Operands = [held], At = At(node) }, T(TypeAt(node))) : held;
            return Emit(new Op(OpKind.Binary) { Name = sign, Operands = [before, new Operand.Constant("1", Kinds.Number)], Detail = "count", IsOpen = held.TypeOf.Kinds.HasFlag(Kinds.Any), At = At(node) }, T(TypeAt(node)));
        }, node);
        return old ? before! : after;
    }

    private Operand Binary(Node node)
    {
        var (left, right, by) = (node.LeftSlot!, node.RightSlot!, node.OperatorTokenSlot!.Kind);
        switch (by)
        {
            case Kind.CommaToken: Dropped(left); return Value(right);
            case Kind.EqualsToken: return Assign(node, left, right);
            case Kind.AmpersandAmpersandToken or Kind.BarBarToken or Kind.QuestionQuestionToken:
                testing++;
                var first = Value(left);
                var test = by == Kind.QuestionQuestionToken ? AbsentOf(first, node) : AsTruth(first, left);
                testing--;
                return by == Kind.AmpersandAmpersandToken ? Choose(test, () => Value(right), () => WhereFalse(first, left), T(TypeAt(node)), node)
                    : by == Kind.BarBarToken ? Choose(test, () => first, () => Value(right), T(TypeAt(node)), node)
                    : Choose(test, () => Value(right), () => first, WithDefault(node, T(TypeAt(node))), node);
            case Kind.AmpersandAmpersandEqualsToken or Kind.BarBarEqualsToken or Kind.QuestionQuestionEqualsToken:
                return AssignWhere(node, left, right, by);
            case Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken:
                return Compared(OpKind.Same, by == Kind.EqualsEqualsEqualsToken ? "===" : "!==", node);
            case Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken:
                if (IsAbsent(left) || IsAbsent(right))
                {
                    var absent = AbsentOf(Value(IsAbsent(left) ? right : left), node);
                    return by == Kind.EqualsEqualsToken ? absent : Emit(new Op(OpKind.Unary) { Name = "!", Operands = [absent], At = At(node) }, TypeRef.Boolean);
                }
                return Compared(OpKind.LooselySame, by == Kind.EqualsEqualsToken ? "==" : "!=", node);
            case Kind.InstanceOfKeyword:
                var (instance, of) = (Value(left), Receiver(right));
                return Emit(new Op(OpKind.InstanceOf) { Operands = [instance, of], Relies = of is Operand.Outside ? Relies.FixedGlobal : Relies.None, At = At(node) }, TypeRef.Boolean);
            case Kind.InKeyword:
                var key = left.Kind == Kind.PrivateIdentifier ? new Operand.Constant(left.Text, Kinds.String) : Value(left);
                return Emit(new Op(OpKind.Has) { Operands = [key, Value(right)], Class = PrivateTo(left), At = At(node) }, TypeRef.Boolean);
        }
        if (by is >= Kind.PlusEqualsToken and <= Kind.CaretEqualsToken)
            return Change(left, held => Worked(held), node);
        return Worked(Value(left));

        // Both sides are worked out before either is made a number or a text.
        Operand.Temp Worked(Operand from)
        {
            var with = Value(right);
            from = Plainly(from, left, isText: false);
            return Compute(node, from, Plainly(with, right, isText: false), Sign(by));
        }
    }

    // `x && y` gives x back only where x is false. An object never is, so what remains of it is its null.
    // spec: CMP-HIL-005(4)
    private Operand WhereFalse(Operand value, Node node) =>
        checker.IsCarried(node) && value.TypeOf.Only(Kinds.Held | Kinds.Absent) && value.TypeOf.May(Kinds.Held) &&
        (value.TypeOf.Kinds & Kinds.Absent) is (Kinds.Null or Kinds.Undefined) and var missing
            ? new Operand.Constant(missing == Kinds.Null ? "null" : "undefined", missing) : value;

    private static bool IsAbsent(Node node) => SkipParentheses(node) is { Kind: Kind.NullKeyword } or { Kind: Kind.Identifier, Text: "undefined" };

    private Operand.Temp AbsentOf(Operand value, Node at) => Emit(new Op(OpKind.Absent) { Operands = [value], At = At(at) }, TypeRef.Boolean);

    private Operand.Temp Compared(OpKind kind, string name, Node node)
    {
        testing++;
        var (a, b) = (Value(node.LeftSlot!), Value(node.RightSlot!));
        testing--;
        return Emit(new Op(kind) { Name = name, Operands = [a, b], Relies = kind == OpKind.LooselySame ? Conversion(a, b) : Relies.None, At = At(node) }, TypeRef.Boolean);
    }

    private Operand.Temp Compute(Node node, Operand a, Operand b, string sign)
    {
        var (x, y) = (a.TypeOf, b.TypeOf);
        var isOpen = x.IsOpen || y.IsOpen;
        if (Project?.Level4 == true && sign is "<" or "<=" or ">" or ">=" && GenericOrder(node) is { } ordered)
            return Emit(new Op(OpKind.Binary) { Name = sign, Operands = [a, b], Detail = ordered ? "ordered" : "whatever they are",
                IsOpen = !ordered, At = At(node) }, TypeRef.Boolean);
        var on = isOpen ? "whatever they are" : sign == "+" && (x.May(Kinds.String | Kinds.Held) || y.May(Kinds.String | Kinds.Held)) ? "text"
            // spec: INTRINSIC-011(1). Neither operand of a relational comparison is coerced to the other.
            : sign is "<" or "<=" or ">" or ">=" && x.Only(Kinds.Number) && y.Only(Kinds.BigInt) ? "bigint"
            : x.Kinds == Kinds.None && x.Shape?.Value == Caldril.Shapes.Ty.Never || y.Kinds == Kinds.None && y.Shape?.Value == Caldril.Shapes.Ty.Never ? "unreachable"
            : x.Only(Kinds.BigInt) ? "bigint" : x.Only(Kinds.Number) && y.Only(Kinds.Number) ? "number" : x.Only(Kinds.String) && y.Only(Kinds.String) ? "text" : "converted";
        return Emit(new Op(OpKind.Binary) { Name = sign, Operands = [a, b], Detail = on, IsOpen = isOpen, Relies = Conversion(a, b), At = At(node) }, T(TypeAt(node)));
    }

    private static string Sign(Kind by) => by switch
    {
        Kind.PlusToken or Kind.PlusEqualsToken => "+", Kind.MinusToken or Kind.MinusEqualsToken => "-", Kind.AsteriskToken or Kind.AsteriskEqualsToken => "*",
        Kind.AsteriskAsteriskToken or Kind.AsteriskAsteriskEqualsToken => "**", Kind.SlashToken or Kind.SlashEqualsToken => "/", Kind.PercentToken or Kind.PercentEqualsToken => "%",
        Kind.LessThanLessThanToken or Kind.LessThanLessThanEqualsToken => "<<", Kind.GreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanEqualsToken => ">>",
        Kind.GreaterThanGreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanGreaterThanEqualsToken => ">>>", Kind.AmpersandToken or Kind.AmpersandEqualsToken => "&",
        Kind.BarToken or Kind.BarEqualsToken => "|", Kind.CaretToken or Kind.CaretEqualsToken => "^", Kind.LessThanToken => "<", Kind.GreaterThanToken => ">",
        Kind.LessThanEqualsToken => "<=", Kind.GreaterThanEqualsToken => ">=", _ => by.ToString(),
    };

    private Operand.Temp Template(Node node)
    {
        var parts = Pieces(node, InText);
        return Emit(new Op(OpKind.Text) { Parts = parts, Relies = Conversion([.. parts.Select(static part => part.Value)]), At = At(node) }, T(TypeAt(node)));
    }

    // Each value becomes a text before the next one is worked out. That shows only where it runs code, which it does for an
    // object, and where something comes after it.
    private Operand InText(Node value)
    {
        var made = Plainly(Value(value), value, isText: true);
        return !MayBeObject(value, made) || value.Parent!.Parent!.Children.Skip(1).SkipWhile(span => span != value.Parent).Skip(1).All(span => IsSilent(span.ExpressionSlot!)) ? made
            : Emit(new Op(OpKind.Text) { Parts = [new(PartKind.Item, null, made)], IsOpen = made.TypeOf.Kinds.HasFlag(Kinds.Any), Relies = Conversion(made), At = At(value) }, TypeRef.Textual);
    }

    // What a tag gets: each text as it is meant and as it is written, the empty ones too, and the values between them. A text
    // with an escape that means nothing is undefined, and only what is written is there.
    private List<Part> Tagging(Node template)
    {
        List<Part> parts = [Said(0, template.Kind == Kind.TemplateExpression ? template.Children[0].Text : template.Text)];
        if (template.Kind == Kind.TemplateExpression)
            foreach (var (span, at) in template.Children.Skip(1).Select(static (span, at) => (span, at)))
            {
                parts.Add(new(PartKind.Item, null, Value(span.ExpressionSlot!)));
                parts.Add(Said(at + 1, span.Children[^1].Text));
            }
        return parts;

        Part Said(int at, string meant)
        {
            var written = template.TemplatePieces![at].Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            return new(PartKind.Text, written, Escapes().Matches(written).Any(static escape => escape.Groups["bad"].Success) ? Operand.Undefined : new Operand.Constant(Quoted(meant), Kinds.String));
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\\(?:(?<bad>[1-9]|0[0-9]|x(?![0-9a-fA-F]{2})|u(?![0-9a-fA-F]{4}|\{0*(?:10[0-9a-fA-F]{4}|[0-9a-fA-F]{1,5})\}))|.)", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.ExplicitCapture)]
    private static partial System.Text.RegularExpressions.Regex Escapes();

    // The texts of a template and the values between them.
    private static List<Part> Pieces(Node template, Func<Node, Operand> work)
    {
        List<Part> parts = [];
        void Written(string text)
        {
            if (text.Length > 0) parts.Add(new(PartKind.Item, null, new Operand.Constant(Quoted(text), Kinds.String)));
        }
        if (template.Kind != Kind.TemplateExpression)
        {
            Written(template.Text);
            return parts;
        }
        Written(template.Children[0].Text);
        foreach (var span in template.Children.Skip(1))
        {
            parts.Add(new(PartKind.Item, null, work(span.ExpressionSlot!)));
            Written(span.Children[^1].Text);
        }
        return parts;
    }

    // ---- objects, arrays and functions -------------------------------------------------------

    // spec: CMP-HIL-012(5)
    private List<Part> Items(IReadOnlyList<Node> elements, Func<int, Type?>? place = null)
    {
        List<Part> parts = [];
        foreach (var (element, at) in elements.Select(static (element, at) => (element, at)))
        {
            if (element.Kind == Kind.SpreadElement) CheckSpread(element, place is null ? ContextOf(element) : place(at));
            parts.Add(element.Kind == Kind.OmittedExpression ? new(PartKind.Hole, null, Operand.Undefined) : element.Kind == Kind.SpreadElement ? new(PartKind.Spread, null, elements.Skip(at + 1).All(IsSilentPart) ? Value(element.ExpressionSlot!)
                    // Its items are taken now, before what comes after it runs.
                    : Emit(new Op(OpKind.Items) { Operands = [Value(element.ExpressionSlot!)], Name = "all now", Relies = Relies.DeclaredMember, At = At(element) }, SnapshotType(element.ExpressionSlot!)))
                : new(PartKind.Item, null, Placed(element, Value(element), place is null ? ContextOf(element) : place(at))));
        }
        return parts;
    }

    // spec: TS-ITERATION-006(22). A spread taken before a later
    // expression makes a fresh list of what the source yields.
    private TypeRef SnapshotType(Node source) => new("items", Kinds.Array)
    {
        Shape = new(() => new Caldril.Shapes.Sequence(
            checker.GetIterationTypesOfIterable(TypeAt(source), IterationUse.ForOf, null).YieldType is { } item
                ? storage.Of(item) : Caldril.Shapes.Ty.Unknown, isReadonly: false)),
    };

    private Type? ContextOf(Node node) => checker.GetContextualTypeOf(node);

    // Whether nothing runs when it is worked out: no member is read, nothing is called and no object converted. Only then
    // does it not matter whether what the source has before it is done before or after it.
    private bool IsSilent(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.Identifier or Kind.ThisKeyword or Kind.NumericLiteral or Kind.BigIntLiteral or Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword or
                Kind.RegularExpressionLiteral or Kind.FunctionExpression or Kind.ArrowFunction or Kind.OmittedExpression => true,
            Kind.ParenthesizedExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression => IsSilent(node.ExpressionSlot!),
            Kind.PrefixUnaryExpression => node.OperatorKind == Kind.ExclamationToken ? IsSilent(node.ExpressionSlot!) : node.ExpressionSlot!.Kind == Kind.NumericLiteral,
            // A name in an enum or a namespace.
            Kind.PropertyAccessExpression => IsQualified(node) || IsNamed(node.ExpressionSlot!) && SymbolOf(node.ExpressionSlot!) is { } container && (container.Flags & SymbolFlags.Enum) != 0,
            Kind.ArrayLiteralExpression => (node.ElementsList ?? []).TrueForAll(IsSilent),
            Kind.ObjectLiteralExpression => (node.PropertiesList ?? []).TrueForAll(property => property.Kind != Kind.SpreadAssignment && IsSilentPart(property)),
            _ => false,
        };
    }

    // The same for a part of an object, an array, a call or JSX. A spread is silent until the whole takes it, in its turn.
    private bool IsSilentPart(Node part) => part.Kind switch
    {
        Kind.SpreadElement or Kind.SpreadAssignment or Kind.JsxSpreadAttribute => IsSilent(part.ExpressionSlot!),
        Kind.PropertyAssignment => IsSilentKey(part) && IsSilent(part.InitializerSlot!),
        Kind.ShorthandPropertyAssignment => true,
        Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor => IsSilentKey(part),
        Kind.JsxAttribute => part.InitializerSlot is not { } given || IsSilentPart(given),
        Kind.JsxExpression => part.ExpressionSlot is not { } inner || IsSilent(inner),
        Kind.JsxText => true,
        _ => IsSilent(part),
    };

    private bool IsSilentKey(Node member) => member.NameSlot is not { Kind: Kind.ComputedPropertyName } name || MemberName(name) is not null && (IsSilent(name.ExpressionSlot!) || IsQualifiedName(name.ExpressionSlot!));

    // The name of a member, or its key where only running it says which it is. A key whose text the type gives is worked out
    // all the same where that runs something. An object is made a text here, once.
    private bool IsWorkedOut(Node name) => MemberName(name) is not { } known || name.Kind == Kind.ComputedPropertyName && !IsCertain(name.ExpressionSlot!, known);

    private (string? Name, Operand? Key) KeyOf(Node name)
    {
        if (!IsWorkedOut(name))
            return (MemberName(name), null);
        return (null, name.Kind != Kind.ComputedPropertyName ? new Operand.Constant(Quoted(name.Text), Kinds.String) : AsKey(Value(name.ExpressionSlot!), name.ExpressionSlot!));
    }

    // Whether the key is what its type says, for that is what is written there: a text or a number, one in an enum, a constant
    // that starts with one, or a symbol of the library.
    private bool IsCertain(Node key, string said) => SkipParentheses(key) is var at && at.Kind switch
    {
        Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral => true,
        Kind.Identifier => Named(at) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } declared } && own.Contains(GetSourceFileOfNode(declared)!) &&
            (GetCombinedNodeFlags(declared) & NodeFlags.BlockScoped) == NodeFlags.Const && WithoutClaims(initial) is { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral } written && written.Text == said,
        Kind.PropertyAccessExpression or Kind.ElementAccessExpression => IsQualifiedName(at) && (SourceText(at).StartsWith("Symbol.", StringComparison.Ordinal) || SymbolOf(at.Kind == Kind.PropertyAccessExpression ? at : at.ArgumentExpression()!) is { ValueDeclaration: { Kind: Kind.EnumMember } member } && checker.GetEnumMemberValueOf(member) is not null),
        _ => false,
    };

    // What a test has shown the value to be counts, and so does what it is before the program says otherwise.
    private bool MayBeObject(Node node, Operand? value = null) => value?.TypeOf.May(Kinds.Held) != false && T(TypeAt(node)).May(Kinds.Held) && T(TypeAt(WithoutClaims(node))).May(Kinds.Held);

    // Where the key is of `owner[key]`, an owner that is undefined or null throws before the key is made a text.
    private Operand AsKey(Operand key, Node node, Operand? owner = null)
    {
        if (!MayBeObject(node, key)) return key;
        if (owner is not null && owner.TypeOf.May(Kinds.Undefined | Kinds.Null)) Emit(new Op(OpKind.Unary) { Name = "there", Operands = [owner], At = At(node) }, owner.TypeOf);
        return Emit(new Op(OpKind.Key) { Operands = [key], IsOpen = key.TypeOf.Kinds.HasFlag(Kinds.Any), Relies = Conversion(key), At = At(node) }, new("key", Kinds.String | Kinds.Symbol));
    }

    // spec: CMP-HIL-009(5)
    private Operand.Temp ObjectOf(Node node)
    {
        // spec: CMP-HIL-006(4). In an unannotated fallback, the left
        // operand supplies inference context. When the literal survives
        // as its own arm, its fields are stored with their inferred types.
        var outerLiteral = SkipOuter(node);
        var inferred = outerLiteral.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind:
            Kind.BarBarToken or Kind.QuestionQuestionToken } choice && choice.RightSlot == outerLiteral &&
            ContextOf(choice) == null && ArmsOf(TypeAt(choice)).Exists(arm =>
                arm.Symbol?.Declarations?.Contains(node) == true);
        Type? FieldType(Node value, string? name) => inferred && name != null
            ? checker.GetTypeOfPropertyOfType(TypeAt(node), name) ?? ContextOf(value)
            : ContextOf(value);

        List<Part> parts = [];
        var relies = Relies.None;
        foreach (var property in node.PropertiesList ?? [])
        {
            var (name, key) = property.NameSlot is { } written ? KeyOf(written) : default;
            switch (property.Kind)
            {
                case Kind.PropertyAssignment:
                    var value = Placed(property.InitializerSlot!, MemberValue(property.InitializerSlot!), FieldType(property.InitializerSlot!, name));
                    parts.Add(property.NameSlot is { Kind: not Kind.ComputedPropertyName, Text: "__proto__" } ? new(PartKind.Prototype, null, value) : new(key is null ? PartKind.Member : PartKind.Computed, name, value, key));
                    break;
                case Kind.ShorthandPropertyAssignment:
                    parts.Add(new(PartKind.Member, name, Placed(property.NameSlot!, MemberValue(property.NameSlot!), FieldType(property.NameSlot!, name))));
                    break;
                case Kind.SpreadAssignment:
                    parts.Add(Copied(property, node.PropertiesList!, ref relies));
                    break;
                case Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor when property.BodySlot is null: Unsupported(property, Op.Invalid + "a method or an accessor without its body"); break;
                case Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor:
                    parts.Add(new(property.Kind switch { Kind.GetAccessor => PartKind.Getter, Kind.SetAccessor => PartKind.Setter, _ => PartKind.Method }, name ?? "[computed]", new Operand.Code(FunctionOf(property)), key));
                    break;
                default:
                    parts.Add(new(PartKind.Item, null, Unsupported(property, property.Kind.ToString())));
                    break;
            }
        }
        var literal = T(TypeAt(node));
        // spec: CMP-HIL-008(4). A proved factory parameter supplies the dictionary slot.
        if ((storage.ArgumentPlaces.GetValueOrDefault(node) ?? ContextOf(node)) is { } context)
        {
            if (Project?.Link != null && NativeLiteralTarget(node, context) is { } handle)
                literal = literal with { Shape = new(() => storage.Of(handle)) };
            else if (checker.GetIndexInfosOf(context).Any(info => (info.KeyType.Flags & TypeFlags.StringLike) != 0))
                literal = literal with { Shape = new(() => storage.Of(context)) };
        }
        return Emit(new Op(OpKind.Object) { Parts = parts, Relies = relies, At = At(node) }, literal);
    }

    // An applicable record arm retains its ordinary fields. Only a fresh
    // object whose destination is the host's indexer needs fromEntries.
    private Type? NativeLiteralTarget(Node literal, Type context)
    {
        var target = checker.GetNonNullableType(context);
        var arms = target.Distributed();
        var handle = arms.FirstOrDefault(t => Projects.NativeInterface.Is(t.Symbol) && checker.TakesEntries(t));
        if (handle == null) return null;
        var outer = SkipOuterParentheses(literal);
        if (outer.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken } join &&
            join.RightSlot == outer && checker.GetNonNullableType(TypeAt(join.LeftSlot!)) is var dictionary &&
            checker.GetDictionaryIndex(dictionary) != null && !Projects.NativeInterface.Is(dictionary.Symbol))
        {
            if (arms.Any(t => t != handle && checker.IsTypeAssignableTo(TypeAt(literal), t)))
                throw new SourceRefusal(literal, "This record is beside a dictionary. To preserve their types, pass the two in calls of their own.");
            if (!checker.IsTypeAssignableTo(TypeAt(literal), dictionary))
                throw new SourceRefusal(literal, "This literal is copied as the dictionary beside it. Use values of the dictionary's entry type.");
            if (!checker.IsNativeArgument(join))
                throw new SourceRefusal(literal, "A dictionary is copied to the host only as an argument of a native method.");
            return dictionary;
        }
        if (arms.Any(t => t != handle && checker.IsTypeAssignableTo(TypeAt(literal), t))) return null;
        return handle;
    }

    // `...o` in an object or in JSX. It is copied here where something runs before the whole is made, and by the whole otherwise.
    private Part Copied(Node spread, IEnumerable<Node> among, ref Relies relies)
    {
        var from = spread.ExpressionSlot!;
        var value = Value(from);
        // What a dictionary has under any key takes the place of the member that is written before it.
        var isOver = checker.GetIndexInfosOf(checker.GetNonNullableType(TypeAt(from))) is { Count: > 0 } any && among.TakeWhile(other => other != spread).Any(other => other.Kind == Kind.PropertyAssignment && any.Any(info => !checker.IsTypeAssignableTo(info.ValueType, checker.GetWidenedType(TypeAt(other.InitializerSlot!)))));
        var hides = !isOver && shapes.ShowsAll(TypeAt(from)) ? Relies.None : Relies.AllShown;
        if (among.SkipWhile(other => other != spread).Skip(1).All(IsSilentPart))
            relies |= hides;
        else
            value = Emit(new Op(OpKind.Object) { Parts = [new(PartKind.Spread, null, value)], Relies = hides, At = At(spread) }, T(TypeAt(from)));
        return new(PartKind.Spread, null, value);
    }

    private Operand.Code FunctionValue(Node node)
    {
        var made = FunctionOf(node);
        Emit(new Op(OpKind.Function) { Function = made, At = At(node) });
        return new Operand.Code(made);
    }

    private Operand.Temp Element(Node node)
    {
        var opening = node.Kind == Kind.JsxElement ? node.Children[0] : node;
        var tag = node.Kind == Kind.JsxFragment ? null : opening.ExpressionSlot!;
        List<Part> parts = [];
        var relies = Relies.None;
        List<Node> attributes = opening.InitializerSlot?.PropertiesList ?? [], children = node.Kind == Kind.JsxSelfClosingElement ? [] : node.ElementsList ?? [];
        Target? target = null;
        var name = tag is null ? "" : SourceText(tag);
        // The function is read before anything of the element is worked out.
        var made = MadeOfJsx(node);
        var (maker, from) = made.Source is null ? Maker(made.Factory, node) : default;
        if (tag is null && made.Source is null) target = new Target.Value(Maker(made.Fragment, node).Value);
        if (tag is not null && !Checker.IsIntrinsicJsxTag(tag))
        {
            var component = Value(tag);
            target = component is Operand.Code c ? new Target.One(c.Function) : new Target.Value(component);
        }
        foreach (var attribute in attributes)
            if (attribute.Kind == Kind.JsxSpreadAttribute)
                parts.Add(Copied(attribute, attributes.Concat(children), ref relies));
            else
                parts.Add(new(PartKind.Member, SourceText(attribute.NameSlot!), attribute.InitializerSlot switch
                {
                    null => new Operand.Constant("true", Kinds.Boolean),
                    { Kind: Kind.JsxExpression, ExpressionSlot: { } inner } => Value(inner),
                    { Kind: Kind.StringLiteral } written => new Operand.Constant(Quoted(System.Net.WebUtility.HtmlDecode(written.Text)), Kinds.String),
                    var given => Value(given),
                }));
        foreach (var (child, at) in children.Select(static (child, at) => (child, at)))
            if (child.Kind == Kind.JsxText)
            {
                if (JsxText(child.Text) is { Length: > 0 } text)
                    parts.Add(new(PartKind.Item, null, new Operand.Constant(Quoted(text), Kinds.String)));
            }
            else if (child.Kind != Kind.JsxExpression)
                parts.Add(new(PartKind.Item, null, Value(child)));
            else if (child.ExpressionSlot is { } inner)
                parts.Add(child.DotDotDotTokenSlot is null ? new(PartKind.Item, null, Value(inner)) : new(PartKind.Spread, "children", children.Skip(at + 1).All(IsSilentPart) ? Value(inner)
                    : Emit(new Op(OpKind.Items) { Operands = [Value(inner)], Name = "all now", Relies = Relies.DeclaredMember, At = At(child) }, SnapshotType(inner))));
        return Emit(new Op(OpKind.Element) { Name = name, Held = maker, Operands = from is null ? [] : [from], Target = target, Parts = parts, Relies = relies, At = At(node) }, T(TypeAt(node)));
    }

    // Text between tags: a line break and the spaces around it are only layout, and other spaces are text.
    private static string JsxText(string written)
    {
        var lines = written.ReplaceLineEndings("\n").Split('\n');
        var kept = lines.Select((line, at) =>
        {
            if (at > 0) line = line.TrimStart(' ', '\t');
            return at < lines.Length - 1 ? line.TrimEnd(' ', '\t') : line;
        }).Where(static line => line.Length > 0);
        return System.Net.WebUtility.HtmlDecode(string.Join(' ', kept));
    }

    // ---- places -------------------------------------------------------------------

    // spec: CMP-HIL-006(12). A directly adopted task has no other
    // holder here. The elements still need their ordinary alias checks.
    private bool MakesArrayTask(Node node) =>
        node is { Kind: Kind.CallExpression, ExpressionSlot: { Kind: Kind.PropertyAccessExpression } method,
            ArgumentsList: [var input] } && SymbolOf(method) is { Parent.Name: "PromiseConstructor" } builtin &&
        IsLibrary(builtin) && !Roots(builtin).Any(changed.Contains) && (builtin.Name == "all" ||
            builtin.Name == "resolve" && SkipParentheses(input).Kind == Kind.ArrayLiteralExpression);

    // Who else can hold an object, by how it is written.
    private Ownership Owned(Node node, int depth = 0)
    {
        node = SkipParentheses(node);
        if (depth > 20)
            return Ownership.Shared;
        if ((TypeAt(node) is var type && T(type).Only(Kinds.Primitive | Kinds.Function)))
            return Ownership.Whole;
        switch (node.Kind)
        {
            case Kind.ObjectLiteralExpression:
                return (node.PropertiesList ?? []).TrueForAll(property => property.Kind switch
                {
                    Kind.PropertyAssignment => Owned(property.InitializerSlot!, depth + 1) == Ownership.Whole,
                    Kind.ShorthandPropertyAssignment => T(TypeAt(property.NameSlot!)).Only(Kinds.Primitive | Kinds.Function),
                    _ => false,
                }) ? Ownership.Whole : Ownership.Outer;
            case Kind.ArrayLiteralExpression:
                // spec: CMP-HIL-006(12). Spreading primitive items into a
                // new array leaves no shared mutable element in the copy.
                return (node.ElementsList ?? []).TrueForAll(element => element.Kind == Kind.SpreadElement
                    ? checker.IsArrayOrTupleType(TypeAt(element.ExpressionSlot!)) &&
                        checker.GetIndexTypeOfType(TypeAt(element.ExpressionSlot!), checker.NumberType) is { } item &&
                        T(item).Only(Kinds.Primitive)
                    : Owned(element, depth + 1) == Ownership.Whole) ? Ownership.Whole : Ownership.Outer;
            case Kind.NewExpression: return Ownership.Outer;
            case Kind.ConditionalExpression: return Least(Owned(node.WhenTrueSlot!, depth + 1), Owned(node.WhenFalseSlot!, depth + 1));
            case Kind.AwaitExpression when MakesArrayTask(SkipParentheses(node.ExpressionSlot!)):
                return Ownership.Outer;
            case Kind.AwaitExpression: return Owned(node.ExpressionSlot!, depth + 1);
            // spec: CMP-HIL-006(12). Tag syntax supplies another argument
            // list to concat. Its elements can still have other owners.
            case Kind.TaggedTemplateExpression when SymbolOf(SkipParentheses(node.ExpressionSlot!)) is
                { Name: "concat", Parent.Name: "Array" or "ReadonlyArray" } concat &&
                IsLibrary(concat) && !Roots(concat).Any(changed.Contains):
                return Ownership.Outer;
            case Kind.CallExpression: break;
            default: return Ownership.Shared;
        }
        var callee = SkipParentheses(node.ExpressionSlot!);
        if (SymbolOf(callee) is not { } symbol)
            return Ownership.Shared;
        if (IsLibrary(symbol) && callee.Kind == Kind.PropertyAccessExpression)
        {
            var maker = callee.NameSlot!.Text;
            if (symbol.Parent?.Name is "Array" or "ReadonlyArray" && maker is "map" or "flatMap" || symbol.Parent?.Name == "ArrayConstructor" && maker == "from")
                return Returned((node.ArgumentsList ?? []).LastOrDefault(), depth) == Ownership.Whole ? Ownership.Whole : Ownership.Outer;
            return symbol.Parent?.Name switch
            {
                "Array" or "ReadonlyArray" => maker is "filter" or "slice" or "concat" or "flat" or "splice" or "toSorted" or "toReversed" or "toSpliced" or "with",
                "ArrayConstructor" => maker == "of",
                // spec: CMP-HIL-004(5). Copied values may still be shared.
                "ObjectConstructor" => maker is "keys" or "values" or "entries" or "fromEntries" ||
                    maker == "assign" && node.ArgumentsList is [var first, ..] && WithoutClaims(first).Kind == Kind.ObjectLiteralExpression,
                "String" => true,
                "JSON" => maker == "parse",
                _ => false,
            } ? Ownership.Outer : Ownership.Shared;
        }
        return Body(symbol) is { } made ? Returned(made, depth) : Ownership.Shared;
    }

    // spec: CMP-HIL-006(12,16). The checker can instantiate a
    // generic producer at the destination if all arguments still fit.
    // Require a local implementation and a result with no other owner.
    private readonly Dictionary<Node, Signature> nestedInstances = [];

    private Type? FreshArrow(Node node) =>
        node is { Kind: Kind.ArrowFunction, TypeSlot: null, BodySlot: { Kind: Kind.CallExpression } body } &&
        FreshInstance(body) != null ? checker.DestinationType(node) : null;

    private Signature? FreshInstance(Node call, Dictionary<Node, Signature>? enclosing = null)
    {
        if (nestedInstances.TryGetValue(call, out var known)) return known;
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (call is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.PropertyAccessExpression,
                Parent: { Kind: Kind.VariableDeclaration, TypeSlot: not null }, ArgumentsList: [{ Kind: Kind.ArrowFunction } transform] } &&
            SymbolOf(call.ExpressionSlot!) is { Name: "map", Parent.Name: "Array" or "ReadonlyArray" } map &&
            IsLibrary(map) && !Roots(map).Any(changed.Contains) && FreshArrow(transform) != null)
            return checker.DestinationSignature(call);
        if (call is not { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.Identifier, ArgumentsList: { } arguments } ||
            enclosing == null && call.Parent is not ({ Kind: Kind.VariableDeclaration, TypeSlot: not null } or
                { Kind: Kind.ArrowFunction, TypeSlot: null }) ||
            Named(call.ExpressionSlot!) is not { Declarations: [{ Kind: Kind.FunctionDeclaration, BodySlot: { } body } declared] } symbol ||
            changed.Contains(symbol) || declared.TypeParameters().Count == 0 || !IsOwn(symbol) ||
            declared.AsteriskTokenSlot != null ||
            declared.Parameters().Count != arguments.Count ||
            declared.Parameters().Any(p => p.NameSlot?.Kind != Kind.Identifier || p.InitializerSlot != null || p.DotDotDotTokenSlot != null) ||
            checker.DestinationSignature(call) is not { } signature) return null;

        // spec: CMP-HIL-006(12,16). A promise or an inline callback
        // can carry a freshly packaged array without exposing another alias.
        if (call.Parent?.Kind == Kind.ArrowFunction || HasSyntacticModifier(declared, ModifierFlags.Async))
            return arguments.TrueForAll(arg => T(TypeAt(arg)).Only(Kinds.Primitive)) &&
                body.Statements() is [{ Kind: Kind.ReturnStatement, ExpressionSlot: { Kind: Kind.ArrayLiteralExpression } arrayResult }] &&
                PackagesInputs(arrayResult) ? signature : null;

        // spec: CMP-HIL-006(12,16). Returning a parameter verbatim
        // can transfer a fresh array. Require scalar elements so a
        // nested writable alias cannot survive in the result.
        if (arguments is [{ Kind: Kind.ArrayLiteralExpression } array] &&
            (array.ElementsList ?? []).TrueForAll(e => e.Kind == Kind.SpreadElement
                ? checker.IsArrayOrTupleType(TypeAt(e.ExpressionSlot!)) &&
                    checker.GetIndexTypeOfType(TypeAt(e.ExpressionSlot!), checker.NumberType) is { } item && T(item).Only(Kinds.Primitive)
                : T(TypeAt(e)).Only(Kinds.Primitive)) &&
            body.Statements() is [{ Kind: Kind.ReturnStatement, ExpressionSlot: { Kind: Kind.Identifier } idResult }] &&
            Named(idResult)?.ValueDeclaration == declared.Parameters()[0]) return signature;

        // Only adopt nested instances if the entire call is proved.
        var children = enclosing ?? [];
        if (!arguments.TrueForAll(FreshArgument)) return null;
        if (body.Statements() is [{ Kind: Kind.ReturnStatement, ExpressionSlot: { } value }] &&
            value.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression && PackagesInputs(value))
        {
            if (enclosing == null)
                foreach (var pair in children) nestedInstances[pair.Key] = pair.Value;
            return signature;
        }

        // A local empty collection can be populated without sharing it.
        // Never infer this for a mutator whose return value escapes.
        if (!arguments.TrueForAll(arg => T(TypeAt(arg)).Only(Kinds.Primitive) || FreshCallback(arg)) ||
            body.Statements() is not [{ Kind: Kind.VariableStatement, DeclarationListSlot.DeclarationsList:
                [{ NameSlot: { Kind: Kind.Identifier } id, InitializerSlot: { } initial }] },
                .., { Kind: Kind.ReturnStatement, ExpressionSlot: { Kind: Kind.Identifier } result }] ||
            !EmptyCollection(initial) ||
            Named(id) is not { } binding || changed.Contains(binding) ||
            captured.Contains(binding) || Named(result) != binding || !LocalUses(body)) return null;
        return signature;

        bool EmptyCollection(Node init) => init is { Kind: Kind.ArrayLiteralExpression, ElementsList: null or { Count: 0 } } ||
            init.Kind == Kind.NewExpression && TypeAt(init).Symbol is { Name: "Map" or "Set" } collection &&
            IsLibrary(collection) && init.ArgumentsList is not { Count: > 0 } &&
            init.ExpressionSlot is { Kind: Kind.Identifier } constructor && Named(constructor) is { } builtin && IsLibrary(builtin);

        bool FreshCallback(Node arg) => arg.Kind is Kind.ArrowFunction or Kind.FunctionExpression &&
            arg.AsteriskTokenSlot == null && !HasSyntacticModifier(arg, ModifierFlags.Async) &&
            Returned(arg, 0) == Ownership.Whole;

        bool FreshArgument(Node arg)
        {
            if (arg.Kind == Kind.SpreadElement) return false;
            if (T(TypeAt(arg)).Only(Kinds.Primitive) || FreshCallback(arg)) return true;
            if (arg.Kind == Kind.CallExpression && FreshInstance(arg, children) is { } child)
            {
                children[arg] = child;
                return true;
            }
            return arg.Kind is Kind.ObjectLiteralExpression or Kind.ConditionalExpression &&
                Owned(arg) == Ownership.Whole;
        }

        bool PackagesInputs(Node expr)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            return expr.Kind switch
            {
                Kind.Identifier => Named(expr)?.ValueDeclaration is { Kind: Kind.Parameter } parameter && parameter.Parent == declared,
                Kind.ArrayLiteralExpression => (expr.ElementsList ?? []).TrueForAll(PackagesInputs),
                Kind.ObjectLiteralExpression => (expr.PropertiesList ?? []).TrueForAll(p =>
                    p.Kind == Kind.PropertyAssignment && p.NameSlot?.Kind != Kind.ComputedPropertyName && PackagesInputs(p.InitializerSlot!)),
                _ => false,
            };
        }

        bool LocalUses(Node node)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node != id && node != result && node.Text == id.Text)
                return node.Parent is { Kind: Kind.PropertyAccessExpression, ExpressionSlot: var receiver,
                    Parent: { Kind: Kind.CallExpression, ExpressionSlot: var invoked, Parent.Kind: Kind.ExpressionStatement } } access &&
                    receiver == node && invoked == access && SymbolOf(access) is { Name: "set" or "add" or "push" } method &&
                    IsLibrary(method) && !Roots(method).Any(changed.Contains);
            return node.Children.All(LocalUses);
        }
    }

    private static Ownership Least(Ownership a, Ownership b) => (Ownership)Math.Min((int)a, (int)b);

    // Who else can hold what a function returns. One that is still being asked about is taken to give nothing new.
    private readonly Dictionary<Node, Ownership> returned = [];
    private Ownership Returned(Node? node, int depth)
    {
        if (node is null || SkipParentheses(node) is not { } made || !IsFunctionLikeDeclaration(made) || made.BodySlot is not { } body || made.AsteriskTokenSlot is not null)
            return Ownership.Shared;
        if (returned.TryGetValue(made, out var known))
            return known;
        returned[made] = Ownership.Shared;
        return returned[made] = ReturnedValues(body).Select(value => Owned(value, depth + 1))
            .DefaultIfEmpty(Ownership.Whole).Aggregate(Least);
    }

    private static List<Node> ReturnedValues(Node body)
    {
        if (body.Kind != Kind.Block) return [body];
        List<Node> given = [];
        Collect(body);
        return given;

        void Collect(Node at)
        {
            if (at.Kind == Kind.ReturnStatement && at.ExpressionSlot is { } value) given.Add(value);
            if (IsFunctionLikeDeclaration(at)) return;
            foreach (var child in at.Children) Collect(child);
        }
    }

    // spec: CMP-HIL-011(3,4). A new cursor can ignore the
    // protocol arguments. Each implemented step must return the
    // identical result type, including the completion arm.
    private bool SameSteps(Type source, Type destination)
    {
        foreach (var key in new[] { "next", "return", "throw" })
        {
            if (checker.GetPropertyOfType(source, key) is not { } actual)
            {
                if (key == "next") return false;
                continue;
            }
            if (Roots(actual).Any(changed.Contains) ||
                actual.Declarations is not [{ Kind: Kind.MethodDeclaration, ParametersList: null or { Count: 0 } }] ||
                checker.GetSignaturesOfType(checker.GetTypeOfSymbol(actual), SignatureKind.Call) is not [var method] ||
                checker.GetTypeOfPropertyOfType(destination, key) is not { } expected ||
                checker.GetSignaturesOfType(checker.GetNonNullableType(expected), SignatureKind.Call) is not [var step] ||
                !checker.IsTypeIdenticalTo(checker.GetReturnTypeOfSignature(method), checker.GetReturnTypeOfSignature(step))) return false;
        }
        return true;
    }

    // A value where another type is expected. Nothing happens to it, and the type it had is not known any more.
    // spec: CMP-HIL-004(3)
    private Operand Placed(Node node, Operand value, Type? place)
    {
        var written = SkipParentheses(node);
        // spec: CMP-HIL-011(3). A contextual tuple inferred from
        // a destructuring pattern only demands iteration. The actual
        // assignments are checked individually by BindAssigned.
        if (place != null && Checker.IsTupleType(place) && TypeAt(written).Symbol is { Name: "Set" } set &&
            IsLibrary(set) && node.Parent is { Kind: Kind.PropertyAssignment, NameSlot: { Kind: Kind.Identifier } key,
                Parent: { Kind: Kind.ObjectLiteralExpression } literal } &&
            (literal.Parent is { Kind: Kind.VariableDeclaration, TypeSlot: null, NameSlot: { Kind: Kind.ObjectBindingPattern,
                ElementsList: [ { PropertyNameSlot: { } label, NameSlot.Kind: Kind.ArrayBindingPattern } ] } } && label.Text == key.Text ||
             literal.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken,
                LeftSlot: { Kind: Kind.ObjectLiteralExpression, PropertiesList: [{ NameSlot: { } assignmentKey, InitializerSlot.Kind: Kind.ArrayLiteralExpression }] } } &&
                assignmentKey.Text == key.Text))
            return value;
        if (place != null && written.Kind == Kind.NewExpression &&
            written.Parent is { Kind: Kind.ReturnStatement, Parent.Parent: { Kind: Kind.MethodDeclaration,
                NameSlot: { Kind: Kind.ComputedPropertyName } hook } } && MemberName(hook) == "[Symbol.iterator]" &&
            place.Symbol is { Name: "Iterator" } protocol && IsLibrary(protocol) &&
            TypeAt(written) is { Symbol.Declarations: [{ Kind: Kind.ClassDeclaration, HeritageClausesList: null or { Count: 0 } }] } cursor &&
            checker.IsTypeAssignableTo(cursor, place) && SameSteps(cursor, place))
            return value;
        if (place != null) CheckViews(written, place);
        if (place is not null && written.Kind == Kind.ObjectLiteralExpression && shapes.StandsIn(TypeAt(written), place))
            return Emit(new Op(OpKind.View) { Operands = [value], Name = T(place).Text, From = value.TypeOf, Detail = HilShapes.IsStandIn, Relies = Relies.ViewHolds, At = At(node) }, T(place));
        if (place is not null && written.Kind == Kind.ObjectLiteralExpression && shapes.Takes(TypeAt(written), place, true) is var (less, method))
            return Emit(new Op(OpKind.View) { Operands = [value], Name = T(place).Text, From = value.TypeOf, Detail = less, Path = method, Relies = Relies.ViewHolds, At = At(node) }, T(place));
        if (place is not null && written.Kind is not (Kind.ObjectLiteralExpression or Kind.ConditionalExpression) && TypeAt(written) is var needy && (T(needy).Kinds & Kinds.Function) != 0 && shapes.NeedsMoreThan(needy, place))
            return Emit(new Op(OpKind.View) { Operands = [value], Name = T(place).Text, From = T(needy), Detail = HilShapes.NeedsMore, Relies = Relies.ViewHolds, At = At(node) }, T(place));
        // spec: CMP-HIL-004(5). A conditional selects an existing array, without copying it.
        if (place != null && written.Kind == Kind.ConditionalExpression && checker.IsArrayType(place))
            foreach (var arm in new[] { written.WhenTrueSlot!, written.WhenFalseSlot! })
                if (SkipParentheses(arm) is { Kind: Kind.Identifier } name && TypeAt(name) is var array &&
                    checker.IsArrayType(array) && shapes.Doubt(array, place, Owned(name), () => IsOnlyRead(node)) is var (risk, member))
                    return Emit(new Op(OpKind.View) { Operands = [value], Name = T(place).Text, From = T(array), Detail = risk,
                        Path = member, Relies = Relies.ViewHolds, At = At(node) }, T(place));
        // spec: CMP-HIL-004(5). The writable array arm of JsonValue needs its own element storage.
        if (place?.Alias?.Symbol is { Name: "JsonValue" } json && IsLibrary(json) && written.Kind == Kind.Identifier &&
            TypeAt(written) is var held && checker.IsArrayType(held) &&
            ArmsOf(place).FirstOrDefault(checker.IsArrayType) is { } items &&
            shapes.Doubt(held, items, Owned(written), static () => false) is var (problem, field))
            return Emit(new Op(OpKind.View) { Operands = [value], Name = T(items).Text, From = T(held), Detail = problem,
                Path = field, Relies = Relies.ViewHolds, At = At(node) }, T(place));
        if (place is null || written.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression or Kind.ArrowFunction or Kind.FunctionExpression or Kind.ConditionalExpression or Kind.ClassExpression or
            Kind.JsxFragment)
            return value;
        // spec: CMP-HIL-006(50). A classic factory can return a shared
        // object. Check the destination as for any other shared result.
        if (written.Kind is Kind.JsxElement or Kind.JsxSelfClosingElement &&
            (ViewChecks == null || !value.TypeOf.Only(Kinds.Object))) return value;
        var source = FreshInstance(written) is { } instance ? checker.GetReturnTypeOfSignature(instance) : TypeAt(written);
        // An `any` is taken for whatever the place says, and nothing in the program says that it is.
        if ((source.Flags & TypeFlags.Any) != 0 && T(place) is { IsOpen: false } taken)
            return Emit(new Op(OpKind.Claim) { Operands = [value], From = T(source), Detail = "any", Relies = Relies.ClaimHolds, At = At(node) }, taken);
        // TypeScript permits this implicit narrowing even when the value is a primitive.
        if ((place.Flags & TypeFlags.NonPrimitive) != 0 && ArmsOf(source).Exists(arm => HilShapes.NonNullish(checker, arm)))
            return Emit(new Op(OpKind.Claim) { Operands = [value], From = T(source), Detail = "{} where object is asked for", Relies = Relies.ClaimHolds, At = At(node) }, T(place));
        if (IsAnyNumber(source, place))
            return Emit(new Op(OpKind.Claim) { Operands = [value], From = T(source), Detail = "a number as one of an enum", Relies = Relies.ClaimHolds, At = At(node) }, T(place));
        if (ArmsOf(source).Exists(IsMatch) && !T(place).IsOpen && !ArmsOf(place).Exists(IsMatch) && ArmsOf(place).Exists(arm => T(arm).Only(Kinds.Array | Kinds.Object)))
            return Emit(new Op(OpKind.Claim) { Operands = [value], From = T(source), Detail = "the groups of a match", Relies = Relies.LibraryHolds, At = At(node) }, T(place));
        if (source == place || value is Operand.Constant || T(place) is var wanted && (wanted.IsOpen || wanted.Only(Kinds.Primitive)) || (T(source).Only(Kinds.Primitive | Kinds.Function) && (T(source).Kinds & ~wanted.Kinds) == 0) || (source.Flags & TypeFlags.Any) != 0)
            return value;
        // A promise that an async function returns is waited for.
        var ownership = Owned(written);
        // spec: CMP-HIL-006(12,13). A factory allocates its result before the caller
        // chooses a view. A write must still fit the factory's existing field slots.
        if (ownership != Ownership.Shared && written.Kind == Kind.CallExpression &&
            source.Symbol?.Declarations is [{ Kind: Kind.ObjectLiteralExpression }] &&
            !IsOnlyRead(node) && shapes.SharedView(source, place, false) is (HilShapes.IsWrittenSo, _))
            ownership = Ownership.Shared;
        // spec: CMP-HIL-006(12,16). A constructed object keeps the
        // fields its class declares. Even a fresh instance cannot take
        // a write forbidden by those fields through a different view.
        if (ownership == Ownership.Outer && written.Kind == Kind.NewExpression &&
            source.Symbol is { Flags: var flags } && (flags & SymbolFlags.Class) != 0 && !IsOnlyRead(node))
        {
            // A freshly constructed class cannot be an arm that
            // requires a field it does not have. Optional fields
            // and narrower writes to existing fields remain checked.
            if ((place.Flags & TypeFlags.Union) != 0 && SymbolOf(written.ExpressionSlot!) == source.Symbol)
            {
                var possible = place.Types().Where(arm => (arm.Flags & TypeFlags.Object) == 0 ||
                    checker.GetPropertiesOf(arm).All(field => (field.Flags & SymbolFlags.Optional) != 0 ||
                        checker.GetPropertyOfType(source, field.Name) != null)).ToList();
                if (possible.Count != 0) place = checker.GetUnionType(possible);
            }
            // A fresh instance can be partitioned by a readonly data
            // field. Retain the shared-write check whenever the view
            // can write to the instance or observe a changing member.
            if (!ArmsOf(place).TrueForAll(arm => checker.GetIndexInfosOf(arm).Count == 0 &&
                checker.GetPropertiesOf(arm).All(field => checker.IsReadonlySymbol(field) &&
                    checker.GetPropertyOfType(source, field.Name) is { } declared && checker.IsReadonlySymbol(declared))))
                ownership = Ownership.Shared;
        }
        if (node.Parent is { Kind: Kind.ReturnStatement or Kind.ArrowFunction } && function.IsAsync && checker.GetAwaitedType(source) is { } awaited)
        {
            source = awaited;
            if (MakesArrayTask(written)) ownership = Ownership.Outer;
        }
        if (IsLoosened(source, place, node))
            return Emit(new Op(OpKind.View) { Operands = [value], Name = wanted.Text, From = T(source), Detail = HilShapes.IsWrittenSo, Relies = Relies.ViewHolds, At = At(node) }, wanted);
        if (ownership == Ownership.Shared && FreshRecordResult(written, source, place)) ownership = Ownership.Whole;
        if (Recording != null) shapes.Comparisons = [];
        var doubt = shapes.Doubt(source, place, ownership, () => IsOnlyRead(node), () => WritesBack(node, source));
        if (Recording != null)
        {
            if (shapes.Comparisons is { Count: > 0 } checks)
                Recording.Sites.Add(new(function, value, At(node), Recording.Emitted.Count, checks));
            shapes.Comparisons = null;
        }
        if (doubt is not var (reason, path) || RestFits(written, source, place))
        {
            function.ProvenViews++;
            return value;
        }
        var view = new Op(OpKind.View) { Operands = [value], Name = wanted.Text, From = T(source),
            Detail = Explained(), Path = path, Relies = Relies.ViewHolds, At = At(node) };
        if (ViewChecks != null && (view.Detail is HilShapes.CanWrite or HilShapes.IsWrittenSo or
                HilShapes.CanTakeAway or "is taken away" || view.Detail == HilShapes.CanChange &&
                checker.GetIndexInfosOf(source).Count != 0) &&
            ReferenceEquals(view.From, value.TypeOf) && wanted.Kinds is Kinds.Array or Kinds.Object &&
            wanted.Kinds == view.From.Kinds)
            ViewChecks.Add(new(function, view, shapes.Contracts, source, place));
        return Emit(view, wanted);

        string Explained() => written.Kind == Kind.NewExpression && source.Symbol is { Flags: var made } symbol && (made & SymbolFlags.Class) != 0 &&
            SymbolOf(written.ExpressionSlot!) == symbol && shapes.LacksOptional(source, place)
            ? HilShapes.NewWithoutOptional : shapes.ExplainView(source, place, reason);
    }
}
