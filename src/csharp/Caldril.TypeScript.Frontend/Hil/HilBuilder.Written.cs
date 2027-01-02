using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// What the program writes into objects, and through which types: two names for one object that could each write
// something else are no harm where neither does.
internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-006(12). A variable that only ever holds the literal it starts with is no second name for an
    // object. What is written through it fits the type that the object was made with.
    private bool IsItsLiteral(Node owner) =>
        owner.Kind == Kind.Identifier && checker.GetResolvedSymbol(owner) is
            { ValueDeclaration: { Kind: Kind.VariableDeclaration, NameSlot.Kind: Kind.Identifier, InitializerSlot: { } initial } } symbol &&
        SkipParentheses(initial).Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression &&
        Declarations(symbol).Count == 1 && !checker.IsSymbolAssigned(symbol);

    // `o.m = v`, `o[k] = v`, `o.m++` and `delete o.m`, found before anything is lowered.
    private void Writing(Node target)
    {
        var place = target;
        while (place.Parent is { Kind: Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression } outer) place = outer;
        var parent = place.Parent!;
        var isDeleted = parent.Kind == Kind.DeleteExpression;
        if (!isDeleted && !IsTarget(target) && !(parent.Kind is Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression && parent.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken)) return;
        var owner = SkipParentheses(target.ExpressionSlot!);
        // Nobody else has the object that a constructor is still making.
        if (owner.Kind == Kind.ThisKeyword && Holder(target)?.Kind == Kind.Constructor) return;
        if (IsItsLiteral(owner)) return;
        var type = checker.GetApparentType(checker.GetNonNullableType(TypeAt(owner)));
        // What is written through an `any` is a matter of using one.
        if ((type.Flags & TypeFlags.Any) != 0) return;
        var value = isDeleted ? checker.UndefinedType : parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken or Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken } && parent.LeftSlot == place ? TypeAt(parent.RightSlot!) : TypeAt(target);
        // An `any` that is written is taken for what the member says.
        if ((value.Flags & TypeFlags.Any) != 0) value = TypeAt(target);
        if (target.Kind == Kind.PropertyAccessExpression) Named(target.NameSlot!.Text);
        else if (checker.IsArrayOrTupleType(type)) shapes.Writes(HilShapes.Items, type, value);
        else
        {
            var key = TypeAt(target.ArgumentExpression()!);
            foreach (var one in (key.Flags & TypeFlags.Union) != 0 ? key.Types() : [key])
                if ((one.Flags & (TypeFlags.StringOrNumberLiteral | TypeFlags.UniqueESSymbol)) != 0) Named(Checker.GetPropertyNameFromType(one));
                else shapes.Writes(checker.GetIndexInfosOf(type).Count > 0 || (type.ObjectFlags & ObjectFlags.Mapped) != 0 ? HilShapes.Entries : HilShapes.Any, type, value);
        }

        void Named(string name)
        {
            shapes.Writes(name, type, value);
            if (checker.GetPropertyOfType(type, name) is null) shapes.Writes(HilShapes.Entries, type, value, isDeleted ? null : name);
        }
    }

    // spec: CMP-HIL-009(3). Follow the imported binding as it enters
    // the program. It can be called through another name or a callback.
    private void SurveyLinkedWrites(Symbol symbol)
    {
        if (Project?.Contracts.Count is not > 0 || !surveyedSymbols.Add(symbol) ||
            (symbol.ValueDeclaration ?? symbol.Declarations?.FirstOrDefault()) is not { } declaration ||
            !Project.FromContract(declaration)) return;
        if (ImportedMember(declaration) is { } member) shapes.IncludeWrites(member);
        else if (Project.Definition(symbol) is { } imported) shapes.IncludeWrites(imported);
    }

    private readonly HashSet<Symbol> surveyedSymbols = [];

    // The functions of the library that put something into what they are called on, or are given.
    private void Filling(Node call)
    {
        if (SkipParentheses(call.ExpressionSlot!) is { Kind: Kind.PropertyAccessExpression } called) shapes.Calls(called.NameSlot!.Text, call);
        if (SkipParentheses(call.ExpressionSlot!) is not { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "push" or "unshift" or "splice" or "fill" or "assign" } callee || call.ArgumentsList is not { Count: > 0 } given) return;
        if (callee.NameSlot!.Text != "assign" && IsItsLiteral(SkipParentheses(callee.ExpressionSlot!))) return;
        var (name, owner) = (callee.NameSlot!.Text, checker.GetNonNullableType(TypeAt(callee.ExpressionSlot!)));
        if (name == "assign")
        {
            if (SkipParentheses(callee.ExpressionSlot!) is not { Kind: Kind.Identifier, Text: "Object" } || WithoutClaims(given[0]).Kind == Kind.ObjectLiteralExpression) return;
            var target = checker.GetApparentType(checker.GetNonNullableType(TypeAt(given[0])));
            if ((target.Flags & TypeFlags.Any) != 0) return;
            foreach (var from in given.Skip(1).Select(TypeAt))
                foreach (var arm in (from.Flags & TypeFlags.Union) != 0 ? from.Types() : [from])
                    if ((arm.Flags & TypeFlags.Object) == 0) shapes.Writes(HilShapes.Any, target, arm);
                    else foreach (var member in checker.GetPropertiesOf(arm))
                    {
                        // spec: CMP-HIL-006(7). Adding a field is refused.
                        // It cannot write through an unrelated optional view.
                        if (FieldProblem(target, member.Name) == "added field") continue;
                        shapes.Writes(member.Name, target, checker.GetTypeOfSymbol(member));
                    }
            return;
        }
        if (!checker.IsArrayOrTupleType(owner)) return;
        foreach (var item in name == "splice" ? given.Skip(2) : name == "fill" ? given.Take(1) : given)
            shapes.Writes(HilShapes.Items, owner, item.Kind == Kind.SpreadElement ? checker.GetIterationTypesOfIterable(TypeAt(item.ExpressionSlot!), IterationUse.Spread, null).YieldType ?? checker.UnknownType : TypeAt(item));
    }

}
