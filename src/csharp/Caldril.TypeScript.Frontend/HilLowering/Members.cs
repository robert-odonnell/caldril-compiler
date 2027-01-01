using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-CLASS-028(5), TS-FUNCTION-009(13)
        // An arrow inherits the method's home. Start at its parent even
        // when this has an override or the base method is absent.
        private readonly Dictionary<int, Function> superMethods = [];

        private bool ReadSuper(Op op)
        {
            var type = TypeOf(op.Result!.Type);
            var home = function;
            while (home is { Kind: FunctionKind.Arrow, Within: { } outer }) home = outer;
            if (type.Kind != IrTypeKind.Function && (!home.IsStatic || home.Class == null)) return false;
            // The direct call already names the base declaration. Keeping
            // a second signature for this read would lose a polymorphic this.
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray()
                is [{ Target: Target.OneOf, Detail: "super", Held: var held }] && held == op.Result) return true;
            if (home.Class is null) throw new NotYetException("super without a home class");
            var parent = owner.Parent(home.Class);
            for (var c = parent; c is not null; c = owner.Parent(c))
            {
                if (home.IsStatic && owner.statics.TryGetValue((c, op.Name!), out var field))
                {
                    // spec: CMP-HIL-014(9). A data property is read starting
                    // at the lexical base, including its own inherited writes.
                    // A backing slot still checks the original receiver.
                    Gives(op, GetStatic(home.Class, c, op.Name!, field, parent));
                    return true;
                }
                if (type.Kind != IrTypeKind.Function) continue;
                if (c.Functions.Find(f => f.Member == op.Name && f.Kind == FunctionKind.Method && f.IsStatic == home.IsStatic) is not { } method)
                    continue;
                superMethods.Add(op.Result.Id, method);
                Gives(op, Declaration(method, type));
                return true;
            }
            if (type.Kind != IrTypeKind.Function)
            {
                if (parent == null || ClassMember(parent, op.Name!) is not { } builtin) return false;
                Gives(op, builtin);
                return true;
            }
            // spec: CMP-HIL-014(1). Constructors inherit prototype
            // methods from Function, including on a built-in base.
            if (home.IsStatic && op.Name is { } name)
            {
                var family = name is "apply" or "bind" or "call" or "toString" ? "Function" :
                    ObjectPrototype.Contains(name, StringComparer.Ordinal) && name is not ("constructor" or "__proto__") ? "Object" : null;
                if (family != null)
                {
                    Gives(op, Unbound(family, name, type.NonNull()));
                    return true;
                }
            }
            // spec: TS-CLASS-028(5). The built-in Error prototype is
            // outside the source class chain. An optional call first
            // observes its method, then calls it with the original this.
            if (!home.IsStatic && op.Name == "toString" && owner.errorBases.ContainsKey(home.Class))
            {
                Gives(op, Unbound("Error", "toString", type.NonNull()));
                return true;
            }
            Gives(op, new IrExpression.Null(type.OrNull()));
            return true;
        }

        // Reading a method and calling it have separate receiver checks.
        private IrExpression Detached(Op op)
        {
            var type = TypeOf(op.Result!.Type);
            // spec: TS-LINK-009(6). A constructor value selects its
            // own static function. A later plain call has no receiver.
            if (op.Operands is [var constructor] && op.Name != null &&
                constructor.TypeOf.Shape?.Value == Caldril.Shapes.Ty.Function && NamedClass(constructor) == null)
                return StaticField(op, Receiver(constructor));
            // spec: TS-FUNCTION-009(28,33). The saved closure comes
            // from the actual receiver. Its call can choose a signature
            // later, independently of the property lookup.
            if (op.Name is { } name && op.Operands is [var source] &&
                source.TypeOf.Shape?.Value.Arms.OfType<Caldril.Shapes.View>().ToArray() is { Length: > 0 } arms &&
                arms.All(v => v.Ordered.Any(m => m.Key.Name == name && m.Kind == Caldril.Shapes.MemberKind.Method)) &&
                (type.IsNullable || type.Kind == IrTypeKind.Object || arms.Length > 1))
            {
                var receiver = Fit(Receiver(source), Any);
                var declared = op.Result.Type.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().FirstOrDefault();
                var shape = owner.MethodProperty(name, declared == null ? owner.Signature([], Any) : owner.TypeOf(declared));
                var method = new IrExpression.ShapeGet(owner.Project(receiver, shape, here), name, Any);
                return type.IsNullable ? Cond(new IrExpression.HasType(receiver, shape), method, new IrExpression.Null(Any)) : method;
            }
            if (PrototypeMethod(op, type) is { } builtin) return builtin;
            if (type.Kind != IrTypeKind.Function || type.IsNullable) throw new NotYetException("an optional detached method");
            return MethodValue(op, type) ?? throw new NotYetException("a method without a receiver layout");
        }

        // spec: TS-CLASS-028(4), TS-CLASS-028(6), TS-CLASS-028(7)
        // Reading an optional method can produce undefined. A later call
        // through the original receiver still uses the override on it.
        private bool OptionalMethod(Op op)
        {
            if (op.Detail == "super" || op is not { Kind: OpKind.Read, Result: { } result, Name: { } name, Operands: [var source] } ||
                !result.Type.May(Kinds.Undefined) ||
                result.Type.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().Any() != true ||
                TypeOf(result.Type) is not { Kind: IrTypeKind.Function, IsNullable: true } type ||
                source is Operand.Made || TypeOf(source.TypeOf).NonNull() is not { Kind: IrTypeKind.Class } receiver ||
                !owner.slots.ContainsKey(receiver.Index) || owner.classes[receiver.Index].Fields.Any(f => f.Name == name))
                return false;
            var held = Local("instance", Any);
            var shape = owner.MethodProperty(name, type.NonNull());
            body.Add(Set(held, Fit(Receiver(source), Any)));
            var projected = owner.Project(Get(held), shape, here);
            var value = new IrExpression.ShapeGet(projected, name, Any);
            // spec: TS-ASYNC-005(24). A void override can satisfy
            // void | Promise<void>. A presence test needs the closure,
            // and the receiver entry checks the actual call.
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(result)).All(s =>
                    s.Kind is OpKind.Absent or OpKind.Missing or OpKind.Truth ||
                    s is { Target: Target.Through, Held: var target } && target == result))
            {
                Gives(op, Cond(new IrExpression.HasType(Get(held), shape), value, new IrExpression.Null(Any)), keepStorage: true);
                heldMethods.Add(result.Id);
                optionalMethods.Add(result.Id);
                return true;
            }
            Gives(op, Cond(new IrExpression.HasType(Get(held), shape), Fit(value, type), new IrExpression.Null(type)));
            optionalMethods.Add(result.Id);
            return true;
        }

        private readonly HashSet<int> optionalMethods = [];

        private bool CallOptional(Op op, IrExpression receiver, IrExpression[] args, IrExpression? spread)
        {
            if (op.Held?.TypeOf.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().ToArray() is not [var signature] ||
                op.Name is not { } name) return false;
            var method = new Caldril.Shapes.Member(new Caldril.Shapes.Key(name), signature, Kind: Caldril.Shapes.MemberKind.Method);
            var view = owner.Interface(new Caldril.Shapes.View([method]));
            if (spread is not null) args = Unpack(spread, owner.views[view.Index].Slots[0].Parameters, false);
            Gives(op, Through(owner.Project(Fit(receiver, Any), view, here), name, args));
            return true;
        }

        private IrExpression Present(Op op)
        {
            var obj = Receiver(op.Operands[1]);
            // spec: TS-CLASS-031(5). A private name tests its declaring
            // class, even if another class uses the same spelling.
            if (op.Class is { } brand && op.Operands[0] is Operand.Constant name)
            {
                var instance = Fit(obj, Any);
                if (brand.Fields.Any(f => f.IsStatic && f.Name == name.Text) ||
                    brand.Functions.Any(f => f.IsStatic && f.Member == name.Text))
                    return Eq(instance, Fit(ClassValue(brand), Any));
                var index = owner.ClassIndex(brand);
                var test = new IrExpression.InstanceOf(instance, index);
                var slot = Array.FindIndex(owner.classes[index].Fields.ToArray(), f => f.Name == owner.FieldName(name.Text, brand));
                if (slot < 0) return test;
                return Cond(test, Defined(Fit(instance, IrType.Of(index)), owner.classes[index].Fields[slot]), False);
            }
            var key = Value(op.Operands[0]);
            if (key is IrExpression.String text)
            {
                if (owner.NativeArm(op.Operands[1]) is { } arm)
                    return NativeUnionHas(arm, obj, text);
                // spec: CMP-HIL-022(1). The constructor keeps its
                // own numeric constants through an immutable alias.
                if (owner.LibraryAlias(function, op.Operands[1]) == "Number" &&
                    Caldril.TypeScript.Runtime.RuntimeLibrary.Constants.ContainsKey("Number." + text.Text)) return True;
            }
            // spec: TS-VALUE-002(19). Numeric text names the
            // same tuple position as its numeric index.
            if (key.Type == IrType.String)
            {
                if (obj.Type.IsArray) return IndexedProperty(KeyAction.Has, obj, key, false);
                if (obj.Type == owner.date) return LibraryHas(key, DateNames);
                if (owner.IsRegex(obj.Type, false)) return LibraryHas(key, PatternNames);
                if (obj.Type.Kind == IrTypeKind.Class && owner.ErrorInstance(obj.Type.Index))
                    return KeyCall(KeyAction.Has, Fit(obj, Any), key);
            }
            if (obj.Type.IsArray && key.Type == IrType.Number)
                return And(And(And(Ge(key, Num(0)), Eq(key, Trunc(key))), Lt(key, Length(obj))), JsonPresent(obj, key));
            if (owner.TableOf(obj.Type) is { IsMap: true } table && table.Key == IrType.String &&
                (op.Operands[1] is Operand.Whole { Space.Kind: SpaceKind.Enum } ||
                 op.Operands[1].TypeOf.Shape?.Value.Arms.Any(a => a is Caldril.Shapes.View) == true))
                return DictionaryHas(table, obj, TextOf(key));
            if (owner.TableOf(obj.Type) is { } collection && key.Type == IrType.String)
                return CollectionHasKey(collection, obj, key);
            if (obj.Type.Kind is IrTypeKind.Shape or IrTypeKind.Object ||
                obj.Type.Kind == IrTypeKind.Class && (owner.slots.ContainsKey(obj.Type.Index) || owner.classes[obj.Type.Index].IsLiteral))
            {
                if (key is IrExpression.String tested && obj.Type.Kind == IrTypeKind.Object) owner.testedKeys.Add(tested.Text);
                var has = KeyCall(KeyAction.Has, obj, PropertyKey(key));
                if (op.Operands[0] is Operand.Constant { Text: "\"cause\"" })
                {
                    // spec: TS-VALUE-002(26). The error’s own flag
                    // distinguishes an absent cause from undefined.
                    var error = owner.ErrorClass("Error");
                    var value = Fit(obj, Any);
                    return Cond(new IrExpression.InstanceOf(value, error),
                        new IrExpression.GetField(new IrExpression.Narrow(value, IrType.Of(error)), 3, IrType.Boolean), has);
                }
                return has;
            }
            throw new NotYetException("membership on a library type");
        }
    }
}
