using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-004(14), TS-ITERATION-005(23)
        // Opening and advancing are distinct calls. An ordinary source
        // supplies a new iterator for each loop or spread.
        // spec: CMP-HIL-017(1)
        private IrExpression OpenIteration(IrExpression source, bool waits, out bool asynchronous)
        {
            asynchronous = source.Type == owner.asyncIterator;
            if (source.Type == owner.iterator || asynchronous) return source;
            if (owner.ByteKind(source.Type) is { } bytes && bytes.IsTypedArray())
                return Cursor(source, "values", ByteItem(bytes));
            if (waits && (source.Type.Kind is IrTypeKind.Object or IrTypeKind.Shape ||
                source.Type.Kind == IrTypeKind.Class && owner.classes[source.Type.Index].IsLiteral))
            {
                asynchronous = true;
                return OpenSource(source, true);
            }
            if (waits && ProtocolCall(source, "[Symbol.asyncIterator]", []) is { } stream)
            {
                asynchronous = true;
                return stream.Type.Kind == IrTypeKind.Object
                    ? new IrExpression.New(owner.StreamSource().Index, null, [Fit(stream, Any), True])
                    : stream;
            }
            return ProtocolCall(source, "[Symbol.iterator]", []) ?? OpenSource(source);
        }

        private IrExpression? ProtocolCall(IrExpression receiver, string name, IrExpression[] args)
        {
            var type = receiver.Type;
            if (type.IsShape)
            {
                var member = owner.views[type.Index].Member(name);
                if (member is null) return null;
                if (member.Kind == IrShapeMemberKind.Method) return CallMember(receiver, name, args);
                if (member.Declared is { Kind: IrTypeKind.Function } fn)
                    return WithReceiver(receiver, Fit(new IrExpression.ShapeGet(receiver, name, member.Type), fn), args);
                throw new NotYetException("an iterator method without its signature");
            }
            if (type.Kind != IrTypeKind.Class) return null;
            if (owner.slots.TryGetValue(type.Index, out var methods))
            {
                var slot = methods.FindIndex(f => f.Kind == FunctionKind.Method && f.Member == name);
                if (slot >= 0) return Invoke(methods[slot], receiver, args, owner.virtualSlots[type.Index][slot]);
            }
            var fields = owner.classes[type.Index].Fields;
            for (int i = 0; i < fields.Length; ++i)
                if (fields[i].Name == name && fields[i].Type.Kind == IrTypeKind.Function)
                    return WithReceiver(receiver, FieldRead(receiver, i, fields[i], here.ToString()), args);
            return null;
        }

        private IrExpression StepMember(IrExpression step, string name)
        {
            if (step.Type.Kind == IrTypeKind.Object) return OpenStep(step, name);
            if (step.Type.Kind == IrTypeKind.Class)
            {
                var fields = owner.classes[step.Type.Index].Fields;
                for (int i = 0; i < fields.Length; ++i)
                    if (fields[i].Name == name) return FieldRead(step, i, fields[i], here.ToString());
                if (owner.classes[step.Type.Index].IsLiteral) return new IrExpression.Null(Any);
            }
            if (step.Type.IsShape && owner.views[step.Type.Index].Member(name) is { Kind: IrShapeMemberKind.Property } m)
                return new IrExpression.ShapeGet(step, name, m.Type);
            return KeyCall(KeyAction.Read, step, Text(name));
        }

        private IrExpression NextItem(IrExpression iterator, bool asynchronous)
        {
            if (iterator.Type == owner.iterator || iterator.Type == owner.asyncIterator)
                return Resume(iterator, 0, new IrExpression.Null(Any));
            if (iterator.Type == owner.streamSource) return MixedStep(iterator, 0, null);
            if (iterator.Type.Kind == IrTypeKind.Object && !asynchronous) return OpenNext(iterator);
            var step = ProtocolCall(iterator, "next", []) ?? throw new NotYetException("an iterator without next");
            return asynchronous ? Await(step) : step;
        }

        private IrExpression? EndIteration(IrExpression iterator, bool asynchronous)
        {
            if (iterator.Type == owner.iterator || iterator.Type == owner.asyncIterator)
                return Resume(iterator, 1, new IrExpression.Null(Any));
            if (iterator.Type == owner.streamSource) return MixedStep(iterator, 1, null);
            if (iterator.Type.Kind == IrTypeKind.Object && !asynchronous) return OpenEnd(iterator);
            // spec: TS-ITERATION-005(8). The iterator may have a return
            // method even when the type of the hook promises only next.
            if (iterator.Type.IsShape && owner.views[iterator.Type.Index].Member("return") is null or { IsOptional: true })
            {
                if (!asynchronous) return OpenEnd(Fit(iterator, Any));
                var method = BindMethod(KeyCall(KeyAction.Bind, Fit(iterator, Any), Text("return")));
                return Cond(new IrExpression.IsNull(Get(method)), new IrExpression.Null(Any), Await(CallBound(method)));
            }
            if (ProtocolCall(iterator, "return", []) is not { } call) return null;
            return asynchronous ? Await(call) : call;
        }
    }
}
