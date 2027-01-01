using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ITERATION-005(18). Built-in collection cursors have
    // next only. The generator prototype adds return and throw.
    private IrType? generatorClass;
    private IrType GeneratorClass() => generatorClass ??= GeneratorSubclass("<>generator", Iterator());

    // spec: CMP-HIL-017(4), CMP-HIL-017(1). A linked
    // generator's private class number is local to its defining module.
    private IrType? generatorMarker;
    private IrType GeneratorMarker() => generatorMarker ??= DispatchView("<>generatorMethods", 0, false);

    private IrType GeneratorSubclass(string name, IrType parent)
    {
        var type = IteratorSubclass(name, parent);
        InstallEntry(type.Index, GeneratorMarker().Index, new("<>generatorMethods", IrFunctionKind.Method, type.Index,
            0, [new IrLocal(0, "this", type)], IrType.Boolean, [Return(True)]));
        return type;
    }

    private readonly Dictionary<(string, IrType), int> iteratorMethods = [];

    // A property read produces the prototype function. An unbound call
    // cannot use a receiver from a previous read.
    private IrExpression.GetField IteratorMethod(string name, IrType type)
    {
        if (!iteratorMethods.TryGetValue((name, type), out var slot))
        {
            var signature = signatures[type.Index];
            var id = Reserve();
            var env = classes.Count;
            classes.Add(new($"<>iteratorMethod{id}", null, [], [], ClosureBody: id));
            var self = new IrLocal(0, "this", IrType.Of(env));
            var error = TypeError(Text(name == "next" ? "Expected a generator" : "Incompatible iterator receiver"));
            functions[id] = new(name, IrFunctionKind.Closure, env, signature.Parameters.Length,
                [self, .. signature.Parameters.Select((p, i) => new IrLocal(i + 1, "arg", p))], signature.Result, [error]);
            // spec: TS-ITERATION-001(27). next(...args: [] | [T])
            // has the rest convention even when read as a value.
            if (rest.Contains(type.Index))
                InstallEntry(env, RestEntry(type.Index).Index, new("<>rest", IrFunctionKind.Method, env, 2,
                    [self, new(1, "receiver", Any), new(2, "arguments", Any)], Any, [error]));
            slot = iteratorMethods[(name, type)] = InitialField($"<>iteratorMethod{id}", new IrExpression.Closure(env, [], type.Index));
        }
        return new(State, slot, type);
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-002(2). A generator returns itself.
        // An async iterable can supply a different iterator on every call.
        private IrExpression.Let AsyncSource(IrExpression receiver)
        {
            var source = Local("source", Any);
            var method = Local("method", Any);
            var read = BindSymbol(Get(source), "Symbol.asyncIterator");
            var call = new IrExpression.Let(method, read, CallBound(method));
            return new IrExpression.Let(source, Fit(receiver, Any),
                Cond(new IrExpression.HasType(Get(source), owner.AsyncIterator()), Get(source), call));
        }

        private bool ReadIteratorMethod(Op op)
        {
            // spec: TS-TOKEN-005(11). Looking up the iterator on
            // an array returns the prototype function, even through T.
            if (op is { Kind: OpKind.ReadAt, Operands: [var obj, var key], Result: { } read } &&
                obj.TypeOf.Shape != null && key.TypeOf.Only(Kinds.Symbol) && TypeOf(read.Type).NonNull() is { Kind: IrTypeKind.Function } signature &&
                TypeOf(obj.TypeOf) is { } storage && (storage.IsArray || storage.Kind == IrTypeKind.Object))
            {
                var input = Fit(Receiver(obj), Any);
                var symbol = Value(key);
                var array = Intrinsic(IntrinsicId.IsArray, IrType.Boolean, input);
                var values = Fit(owner.IteratorMethod("Array.values", signature), Any);
                var other = KeyCall(KeyAction.Read, input, symbol);
                Gives(op, Cond(array, Cond(Eq(symbol, WellKnown("Symbol.iterator")), values, new IrExpression.Null(Any)), other));
                return true;
            }
            if (op is not { Kind: OpKind.Read, Name: "return" or "throw" or "next", Operands: [var source] } ||
                source.TypeOf.Shape?.Value.Arms.OfType<Hil.HilShapes.Builtin>().Any(t =>
                    t.Name is "ArrayIterator" or "SetIterator" or "MapIterator" or "StringIterator" or "RegExpStringIterator" or
                        "Iterator" or "Generator" or "IterableIterator" or "AsyncIterator" or "AsyncIterableIterator" or "AsyncGenerator") != true) return false;
            var async = source.TypeOf.Shape!.Value.Arms.OfType<Hil.HilShapes.Builtin>().Any(t =>
                t.Name is "AsyncIterator" or "AsyncIterableIterator" or "AsyncGenerator");
            var type = TypeOf(op.Result!.Type).NonNull();
            if (type.Kind != IrTypeKind.Function) throw new NotYetException("an iterator method without a signature");
            var it = Local("iterator", Any);
            body.Add(Set(it, Fit(Receiver(source), Any)));
            var builtIn = new IrExpression.HasType(Get(it), async ? owner.AsyncIterator() : owner.Iterator());
            var method = Fit(owner.IteratorMethod(op.Name!, type), Any);
            var value = async || op.Name == "next" ? method : Cond(new IrExpression.HasType(Get(it), owner.GeneratorMarker()),
                method, new IrExpression.Null(Any));
            var result = Local("method", Any);
            body.Add(Set(result, Cond(builtIn, value, KeyCall(KeyAction.Read, Get(it), Text(op.Name!)))));
            results[op.Result.Id] = Get(result);
            return true;
        }

        // spec: TS-ITERATION-007(14). Forward the original request
        // promise even when the caller only knows AsyncIterator.
        private void IteratorRequest(Op op, bool async = false)
        {
            var receiver = Receiver(op.Operands[0]);
            var method = op.Name!;
            var args = Arguments(op);
            var argument = args.FirstOrDefault() ?? new IrExpression.Null(Any);
            var operation = method switch { "return" => 1, "throw" => 2, _ => 0 };
            if (async && receiver.Type == owner.asyncIterator)
            {
                Gives(op, Request(receiver, Num(operation), argument));
                return;
            }
            if (!async && receiver.Type == owner.Iterator())
            {
                Gives(op, Resume(receiver, operation, argument));
                return;
            }
            var it = Local("iterator", Any);
            body.Add(Set(it, Fit(receiver, Any)));
            var type = async ? owner.AsyncIterator() : owner.Iterator();
            var builtIn = new IrExpression.HasType(Get(it), type);
            var target = new IrExpression.Narrow(Get(it), type);
            var call = async ? Request(target, Num(operation), argument) : Resume(target, operation, argument);
            var bound = Local("method", Any);
            var read = KeyCall(args.Length == 0 ? KeyAction.Bind : KeyAction.Send, Get(it), Text(method));
            var other = new IrExpression.Let(bound, read, CallBound(bound, args.Length == 0 ? null : argument));
            var next = Cond(builtIn, Fit(call, Any), other);
            Gives(op, next);
        }

        // Keep the actual result across calls and stores. An absent
        // done or a getter is observed only at the property read.
        private bool ReadStep(Op op)
        {
            if (op is not { Kind: OpKind.Read, Name: "value" or "done", Operands: [var source] } ||
                source.TypeOf.Shape?.Value.Arms.OfType<Hil.HilShapes.Builtin>().Any(t =>
                    t.Name is "IteratorReturnResult" or "IteratorYieldResult") != true) return false;
            // spec: TS-ITERATION-005(10). After completion, value
            // can be undefined even for a declared numeric return.
            var step = OpenStep(Fit(Receiver(source), Any), op.Name!);
            Gives(op, step, keepStorage: Observed(op));
            return true;
        }
    }
}
