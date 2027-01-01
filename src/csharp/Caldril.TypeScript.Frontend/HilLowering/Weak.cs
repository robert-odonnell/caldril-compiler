using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Bytecode;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: INTRINSIC-008(5). The wrapper holds only the VM weak reference.
    private IrType? weakReference;
    private IrType WeakReferenceType()
    {
        if (weakReference is { } type) return type;
        weakReference = IrType.Of(classes.Count);
        classes.Add(new("<>WeakRef", null, [new("<>target", IrType.Object)], []));
        return weakReference.Value;
    }

    private sealed partial class FunctionLowering
    {
        // spec: VM-GC-006(1), INTRINSIC-008(4)
        // Symbols have an identity like other objects, but the registry keeps
        // its entries alive and JavaScript excludes those symbols as keys.
        private IrExpression InvalidKey(Op op, IrExpression key)
        {
            var value = Fit(key, Any);
            var invalid = Or(new IrExpression.IsNull(value), Or(Is(value, IrTypeOfKind.Boolean),
                Or(Is(value, IrTypeOfKind.Number), Or(Is(value, IrTypeOfKind.String), Is(value, IrTypeOfKind.BigInt)))));
            return Or(invalid, And(IsSymbol(value), Not(Missing(SymbolCall(op, "Symbol.keyFor", value)))));
        }

        private IrStatement RequireKey(Op op, IrExpression key)
        {
            var message = Text("Invalid weak key");
            return IrCode.If(InvalidKey(op, key), owner.TypeError(message));
        }

        private IrExpression WeakNew(Op op)
        {
            var args = Arguments(op);
            var type = TypeOf(op.Result!.Type);
            if (type == owner.weakReference && args is [var target])
            {
                body.Add(RequireKey(op, target));
                return new IrExpression.New(type.Index, null, [Intrinsic(IntrinsicId.WeakRefNew, IrType.Object, Fit(target, IrType.Object))]);
            }
            if (owner.TableOf(type) is not { IsWeak: true } table) throw new NotYetException("a weak collection without type arguments");
            var lib = owner.library;
            var empty = lib.CollectionNew(table);
            if (args is [] or [IrExpression.Null]) return empty;
            if (args is not [var source] || source.Type.IsNullable) throw new NotYetException("a possible weak collection source");
            var made = Local("collection", table.Type);
            var i = Local("index", IrType.Number);
            body.Add(Set(made, empty));
            body.Add(Set(i, Num(0)));
            IrExpression Insert(IrExpression key, IrExpression? value)
            {
                var checkedKey = Fit(key, table.Key);
                var insert = table.IsMap ? lib.MapSet(table, Get(made), checkedKey, Fit(value!, table.Value)) :
                    lib.CollectionAdd(table, Get(made), checkedKey);
                return new IrExpression.Sequence([RequireKey(op, key)], insert);
            }
            if (source.Type.IsArray)
            {
                var item = Local("item", source.Type.ElementType());
                IrStatement add;
                if (!table.IsMap) add = Do(Insert(Get(item), null));
                else
                {
                    // Different pairs may use different item types. Read the
                    // actual array after checking its tag and both positions.
                    var pair = Fit(Get(item), IrType.Object);
                    var valid = And(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, Fit(Get(item), Any)), Ge(Length(pair), Num(2)));
                    add = IfElse(valid,
                        [Do(Insert(new IrExpression.ArrayGetObject(pair, Num(0)), new IrExpression.ArrayGetObject(pair, Num(1))))],
                        [new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: missing weak map pair")]);
                }
                body.Add(While(Lt(Get(i), Length(source)), Set(item, At(source, Get(i))), add, Set(i, Add(Get(i), Num(1)))));
            }
            else if (owner.TableOf(source.Type) is { IsWeak: false } input && input.IsMap == table.IsMap)
            {
                var last = Local("last", IrType.Number);
                body.Add(Set(last, Num(-1)));
                var advance = Set(i, lib.CollectionAdvance(input, source, Get(i), Get(last)));
                body.Add(advance);
                body.Add(While(Ge(Get(i), Num(0)),
                    Set(last, RuntimeLibrary.CollectionOrderAt(source, Get(i))),
                    Do(Insert(RuntimeLibrary.CollectionKeyAt(input, source, Get(i)),
                        table.IsMap ? RuntimeLibrary.CollectionValueAt(input, source, Get(i)) : null)),
                    Set(i, Add(Get(i), Num(1))), advance));
            }
            else if (!table.IsMap && FromIterable(op, source.Type))
                VisitInput(source, (item, _) => Insert(item, null));
            else throw new NotYetException("weak keys from another iterable");
            return Get(made);
        }

        private IrExpression WeakCall(Op op, string name)
        {
            var source = Receiver(op.Operands[0]);
            if (name == "WeakRef.deref" && source.Type == owner.weakReference)
                return Intrinsic(IntrinsicId.WeakRefDeref, Any, new IrExpression.GetField(source, 0, IrType.Object));
            if (owner.TableOf(source.Type) is not { IsWeak: true } table)
                throw new NotYetException("a weak collection view");
            var lib = owner.library;
            var args = Arguments(op);
            if (args.Length == 0) throw new NotYetException("a missing weak key");
            var key = Fit(args[0], table.Key);
            if (op.Name is "has" or "delete" or "get")
            {
                var found = op.Name switch
                {
                    "has" => lib.CollectionHas(table, source, key),
                    "delete" => lib.CollectionDelete(table, source, key),
                    _ => lib.MapGet(table, source, key, Presence.OrAbsent),
                };
                return Cond(InvalidKey(op, args[0]), op.Name == "get" ? new IrExpression.Null(found.Type) : False, found);
            }
            body.Add(RequireKey(op, args[0]));
            return op.Name switch
            {
                "add" => lib.CollectionAdd(table, source, key),
                "set" when args.Length == 2 => lib.MapSet(table, source, key, Fit(args[1], table.Value)),
                "getOrInsert" when args.Length == 2 => lib.MapDefault(table, source, key, Fit(args[1], table.Value), null),
                "getOrInsertComputed" when args.Length == 2 => ComputedDefault(table, source, key, args[1]),
                _ => throw new NotYetException(name),
            };
        }

        private IrExpression ComputedDefault(Table table, IrExpression source, IrExpression key, IrExpression apply)
        {
            var callback = ArrayCallback(apply, [table.Key], table.Value);
            return owner.library.MapDefault(table, source, key, callback.Function, callback);
        }
    }
}
