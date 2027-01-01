using Caldril.Backend.Ir;
using Caldril.TypeScript.Runtime;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private IrExpression MapBytes(IrExpression input, ByteViewKind kind, IrExpression mapper, IrType element, IrExpression? thisArg)
        {
            var i = Local("i", IrType.Number);
            var result = Local("items", IrType.ArrayOf(element));
            var callback = ArrayCallback(mapper, [ByteItem(kind), IrType.Number], element, thisArg: thisArg);
            var item = Apply(callback.Function, [ByteRead(input, kind, Get(i)), Get(i)]);
            body.Add(Set(result, ArrayOf(element)));
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), ByteSize(input)), Do(new IrExpression.ArrayAppend(Get(result), ArrayOf(element, item))),
                Set(i, Add(Get(i), Num(1)))));
            return Get(result);
        }

        private IrExpression FlatMap(IrExpression list, RuntimeLibrary.Callback callback, IrType output)
        {
            if (callback.Signature.Result == output && output.IsArray) return owner.library.ArrayFlatMap(list, callback);
            if (!output.IsArray)
                throw new NotYetException("flatMap to another item storage");
            if (callback.Signature.Result != Any)
                callback = ArrayCallback(callback.Function, [list.Type.ElementType(), IrType.Number, list.Type], Any);
            return owner.library.ArrayFlatMapByValue(list, callback, output,
                item => output.ElementType().IsShape ? owner.Project(item, output.ElementType(), here) :
                    RuntimeLibrary.NarrowElement(item, output.ElementType()));
        }

        private IrExpression Flat(IrExpression list, IrExpression[] args, IrType output)
        {
            if (!output.IsArray) throw new NotYetException("flat to a structural view");
            // spec: TS-PATTERN-002(22). A fixed spread supplies the
            // depth at run time. The loop visits positive levels only.
            IrExpression depth = args.Length == 0 ? Num(1) : Trunc(args[0]);
            return owner.library.ArrayFlat(Fit(list, IrType.Object), depth, output,
                item => output.ElementType().IsShape ? owner.Project(item, output.ElementType(), here) :
                    RuntimeLibrary.NarrowElement(item, output.ElementType()));
        }

        // The callback sees every argument, including the index and the original array.
        // Adapt only this call. Keep the original closure for identity and captures.
        private RuntimeLibrary.Callback ArrayCallback(IrExpression callback, IrType[] offered, IrType result,
            bool predicate = false, IrExpression? thisArg = null, Caldril.Hil.Function? known = null, Caldril.Hil.Op? tableMethod = null)
        {
            if (callback.Type.Kind != IrTypeKind.Function || callback.Type.IsNullable)
                throw new NotYetException("an array callback without a signature");
            var signature = owner.signatures[callback.Type.Index];
            if (!owner.rest.Contains(callback.Type.Index) && offered.Length != signature.Parameters.Length &&
                PacksTuple(callback.Type))
                throw new NotYetException("a callback supplying extra arguments to a fixed tuple");
            // spec: VM-EXEC-017(6). A closure returned through a shorter
            // signature may accept the trailing arguments. Let the VM
            // adapt the full call to its actual entry.
            if (known == null && !owner.rest.Contains(callback.Type.Index) &&
                offered.Length > signature.Parameters.Length && !offered.Any(owner.ContainsParameter))
            {
                var full = owner.Signature([.. signature.Parameters, .. offered.Skip(signature.Parameters.Length)], signature.Result);
                if (CallableAs(callback.Type, full))
                {
                    callback = Fit(callback, full);
                    signature = owner.signatures[full.Index];
                }
            }
            if (thisArg == null && signature.Result == result && !owner.rest.Contains(callback.Type.Index))
            {
                if (RuntimeLibrary.Accepts(signature, null, offered)) return new(callback, signature);
                // spec: CMP-IR-004(3). An open argument belongs to the
                // array template. Box it there for the predicate, without
                // introducing its type parameter into a closed wrapper.
                static bool BoxParameter(IrType offered, IrType slot) => offered.IsTypeParameter && slot == Any;
                if (RuntimeLibrary.Accepts(signature, BoxParameter, offered))
                    return new(callback, signature, BoxParameter);
                var expected = owner.Signature([.. offered.Take(signature.Parameters.Length)], result);
                if (CallableAs(callback.Type, expected)) return new(Fit(callback, expected), owner.signatures[expected.Index]);
            }
            // spec: CMP-IR-004(3). The adapter is closed, even if
            // its caller supplies T and T[]. Inject both in the open
            // helper and perform the callback's checks in its own body.
            bool BoxOpen(IrType source, IrType destination) => destination == Any && owner.ContainsParameter(source);
            var erase = offered.Any(owner.ContainsParameter);
            if (erase) offered = [.. offered.Select(t => owner.ContainsParameter(t) ? Any : t)];
            var code = new FunctionLowering(owner, function) { here = here };
            var index = owner.Reserve();
            var env = owner.classes.Count;
            // spec: TSD-039. The call supplies thisArg on every visit.
            // A plain arrow has no receiver entry and keeps its lexical this.
            List<IrField> fields = [new("function", callback.Type)];
            List<IrExpression> bindings = [callback];
            if (thisArg != null)
            {
                fields.Add(new("receiver", Any));
                bindings.Add(Fit(thisArg, Any));
            }
            owner.classes.Add(new("<>callback" + index, null, [.. fields], [], ClosureBody: index));
            var receiver = code.Local("this", IrType.Of(env));
            var fn = new IrExpression.GetField(Get(receiver), 0, callback.Type);
            IrExpression[] args = [.. offered.Select(t => Get(code.Local("argument", t)))];
            // spec: CMP-HIL-012(4). A prototype method's ordinary
            // entry throws on a missing receiver. Use the supplied table.
            IrExpression call;
            if (tableMethod != null && thisArg != null && owner.TableOf(thisArg.Type) is { } table)
            {
                var target = code.Fit(new IrExpression.GetField(Get(receiver), 1, Any), table.Type);
                if (table.IsMap) code.CheckMap(target);
                call = code.TableMethod(tableMethod, target, table, args);
            }
            else
            {
                call = code.Apply(fn, args, known: known);
                if (thisArg != null)
                    call = code.MemberCall(new IrExpression.GetField(Get(receiver), 1, Any), code.Fit(fn, Any), args, call, null);
            }
            if (result == IrType.Void)
                code.body.AddRange([Do(call), new IrStatement.Return(null)]);
            else if (call.Type == IrType.Void)
                code.body.AddRange([Do(call), Return(predicate ? False : code.Fit(new IrExpression.Null(Any), result))]);
            else
            {
                var saved = code.Local("returned", call.Type);
                code.body.Add(Set(saved, call));
                code.body.Add(Return(predicate ? Truth(Get(saved)) : code.Fit(Get(saved), result)));
            }
            // spec: CMP-HIL-026(2). This closure adapts one source operation.
            owner.functions[index] = new IrFunction("<>callback" + index, IrFunctionKind.Closure, env, offered.Length,
                [.. code.locals], result, [.. code.body]) { Span = owner.project?.Span(here) };
            var type = owner.Signature([.. offered], result);
            return new(new IrExpression.Closure(env, [.. bindings], type.Index), owner.signatures[type.Index], erase ? BoxOpen : null);
        }
    }
}
