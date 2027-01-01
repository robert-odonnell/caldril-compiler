using Caldril.TypeScript.Frontend.Library;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

internal static partial class HilObject
{
    private enum ValueTag { None, Temp, Named, Constant, Code, Made, Whole, Key, Outside }
    private enum CallTag { None, One, Many, Library, Through, Held, Open, Intrinsic, Native }

    private sealed partial class Encoder
    {
        private void Value(Operand? value)
        {
            switch (value)
            {
                case null: Int((int)ValueTag.None); break;
                case Operand.Temp t: Int((int)ValueTag.Temp); Int(t.Id); Type(t.Type); break;
                case Operand.Named n: Int((int)ValueTag.Named); Variable(n.Variable);
                    Span(project.Reads.TryGetValue(n, out var read) ? read : null); break;
                case Operand.Constant c: Int((int)ValueTag.Constant); Text(c.Text); Int((int)c.Kinds); break;
                case Operand.Code f: Int((int)ValueTag.Code); Function(f.Function); break;
                case Operand.Made m: Int((int)ValueTag.Made); Class(m.Class); break;
                case Operand.Whole s: Int((int)ValueTag.Whole); Space(s.Space); Flag(s.IsNames); break;
                case Operand.MemberKey k: Int((int)ValueTag.Key); Class(k.Class); Int(k.Place); break;
                case Operand.Outside o: Int((int)ValueTag.Outside); Text(o.Name); break;
                default: throw new NotSupportedException($"HIL operand {value.GetType().Name}.");
            }
        }
        private void Call(Target? target)
        {
            switch (target)
            {
                case null: Int((int)CallTag.None); break;
                case Target.One f: Int((int)CallTag.One); Function(f.Function); break;
                case Target.OneOf m: Int((int)CallTag.Many); Text(m.Method); List(m.Functions, Function); Text(m.And); break;
                case Target.Library l:
                    Int((int)CallTag.Library); Text(l.Name);
                    if (l.Name == "providers") ServiceName(project.Discovery[l].Key);
                    break;
                case Target.Through t: Int((int)CallTag.Through); Text(t.Member); break;
                case Target.Value v: Int((int)CallTag.Held); Value(v.Held); break;
                case Target.Open: Int((int)CallTag.Open); break;
                case Target.Package p when project.Intrinsics.TryGetValue(p, out var row):
                    Int((int)CallTag.Intrinsic); Text(p.Name); Text(IntrinsicFunctions.All.First(e => e.Value == row).Key); break;
                case Target.Package p when project.NativeCalls.TryGetValue(p, out var native):
                    Int((int)CallTag.Native); NativeUse(native); break;
                default: throw new NotSupportedException($"Unresolved HIL call to '{target}'.");
            }
        }
        private void Op(Op op)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            Int((int)op.Kind); Value(op.Result); List(op.Operands, Value);
            Text(op.Name); Text(op.Detail); Text(op.Path); Variable(op.Variable); Value(op.Item); Value(op.Held); Call(op.Target);
            List(op.Parts, p =>
            {
                Int((int)p.Kind); Text(p.Name); Value(p.Value); Value(p.Key);
                Flag(p.Positions != null); if (p.Positions != null) List(p.Positions, Type);
            });
            List(op.Regions, region => { Text(region.Role); List(region.Body, Op); Value(region.Test); });
            Class(op.Class); Request(op.Request); Space(op.Space); Function(op.Function); Type(op.From);
            Int((int)op.Relies); Flag(op.IsOpen); Flag(op.CheckLiteral); Flag(op.StartsFiber); Flag(op.RunsLater);
            List(op.Reaches, Variable); At(op.At);
            Flag(op.PatternError != null);
            if (op.PatternError is { } error) { Text(error.Code); Text(error.Message); At(error.At); }
            Flag(project.NativeProperties.TryGetValue(op, out var property));
            if (property != null) NativeUse(property);
        }
    }

    private sealed partial class Decoder
    {
        private Operand? Value() => (ValueTag)Int() switch
        {
            ValueTag.None => null,
            ValueTag.Temp => new Operand.Temp(Int(), Type() ?? throw Bad()),
            ValueTag.Named => Named(),
            ValueTag.Constant => new Operand.Constant(Name(), (Kinds)Int()),
            ValueTag.Code => new Operand.Code(Function() ?? throw Bad()),
            ValueTag.Made => new Operand.Made(Class() ?? throw Bad()),
            ValueTag.Whole => new Operand.Whole(Space() ?? throw Bad(), Flag()),
            ValueTag.Key => new Operand.MemberKey(Class() ?? throw Bad(), Int()),
            ValueTag.Outside => new Operand.Outside(Name()),
            _ => throw Bad(),
        };
        private Operand.Named Named()
        {
            var n = new Operand.Named(Variable() ?? throw Bad());
            if (Span() is { } span) project.Reads.Add(n, span);
            return n;
        }
        private Target? Call() => (CallTag)Int() switch
        {
            CallTag.None => null,
            CallTag.One => new Target.One(Function() ?? throw Bad()),
            CallTag.Many => new Target.OneOf(Name(), List(() => Function() ?? throw Bad()), Text()),
            CallTag.Library => LibraryCall(),
            CallTag.Through => new Target.Through(Name()),
            CallTag.Held => new Target.Value(Value() ?? throw Bad()),
            CallTag.Open => new Target.Open(),
            CallTag.Intrinsic => Intrinsic(),
            CallTag.Native => NativeCall(),
            _ => throw Bad(),
        };
        private Target.Package Intrinsic()
        {
            var target = new Target.Package("intrinsic", Name());
            var row = IntrinsicFunctions.All[Name()];
            // spec: CMP-HIL-022(4). Only the toolchain runtime may carry
            // the generic provider constructor, even in a serialized body.
            if (row.IsGeneric && !project.IsRuntimeLibrary) throw Bad();
            project.Intrinsics.Add(target, row);
            return target;
        }
        private Op Op()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++depth > 256) throw Bad();
            var op = new Op((OpKind)Int())
            {
                Result = (Operand.Temp?)Value(), Operands = List(() => Value() ?? throw Bad()),
                Name = Text(), Detail = Text(), Path = Text(), Variable = Variable(), Item = (Operand.Temp?)Value(),
                Held = Value(), Target = Call(),
                Parts = List(() => new Part((PartKind)Int(), Text(), Value() ?? throw Bad(), Value())
                    { Positions = Flag() ? List(() => Type() ?? throw Bad()) : null }),
                Regions = List(() => new Region(Name(), List(Op), Value())),
                Class = Class(), Request = Request(), Space = Space(), Function = Function(), From = Type(),
                Relies = (Relies)Int(), IsOpen = Flag(), CheckLiteral = Flag(), StartsFiber = Flag(), RunsLater = Flag(),
                Reaches = List(() => Variable() ?? throw Bad()), At = At(),
                PatternError = Flag() ? new Fault(Text(), Name(), At()) : null,
            };
            if (!Enum.IsDefined(op.Kind)) throw Bad();
            if (Flag())
            {
                var property = NativeUse();
                var valid = op.Kind switch
                {
                    OpKind.Global => property is { Kind: NativeMemberKind.Getter, IsStatic: true },
                    OpKind.Read => property.Kind is NativeMemberKind.Getter or NativeMemberKind.IndexRead,
                    OpKind.Write => property.Kind is NativeMemberKind.Setter or NativeMemberKind.IndexWrite,
                    OpKind.ReadAt => property.Kind == NativeMemberKind.IndexRead,
                    OpKind.WriteAt => property.Kind == NativeMemberKind.IndexWrite,
                    _ => false,
                };
                if (!valid || property.HasReceiver && op.Operands.Count == 0) throw Bad();
                project.NativeProperties.Add(op, property);
            }
            if (op.Target is Target.Package target && project.NativeCalls.TryGetValue(target, out var native) &&
                (op.Kind is not (OpKind.Call or OpKind.CallTagged) || native.HasReceiver != (op.Operands.Count == 1) ||
                 native.IsFactory && op.Parts.Count != 0)) throw Bad();
            depth--;
            return op;
        }
    }
}
