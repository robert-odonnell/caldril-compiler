using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // The checker admits one host arm alongside distinguishable program
    // objects. Its member is always resolved on the declaring interface.
    private NativeName? NativeArm(Operand operand)
    {
        if (project?.Link == null || project.LocalNatives.Count + project.LinkedNatives.Count == 0 ||
            operand.TypeOf.Shape?.Value.Arms.Where(a => a != Caldril.Shapes.Ty.Null && a != Caldril.Shapes.Ty.Undefined)
                .ToArray() is not { Length: > 1 } arms) return null;
        foreach (var arm in arms)
            if (arm is HilShapes.Handle handle)
                return handle.Name ?? project.NativeName(handle.Owner!);
        return null;
    }

    private NativeOperation? NativeProperty(NativeName id, string name, bool write)
    {
        var pending = new Stack<NativeName>([id]);
        var seen = new HashSet<NativeName>();
        while (pending.TryPop(out var current))
        {
            if (!seen.Add(current)) continue;
            var declaration = project!.NativeDeclaration(current)!;
            if (declaration.Members.GetValueOrDefault(write ? "set:" + name : name) is { HasReceiver: true } member)
                return member;
            if (declaration.Members.GetValueOrDefault(write ? "set" : "get") is
                { Kind: NativeMemberKind.IndexRead or NativeMemberKind.IndexWrite } indexer) return indexer;
            foreach (var parent in declaration.Bases) pending.Push(parent);
        }
        return null;
    }

    private sealed partial class FunctionLowering
    {
        private bool NativeUnionMember(Op op)
        {
            if (op.Name is not { } name || op.Detail == "method" || op.Operands.Count == 0 ||
                owner.NativeArm(op.Operands[0]) is not { } arm) return false;
            var write = op.Kind == OpKind.Write;
            if (owner.NativeProperty(arm, name, write) is not { } member || member.Kind == NativeMemberKind.Method)
                throw new NotYetException($"a native union without the property '{name}'");
            var receiver = Local("receiver", Any);
            body.Add(Set(receiver, Fit(Receiver(op.Operands[0]), Any)));
            var source = Get(receiver);
            var type = owner.project!.Handle(arm);
            var host = new IrExpression.HasType(source, type);
            var key = Text(name);
            var index = member.Kind is NativeMemberKind.IndexRead or NativeMemberKind.IndexWrite;
            if (!write)
            {
                var read = InvokeNative(member, new IrExpression.Narrow(source, type), index ? [key] : [], Any);
                Gives(op, Cond(host, Fit(read, Any), KeyCall(KeyAction.Read, source, key)));
                return true;
            }
            var value = Value(op.Operands[1]);
            var put = InvokeNative(member, new IrExpression.Narrow(source, type), index ? [key, value] : [value], IrType.Void);
            body.Add(IfElse(host, [Do(put)], [IrCode.If(Not(KeyCall(KeyAction.Write, source, key, value)),
                new IrStatement.Trap(TrapCode.TypeMismatch, $"No matching receiver for '{name}'."))]));
            return true;
        }

        private IrExpression NativeUnionHas(NativeName arm, IrExpression value, IrExpression.String name)
        {
            var saved = Local("receiver", Any);
            body.Add(Set(saved, Fit(value, Any)));
            var source = Get(saved);
            var type = owner.project!.Handle(arm);
            var member = owner.NativeProperty(arm, name.Text, false);
            IrExpression present = member == null ? False : True;
            if (member?.Kind == NativeMemberKind.IndexRead)
                present = Not(new IrExpression.IsNull(InvokeNative(member, new IrExpression.Narrow(source, type), [name], Any)));
            return Cond(new IrExpression.HasType(source, type), present, KeyCall(KeyAction.Has, source, name));
        }
    }
}
