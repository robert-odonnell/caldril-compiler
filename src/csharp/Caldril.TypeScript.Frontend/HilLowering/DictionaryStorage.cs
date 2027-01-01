using Caldril.Backend.Ir;
using Caldril.Hil;
using View = Caldril.Shapes.View;
using TailKind = Caldril.Shapes.TailKind;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-002(18), TS-ASSIGN-024(33). Allocate
        // a fresh object directly as its one dictionary destination.
        // Converting an existing object would lose aliases.
        // spec: CMP-HIL-009(6)
        private IrType DictionaryDestination(Op literal, IrType original)
        {
            if (original.Kind != IrTypeKind.Class || !owner.classes[original.Index].IsLiteral ||
                literal.Parts.Any(p => p.Kind != PartKind.Member) ||
                owner.Consumers(function, literal.Result!) is not [var use])
                return original;
            // spec: TS-ASSIGN-024(65). An empty initializer for
            // a mapped field has no known keys until the class is
            // instantiated. Allocate its entries before publishing it.
            if (literal.Parts.Count == 0 && use is { Kind: OpKind.Write, Detail: "define", Name: { } name } &&
                function.Class?.Fields.Find(f => f.Name == name && f.IsStatic == function.IsStatic) is { } field &&
                field.Type.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Open, ClassName: null, Ordered: [] }])
            {
                owner.hasMappedTables = true;
                return owner.library.MapOf(IrType.String, Any).Type;
            }
            // spec: TS-PATTERN-005(2). The promise carries the
            // dictionary itself. Choose its slots before creating it.
            if (use.Kind == OpKind.Return && Async &&
                function.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var item] }] &&
                item.Arms.ToArray() is [View { Tail.Kind: TailKind.Dictionary } map])
                return owner.TypeOf(map);
            // spec: CMP-HIL-009(6). A fresh element has the same
            // dictionary destination as its siblings, even when the
            // array itself is stored in unknown. Follow nested entries.
            if (use.Kind is OpKind.Array or OpKind.Object && DictionaryEntry(use) is { } entry)
                return owner.TypeOf(entry);
            TypeRef? place = null;
            if (use.Kind == OpKind.Give)
                place = owner.StepsOf(function).FirstOrDefault(s => s.Kind == OpKind.If &&
                    s.Regions.Any(r => r.Body.Contains(use)))?.Result?.Type;
            else if (use.Kind == OpKind.Store) place = use.Variable?.Type;
            else if (use.Kind is OpKind.Call or OpKind.New && use.Parts.All(p => p.Kind == PartKind.Item))
            {
                var called = use.Target switch
                {
                    Target.One target => target.Function,
                    Target.OneOf target when use.Kind == OpKind.New && owner.byName.TryGetValue(target.Method, out var c) =>
                        InheritedConstructor(c),
                    _ => null,
                };
                if (called != null)
                    for (var i = 0; i < use.Parts.Count && i < called.Parameters.Count; i++)
                        if (use.Parts[i].Value == literal.Result && !called.Parameters[i].IsRest)
                            place = called.Parameters[i].Type;
            }
            // spec: CMP-HIL-009(6). A literal is an instance of no class,
            // so the dictionary arm is its only place beside class arms.
            return place?.Shape?.Value.Arms.OfType<View>().Where(v => v.ClassName == null).ToArray() is [View { Tail.Kind: TailKind.Dictionary } dictionary]
                ? owner.TypeOf(dictionary) : original;
        }

        private View? DictionaryEntry(Op container)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            var shape = container.Result?.Type.Shape?.Value;
            if (container.Kind == OpKind.Array)
                return shape?.Arms.ToArray() is [Caldril.Shapes.Sequence list] &&
                    list.Item.Arms.ToArray() is [View { Tail.Kind: TailKind.Dictionary } item] ? item : null;
            if (container.Kind != OpKind.Object || container.Parts.Any(p => p.Kind != PartKind.Member)) return null;
            var map = shape?.Arms.ToArray() is [View { Tail.Kind: TailKind.Dictionary } known] ? known :
                owner.Consumers(function, container.Result!) is [var parent]
                    ? DictionaryEntry(parent) : null;
            return map?.Tail.Value?.Arms.ToArray() is [View { Tail.Kind: TailKind.Dictionary } entry] ? entry : null;
        }

        // spec: TS-ASSIGN-024(13). A default derived constructor
        // passes the literal straight to its base.
        private Function? InheritedConstructor(Class? type)
        {
            for (; type != null; type = owner.Parent(type))
                if (type.Functions.Find(f => f.Kind == FunctionKind.Constructor) is { } found) return found;
            return null;
        }

        private IrExpression DictionaryItem(Operand source, IrType slot)
        {
            var item = Value(source);
            if (item.Type.IsArray && !item.Type.IsNullable && slot.IsArray && item.Type != slot.NonNull() &&
                source is Operand.Temp && owner.StepsOf(function).Any(s => s.Result == source && s.Kind == OpKind.Array) &&
                owner.StepsOf(function).Count(s => s.Uses.Contains(source)) == 1)
                item = Collect(item, slot.NonNull());
            return Fit(item, slot);
        }
    }
}
