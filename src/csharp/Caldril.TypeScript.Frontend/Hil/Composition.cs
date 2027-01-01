using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Diagnostics;
using Diagnostic = Caldril.Diagnostics.Diagnostic;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using static Caldril.TypeScript.Frontend.Projects.ComposedInterfaces;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal sealed record Composing(int Index, ServiceName Interface, string? ReadProperty);

    // spec: CMP-SOURCE-009(5). Both a direct call and a call through a
    // variable must enforce the rule at the entry of the same function.
    internal Dictionary<Function, Composing> Composers { get; } = [];
    internal Dictionary<(Class Code, ServiceName Interface), string?> Eligibility { get; } = [];
    internal Dictionary<Node, Composing> CompositionSites { get; } = [];
    internal Dictionary<(Node Declaration, ServiceName Interface), string?> ClassVerdicts { get; } = [];

    private void CheckComposition(Checker checker, DiagnosticBag diagnostics)
    {
        var contracts = new Dictionary<ServiceName, string?>();
        foreach (var unit in Link!.Libraries)
            foreach (var composer in unit.Project.Composers.Values)
                contracts.TryAdd(composer.Interface, composer.ReadProperty);
        foreach (var file in layout.Files)
            if (file.File.SourceText.Contains("@" + Tag, StringComparison.Ordinal)) CheckTags(file.File);
        if (contracts.Count == 0 || diagnostics.HasErrors) return;

        var classes = new CompositionClassFacts(layout, checker);
        var bases = new HashSet<Symbol>();
        var calls = new List<(Node Call, Composing Role, string Name)>();
        foreach (var file in layout.Files) Visit(file.File);
        // A rejected declaration has no eligibility record. Diagnosing a
        // call now would incorrectly claim it lacks the declared interface.
        if (diagnostics.HasErrors) return;
        foreach (var (call, role, name) in calls)
        {
            if (call.ArgumentsList is not { } args || role.Index >= args.Count) continue;
            var argument = SkipParentheses(args[role.Index]);
            if (argument.Kind == Kind.ObjectLiteralExpression)
            {
                spans.Error(diagnostics, argument, $"An object literal cannot be given to '{name}', which runs when the program is built and needs a class. " +
                    $"Declare a class that implements '{role.Interface.Name}'.", Refusals.ComposedInterfaceClass);
                continue;
            }
            var generator = Constructed(argument);
            ImmutableArray<string> route = [];
            var projectScoped = false;
            if (generator == null)
            {
                var source = SkipParentheses(Constant(argument)?.InitializerSlot ?? argument);
                if (Factory(source) is not { } factory || FactoryReturn(factory.Method) is not { } returned) continue;
                generator = Constructed(returned);
                route = [factory.Method.Kind == Kind.MethodDeclaration
                    ? $"{factory.Method.Parent!.NameSlot?.Text ?? "default"}.{factory.Method.NameSlot!.Text}()"
                    : $"{factory.Method.NameSlot!.Text}()"];
                projectScoped = factory.Scoped;
            }
            if (generator?.ValueDeclaration is not { } declaration) continue;
            var imported = FromContract(declaration);
            string? reason = null;
            var known = imported
                ? Definition(generator) is Operand.Made(var code) && Contracts[GetSourceFileOfNode(declaration)!].Unit.Project.Eligibility.TryGetValue((code, role.Interface), out reason)
                : ClassVerdicts.TryGetValue((declaration, role.Interface), out reason);
            if (!known) reason = $"it does not declare that it implements '{role.Interface.Name}'";
            if (reason == null) continue;
            if (route.IsEmpty && IsUnguardedComposition(call))
                ReportIneligible(layout, spans, diagnostics, call, generator, declaration, name, reason);
            else if (!imported)
            {
                var data = new CompositionDiagnosticData(generator.Name, CompositionLocation(layout, spans, declaration), name, reason, route);
                diagnostics.Report(new Diagnostic(DiagnosticCode.IneligibleGenerator, DiagnosticSeverity.Warning, spans.Of(call),
                    CompositionMessage(data, warning: true, projectScoped), []) { Data = data });
            }
        }

        ServiceName? Identity(Symbol symbol)
        {
            if (symbol.Declarations is not [{ Kind: Kind.InterfaceDeclaration, Parent: SourceFile file } declaration] ||
                declaration.TypeParameters().Count != 0 || NativeInterface.Is(symbol)) return null;
            return new(ContractModule(file)?.File ?? file.FileName, symbol.Name);
        }

        void CheckTags(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.MethodSignature or Kind.PropertyDeclaration
                or Kind.PropertySignature or Kind.Constructor or Kind.GetAccessor or Kind.SetAccessor or Kind.VariableStatement
                or Kind.InterfaceDeclaration or Kind.ClassDeclaration or Kind.TypeAliasDeclaration or Kind.EnumDeclaration
                or Kind.ModuleDeclaration && TagOf(node) is { } tag && Problem(node, tag) is { } problem)
                spans.Error(diagnostics, node, $"This '@{Tag}' cannot be used: {problem}.", Refusals.ComposesTag);
            foreach (var child in node.Children) CheckTags(child);
        }

        string? Problem(Node function, string tag)
        {
            if (function.Kind != Kind.FunctionDeclaration) return $"'@{Tag}' belongs to a function declaration of a file";
            if (function.Parent is not SourceFile || function.TypeParameters().Count != 0 || function.AsteriskTokenSlot != null ||
                function.NameSlot == null || function.Symbol()?.Declarations is not [_])
                return "it is for a function with a name, declared in a file once, without type parameters and without '*'";
            if (MarkerTags.Documented(function).Count(t => t.Name == Tag) != 1) return $"'@{Tag}' is written more than once";
            var parameters = function.Parameters();
            var index = Enumerable.Range(0, parameters.Count).FirstOrDefault(i => parameters[i].NameSlot is { Kind: Kind.Identifier } name && name.Text == tag, -1);
            if (index < 0) return $"'@{Tag}' takes the name of one parameter, not '{tag}'";
            if (parameters[index] is not { QuestionTokenSlot: null, DotDotDotTokenSlot: null, InitializerSlot: null } parameter ||
                parameter.Symbol() is not { } binding || checker.GetTypeOfSymbol(binding) is not { Symbol: { } symbol } type ||
                Identity(symbol) is not { } key)
                return $"the parameter '{tag}' has to be given in every call, and its type is one interface without type parameters";
            var members = checker.GetPropertiesOf(type);
            var properties = members.Where(m => (m.Flags & SymbolFlags.Method) == 0).ToArray();
            if (members.Count - properties.Length != 1 || members.Any(m => (m.Flags & SymbolFlags.Optional) != 0) ||
                properties.Length > 1 || properties.Length == 1 && !checker.IsReadonlySymbol(properties[0]))
                return $"'{key.Name}' has to have one method and at most one property, which is 'readonly', and neither can be optional";
            if (Contracts.TryGetValue(GetSourceFileOfNode(symbol.Declarations![0])!, out var owner) && !contracts.ContainsKey(key))
                return $"'{owner.Unit.Code.Name}' declares no function with '@composes' for its interface '{key.Name}'. Declare that function in '{owner.Unit.Code.Name}'";
            var property = properties.Length == 1 ? properties[0].Name : null;
            CompositionSites.Add(function, new(index, key, property));
            contracts[key] = property;
            return null;
        }

        void Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind is Kind.ClassDeclaration or Kind.ClassExpression && node.Symbol() is { } owner)
                CheckClass(node, owner);
            else if (node.Kind == Kind.CallExpression && checker.GetResolvedSignatureAt(node)?.Declaration is { Kind: Kind.FunctionDeclaration } target)
            {
                if (!CompositionSites.TryGetValue(target, out var role) && target.Symbol() is { } symbol &&
                    Definition(symbol) is Operand.Code(var code))
                    Contracts[GetSourceFileOfNode(target)!].Unit.Project.Composers.TryGetValue(code, out role);
                if (role != null) calls.Add((node, role, target.NameSlot!.Text));
            }
            foreach (var child in node.Children) Visit(child);
        }

        void CheckClass(Node declaration, Symbol owner)
        {
            var seen = new HashSet<Symbol>();
            var queue = new Queue<Symbol>();
            queue.Enqueue(owner);
            while (queue.TryDequeue(out var symbol))
            {
                if (!seen.Add(symbol)) continue;
                if (Identity(symbol) is { } contract && contracts.TryGetValue(contract, out var read) &&
                    !HasSyntacticModifier(declaration, ModifierFlags.Abstract))
                {
                    if (declaration.TypeParameters().Count != 0)
                        spans.Error(diagnostics, declaration, $"The generic class '{owner.Name}' cannot implement '{contract.Name}', which is composed: " +
                            "its classes are used when the program is built, without type arguments. Implement it in a class without type parameters that extends this one.", Refusals.ComposedInterfaceClass);
                    else
                    {
                        var id = new ModuleTypeIdentity.Nominal(new(project.ModuleName), new([contract.File]), contract.Name, 0);
                        ClassVerdicts[(declaration, contract)] = CompositionRefusal(classes, declaration, new(id, read));
                    }
                }
                foreach (var parent in checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(symbol)))
                    if (parent.Symbol is { } baseSymbol)
                    {
                        if (symbol == owner) bases.Add(baseSymbol);
                        queue.Enqueue(baseSymbol);
                    }
                foreach (var clause in symbol.ValueDeclaration?.HeritageClausesList ?? [])
                    if (clause.OperatorKind == Kind.ImplementsKeyword)
                        foreach (var heritage in clause.TypesList ?? [])
                            if (checker.GetTypeFromTypeNode(heritage).Symbol is { } implemented) queue.Enqueue(implemented);
            }
        }

        Symbol? Resolve(Node node)
        {
            var symbol = checker.GetSymbolAtLocationOf(node);
            if (symbol != null && (symbol.Flags & SymbolFlags.Alias) != 0) symbol = checker.ResolveAlias(symbol);
            return symbol;
        }

        Node? Constant(Node argument) => argument.Kind == Kind.Identifier && Resolve(argument)?.ValueDeclaration is
            { Kind: Kind.VariableDeclaration, Parent.Flags: var flags } declaration && (flags & NodeFlags.Const) != 0 ? declaration : null;

        Symbol? Constructed(Node argument)
        {
            argument = SkipParentheses(argument);
            return Constant(argument)?.InitializerSlot is { } value ? FromInitializer(value) : NewClass(argument);

            Symbol? FromInitializer(Node expression)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                expression = SkipParentheses(expression);
                if (expression.Kind != Kind.ConditionalExpression) return NewClass(expression);
                var first = FromInitializer(expression.WhenTrueSlot!);
                return first != null && first == FromInitializer(expression.WhenFalseSlot!) ? first : null;
            }
            Symbol? NewClass(Node expression) => expression is { Kind: Kind.NewExpression, ExpressionSlot: { } callee } &&
                Resolve(SkipParentheses(callee)) is { ValueDeclaration.Kind: Kind.ClassDeclaration } generator ? generator : null;
        }

        (Node Method, bool Scoped)? Factory(Node call)
        {
            if (call.Kind != Kind.CallExpression || (call.Flags & NodeFlags.OptionalChain) != 0) return null;
            var target = SkipParentheses(call.ExpressionSlot!);
            var method = checker.GetResolvedSignatureAt(call)?.Declaration;
            if (method?.BodySlot == null || layout.FileOf(method) == null || AstQueries.IsAsyncFunction(method)) return null;
            if (target.Kind == Kind.Identifier)
                return method is { Kind: Kind.FunctionDeclaration, Parent: SourceFile } ? (method, false) : null;
            if (target.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression) ||
                method is not { Kind: Kind.MethodDeclaration, Parent.Kind: Kind.ClassDeclaration }) return null;
            var expression = target.ExpressionSlot!;
            if (IsStatic(method)) return expression.Kind is Kind.ThisKeyword or Kind.SuperKeyword ||
                Resolve(expression)?.ValueDeclaration?.Kind == Kind.ClassDeclaration ? (method, false) : null;
            if (checker.GetTypeAtLocation(expression).Symbol is not { ValueDeclaration: { Kind: Kind.ClassDeclaration } receiverClass } receiver ||
                HasSyntacticModifier(receiverClass, ModifierFlags.Abstract)) return null;
            if (HasSyntacticModifier(method, ModifierFlags.Private) || method.NameSlot?.Kind == Kind.PrivateIdentifier) return (method, false);
            return method.Parent == receiverClass && !bases.Contains(receiver) ? (method, true) : null;
        }

        Node? FactoryReturn(Node factory)
        {
            var statements = factory.BodySlot!.Statements();
            if (statements is [{ Kind: Kind.ReturnStatement } returned]) return returned.ExpressionSlot;
            return statements is [{ Kind: Kind.VariableStatement } variable, { Kind: Kind.ReturnStatement, ExpressionSlot: { } result }] &&
                Constant(SkipParentheses(result))?.Parent is { Parent: var parent, DeclarationsList.Count: 1 } && parent == variable ? result : null;
        }
    }
}

internal sealed partial class HilBuilder
{
    private void CompositionFacts(HilProject project)
    {
        foreach (var (site, role) in project.CompositionSites)
            if (functions.TryGetValue(site, out var function)) project.Composers.Add(function, role);
        foreach (var ((site, contract), reason) in project.ClassVerdicts)
            if (classes.TryGetValue(site, out var code)) project.Eligibility.Add((code, contract), reason);
    }
}
