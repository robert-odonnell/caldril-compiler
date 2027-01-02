using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    internal VariableRepairs? LocalRewrites { get; init; }
    private readonly HashSet<Symbol> exportedLocals = [], earlyLocals = [];
    private readonly Dictionary<Node, bool> localLists = [];
    private readonly HashSet<Variable> liftedLocals = [];
    private readonly Dictionary<Variable, Op> liftedDeclarations = [];

    // spec: CMP-HIL-006(21,42). Choose one identity for every reference
    // before emitting any of them. An export may be observed during a cycle.
    private bool CanDeclareLet(Symbol symbol, Node root, out bool lift)
    {
        lift = false;
        if (root is not { Kind: Kind.VariableDeclaration, Parent: { Kind: Kind.VariableDeclarationList } list } ||
            outer.ContainsKey(symbol) || exportedLocals.Contains(symbol) || earlyLocals.Contains(symbol) ||
            Holder(root) is not { } owner || visible.Contains(owner) || owner.AsteriskTokenSlot != null ||
            owner is SourceFile file && (!IsExternalModule(file) || captured.Contains(symbol) &&
                file.Statements().Any(static node => node.ModuleSpecifierSlot?.Text.StartsWith('.') == true)))
            return false;
        var declarations = Declarations(symbol);
        foreach (var declaration in declarations)
        {
            if (GetRootDeclaration(declaration) is not { Kind: Kind.VariableDeclaration,
                    Parent: { Kind: Kind.VariableDeclarationList, Parent: { } statement } other } ||
                (other.Flags & (NodeFlags.BlockScoped | NodeFlags.Ambient)) != 0 ||
                (statement.ModifierFlags() & (ModifierFlags.Export | ModifierFlags.Ambient)) != 0 ||
                Around(statement, at => at == owner || at.Kind is Kind.ModuleBlock or Kind.WithStatement ||
                    at.Kind == Kind.CatchClause && at.VariableDeclarationSlot?.NameSlot?.Text == symbol.Name) != owner)
                return false;
        }

        // The source repair suffices when the block can own the binding.
        // Otherwise the declaration belongs at function entry. In particular
        // a captured loop variable must never be recreated on each turn.
        if (!localLists.TryGetValue(list, out var local))
            localLists.Add(list, local = LocalRewrites!.Of(list) is [{ PreservesMeaning: true }]);
        lift = declarations.Count > 1 || !local;
        return true;
    }

    private void DeclareLocal(Variable variable, Node at)
    {
        var op = new Op(OpKind.Declare) { Variable = variable, At = At(at) };
        if (!liftedLocals.Contains(variable)) Emit(op);
        // Only the declaration moves. Initializers, assignments and defaults
        // keep their evaluation order, including repeated declarations.
        else if (liftedDeclarations.TryAdd(variable, op)) Recording?.Emitted.Add((function, op));
    }
}
