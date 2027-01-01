using System.Globalization;
using System.Numerics;
using Caldril.Hil;
using Caldril.Shapes;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-HIL-009(3). An implicit helper has a fixed array
    // representation. An unrelated generic caller can widen its own arrays
    // without changing that helper, including when both use the same atom.
    private readonly HashSet<Sequence> runtimeArrays = new(ReferenceEqualityComparer.Instance);
    internal bool IsRuntimeArray(Sequence type) => runtimeArrays.Contains(type);
    internal Sequence RestoreArray(Sequence type)
    {
        if (IsRuntimeLibrary) runtimeArrays.Add(type);
        return type;
    }
}

internal sealed partial class HilShapes
{
    internal static void Restore(View view, bool isIterable, bool thenable)
    {
        if (isIterable) iterable.Add(view, view);
        if (thenable) promiseLike.Add(view, view);
    }
    internal static void RestoreTuple(Ty type, Ty[] items) => positions.Add(type, new(items));
}

internal static partial class HilObject
{
    private enum ShapeTag { Atom, Number, Text, Boolean, BigInt, Union, Array, View, Reference, Callable, Builtin, Predicate, Native, NativeMap }
    private static readonly Atom[] atoms = [Ty.Never, Ty.Unknown, Ty.Object, Ty.Null, Ty.Undefined,
        Ty.Number, Ty.String, Ty.Boolean, Ty.Symbol, Ty.Function, Ty.Json, Ty.BigInt];

    private sealed partial class Encoder
    {
        private void Type(TypeRef? type) => Ref(type, t =>
        {
            Text(t.Text); Int((int)t.Kinds); Shape(t.Shape?.Value);
        });

        private void Key(Key k) { Text(k.Name); Int((int)k.Kind); }
        private void Shape(Ty? shape) => Ref(shape, t =>
        {
            switch (t)
            {
                case Atom { Literal: null } atom: Int((int)ShapeTag.Atom); Int((int)atom.Tag); break;
                case Atom { Literal: double d }: Int((int)ShapeTag.Number); w.Write(d); break;
                case Atom { Literal: string s }: Int((int)ShapeTag.Text); Text(s); break;
                case Atom { Literal: bool b }: Int((int)ShapeTag.Boolean); Flag(b); break;
                case Atom { Literal: BigInteger n }: Int((int)ShapeTag.BigInt); Text(n.ToString(CultureInfo.InvariantCulture)); break;
                case Union u: Int((int)ShapeTag.Union); List(u.Options, Shape); break;
                case Sequence a: Int((int)ShapeTag.Array); Shape(a.Item); Flag(a.Readonly); Flag(a.Frozen); break;
                case Reference reference:
                    Int((int)ShapeTag.Reference); Text(reference.Target.Name);
                    later.Enqueue(() =>
                    {
                        Shape(reference.Unfold());
                        var tuple = HilShapes.FixedTuple(reference);
                        Flag(tuple != null); if (tuple != null) List(tuple, Shape);
                    });
                    break;
                case HilShapes.Callable f:
                    Int((int)ShapeTag.Callable); List(f.Parameters, Shape); Shape(f.Result); Flag(f.Rest);
                    Flag(f.Generic); Flag(f.PublishedMethod); Flag(f.BoundIdentity); break;
                case HilShapes.Builtin { Map: { } map } b:
                    Int((int)ShapeTag.NativeMap); NativeName(map); List(b.Arguments, Shape); break;
                case HilShapes.Builtin b:
                    Int((int)ShapeTag.Builtin); Text(b.Name); List(b.Arguments, Shape); break;
                case HilShapes.Handle handle:
                    Int((int)ShapeTag.Native); NativeName(handle.Name ?? project.NativeName(handle.Owner!)); break;
                case HilShapes.Predicate p:
                    Int((int)ShapeTag.Predicate); Int(p.Position); Shape(p.Target); Flag(p.Assertion); break;
                case View v:
                    Int((int)ShapeTag.View);
                    List(v.Ordered, m => { Key(m.Key); Shape(m.Type); Flag(m.Optional); Flag(m.Readonly); Int((int)m.Kind); });
                    Int((int)v.Tail.Kind); Shape(v.Tail.Value); Flag(v.Tail.Writable);
                    List(v.Facts.Exclusions, e => { Key(e.Key); Int((int)e.Value); });
                    Text(v.ClassName); List(v.Lineage, Text); Flag(v.Erased); Flag(v.Frozen);
                    Flag(HilShapes.IsIterable(v)); Flag(HilShapes.IsPromiseLike(v)); break;
                default: throw new NotSupportedException($"Cannot publish the HIL shape '{t.GetType().Name}'.");
            }
        });
    }

    private sealed partial class Decoder
    {
        private TypeRef? Type() => Ref(() =>
        {
            var name = Name(); var kinds = (Kinds)Int(); var shape = Shape();
            return new TypeRef(name, kinds) { Shape = shape == null ? null : new(shape) };
        });
        private Ty Required() => Shape() ?? throw Bad();
        private Ty? Shape() => Ref<Ty>(() => (ShapeTag)Int() switch
        {
            ShapeTag.Atom => atoms[Int()],
            ShapeTag.Number => Ty.Lit(r.ReadDouble()),
            ShapeTag.Text => Ty.Lit(Name()),
            ShapeTag.Boolean => Ty.Lit(Flag()),
            ShapeTag.BigInt => Ty.Lit(BigInteger.Parse(Name(), CultureInfo.InvariantCulture)),
            ShapeTag.Union => Ty.Or(List(Required)),
            ShapeTag.Array => project.RestoreArray(new Sequence(Required(), Flag()) { Frozen = Flag() }),
            ShapeTag.Reference => Recursive(),
            ShapeTag.View => View(),
            ShapeTag.Callable => new HilShapes.Callable([.. List(Required)], Required(), Flag())
                { Generic = Flag(), PublishedMethod = Flag(), BoundIdentity = Flag() },
            ShapeTag.Builtin => new HilShapes.Builtin(Name(), [.. List(Required)]),
            ShapeTag.Predicate => new HilShapes.Predicate(Int(), Required(), Flag()),
            ShapeTag.Native => project.NativeDeclaration(NativeName()) is { IsInterface: true } declaration
                ? new HilShapes.Handle(declaration.Id) : throw Bad(),
            ShapeTag.NativeMap => MapShape(),
            _ => throw Bad(),
        });
        private Reference Recursive()
        {
            var definition = new Definition(Name());
            var reference = definition.Of();
            later.Enqueue(() =>
            {
                definition.Be(Required());
                if (Flag()) HilShapes.RestoreTuple(reference, [.. List(Required)]);
            });
            return reference;
        }
        private Key Key() => new(Name(), (KeyKind)Int());
        private View View()
        {
            var members = List(() => new Member(Key(), Required(), Flag(), Flag(), (MemberKind)Int()));
            var kind = (TailKind)Int(); var value = Shape(); var writable = Flag();
            var tail = kind switch
            {
                TailKind.Open => Tail.Open,
                TailKind.Exact => Tail.Exact,
                TailKind.Dictionary => Tail.Computed(value ?? throw Bad(), writable),
                _ => throw Bad(),
            };
            var excluded = List(() => new KeyValuePair<Key, Exclusion>(Key(), (Exclusion)Int()));
            var v = new View(members, tail, excluded, Text()) { Lineage = [.. List(Name)], Erased = Flag(), Frozen = Flag() };
            HilShapes.Restore(v, Flag(), Flag());
            return v;
        }
    }
}
