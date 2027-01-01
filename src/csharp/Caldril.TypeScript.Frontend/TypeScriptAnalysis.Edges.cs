using System.Collections.Immutable;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend;

// How a reference uses its symbol. A declaration's own name is a Declaration.
public enum TypeScriptUse
{
    Read,
    Write,
    Call,
    Construct,
    Type,
    Import,
    Export,
    Declaration,
}

public enum TypeScriptEdgeKind
{
    Declares,
    Extends,
    Implements,
    Calls,
    ReExports,
}

// A relation between two symbols at a site in a project source. From is null where the
// source of the relation is the module or script itself: a call or a re-export at its top
// level. Both ends are symbols the project sources name, so each has a symbol of its own
// in Symbols and among the project occurrences.
public sealed record TypeScriptEdge(TypeScriptEdgeKind Kind, TypeScriptSymbol? From, TypeScriptSymbol To, SourceSpan Span);

public sealed partial class TypeScriptAnalysis
{
    // The symbols the project sources name. Edges end only at these.
    private HashSet<TypeScriptSymbol> ProjectSymbols()
    {
        var project = new HashSet<TypeScriptSymbol>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < projectNameCount; i++)
        {
            CompilationBudget.Checkpoint();
            project.Add(namesInSourceOrder[i].Symbol);
        }
        return project;
    }

    // The innermost declaration around a node that declares a symbol of the index. A
    // parameter or type parameter belongs to its function or type, so it holds nothing.
    private TypeScriptSymbol? ContainerOf(Node node)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            CompilationBudget.Checkpoint();
            if (parent.Kind is Kind.Parameter or Kind.TypeParameter || !parent.IsDeclarationNode())
                continue;
            var name = parent.Name();
            // A literal key is the name inside its brackets: ["run"]() { }.
            if (name is { Kind: Kind.ComputedPropertyName } && IsStringOrNumericLiteralLike(name.Expression()!))
                name = name.Expression();
            if (name is not null && byName.TryGetValue(name, out var binding) && binding.Declaration == parent)
                return binding.Symbol;
        }
        return null;
    }

    // The symbol that declares a declaration as its member. An assignment declaration
    // `C.member = value` is a member of its receiver, as its qualified name says.
    private TypeScriptSymbol? DeclaringSymbol(Node declaration)
    {
        if (declaration is { Kind: Kind.BinaryExpression, LeftSlot.ExpressionSlot: { } receiver })
        {
            var name = receiver.Kind == Kind.PropertyAccessExpression ? receiver.Name() : receiver;
            return name is not null && byName.TryGetValue(name, out var binding) ? binding.Symbol : null;
        }
        return ContainerOf(declaration);
    }

    private static TypeScriptUse UseOf(Node name, bool write)
    {
        var parent = name.Parent!;
        switch (parent.Kind)
        {
            case Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport:
                return TypeScriptUse.Import;
            case Kind.ImportEqualsDeclaration when parent.Name() == name:
                return TypeScriptUse.Import;
            case Kind.ExportSpecifier or Kind.NamespaceExport:
                return TypeScriptUse.Export;
            case Kind.ExportAssignment when parent.Expression() == name:
                return TypeScriptUse.Export;
        }
        if (IsPartOfTypeNode(name))
            return TypeScriptUse.Type;
        if (CallOf(name) is { } call)
            return call.Kind == Kind.NewExpression ? TypeScriptUse.Construct : TypeScriptUse.Call;
        return write ? TypeScriptUse.Write : TypeScriptUse.Read;
    }

    // The call, construction, tagged template, decorator or component element whose callee
    // the name is: f(), o.f(), o["f"](), new C(), tag`...`, @decorator, <Component />. An
    // intrinsic element such as <div /> calls nothing. A computed index is read to find the
    // callee and is not its name: fs[i]() calls no name.
    private static Node? CallOf(Node name)
    {
        var callee = name;
        if (name.Parent is { Kind: Kind.PropertyAccessExpression } access && access.Name() == name)
            callee = access;
        else if (name.Parent is { Kind: Kind.ElementAccessExpression } element && element.ArgumentExpression() == name)
        {
            if (!IsStringOrNumericLiteralLike(name))
                return null;
            callee = element;
        }
        while (callee.Parent is { Kind: Kind.ParenthesizedExpression or Kind.NonNullExpression } wrapper)
            callee = wrapper;
        if (callee.Parent is not { } call || call.Expression() != callee)
            return null;
        return call.Kind switch
        {
            Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.Decorator => call,
            Kind.JsxOpeningElement or Kind.JsxSelfClosingElement when !IsIntrinsicTag(callee) => call,
            _ => null,
        };

        static bool IsIntrinsicTag(Node tag) =>
            tag.Kind == Kind.JsxNamespacedName ||
            tag.Kind == Kind.Identifier && (tag.Text is [>= 'a' and <= 'z', ..] || tag.Text.Contains('-'));
    }

    // One project source's edges, in its names' source order, then its re-exports.
    private void AddEdges(ImmutableArray<TypeScriptEdge>.Builder result, int source, HashSet<TypeScriptSymbol> project)
    {
        for (var i = nameStarts[source]; i < nameStarts[source + 1]; i++)
        {
            CompilationBudget.Checkpoint();
            var binding = namesInSourceOrder[i];
            var name = binding.Node;
            if (binding.Declaration is { } declaration)
            {
                // spec: index-format.md (1.2), declares.
                if (DeclaringSymbol(declaration) is { } owner && owner != binding.Symbol)
                    Add(TypeScriptEdgeKind.Declares, owner, binding.Symbol, name);
                continue;
            }
            if (HeritageClauseOf(name) is { } clause)
            {
                // spec: index-format.md (1.2), extends and implements.
                if (ContainerOf(clause) is { } heir)
                    Add(clause.OperatorKind == Kind.ImplementsKeyword ? TypeScriptEdgeKind.Implements : TypeScriptEdgeKind.Extends,
                        heir, binding.Symbol, name);
            }
            else if (CallOf(name) is not null && !IsPartOfTypeNode(name))
                // spec: index-format.md (1.2), calls.
                Add(TypeScriptEdgeKind.Calls, ContainerOf(name), binding.Symbol, name);
        }
        var file = sourceFiles[source];
        SuperCalls(file);
        ReExports(file.Statements());

        void Add(TypeScriptEdgeKind kind, TypeScriptSymbol? from, TypeScriptSymbol to, Node site)
        {
            if ((from is null || project.Contains(from)) && project.Contains(to))
                result.Add(new(kind, from, to, spans.Of(site)));
        }

        // super(...) calls the base class's constructor. Its target is the base class.
        void SuperCalls(Node node)
        {
            CompilationBudget.Checkpoint();
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.SuperKeyword } call &&
                BaseOf(call) is { } baseName && byName.TryGetValue(baseName, out var target) && target.Declaration is null)
                Add(TypeScriptEdgeKind.Calls, ContainerOf(call), target.Symbol, call.ExpressionSlot!);
            foreach (var child in node.Children)
                SuperCalls(child);
        }

        // spec: index-format.md (1.2), reexports.
        void ReExports(IReadOnlyList<Node> statements)
        {
            foreach (var statement in statements)
            {
                CompilationBudget.Checkpoint();
                if (statement is { Kind: Kind.ModuleDeclaration })
                {
                    var body = statement.Body();
                    while (body is { Kind: Kind.ModuleDeclaration })
                        body = body.Body();
                    if (body is not null)
                        ReExports(body.Statements());
                    continue;
                }
                if (statement.Kind != Kind.ExportDeclaration)
                    continue;
                var from = ContainerOf(statement);
                var specifier = statement.ModuleSpecifierSlot;
                switch (statement.ExportClauseSlot)
                {
                    case { Kind: Kind.NamedExports, ElementsList: { } elements }:
                        foreach (var element in elements)
                        {
                            // export { a } re-exports only a name another source declares.
                            var local = element.PropertyName() ?? element.Name();
                            if (local is not null && byName.TryGetValue(local, out var target) && target.Declaration is null &&
                                (specifier is not null || target.Symbol.Declarations.All(span => span.Source.Value != source + 1)))
                                Add(TypeScriptEdgeKind.ReExports, from, target.Symbol, local);
                        }
                        break;
                    case { Kind: Kind.NamespaceExport } namespaceExport:
                        if (namespaceExport.Name() is { } alias && byName.TryGetValue(alias, out var module))
                            Add(TypeScriptEdgeKind.ReExports, from, module.Symbol, alias);
                        break;
                    case null when specifier is not null:
                        // export * re-exports every name of the module except its default.
                        if (checker.ModuleResolver?.Invoke(specifier) is not { } targetFile ||
                            checker.GetSymbolOfDeclaration(targetFile) is not { } moduleSymbol)
                            break;
                        // Two names of the module can export one symbol: it is re-exported once.
                        var reExported = new HashSet<TypeScriptSymbol>(ReferenceEqualityComparer.Instance);
                        foreach (var (exportName, exported) in checker.GetExportsOfModuleOf(moduleSymbol).All())
                        {
                            CompilationBudget.Checkpoint();
                            if (exportName == "default")
                                continue;
                            foreach (var target in Targets(exported))
                                if (bySymbol.TryGetValue(target, out var symbol) && reExported.Add(symbol))
                                    Add(TypeScriptEdgeKind.ReExports, from, symbol, specifier);
                        }
                        break;
                }
            }
        }
    }

    // The heritage clause whose named type or base the name ends: the C of `extends a.b.C`.
    private static Node? HeritageClauseOf(Node name)
    {
        var entity = name;
        if (name.Parent is { Kind: Kind.QualifiedName } qualified && qualified.RightSlot == name)
            entity = qualified;
        else if (name.Parent is { Kind: Kind.PropertyAccessExpression } access && access.Name() == name)
            entity = access;
        return entity.Parent is { Kind: Kind.TypeReference or Kind.ExpressionWithTypeArguments } type &&
            type.HeritageName() == entity && type.Parent is { Kind: Kind.HeritageClause } clause ? clause : null;
    }

    // The name of the base class of the class around a super(...) call.
    private static Node? BaseOf(Node call)
    {
        for (var parent = call.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.Kind is not (Kind.ClassDeclaration or Kind.ClassExpression))
                continue;
            foreach (var clause in parent.HeritageClausesList ?? [])
                if (clause.OperatorKind == Kind.ExtendsKeyword && clause.TypesList is [var type, ..])
                    return type.HeritageName() switch
                    {
                        { Kind: Kind.Identifier } identifier => identifier,
                        { Kind: Kind.PropertyAccessExpression } access => access.Name(),
                        _ => null,
                    };
            return null;
        }
        return null;
    }
}
