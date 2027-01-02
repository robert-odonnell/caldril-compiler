using Caldril.TypeScript.Frontend.Findings;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // Services are identified by their declaration files. The containing
    // image is assigned at final link, including for a re-exported token.
    internal readonly record struct ServiceName(string File, string Name);
    internal sealed record ServiceToken(ServiceName Key, ServiceName Interface, TokenDefinition Token, Caldril.Shapes.Ty Shape);
    internal Dictionary<ServiceName, ServiceToken> Services { get; } = [];
    internal Dictionary<ServiceName, ServiceToken> LocalServices { get; } = [];
    internal List<(ServiceToken Service, Class Code, Place At)> LocalProviders { get; } = [];
    internal Dictionary<Target, ServiceToken> Discovery { get; } = new(ReferenceEqualityComparer.Instance);
    internal List<(ServiceToken Service, Class Code, Place At)> Providers { get; } = [];

    // spec: CMP-TOKEN-003(1). An immutable name for providers keeps the
    // intrinsic's identity. A signature alone never identifies the function.
    private readonly Dictionary<Symbol, bool> providerNames = [];

    internal bool NamesProviders(Checker checker, Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((symbol.Flags & SymbolFlags.Alias) != 0) symbol = checker.ResolveAlias(symbol);
        if (symbol.Name == "providers" && Builtin(symbol)) return true;
        if (symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, Parent.Flags: var flags } declared ||
            (flags & NodeFlags.Const) == 0) return false;
        if (providerNames.TryGetValue(symbol, out var known)) return known;
        providerNames[symbol] = false;
        return providerNames[symbol] = declared.InitializerSlot is { } value
            ? SkipParentheses(value) is { Kind: Kind.Identifier or Kind.PropertyAccessExpression } name &&
                checker.GetSymbolAtLocationOf(name) is { } source && NamesProviders(checker, source)
            : Definition(symbol) is Operand.Named { Variable: { Kind: VariableKind.Const } variable } &&
                variable.Owner.Body.Any(op => op is { Kind: OpKind.Declare, Detail: "intrinsic", Name: "providers" } &&
                    op.Variable == variable);
    }

    // spec: CMP-TOKEN-002(2). Check the token's binding before building the body.
    internal void CheckTokenUses(Checker checker, DiagnosticBag errors)
    {
        if (!project.Files.Any(file => file.Text.Contains("Provision", StringComparison.Ordinal) ||
                file.Text.Contains("provide", StringComparison.Ordinal) || file.Text.Contains(@"\u", StringComparison.Ordinal)) &&
            Contracts.Count == 0)
            return;
        foreach (var file in layout.Files) Visit(file.File);

        void Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (Checker.IsIntrinsicJsxTag(node)) return;
            // spec: CMP-TOKEN-002(1,2). A token never occupies a parameter,
            // field or local. Check the annotation even when the binding
            // is unused and no service slot would reach the linked image.
            if (node is { Kind: Kind.TypeReference, NameSlot: { } name } &&
                checker.GetSymbolAtLocationOf(name) is { Name: "Provision" } marker && Builtin(marker))
            {
                var service = node.TypeArguments() is [var named] ? checker.GetTypeFromTypeNode(named).Symbol : null;
                if (node.Parent is not { Kind: Kind.VariableDeclaration } declaration ||
                    declaration.TypeSlot != node || !TokenDeclaration(declaration, checker))
                    spans.Error(errors, node, "Declare a provision token as a top-level const of type Provision<T> initialized with Symbol and a string literal (CMP-TOKEN-002(1)).",
                        Refusals.ProvisionTokenUse);
                else if (ServiceProblem(service, out _) is { } problem)
                    spans.Error(errors, node, problem, Refusals.ProvisionTokenInterface);
            }
            if (node.Kind is Kind.Identifier or Kind.PropertyAccessExpression &&
                (node.Parent?.Kind == Kind.ShorthandPropertyAssignment ||
                    IsExpressionNode(node) && !IsDeclarationNameOrImportPropertyName(node) && !IsRightSideOfQualifiedNameOrPropertyAccess(node)) &&
                checker.GetSymbolAtLocationOf(node) is { } function && NamesProviders(checker, function) && !AstQueries.IsCallee(node))
            {
                var value = node;
                while (value.Parent is { Kind: Kind.ParenthesizedExpression } outer) value = outer;
                if (value.Parent is not { Kind: Kind.VariableDeclaration, NameSlot.Kind: Kind.Identifier, Parent.Flags: var flags } ||
                    (flags & NodeFlags.Const) == 0)
                    spans.Error(errors, node, "'providers' is a value only as a constant that names it, as in 'const find = providers'.",
                        Refusals.ProvidersFunctionValue);
            }
            if (node is { Kind: Kind.CallExpression, ExpressionSlot: { } callee } &&
                checker.GetSymbolAtLocationOf(SkipParentheses(callee)) is { } called && IsServiceCall(called))
            {
                if (!NamesProviders(checker, called) && node.Parent is not { Kind: Kind.ExpressionStatement, Parent: SourceFile })
                    spans.Error(errors, node, "'provide' is a statement of its own at the top level of a file (CMP-TOKEN-004(2)).", Refusals.ProvideAtTopLevel);
                else if (NamesProviders(checker, called) && node.ArgumentsList is not [{ Kind: Kind.Identifier or Kind.PropertyAccessExpression }])
                {
                    spans.Error(errors, node, "'providers' takes a token by its name, as in 'providers(Parts)' (CMP-TOKEN-003(1)).", Refusals.ProvidersArgument);
                    return;
                }
            }
            if (node.Kind is Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression &&
                (node.Parent?.Kind == Kind.ShorthandPropertyAssignment ||
                    IsExpressionNode(node) && !IsDeclarationNameOrImportPropertyName(node) && !IsRightSideOfQualifiedNameOrPropertyAccess(node)) &&
                checker.GetTypeAtLocation(node).Symbol is { Name: "Provision" } token && Builtin(token) &&
                !TokenOperand(node) && node.Parent?.Kind != Kind.ExportAssignment)
                spans.Error(errors, node, "A token is used only in 'provide(...)' and in 'providers(...)' (CMP-TOKEN-002(2)).", Refusals.ProvisionTokenUse);
            foreach (var child in node.Children) Visit(child);
        }

        bool IsServiceCall(Symbol called) => called.Name == "provide" && Builtin(called) || NamesProviders(checker, called);

        bool TokenOperand(Node node) => node.Kind is Kind.Identifier or Kind.PropertyAccessExpression &&
            node.Parent is { Kind: Kind.CallExpression, ArgumentsList: [var first, ..], ExpressionSlot: { } callee } &&
            first == node && checker.GetSymbolAtLocationOf(SkipParentheses(callee)) is { } intrinsic && IsServiceCall(intrinsic) &&
            checker.GetSymbolAtLocationOf(node) is { } symbol &&
            ((symbol.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAlias(symbol) : symbol)?.ValueDeclaration is { } declaration &&
            IsProvision(declaration, checker) && TokenDeclaration(declaration, checker);
    }

    internal bool TokenDeclaration(Node declaration, Checker checker) =>
        TokenSyntax.IsTopLevelConst(declaration) &&
        (declaration.InitializerSlot is null && IsLinked(GetSourceFileOfNode(declaration)!) ||
         declaration.InitializerSlot is { } value && SkipParentheses(value) is { Kind: Kind.CallExpression } call &&
         TokenSyntax.IsLiteralCall(call) && checker.GetSymbolAtLocationOf(SkipParentheses(call.ExpressionSlot!)) is
             { Name: "Symbol" } symbol && Builtin(symbol));

    internal bool IsProvision(Node declaration, Checker checker) =>
        declaration.TypeSlot is { Kind: Kind.TypeReference, NameSlot: { } name } &&
        checker.GetSymbolAtLocationOf(name) is { Name: "Provision" } token && Builtin(token);

    internal ServiceToken AddService(ServiceName key, ServiceName service, Caldril.Shapes.Ty shape)
    {
        if (Services.TryGetValue(key, out var known))
        {
            if (known.Interface != service) throw new InvalidDataException($"Conflicting service for '{key.File}/{key.Name}'.");
            return known;
        }
        var identity = new ModuleTypeIdentity.Nominal(new(project.ModuleName), new([service.File]), service.Name, 0);
        var definition = new TokenDefinition(new(new SymbolOwnerIdentity.Namespace(new(project.ModuleName), new([key.File])),
            key.Name, SymbolDeclarationKind.Token, 0), new(identity, ModuleNullability.Oblivious), TokenKind.Provision);
        Symbols.Add(definition);
        return Services[key] = new(key, service, definition, shape);
    }

    // spec: CMP-TOKEN-002(1). A renamed import still names its original declaration.
    private string? ServiceProblem(Symbol? service, out ServiceName contract)
    {
        contract = default;
        if (service?.Declarations is not [{ Kind: Kind.InterfaceDeclaration, Parent: SourceFile source } declared] ||
            declared.TypeParameters().Count != 0 || NativeInterface.Is(service) || declared.Members().Count == 0)
            return ProvisionInterface.NotAnInterface;
        var file = ContractModule(source)?.File ?? source.FileName;
        contract = new ServiceName(file, service.Name);
        if (Contracts.TryGetValue(source, out var declaring) &&
            !declaring.Unit.Project.LocalServices.Values.Any(t => t.Interface.File == file && t.Interface.Name == service.Name))
            return ProvisionInterface.NotPublished(new(new(declaring.Unit.Code.Name), new([file]), service.Name, 0));
        return null;
    }

    internal ServiceToken Register(Symbol binding, Symbol service, Caldril.Shapes.Ty shape)
    {
        if (ServiceProblem(service, out var contract) is { } problem)
            throw new SourceRefusal(binding.ValueDeclaration, problem, Refusals.ProvisionTokenInterface);
        var file = GetSourceFileOfNode(binding.ValueDeclaration!)!;
        var key = new ServiceName(ContractModule(file)?.File ?? file.FileName, binding.Name);
        if (Contracts.TryGetValue(file, out var owner))
        {
            if (!owner.Unit.Project.LocalServices.TryGetValue(key, out var token) || token.Interface != contract)
                throw new SourceRefusal(binding.ValueDeclaration, $"The token '{binding.Name}' has no matching service declaration. Rebuild '{owner.Unit.Code.Name}'.");
            return AddService(key, token.Interface, token.Shape);
        }
        return LocalServices[key] = AddService(key, contract, shape);
    }

    internal void MergeServices(HilProject other)
    {
        ServiceToken Local(ServiceToken token) => AddService(token.Key, token.Interface, token.Shape);
        foreach (var token in other.LocalServices.Values) Local(token);
        foreach (var (target, token) in other.Discovery) Discovery.Add(target, Local(token));
        foreach (var (token, code, at) in other.LocalProviders) Providers.Add((Local(token), code, at));
    }

    // spec: CMP-TOKEN-004(2). Follow the named implements and extends
    // edges. Structural assignability alone does not register a class.
    internal void CheckProvider(Checker checker, Node at, Symbol provider, Type service)
    {
        void Refuse(string message) => throw new SourceRefusal(at, message, Refusals.ProvideDeclaration);
        var declaration = provider.ValueDeclaration!;
        if (GetSourceFileOfNode(declaration) != GetSourceFileOfNode(at))
            Refuse("'provide' takes a class that this file declares. Write it in the file of the class (CMP-TOKEN-004(2)).");
        if (!HasSyntacticModifier(declaration, ModifierFlags.Export) &&
            !(GetSourceFileOfNode(declaration)?.Symbol() is { } module && ProjectDeclarations.Targets(module, new CheckedView(checker))
                .Any(target => target.ValueDeclaration == declaration)))
            Refuse("'provide' takes a class that this file exports. Write 'export' before the class (CMP-TOKEN-004(2)).");
        var implemented = false;
        var seen = new HashSet<Symbol>();
        Node? constructor = null;
        for (Symbol? current = provider; current?.ValueDeclaration is { } def && seen.Add(current);
            current = checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(current)) is [var parent, ..] ? parent.Symbol : null)
        {
            constructor ??= def.Members().FirstOrDefault(static member => member.Kind == Kind.Constructor && member.BodySlot != null);
            foreach (var clause in def.HeritageClausesList ?? [])
                if (clause.OperatorKind == Kind.ImplementsKeyword)
                    foreach (var heritage in clause.TypesList ?? [])
                        implemented |= Extends(checker.GetTypeFromTypeNode(heritage));
        }
        bool Extends(Type type)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return type.Symbol == service.Symbol || type.Symbol is { } symbol && seen.Add(symbol) &&
                checker.GetBaseTypesOf(type).Any(Extends);
        }
        if (declaration.TypeParameters().Count != 0 || HasSyntacticModifier(declaration, ModifierFlags.Abstract) ||
            constructor != null && HasSyntacticModifier(constructor, ModifierFlags.Private | ModifierFlags.Protected))
            Refuse("'provide' makes an instance of the class, so the class is not abstract or generic and its constructor is public (CMP-TOKEN-004(2)).");
        if (constructor != null && constructor.Parameters().Any(static p => p.DotDotDotTokenSlot == null && p.QuestionTokenSlot == null && p.InitializerSlot == null))
            Refuse($"Declare a public constructor callable without arguments on '{provider.Name}' (CMP-TOKEN-004(2)).");
        if (!implemented || !checker.IsTypeAssignableTo(checker.GetDeclaredTypeOfSymbol(provider), service))
            Refuse($"The provided class must implement '{service.Symbol!.Name}' (CMP-TOKEN-004(2)). Add 'implements {service.Symbol.Name}' to '{provider.Name}' or its base class.");
    }
}

