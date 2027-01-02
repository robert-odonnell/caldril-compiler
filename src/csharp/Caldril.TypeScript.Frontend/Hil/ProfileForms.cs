using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Diagnostic = Caldril.Diagnostics.Diagnostic;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-HIL-006(6), CMP-HIL-022(4). Check the actual binding before ABI layout.
    internal void CheckForms(Checker checker, int level, DiagnosticBag errors)
    {
        if (IsRuntimeLibrary || level < 2) return;
        var clauseDepth = 0;
        var writes = new ProfileWrites(checker, level, Builtin, Rule, RequireAnnotation);
        var results = new ProfileResults(checker, level, Builtin, Rule, this);
        var linkedParameters = new ParameterWrites();
        foreach (var file in layout.Files) Visit(file.File);
        writes.Finish(layout.Files.Select(f => f.File));
        results.Finish();

        // spec: P-9, INTRINSIC-STRING-020(1,2). A literal type computed
        // using the checker's Unicode tables must agree with the VM.
        foreach (var mapping in checker.CaseMappings)
        {
            var at = mapping.At ?? layout.Files[0].File;
            var source = GetSourceFileOfNode(at);
            if (layout.Files.Any(file => file.File == source))
                Rule(at, "Depending on a literal case mapping that differs at run time",
                    $"TypeScript maps '{mapping.Operand}' to '{mapping.Text}' and the runtime gives '{mapping.RunTime}'. Write the intended literal type explicitly.",
                    Findings.Refusals.LiteralCaseMapping);
        }

        void Rule(Node node, string form, string advice, ProfileRule? rule = null) =>
            errors.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, spans.Of(node),
                $"{form} is not in Caldril at level {level}. {advice}").AtLevel(rule));

        void RequireAnnotation(Node name, Node use, Checking.Type target) =>
            errors.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, spans.Of(name),
                $"Sharing the evolving array '{name.Text}' across incompatible element types is not in Caldril at level {level}. " +
                "Give the variable an explicit array type that includes every element.").AtLevel(Findings.Refusals.UntypedArrayRead)
                with { Fixes = Annotations(checker).Of(use, target) });

        void Library(Node node, string feature, string advice) =>
            errors.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, spans.Of(node),
                $"{feature} is not available yet and will come as a library. {advice}").Unavailable());

        // spec: CMP-OWNERSHIP-003(4). Open dictionaries store arbitrary text as data.
        void CheckMemberName(Node node)
        {
            if (node.Kind is Kind.PropertyDeclaration or Kind.PropertySignature or Kind.MethodDeclaration or
                Kind.MethodSignature or Kind.PropertyAssignment or Kind.GetAccessor or Kind.SetAccessor or Kind.EnumMember &&
                node.NameSlot is { } name)
            {
                var site = name.Kind == Kind.ComputedPropertyName ? name.ExpressionSlot! : name;
                var key = name.Kind == Kind.ComputedPropertyName
                    ? (checker.GetTypeAtLocation(site) as LiteralType)?.Value as string : name.Text;
                if (key?.StartsWith("<>", StringComparison.Ordinal) != true) return;
                if (node.Parent is { Kind: Kind.ObjectLiteralExpression } literal && (IsAssignmentTarget(literal) ||
                    checker.GetContextualTypeOf(literal) is { } context && checker.GetIndexInfosOf(checker.GetNonNullableType(context))
                        .Any(i => (i.KeyType.Flags & TypeFlags.String) != 0))) return;
                Reserved(site, key);
            }
            else if (node.Kind == Kind.TypeReference && node.TypeArguments() is [var keys, _] &&
                node.Children[0].Text == "Record" && checker.GetSymbolAtLocationOf(node.Children[0]) is { } record && Builtin(record))
                Finite(keys);

            void Finite(Node keys)
            {
                if (keys.Kind == Kind.UnionType)
                {
                    foreach (var arm in keys.TypesList!) Finite(arm);
                    return;
                }
                var type = checker.GetTypeFromTypeNode(keys);
                foreach (var arm in (type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type])
                    if (arm is LiteralType { Value: string text } && text.StartsWith("<>", StringComparison.Ordinal))
                        Reserved(keys, text);
            }

            void Reserved(Node name, string key) => Rule(name, $"Declaring member '{key}'",
                $"A member cannot be named '{key}'. Choose a name without the reserved '<>' prefix.", Findings.Refusals.CompilerMemberName);
        }

        void Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            // An intrinsic JSX tag contributes a string, never a lexical read.
            if (Checker.IsIntrinsicJsxTag(node)) return;
            CheckMemberName(node);
            if (node.Kind == Kind.CallExpression && checker.GetResolvedSignatureAt(node)?.Declaration is { } target)
            {
                // spec: CMP-HIL-006(14,15). An annotated alias has a local
                // signature. Load the original definition before mapping
                // the callee's parameters to that signature.
                if (target is { Kind: Kind.FunctionType, Parent: { Kind: Kind.VariableDeclaration,
                        InitializerSlot: { } initial } alias } && alias.Symbol() is { } binding &&
                    checker.IsFixedReceiver(binding) && checker.GetSignaturesOfType(checker.GetTypeAtLocation(initial),
                        SignatureKind.Call) is [{ Declaration: { } original }])
                    target = original;
                var imported = FromContract(target);
                var arrays = (target.BodySlot != null || imported) && results.JoinArguments(node, target);
                var generic = target.TypeParameters().Count != 0;
                if (imported && (arrays || generic))
                {
                    var declaration = target.Kind == Kind.FunctionType ? target.Parent : target;
                    var value = declaration?.Symbol() is { } symbol ? Definition(symbol) : null;
                    if (value == null && target.Kind == Kind.MethodDeclaration &&
                        ImportedMember(target, target.NameSlot?.Text) is { } implementation)
                        value = new Caldril.Hil.Operand.Code(implementation);
                    if (value != null)
                    {
                        if (generic) writes.Import(target, value, linkedParameters);
                        if (arrays && linkedParameters.FunctionOf(value) is { } function)
                            results.ImportJoins(target, linkedParameters.JoinedBy(function));
                    }
                }
            }
            if (node.Kind == Kind.CallExpression) writes.SelectedCall(node);
            writes.Visit(node);
            results.Visit(node);
            // spec: CMP-HIL-004(5). Check the chosen signature, including inferred type arguments.
            if (node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression)
                foreach (var (parameter, constraint) in checker.ConstraintSites(node))
                    if (parameter != null && !Builtin(parameter) && checker.BroadenedArray(node, parameter, constraint) is { } site)
                        Rule(site.ErrorNode, $"Using '{checker.TypeToString(site.Source)}' under the writable array constraint '{checker.TypeToString(site.Target)}'",
                            "The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. " +
                            "Use a readonly array constraint or declare the array with the wider item type.", Findings.Refusals.ProfileAssignability);
            switch (node.Kind)
            {
                // spec: CMP-HIL-023(4). Even an unused binding is checked
                // before import elision. A static request cannot defer a file
                // or import its source as a value.
                case Kind.ImportClause when node.OperatorKind is Kind.DeferKeyword or Kind.SourceKeyword:
                    Rule(node, "Using an import phase",
                        "Write a plain import. Every import is loaded before the file runs.", Findings.Refusals.ImportPhases);
                    break;
                case Kind.VariableStatement when HasSyntacticModifier(node, ModifierFlags.Export) &&
                    HasSyntacticModifier(node, ModifierFlags.Ambient) && !NativeInterface.HasLibrary(node) &&
                    node.DeclarationListSlot?.DeclarationsList is { } declarations &&
                    declarations.Any(declaration => MarkerTags.IntrinsicTag(declaration) == null):
                    Rule(node, "Exporting a value with no implementation",
                        "Define the value or declare a host interface with @library.", Findings.Refusals.DeclareOnValue);
                    break;
                // spec: CMP-HIL-006(15). Reject invalid runtime bindings at the declaration.
                case Kind.CatchClause when node.VariableDeclarationSlot?.InitializerSlot is { } initializer:
                    Rule(initializer, "Giving a catch variable an initializer",
                        "Handle an absent value inside the catch block.", Findings.Refusals.CatchVariableInitializer);
                    break;
                case Kind.ModuleDeclaration when node.BodySlot is { Kind: Kind.ModuleBlock } block &&
                    node.NameSlot is { Kind: Kind.Identifier } moduleName &&
                    checker.GetSymbolAtLocationOf(moduleName) is { } ns && (ns.Flags & SymbolFlags.Function) != 0:
                    foreach (var statement in block.Statements())
                    {
                        if (!HasSyntacticModifier(statement, ModifierFlags.Export) ||
                            statement.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration) continue;
                        foreach (var exported in statement.DeclarationListSlot?.DeclarationsList ?? [statement])
                            if (exported.NameSlot is { Text: "length" or "name" or "prototype" or "arguments" or "caller" } property)
                                Rule(property, $"Exporting '{property.Text}' on a function through its namespace",
                                    "Choose a different export name or use a separate namespace.", Findings.Refusals.NamespaceBuiltInMember);
                    }
                    break;
                case Kind.ModuleDeclaration when IsGlobalScopeAugmentation(node):
                    Rule(node, "Adding declarations with 'declare global'", "Export the type or value from a file and import it where needed.");
                    break;
                case Kind.ModuleDeclaration when node.NameSlot?.Kind == Kind.StringLiteral &&
                    node.BodySlot?.Statements().Any(static item => item.Kind != Kind.EmptyStatement &&
                        item is not { Kind: Kind.ExportDeclaration, ExportClauseSlot: { Kind: Kind.NamedExports, ElementsList.Count: 0 } }) == true:
                    Rule(node, "Adding members with 'declare module'", "Define and export the members in the module itself.");
                    break;
                case Kind.InterfaceDeclaration when node.NameSlot is { } name &&
                    checker.GetSymbolAtLocationOf(name) is { } merged && MissingClassMember(merged) is { } missing:
                    Rule(name, $"Adding '{missing}' to a class through an interface",
                        "Implement the member in the class or give the interface another name.", Findings.Refusals.InterfaceClassMerge);
                    break;
                // constructor-result. A return in a nested function belongs to that function.
                case Kind.ReturnStatement when node.ExpressionSlot is { } result &&
                    FindAncestor(node.Parent, IsFunctionLikeDeclaration)?.Kind == Kind.Constructor &&
                    HilBuilder.WithoutClaims(result).Kind != Kind.ThisKeyword &&
                    (checker.GetTypeAtLocation(result).Flags & (TypeFlags.Undefined | TypeFlags.Never | TypeFlags.Void)) == 0:
                    Rule(result, "Returning another object from a constructor",
                        "Use a static factory method to return another object, or initialize this instance.", Findings.Refusals.ConstructorResult);
                    break;
                // case-clause-declaration. Shorthand names are both keys and reads.
                case Kind.Identifier when node.Parent?.Kind == Kind.ShorthandPropertyAssignment ||
                    IsExpressionNode(node) && !IsDeclarationNameOrImportPropertyName(node) &&
                    !IsRightSideOfQualifiedNameOrPropertyAccess(node):
                    // spec: CMP-HIL-006(14). The checker retains paths on which
                    // a present operand or pattern value skips the only assignment.
                    if (level == 4 && checker.GetResolvedSymbol(node).ValueDeclaration is
                        { Kind: Kind.VariableDeclaration, InitializerSlot: null, PostfixTokenSlot: null,
                          Parent.Parent.Kind: Kind.VariableStatement } variable &&
                        checker.MayBeUnassigned(node, variable) != null)
                        Rule(node, $"Reading '{node.Text}' after a condition that can skip its assignment",
                            $"Initialize '{node.Text}' before the condition or assign it on every path.", Findings.Refusals.SkippedAssignment);
                    if (clauseDepth != 0 && !IsPartOfTypeNode(node)) CheckClause(node);
                    if (node.Parent?.Kind != Kind.ShorthandPropertyAssignment) Global(node);
                    break;
                // spec: CMP-HIL-006(11). An arrow captures the receiver but only its call reads it.
                case Kind.CallExpression when node.ExpressionSlot?.Kind == Kind.SuperKeyword:
                    CheckSuperArguments(node);
                    break;
                // computed-key-before-initialization. Class keys run at definition time.
                case Kind.ComputedPropertyName when node.Parent is { Parent: { } owner } member && IsClassLike(owner) &&
                    (owner.Flags & NodeFlags.Ambient) == 0 && !HasSyntacticModifier(member, ModifierFlags.Ambient | ModifierFlags.Abstract) &&
                    (member.Kind == Kind.PropertyDeclaration || member.BodySlot != null):
                    CheckKey(node.ExpressionSlot!, owner);
                    break;
                // spec: CMP-HIL-009. A destructuring elision skips a read, it creates no hole.
                case Kind.OmittedExpression when node.Parent is { Kind: Kind.ArrayLiteralExpression } array && !IsAssignmentTarget(array):
                    Rule(node, "An omitted array element", "Use a dense list with a presence tag or store the present indices separately.");
                    break;
                // spec: CMP-HIL-015. A later, open set of keys can replace the earlier values.
                case Kind.SpreadAssignment when (checker.GetTypeAtLocation(node.ExpressionSlot!).Flags & TypeFlags.Any) != 0:
                    Rule(node, "Spreading an unchecked value", "Validate the source and copy the known fields explicitly.");
                    break;
                case Kind.ObjectLiteralExpression when node.PropertiesList is { Count: > 1 } && node.PropertiesList.Count(p => p.Kind == Kind.SpreadAssignment) > 1 &&
                    (checker.GetTypeAtLocation(node).Flags & TypeFlags.Intersection) != 0 &&
                    node.PropertiesList!.Count(p => p.Kind == Kind.SpreadAssignment &&
                        (checker.GetTypeAtLocation(p.ExpressionSlot!).Flags & TypeFlags.TypeParameter) != 0) > 1:
                    Rule(node, "Assuming a spread of open types satisfies their intersection",
                        "Name the combined fields explicitly and resolve overlapping keys.");
                    break;
                case Kind.FunctionDeclaration when node.TypeParameters().Count != 0 && MarkerTags.IntrinsicTag(node) is { } intrinsic:
                    Rule(node, $"Declaring generic intrinsic '{intrinsic}' outside the runtime bootstrap",
                        intrinsic == "provider_create" ? "Use providers(Parts).at(i).create()." : "Call the public runtime library operation.");
                    break;
                case Kind.CallExpression when SkipParentheses(node.ExpressionSlot!) is { } callee &&
                    (callee.NameSlot?.Text ?? callee.ArgumentExpression()?.Text) is "normalize" or "localeCompare" &&
                    checker.GetResolvedSignatureAt(node)?.Declaration is { Parent.NameSlot.Text: "String" } method &&
                    method.Symbol() is { } member && Builtin(member):
                    if (member.Name == "normalize")
                        Library(node, "Unicode normalization", "Normalize the text with a declared Unicode service.");
                    // Without a locale the order is one that no host changes.
                    else if (node.ArgumentsList is [_, var locale, ..] && (checker.GetTypeAtLocation(locale).Flags & TypeFlags.Undefined) != 0)
                        Rule(node, "Using the host's default collation", "Leave the locale out for the fixed order.");
                    else if (node.ArgumentsList is { Count: > 1 })
                        Library(node, "Locale-sensitive collation", "Use a declared collation service with explicit locale data.");
                    break;
                case Kind.PropertyAccessExpression or Kind.ElementAccessExpression when
                    SkipParentheses(node.ExpressionSlot!) is { Kind: Kind.Identifier, Text: "globalThis" } global &&
                    checker.GetResolvedSymbol(global) == checker.GlobalThisSymbol:
                    // spec: CMP-HIL-006(3), CMP-HIL-012(2). Check the binding before
                    // lowering a compound assignment's implicit read.
                    if (IsAssignmentTarget(node))
                        Rule(node, "Assigning to a global or one of its properties", "Keep the value in a local binding.");
                    else Global(node);
                    break;
            }
            var clause = node.Kind is Kind.CaseClause or Kind.DefaultClause;
            if (clause) clauseDepth++;
            foreach (var child in node.Children) Visit(child);
            if (clause) clauseDepth--;
        }

        // interface-class-merge. Repeating a field, parameter property or inherited
        // member adds no instance storage. Inspect the class's own extends clause,
        // since an interface may itself extend a type that promises more members.
        string? MissingClassMember(Symbol symbol)
        {
            if (symbol.Declarations?.FirstOrDefault(static d => d.Kind == Kind.ClassDeclaration) is not { } owner) return null;
            var parent = owner.HeritageClausesList?.FirstOrDefault(static h => h.OperatorKind == Kind.ExtendsKeyword)?.TypesList?.FirstOrDefault();
            var type = checker.GetDeclaredTypeOfSymbol(symbol);
            var inherited = parent == null ? null : checker.GetTypeAtLocation(parent);
            foreach (var property in checker.GetPropertiesOf(type))
            {
                if (property.Declarations?.Any(d => d.Parent == owner || d.Parent is { Kind: Kind.Constructor } ctor && ctor.Parent == owner) == true)
                    continue;
                if (inherited != null && checker.GetPropertyOfType(inherited, property.Name) != null) continue;
                return property.Name;
            }
            foreach (var index in checker.GetIndexInfosOf(type))
                if (index.Declaration?.Parent != owner &&
                    (inherited == null || !checker.GetIndexInfosOf(inherited).Any(i => i.KeyType == index.KeyType)))
                    return "index signature";
            foreach (var kind in new[] { SignatureKind.Call, SignatureKind.Construct })
                if (checker.GetSignaturesOfType(type, kind).Count != 0 &&
                    (inherited == null || checker.GetSignaturesOfType(inherited, kind).Count == 0))
                    return kind == SignatureKind.Call ? "call signature" : "construct signature";
            return null;
        }

        // case-clause-declaration. Match the binding, including destructured
        // names, and the clause of this switch even inside a nested switch.
        void CheckClause(Node use)
        {
            if (checker.GetResolvedSymbol(use).ValueDeclaration is not { Kind: Kind.VariableDeclaration or Kind.BindingElement } binding)
                return;
            while (binding.Kind == Kind.BindingElement) binding = binding.Parent!.Parent!;
            if (binding.Parent is not { Kind: Kind.VariableDeclarationList, Parent.Kind: Kind.VariableStatement } list ||
                (list.Flags & (NodeFlags.Const | NodeFlags.Let)) == 0 ||
                list.Parent.Parent is not { Kind: Kind.CaseClause or Kind.DefaultClause } owner) return;
            if (FindAncestor(use, n => n.Parent == owner.Parent) is { } clause && clause != owner)
                Rule(use, $"Using '{use.Text}' from another switch clause",
                    "Declare it before the switch or give each clause its own block and binding.", Findings.Refusals.CaseClauseDeclaration);
        }

        // receiver-before-super. Follow calls of local arrows, never the body of
        // an arrow that is just passed on. A recursive call adds no new sites.
        void CheckSuperArguments(Node call)
        {
            var constructor = GetThisContainer(call, false, false);
            if (constructor.Kind != Kind.Constructor) return;
            HashSet<Node> invoked = [];
            foreach (var argument in call.ArgumentsList ?? []) Evaluate(argument);

            void Evaluate(Node part)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (IsFunctionLikeDeclaration(part) || IsTypeNode(part)) return;
                if (part.Kind is Kind.ThisKeyword or Kind.SuperKeyword && GetThisContainer(part, false, false) == constructor)
                {
                    Rule(part, $"Using '{(part.Kind == Kind.ThisKeyword ? "this" : "super")}' while evaluating an argument of super(...)",
                        "Move the call after super(...) or pass a function to call later.", Findings.Refusals.ReceiverBeforeSuper);
                    return;
                }
                foreach (var child in part.Children) Evaluate(child);
                if (part.Kind != Kind.CallExpression) return;
                var target = HilBuilder.WithoutClaims(part.ExpressionSlot!);
                if (target.Kind == Kind.Identifier &&
                    checker.GetResolvedSymbol(target).ValueDeclaration is { Kind: Kind.VariableDeclaration, InitializerSlot: { } init } variable &&
                    (GetCombinedNodeFlags(variable) & NodeFlags.Const) != 0)
                    target = HilBuilder.WithoutClaims(init);
                var arrow = target.Kind == Kind.ArrowFunction ? target : checker.GetResolvedSignatureAt(part).Declaration;
                if (arrow is not { Kind: Kind.ArrowFunction, BodySlot: { } body } ||
                    GetThisContainer(arrow, false, false) != constructor || !invoked.Add(part)) return;
                var args = part.ArgumentsList!;
                for (var i = 0; i < arrow.ParametersList!.Count; i++)
                    if (arrow.ParametersList[i].InitializerSlot is { } initial &&
                        (i >= args.Count || (checker.GetTypeAtLocation(args[i]).Flags & TypeFlags.Undefined) != 0))
                        Evaluate(initial);
                Evaluate(body);
            }
        }

        // computed-key-before-initialization. Text order alone cannot prove an
        // early read across files, a deferred function or an instance initializer.
        void CheckKey(Node expression, Node owner)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsFunctionLikeDeclaration(expression) || IsTypeNode(expression)) return;
            if (expression.Kind == Kind.Identifier && !IsRightSideOfQualifiedNameOrPropertyAccess(expression) &&
                IsExpressionNode(expression) &&
                checker.GetResolvedSymbol(expression).ValueDeclaration is { Kind: Kind.VariableDeclaration or Kind.BindingElement } binding &&
                (GetCombinedNodeFlags(binding) & NodeFlags.Const) != 0 && binding.End > owner.Pos &&
                GetSourceFileOfNode(binding) == GetSourceFileOfNode(owner) && Scope(binding) == Scope(owner))
                Rule(expression, $"Reading '{expression.Text}' in a class key before it is initialized",
                    "Move the const declaration above the class.", Findings.Refusals.ComputedKeyBeforeInitialization);
            foreach (var child in expression.Children) CheckKey(child, owner);

            static Node? Scope(Node node) => FindAncestor(node.Parent, static n => IsFunctionLikeDeclaration(n) ||
                n.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(n, ModifierFlags.Static));
        }

        // spec: VM-CAP-002. A host declaration supplies types, never an implicit grant.
        void Global(Node node)
        {
            var binding = node.Kind == Kind.ElementAccessExpression ? node.ArgumentExpression()! : node;
            if (checker.GetSymbolAtLocationOf(binding) is not { ValueDeclaration: { } declaration } symbol) return;
            var name = symbol.Name;
            if ((declaration.Flags & NodeFlags.Ambient) != 0 && layout.FileOf(declaration) != null &&
                // spec: CMP-HIL-006(9). An ambient namespace supplies no value either.
                declaration.Kind is Kind.FunctionDeclaration or Kind.VariableDeclaration or Kind.ClassDeclaration or Kind.ModuleDeclaration &&
                NativeStatics.Statement(symbol) == null && MarkerTags.IntrinsicTag(declaration) == null)
            {
                Rule(node, $"Using unbound '{name}'", "Supply an implementation or import a declared binding.");
                return;
            }
            if (name is "Intl" or "Temporal" && Builtin(symbol))
            {
                if (name == "Intl") Library(node, "Intl formatting", "Pass formatted text or use a declared formatting service.");
                else Library(node, "Temporal", "Use explicit nanoseconds or a declared time service.");
                return;
            }
            if (name is "console" or "setTimeout" or "setInterval" or "clearTimeout" or "clearInterval" ||
                Path.GetFileName(GetSourceFileOfNode(declaration)?.FileName) is not ("lib.dom.d.ts" or "lib.webworker.d.ts") ||
                !Builtin(symbol)) return;
            Rule(node, $"Ambient {name} access", name switch
            {
                "document" => "Pass page data as text or use a declared page service.",
                "fetch" => "Supply the response as input or use a declared, granted network service.",
                "performance" => "For performance.now use a granted monotonic timing service.",
                "btoa" or "atob" => "Use a declared base64 routine with explicitly selected bytes.",
                "TextEncoder" => "Import encode from caldril:utf8 for supported inputs.",
                "structuredClone" => "Explicitly copy the values that must be independent.",
                _ => "Pass the value as input or use a declared, granted host service.",
            });
        }
    }
}
