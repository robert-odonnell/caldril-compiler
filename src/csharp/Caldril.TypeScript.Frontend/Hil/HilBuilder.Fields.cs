using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-006(7), CMP-HIL-014(7). Only a name can stand for a fixed base.
    // Follow const bindings to their definitions, including imports.
    private string? ClassOrigin(Node node)
    {
        if (Extended(node) is not { } baseExpression) return null;
        var parent = SkipParentheses(baseExpression);
        HashSet<Symbol> seen = [];
        while ((parent.Kind == Kind.Identifier || IsNamed(parent)) && SymbolOf(parent) is { } symbol && seen.Add(symbol) && !changed.Contains(symbol))
        {
            if (ClassNamed(parent) != null) return null;
            if (IsLibrary(symbol) && checker.GetSignaturesOfType(TypeAt(parent), SignatureKind.Construct).Count != 0)
            {
                // spec: CMP-HIL-007(4). Of the library's own constructors
                // only the error family supplies a base class layout.
                // HIL can use a separately bound declaration library, so
                // resolve its constructor in the shared profile table.
                if (Project != null && !(Library.ProfileLibrary.Instance.File.Locals()?.Get(symbol.Name) is { } intrinsic &&
                    Library.ProfileLibrary.Instance.IsErrorClass(intrinsic)))
                    Project.Missing.TryAdd((At(baseExpression), $"Caldril cannot yet compile a class that extends the library's {symbol.Name}. Hold an instance of {symbol.Name} in a field instead."), null);
                return null;
            }
            if (symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, InitializerSlot: { } value } declared ||
                (GetCombinedNodeFlags(declared) & NodeFlags.BlockScoped) != NodeFlags.Const) break;
            parent = SkipParentheses(value);
            if (parent.Kind == Kind.ClassExpression) return null;
        }
        return "dynamic base";
    }

    // spec: CMP-HIL-015(6), CMP-HIL-015(7). A literal made here has no other owner.
    // For an existing target check the names the types show. A source
    // may still have more keys when the call runs.
    private string? FieldCopy(Node call, Target target, ref Relies relies)
    {
        if (target is not Target.Library { Name: "Object.assign" or "globalThis.Object.assign" or
            "Object.defineProperty" or "globalThis.Object.defineProperty" } library ||
            call.ArgumentsList is not [var first, _, ..] args) return null;
        var assign = library.Name.EndsWith(".assign", StringComparison.Ordinal);
        var fresh = WithoutClaims(first).Kind == Kind.ObjectLiteralExpression;
        var destination = checker.GetNonNullableType(TypeAt(first));
        if (!fresh && ArmsOf(destination).Exists(IsFunctionTarget))
            return "function fields";
        if (!assign)
        {
            if (!fresh && ArmsOf(TypeAt(args[1])).Exists(key =>
                (key.Flags & (TypeFlags.StringOrNumberLiteral | TypeFlags.UniqueESSymbol)) != 0 &&
                FieldProblem(destination, Checker.GetPropertyNameFromType(key)) == "added field"))
                return "added field";
            return null;
        }

        var open = false;
        foreach (var arg in args.Skip(1))
        {
            var source = arg.Kind == Kind.SpreadElement
                ? checker.GetIterationTypesOfIterable(TypeAt(arg.ExpressionSlot!), IterationUse.Spread, null).YieldType ?? checker.UnknownType
                : TypeAt(arg);
            open |= !shapes.ShowsAll(source);
            if (fresh) continue;
            foreach (var arm in ArmsOf(source))
            {
                if ((arm.Flags & (TypeFlags.Object | TypeFlags.Intersection)) == 0 || checker.IsArrayOrTupleType(arm)) continue;
                foreach (var index in checker.GetIndexInfosOf(arm))
                    if (checker.GetApplicableIndexInfo(destination, index.KeyType) is { IsReadonly: true })
                        return "readonly assignment";
                foreach (var member in checker.GetPropertiesOf(arm))
                {
                    if (member.ValueDeclaration?.NameSlot?.Kind == Kind.PrivateIdentifier) continue;
                    if (member.ValueDeclaration is { Kind: Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor,
                        Parent: { } owner } && IsClassLike(owner)) continue;
                    if (FieldProblem(destination, member.Name) is { } problem)
                        return problem;
                }
            }
        }
        if (open) relies |= Relies.AllShown;
        if (fresh) return "fresh assignment";
        var indices = checker.GetIndexInfosOf(destination);
        return indices.Any(i => (i.KeyType.Flags & TypeFlags.Number) != 0) &&
            !indices.Any(i => (i.KeyType.Flags & TypeFlags.String) != 0) ? "numeric assignment" : null;
    }

    // spec: CMP-HIL-009(6). As for a literal, reserve optional fields
    // from the destination before the object has any other owners.
    private TypeRef FreshCopyType(Node call, Type result)
    {
        var given = T(result);
        if (ContextOf(call) is not { } context || context == result || checker.IsArrayOrTupleType(context))
            return given;
        if (checker.GetIndexInfosOf(context).Any(i => (i.KeyType.Flags & TypeFlags.StringLike) != 0))
            return given with { Shape = new(() => storage.Of(context)) };
        if (!checker.GetPropertiesOf(context).Any(m => m.Flags.HasFlag(SymbolFlags.Optional))) return given;
        return given with { Shape = new(() =>
        {
            var original = storage.Of(result);
            if (original.Arms.ToArray() is not [Caldril.Shapes.View { ClassName: null } view] ||
                storage.Of(context).Arms.ToArray() is not [Caldril.Shapes.View { ClassName: null } destination]) return original;
            var extra = destination.Ordered.Where(m => m.Optional && m.Key.Kind == Caldril.Shapes.KeyKind.Text &&
                !view.Keys.Contains(m.Key));
            return new Caldril.Shapes.View(view.Ordered.Concat(extra), view.Tail);
        }) };
    }

    private bool IsFunctionTarget(Type type) => checker.GetSignaturesOfType(type, SignatureKind.Call).Count != 0 ||
        checker.GetSignaturesOfType(type, SignatureKind.Construct).Count != 0;

    private string? FieldProblem(Type destination, string name)
    {
        foreach (var arm in ArmsOf(destination))
        {
            if ((arm.Flags & (TypeFlags.Any | TypeFlags.Unknown)) != 0) continue;
            if (checker.GetPropertiesOf(arm).FirstOrDefault(m => m.Name == name) is { } field)
            {
                if ((field.Flags & SymbolFlags.Method) != 0) return "method assignment";
                if (checker.IsReadonlySymbol(field)) return "readonly assignment";
            }
            else if (checker.GetApplicableIndexInfoForName(arm, name) is not { } index) return "added field";
            else if (index.IsReadonly) return "readonly assignment";
        }
        return null;
    }
}