internal sealed partial class HilBuilder
{
    private readonly HashSet<Symbol> serviceInterfaces = [];

    private (HilProject.ServiceToken Token, Type Service) Service(Symbol binding)
    {
        if (binding.ValueDeclaration is not { } declaration || !Project!.IsProvision(declaration, checker) ||
            declaration.TypeSlot!.TypeArguments() is not [var named] ||
            checker.GetTypeFromTypeNode(named) is not { Symbol: { } service } type)
            throw new SourceRefusal(binding.ValueDeclaration, "'provide' or 'providers' takes a token by its name. Declare a Provision<T> constant first.",
                Refusals.ProvisionTokenUse);
        if (!Project.TokenDeclaration(declaration, checker))
            throw new SourceRefusal(binding.ValueDeclaration, "Declare the token as a top-level const of type Provision<T> initialized with Symbol and a string literal.");
        serviceInterfaces.Add(service);
        return (Project.Register(binding, service, storage.Of(type)), type);
    }

    // spec: CMP-TOKEN-003(1), CMP-TOKEN-004(2). The operands are names
    // in the module contract. Neither call evaluates an arbitrary expression.
    private Operand.Temp ServiceCall(Node node, Target.Library target)
    {
        if (node.ArgumentsList is not [{ Kind: Kind.Identifier or Kind.PropertyAccessExpression } name, ..] || node.TypeArguments().Count != 0 ||
            (node.Flags & NodeFlags.OptionalChain) != 0 || SymbolOf(name) is not { } binding)
            throw new SourceRefusal(node, $"Pass a provision token name directly to {target.Name}.");
        var (token, service) = Service(binding);
        if (target.Name == "providers" && node.ArgumentsList.Count == 1)
            Project!.Discovery.Add(target, token);
        else if (target.Name == "provide" && node.Parent is { Kind: Kind.ExpressionStatement, Parent: SourceFile } &&
            node.ArgumentsList is [_, { Kind: Kind.Identifier } implementation] && ProvidedClass(implementation) is
                { ValueDeclaration: { Kind: Kind.ClassDeclaration } declared } symbol)
        {
            Project!.CheckProvider(checker, implementation, symbol, service);
            var code = ClassOf(declared);
            if (Project.LocalProviders.Any(p => p.Service.Key == token.Key && p.Code == code))
                throw new SourceRefusal(node, "This class is given to the same token twice. Leave one of them out (CMP-TOKEN-004(3)).", Refusals.ProvideDeclaration);
            Project.LocalProviders.Add((token, code, At(node)));
            Project.Providers.Add((token, code, At(node)));
        }
        else throw new SourceRefusal(node, "Use provide at file scope with an exported class implementing the service and a public parameterless constructor.", Refusals.ProvideDeclaration);
        return Emit(new Op(OpKind.Call) { Target = target, At = At(node) }, T(TypeAt(node)));
    }

    // spec: CMP-TOKEN-004(2,3). A local const naming a class has the
    // same declaration and the same duplicate check as its initializer.
    private Symbol? ProvidedClass(Node name)
    {
        var symbol = SymbolOf(name);
        while (symbol?.ValueDeclaration is { Kind: Kind.VariableDeclaration, InitializerSlot: { } value } binding &&
            TokenSyntax.IsTopLevelConst(binding) && GetSourceFileOfNode(binding) == GetSourceFileOfNode(name) &&
            value.End <= name.Pos && SkipParentheses(value) is { Kind: Kind.Identifier } earlier)
        {
            name = earlier;
            symbol = SymbolOf(name);
        }
        return symbol;
    }
}
