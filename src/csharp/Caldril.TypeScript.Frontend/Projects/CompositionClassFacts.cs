using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Projects;

// What the composition rule reads of a class and its bases (ComposedInterfaces.Eligibility.cs): the
// classes of the chain, whether its construction is implicit and parameterless, and its instance
// fields with whether each initializer is stable (03-profile.md section 8.6).
internal sealed class CompositionClassFacts(ProjectLayout layout, Checker checker)
{
    // Stable: the initializer has one value. Shared: it reads a module constant that holds an array or object.
    internal sealed record Field(string Name, bool Public, bool Readonly, bool Stable, bool Shared);

    internal sealed record Facts(bool ImplicitParameterlessConstruction, IReadOnlyList<Field> InstanceFields);

    // A module constant's proof: whether it is stable, and whether its value is (or reads) an
    // array or object literal, one value every reader shares.
    private readonly Dictionary<Node, (bool Stable, bool Shared)> stableBindings = [];

    // The class and its bases, nearest first, or null when one of them is declared outside this project.
    internal IReadOnlyList<Node>? LocalChain(Node declaration)
    {
        var chain = new List<Node>();
        for (Node? current = declaration; current is not null;)
        {
            if (layout.FileOf(current) is null || chain.Contains(current))
                return null;
            chain.Add(current);
            if (current.HeritageClausesList?.Any(static clause => clause.OperatorKind == Kind.ExtendsKeyword) != true)
                return chain;
            current = current.Symbol() is { } symbol && checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(symbol)) is [var parent, ..]
                ? parent.Symbol?.ValueDeclaration : null;
        }
        return null;
    }

    // Null when a class of the chain declares an instance accessor. Every instance field is retained,
    // one that a derived class declares again included.
    internal Facts? Of(IReadOnlyList<Node> chain)
    {
        var fields = new List<Field>();
        var implicitConstructor = true;
        foreach (var member in chain.SelectMany(static declaration => declaration.Members()))
        {
            // Section 10: an erased redeclaration contributes no instance field or initializer.
            if (HasSyntacticModifier(member, ModifierFlags.Static | ModifierFlags.Ambient))
                continue;
            if (member.Kind == Kind.Constructor)
            {
                implicitConstructor = false;
                foreach (var parameter in member.Parameters().Where(static parameter => HasSyntacticModifier(parameter,
                    ModifierFlags.Public | ModifierFlags.Private | ModifierFlags.Protected | ModifierFlags.Readonly)))
                    fields.Add(new(parameter.Name()!.Text, !HasSyntacticModifier(parameter, ModifierFlags.Private | ModifierFlags.Protected),
                        HasSyntacticModifier(parameter, ModifierFlags.Readonly), Stable: false, Shared: false));
                continue;
            }
            if (member.Name() is not { } name)
                continue;
            if (member.Kind is Kind.GetAccessor or Kind.SetAccessor)
                return null;
            if (member.Kind != Kind.PropertyDeclaration)
                continue;
            var reads = new ConstantReads();
            var stable = member.Initializer() is { } initializer && StableInitializer(initializer, [], reads);
            fields.Add(new(name.Kind == Kind.ComputedPropertyName ? member.Symbol()?.Name ?? "" : name.Text,
                name.Kind != Kind.PrivateIdentifier && !HasSyntacticModifier(member, ModifierFlags.Private | ModifierFlags.Protected),
                HasSyntacticModifier(member, ModifierFlags.Readonly), stable, stable && reads.Shared));
        }
        return new(implicitConstructor, fields);
    }

    private static Node Unwrap(Node node)
    {
        while (node.Kind is Kind.ParenthesizedExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.NonNullExpression &&
            node.Expression() is { } inner)
            node = inner;
        return node;
    }

    private sealed class ConstantReads
    {
        public bool Shared;
    }

    private bool StableInitializer(Node node, HashSet<Node> visiting, ConstantReads reads)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool Stable(Node? child) => child is not null && StableInitializer(child, visiting, reads);
        bool Constant(Symbol? symbol)
        {
            if (symbol?.ValueDeclaration is not { Kind: Kind.VariableDeclaration, Parent: { } list } binding ||
                (list.Flags & NodeFlags.Const) == 0 || list.Parent?.Parent is not SourceFile)
                return false;
            if (!stableBindings.TryGetValue(binding, out var proof))
            {
                if (!visiting.Add(binding)) return false;
                try
                {
                    var own = new ConstantReads();
                    var initializer = binding.Initializer();
                    var stable = initializer is not null && StableInitializer(initializer, visiting, own);
                    proof = stableBindings[binding] = (stable, own.Shared ||
                        initializer is not null && Unwrap(initializer).Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression);
                }
                finally { visiting.Remove(binding); }
            }
            if (proof.Stable)
                reads.Shared |= proof.Shared;
            return proof.Stable;
        }
        return node.Kind switch
        {
            Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword or Kind.NumericLiteral or Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral => true,
            Kind.Identifier or Kind.PropertyAccessExpression => Constant(checker.GetSymbolAtLocationOf(node)),
            Kind.ParenthesizedExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.NonNullExpression
                or Kind.SpreadAssignment or Kind.SpreadElement => Stable(node.Expression()),
            Kind.ArrayLiteralExpression => node.ElementsList?.All(Stable) != false,
            Kind.ObjectLiteralExpression => node.PropertiesList?.All(Stable) != false,
            Kind.PropertyAssignment => node.Name()?.Kind is Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral && Stable(node.Initializer()),
            Kind.ShorthandPropertyAssignment => node.Name() is { } name && Constant(checker.GetResolvedSymbol(name)),
            Kind.PrefixUnaryExpression => node.OperatorKind is Kind.PlusToken or Kind.MinusToken or Kind.TildeToken or Kind.ExclamationToken && Stable(node.Expression()),
            Kind.BinaryExpression => node.OperatorTokenSlot is { } op && !IsAssignmentOperator(op.Kind) && Stable(node.LeftSlot) && Stable(node.RightSlot),
            Kind.ConditionalExpression => Stable(node.ConditionSlot) && Stable(node.WhenTrueSlot) && Stable(node.WhenFalseSlot),
            _ => false,
        };
    }
}
