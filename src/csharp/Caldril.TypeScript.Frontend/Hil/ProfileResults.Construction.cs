using Caldril.TypeScript.Frontend.Findings;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class ProfileResults
{
    private static Node? ImplementationOf(Node declaration) => declaration.Kind == Kind.Constructor
        ? declaration.Parent!.Members().FirstOrDefault(d => d.Kind == Kind.Constructor && d.BodySlot != null)
        : AstQueries.Implementation(declaration.Symbol(), declaration);

    // spec: CMP-HIL-006(9), CMP-HIL-014(10). TypeScript can compare a
    // method parameter in either direction. A call through its published
    // overload may supply any of the promised inputs to this one body.
    private void CheckOverloadParameters(Node overload, Node body)
    {
        var promised = checker.GetSignatureFromDeclarationOf(overload);
        var actual = checker.GetSignatureFromDeclarationOf(body);
        // A generic body needs the relationships between the promised
        // inputs, including both x: T and f: (x: T) => void. A fixed body
        // accepts the base types with the usual checked conversions.
        if (actual.TypeParameters is { Count: > 0 }) actual = checker.ImplementationFor(actual, promised, proveResult: false);
        else promised = checker.GetBaseSignature(promised);
        if (!checker.IsTypeAssignableTo(checker.GetRestTypeAtPosition(promised, 0, false), AcceptedBy(actual)))
            rule(overload, "Declaring an overload whose arguments the implementation cannot accept",
                "Widen the implementation parameters to accept all declared arguments.", Refusals.OverloadImplementation);
    }

    // spec: CMP-HIL-012(6), CMP-HIL-014(10). TypeScript allows a
    // shorter signature to ignore trailing arguments. An overload can
    // hide implementation parameters which consume those arguments.
    // A constructor can also be widened by TypeScript's bivariant
    // comparison even when it has a single declared signature.
    private void CallableValue(Node value)
    {
        if (value.Parent?.ExpressionSlot == value && value.Parent.Kind is
            Kind.NewExpression or Kind.CallExpression or Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
            return;
        var visible = At(value);
        var source = value.Kind == Kind.Identifier && (visible.Flags & TypeFlags.Object) != 0 &&
            checker.GetResolvedSymbol(value).ValueDeclaration is { Kind: Kind.VariableDeclaration, TypeSlot: not null }
            ? At(InitialValue(value)) : visible;
        if (source.Symbol is not { Flags: var flags } symbol ||
            (flags & (SymbolFlags.Class | SymbolFlags.Function | SymbolFlags.Method)) == 0 || builtin(symbol)) return;
        var kind = (flags & SymbolFlags.Class) != 0 ? SignatureKind.Construct : SignatureKind.Call;
        var signatures = checker.GetSignaturesOfType(source, kind);
        if (signatures.Count == 0 || signatures[0].Declaration is not { } declaration) return;
        var single = signatures.Count == 1 && visible == source && !CompilerTags.Has(declaration, CompilerTags.Overload) &&
            !(declaration.Kind == Kind.Constructor ? declaration.Parent!.Members().Count(m => m.Kind == Kind.Constructor) > 1 :
                AstQueries.IsOverload(declaration));
        if (single && kind == SignatureKind.Call) return;
        if (checker.GetContextualTypeOf(value) is not { } context || source == context) return;
        var body = ImplementationOf(declaration);
        // A method read through an interface has only signatures there.
        // An unmodified receiver can still give us the actual body and
        // therefore the number and types of arguments it can observe.
        if (body == null && declaration.Kind == Kind.MethodSignature &&
            InitialValue(value) is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } access &&
            MemberName(access) is { } name &&
            checker.GetPropertyOfType(At(InitialValue(access.ExpressionSlot!)), name)?.ValueDeclaration is
                { Kind: Kind.MethodDeclaration } method)
            body = ImplementationOf(method);
        var implementation = body != null ? checker.GetSignatureFromDeclarationOf(body) : null;
        foreach (var target in checker.GetSignaturesOfType(checker.GetNonNullableType(context), kind))
        {
            // The ordinary arity gate handles a missing argument. Here the
            // declared parameter must accept the values at each shared slot.
            if (single && HilShapes.TakesAll(checker, signatures[0], target)) continue;
            var observed = Math.Min(Width(target), ImplementationWidth());
            var arguments = checker.GetRestTypeAtPosition(target, 0, false);
            if (kind == SignatureKind.Call)
            {
                if (signatures.Any(s => s == target || Width(s) >= observed &&
                    checker.IsSignatureAssignableTo(s, target, ignoreReturnTypes: false))) continue;
                // A shorter overload does not hide a conflicting input when
                // the body itself accepts the whole call and gives its result.
                if (implementation != null && checker.IsTypeAssignableTo(arguments, AcceptedBy(implementation)) &&
                    checker.IsSignatureAssignableTo(implementation, target, ignoreReturnTypes: false)) continue;
                rule(value, "Using a callback that cannot accept all supplied arguments",
                    "Wrap it in an arrow that passes only the accepted arguments.",
                    visible == source ? Refusals.OverloadImplementation : Refusals.ErasedCallback);
                return;
            }
            if (signatures.Any(ctor => ctor == target || Width(ctor) >= observed && (ctor.TypeParameters is { Count: > 0 }
                ? checker.IsSignatureAssignableTo(ctor, target, ignoreReturnTypes: false)
                : checker.IsTypeAssignableTo(arguments, AcceptedBy(ctor))))) continue;
            rule(value, single
                    ? "Using a constructor that cannot accept all supplied arguments"
                    : "Passing arguments that no constructor overload accepts",
                $"Use a constructor signature of '{symbol.Name}' that accepts '{checker.TypeToString(arguments)}'.",
                Refusals.OverloadedConstructorValue);
            return;
        }

        int Width(Signature signature) => checker.HasEffectiveRestParameter(signature) ? int.MaxValue : checker.GetParameterCount(signature);

        int ImplementationWidth()
        {
            if (implementation != null) return Width(implementation);
            if (project.FromContract(declaration) && (kind == SignatureKind.Construct
                ? (project.Definition(declaration.Parent!.Symbol()!) as Operand.Made)?.Class.Functions.Find(f => f.Kind == FunctionKind.Constructor)
                : project.ImportedMember(declaration, declaration.NameSlot?.Text) ??
                    (project.Definition(symbol) as Operand.Code)?.Function) is { } function)
                return function.Parameters is [.., { IsRest: true }] ? int.MaxValue : function.Parameters.Count;
            return int.MaxValue;
        }
    }

    // spec: CMP-HIL-014(9). In a static body the source checker sees the
    // declaring constructor. The receiver selects the one actually invoked.
    private void InheritedCall(Node call, Node receiver)
    {
        if (checker.GetResolvedSignatureAt(call)?.Declaration is not
            { Kind: Kind.MethodDeclaration, Parent: { } owner } method ||
            !HasSyntacticModifier(method, ModifierFlags.Static) || !IsClassLike(owner)) return;
        // An annotation on a binding can expose a base constructor.
        // It does not make that constructor the receiver of the call.
        var origin = InitialValue(receiver);
        // A super call starts lookup on the base and supplies the
        // invoking class as the receiver, including inside an arrow.
        var type = origin.Kind == Kind.SuperKeyword && GetThisContainer(origin, false, false).Parent is { } enclosing &&
            IsClassLike(enclosing) && enclosing.Symbol() is { } derived ? checker.GetTypeOfSymbol(derived) : At(origin);
        if (type.Symbol?.ValueDeclaration is not { Kind: Kind.ClassDeclaration or Kind.ClassExpression })
            type = checker.GetBaseConstraintOfType(At(receiver)) ?? At(receiver);
        if (type.Symbol?.ValueDeclaration is not { } actual || !IsClassLike(actual)) return;
        if (actual == owner)
        {
            // A class created in a function is refused at its declaration.
            if (origin == owner || FindAncestor(owner.Parent, IsFunctionLikeDeclaration) != null) return;
            var binding = checker.GetSymbolAtLocationOf(origin);
            if (binding != null && (binding.Flags & SymbolFlags.Alias) != 0) binding = checker.ResolveAlias(binding);
            if (binding?.ValueDeclaration == owner) return;
        }
        var constructors = checker.GetSignaturesOfType(type, SignatureKind.Construct);
        if (method.Symbol()?.ValueDeclaration is { BodySlot: not null } implementation) method = implementation;
        if (method.BodySlot is { } body)
        {
            CheckBody(body);
            if (PrivateRead(body)) Rebinding();
        }
        else if (project.ImportedMember(method, method.NameSlot?.Text) is { } code)
        {
            // spec: CMP-HIL-014(9). Only arrows keep the enclosing
            // method's receiver. Their bodies have separate HIL entries.
            var pending = new Stack<Function>([code]);
            HashSet<Function> seen = [];
            var constructs = false;
            var readsPrivate = false;
            while (pending.TryPop(out var current))
            {
                if (!seen.Add(current)) continue;
                foreach (var step in Program.Walk(current.Body))
                {
                    if (step is { Kind: OpKind.Function, Function: { Kind: FunctionKind.Arrow } nested })
                        pending.Push(nested);
                    if (step.Operands is not [Operand.Named { Variable.Kind: VariableKind.This }, ..]) continue;
                    constructs |= step.Kind is OpKind.New or OpKind.Return;
                    readsPrivate |= step.Kind == OpKind.Read && step.Name?.StartsWith('#') == true;
                }
            }
            if (constructs) CheckContract();
            if (readsPrivate) Rebinding();
        }

        void CheckBody(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind is Kind.NewExpression or Kind.ReturnStatement && node.ExpressionSlot is { } target &&
                SkipParentheses(target).Kind == Kind.ThisKeyword && GetThisContainer(target, false, false) == method)
            {
                if (node.Kind == Kind.NewExpression)
                    CheckArguments(ArgumentTuple(node.ArgumentsList ?? []));
                else if (checker.GetSignaturesOfType(checker.GetReturnTypeOfSignature(checker.GetResolvedSignatureAt(call)!),
                        SignatureKind.Construct).Count != 0)
                    CheckContract();
            }
            foreach (var child in node.Children) CheckBody(child);
        }

        void CheckContract()
        {
            if (owner.Symbol() is not { } symbol) return;
            foreach (var expected in checker.GetSignaturesOfType(checker.GetTypeOfSymbol(symbol), SignatureKind.Construct))
                if (!CheckArguments(checker.GetRestTypeAtPosition(expected, 0, false))) break;
        }

        bool CheckArguments(Type arguments)
        {
            if (!HasSyntacticModifier(actual, ModifierFlags.Abstract) && constructors.Any(ctor =>
                (ctor.Flags & SignatureFlags.Abstract) == 0 &&
                (ctor.Declaration is not { } node || !HasSyntacticModifier(node, ModifierFlags.Private | ModifierFlags.Protected)) &&
                (ctor.TypeParameters is { Count: > 0 } || checker.IsTypeAssignableTo(arguments, AcceptedBy(ctor))))) return true;
            rule(call, "Calling an inherited static method with an incompatible constructor",
                $"The constructor of '{actual.NameSlot?.Text}' must be accessible and accept '{checker.TypeToString(arguments)}'. Match the inherited constructor signature.",
                Refusals.InheritedStaticConstructor);
            return false;
        }

        // spec: CMP-HIL-006(15). A private static name belongs to its
        // declaring constructor. An inherited call binds this to the subclass.
        void Rebinding() => rule(call, "Calling an inherited static method that reads a private static member through this",
            "Read the private member through its declaring class.", Refusals.StaticReceiverRebinding);

        bool PrivateRead(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node is { Kind: Kind.PropertyAccessExpression, NameSlot.Kind: Kind.PrivateIdentifier } &&
                SkipParentheses(node.ExpressionSlot!).Kind == Kind.ThisKeyword &&
                GetThisContainer(node.ExpressionSlot!, false, false) == method &&
                Checker.GetAssignmentTargetKind(node) != AssignmentKind.Definite) return true;
            return node.Children.Any(PrivateRead);
        }
    }

    // A tuple retains optional positions and variadic tails. A free spread
    // can supply zero items, so cannot establish a required parameter.
    private Type ArgumentTuple(IReadOnlyList<Node> args)
    {
        var types = new List<Type>();
        var elements = new List<TupleElementInfo>();
        foreach (var arg in args)
        {
            var spread = arg.Kind == Kind.SpreadElement;
            var type = At(spread ? arg.ExpressionSlot! : arg);
            var flags = spread ? ElementFlags.Variadic : ElementFlags.Required;
            if (spread && !checker.IsArrayLikeType(type))
            {
                type = checker.GetIterationTypesOfIterable(type, IterationUse.Spread, null).YieldType ?? checker.UnknownType;
                flags = ElementFlags.Rest;
            }
            types.Add(type);
            elements.Add(new(flags, null));
        }
        return checker.CreateTupleTypeEx(types, elements, false);
    }

    // A JavaScript function can ignore trailing arguments. A declared
    // rest parameter observes them and imposes its own type instead.
    private Type AcceptedBy(Signature signature)
    {
        var parameters = checker.GetRestTypeAtPosition(signature, 0, false);
        return checker.HasEffectiveRestParameter(signature) ? parameters :
            checker.CreateTupleTypeEx([parameters, checker.UnknownType],
                [new(ElementFlags.Variadic, null), new(ElementFlags.Rest, null)], false);
    }
}
