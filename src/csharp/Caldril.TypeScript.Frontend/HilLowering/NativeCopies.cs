using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: CMP-NATIVE-003(1,2). A copy has the host's storage at one
    // end, ordinary TypeScript storage at the other. A recursive record
    // can refer back through arrays, unions and dictionaries.
    private readonly Dictionary<(bool ToHost, NativeValue Contract, IrType From, IrType To, string? Whose), int> nativeCopies = [];
    private readonly Dictionary<NativeName, Ty> nativeViews = [];
    private readonly Dictionary<NativeName, bool> recursiveCopies = [];

    private Ty NativeLanguage(NativeValue value) => value.Kind switch
    {
        NativeKind.Nullable or NativeKind.Optional => Ty.Or(NativeLanguage(value.Element),
            value.Kind == NativeKind.Optional ? Ty.Undefined : Ty.Null),
        NativeKind.Handle => new HilShapes.Handle(value.Id),
        NativeKind.Map or NativeKind.Object => Ty.Object,
        NativeKind.Record => NativeView(value.Id),
        NativeKind.Number => Ty.Number,
        NativeKind.Boolean => Ty.Boolean,
        NativeKind.String => Ty.String,
        NativeKind.Array => new Sequence(NativeLanguage(value.Element)),
        NativeKind.Tuple => new Sequence(Ty.Or(value.Parts.Select(NativeLanguage))),
        NativeKind.Union => Ty.Or(value.Parts.Select(NativeLanguage)),
        NativeKind.Dictionary => new View([], Tail.Dictionary(NativeLanguage(value.Element.Parts[1]), true)),
        _ => throw new NotYetException($"a native copy of {value.Kind}"),
    };

    private Ty NativeView(NativeName id)
    {
        if (nativeViews.TryGetValue(id, out var known)) return known;
        return nativeViews[id] = Definition.OnDemand(id.Name, () => new View(
            nativeRecords[id].Fields.Select(field => new Member(new Key(field.Name), NativeLanguage(field.Value))), Tail.Open));
    }

    private bool RecursiveCopy(NativeValue value)
    {
        var pending = new HashSet<NativeName>();
        return Contains(value);

        bool Contains(NativeValue item)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (item.Kind != NativeKind.Record) return item.Parts.Any(Contains);
            if (recursiveCopies.TryGetValue(item.Id, out var answer)) return answer;
            if (!pending.Add(item.Id)) return true;
            var result = nativeRecords[item.Id].Fields.Any(field => Contains(field.Value));
            pending.Remove(item.Id);
            return recursiveCopies[item.Id] = result;
        }
    }

    // Where a copy is in a graph that can contain itself: only a record whose type reaches itself can,
    // so no other copy carries one. Whose names the parameter or result. Ancestor is one object the
    // copy is inside of, and is replaced by the current one after Left more records, twice as many
    // each time. A copy without an end repeats a cycle, which in the end is shorter than that span
    // and meets its ancestor again: one comparison for each record, whatever the depth.
    //
    // A cycle too long for that, and a chain as deep, would spend the call depth before it was found,
    // so a copy also stops at DeepestCopy records inside one another. The ancestor is replaced at the
    // records 0, 2, 6, 14, ... and with it the limit is tested, which is why it is two less than a power.
    private const int DeepestCopy = 510;

    private sealed record NativePath(string Whose, IrExpression Ancestor, IrExpression Left, IrExpression Span)
    {
        public static NativePath Start(string whose) => new(whose, new IrExpression.Null(IrType.Object.OrNull()), Num(0), Num(1));
    }

    private static IrStatement[] NativeStep(IrExpression source, NativePath path)
    {
        var (ancestor, left, span) = (((IrExpression.Local)path.Ancestor).Source, ((IrExpression.Local)path.Left).Source, ((IrExpression.Local)path.Span).Source);
        IrExpression current = new IrExpression.Inject(source, IrType.Object.OrNull());
        return [
            If(Eq(path.Ancestor, current), new IrStatement.Trap(TrapCode.TypeMismatch, $"{path.Whose} contains itself, so a copy of it has no end.")),
            If(Eq(path.Left, Num(0)),
                If(Eq(path.Span, Num((DeepestCopy + 2) / 2)), new IrStatement.Trap(TrapCode.TypeMismatch,
                    $"{path.Whose} contains itself, or holds more than {DeepestCopy} records inside one another, the most a native call copies.")),
                Set(ancestor, current), Set(span, Mul(path.Span, Num(2))), Set(left, path.Span)),
            Set(left, Sub(path.Left, Num(1))),
        ];
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression NativeCopy(bool toHost, IrExpression value, NativeValue contract, IrType target, NativePath path)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (toHost && contract.Kind == NativeKind.Map) return PassNativeMap(value, contract.Id);
            if (toHost && owner.TableOf(value.Type) is { IsMap: true } && owner.EntryConversion(contract) is { } conversion)
                return Fit(NativeFromEntries(conversion, value), target);
            if (contract.Kind is NativeKind.Handle or NativeKind.Object or NativeKind.Map ||
                contract.Scalar && (toHost || contract.Literals.IsEmpty))
                return Fit(value, target);

            // An erased field of an object may contain any array layout.
            // Read each item using the VM's array view, then check it below.
            if (toHost && contract.Kind is NativeKind.Array or NativeKind.Tuple && !value.Type.IsArray)
                value = Fit(value, IrType.ArrayOf(Any), readsOnly: true);
            // Contract arrays omit the guest's element-storage details.
            // Read nested arrays through a checked, read-only view and
            // validate each present value at its own declared position.
            if (!toHost && contract.Kind == NativeKind.Array && (value.Type.IsContractArray || !value.Type.IsArray))
                value = Fit(value, IrType.ArrayOf(Any), readsOnly: true);
            if (!toHost && value.Type.Kind == IrTypeKind.Object &&
                contract.Kind is NativeKind.Record or NativeKind.Tuple or NativeKind.Dictionary)
                value = Fit(value, owner.NativeSlot(contract));
            if (toHost && contract.Kind == NativeKind.Dictionary && owner.TableOf(value.Type) == null)
                value = Fit(value, owner.TypeOf(owner.NativeLanguage(contract)));
            if (!toHost && target.Kind == IrTypeKind.Object && !contract.Absent &&
                contract.Kind is NativeKind.Array or NativeKind.Tuple or NativeKind.Dictionary)
            {
                var ordinary = owner.TypeOf(owner.NativeLanguage(contract));
                return Fit(NativeCopy(false, value, contract, ordinary, path), target);
            }

            var repeats = owner.RecursiveCopy(contract);
            var key = (toHost, contract, value.Type, target, repeats ? path.Whose : null);
            if (!owner.nativeCopies.TryGetValue(key, out var index))
            {
                index = owner.nativeCopies[key] = owner.Reserve();
                var code = new FunctionLowering(owner, owner.program.Modules[0].Start) { here = here };
                var source = Get(code.Local("value", value.Type));
                var inner = repeats ? new NativePath(path.Whose, Get(code.Local("ancestor", Any)),
                    Get(code.Local("left", IrType.Number)), Get(code.Local("span", IrType.Number))) : path;
                var count = code.locals.Count;
                if (repeats && contract.Kind == NativeKind.Record) code.body.AddRange(NativeStep(source, inner));
                code.body.AddRange(code.CopyNativeBody(toHost, source, contract, target, inner));
                owner.functions[index] = new IrFunction($"<>{(toHost ? "toHost" : "fromHost")}{index}", IrFunctionKind.Free,
                    null, count, [.. code.locals], target, [.. code.body]) { Span = owner.project?.Span(here) };
            }
            return new IrExpression.Call(new IrCallee.Function(index), repeats ? [value, path.Ancestor, path.Left, path.Span] : [value], target);
        }

        private IrStatement[] CopyNativeBody(bool toHost, IrExpression source, NativeValue contract, IrType target, NativePath path)
        {
            if (contract.Absent)
            {
                var absent = toHost || contract.Kind == NativeKind.Optional ? IrAbsence.Undefined : IrAbsence.Null;
                var inner = contract.Element;
                // A flow-narrowed read can promise presence, even for an
                // indexer whose next call is allowed to report absence.
                IrStatement missing = target.IsNullable
                    ? Return(new IrExpression.Null(target, absent))
                    : new IrStatement.Trap(TrapCode.TypeMismatch, $"{path.Whose} has no value.");
                if (toHost)
                {
                    var present = source.Type.IsNullable ? new IrExpression.Narrow(source, source.Type.NonNull()) : source;
                    var slot = target.Kind == IrTypeKind.Handle ? owner.NativeSlot(inner) : target.NonNull();
                    var sent = NativeCopy(true, present, inner, slot, path);
                    var result = target.Kind == IrTypeKind.Handle
                        ? new IrExpression.Inject(Fit(sent, IrType.Object), target) : Fit(sent, target);
                    return source.Type.IsNullable ? [IrCode.If(new IrExpression.IsNull(source), missing), Return(result)]
                        : [Return(result)];
                }
                var type = source.Type.Kind == IrTypeKind.Handle ? owner.NativeSlot(inner) : source.Type.NonNull();
                var reply = NativeCopy(false, new IrExpression.Narrow(source, type), inner, target.NonNull(), path);
                return [IrCode.If(new IrExpression.IsNull(source), missing), Return(Fit(reply, target))];
            }
            if (contract.Scalar)
                return [IrCode.If(NativeLiteral(source, contract.Literals), Return(Fit(source, target))),
                    new IrStatement.Trap(TrapCode.TypeMismatch,
                        $"The host returned a value that is none of {string.Join(", ", contract.Literals.Select(LiteralText))}.")];

            switch (contract.Kind)
            {
                case NativeKind.Record:
                    var record = owner.nativeRecords[contract.Id];
                    return [Return(toHost ? PassRecord(record, source, target, path) : ReceiveRecord(record, source, target, path))];
                case NativeKind.Array:
                    // A read-only view uses nullable object slots for all
                    // elements. Absence follows the declared element type.
                    return CopyElements(source, target, element => NativeCopy(toHost,
                        toHost || contract.Element.Absent || !element.Type.IsReference ? element :
                            new IrExpression.Present(element, "The host returned an array with a missing element."),
                        contract.Element, target.ElementType(), path));
                case NativeKind.Tuple:
                    if (toHost)
                        return [IrCode.If(Ne(Length(source), Num(contract.Parts.Length)),
                            new IrStatement.Trap(TrapCode.TypeMismatch, $"The tuple passed to the host does not have {contract.Parts.Length} elements.")),
                            Return(new IrExpression.InitializeObject(target.Index, [.. contract.Parts.Select((part, i) =>
                                new IrFieldValue(i, NativeCopy(true, At(source, Num(i)), part, owner.NativeSlot(part), path)))]))];
                    return [Return(new IrExpression.ArrayLiteral(target, [.. contract.Parts.Select((part, i) =>
                        NativeCopy(false, Given(new IrExpression.GetField(source, i, owner.NativeSlot(part)),
                            $"The host returned a tuple with no value at {i}."), part, target.ElementType(), path))]))];
                case NativeKind.Dictionary:
                    return toHost ? PassDictionary(source, target, contract.Element, path) :
                        ReceiveDictionary(source, target, contract.Element, path);
                case NativeKind.Union:
                    return CopyNativeUnion(toHost, source, target, contract, path);
                default: throw new NotYetException($"a native copy of {contract.Kind}");
            }
        }

        private IrExpression.InitializeObject PassRecord(NativeRecordType record, IrExpression source, IrType target, NativePath path)
        {
            List<IrFieldValue> fields = [];
            foreach (var (name, type) in record.Fields)
            {
                var read = NativeField(source, name);
                if (!type.Absent && read.Type.IsNullable)
                    read = new IrExpression.Present(read, $"The '{record.Id.Name}' passed to the host has no value for '{name}'.");
                fields.Add(new(fields.Count, NativeCopy(true, read, type, owner.NativeSlot(type), path)));
            }
            return new IrExpression.InitializeObject(target.Index, [.. fields]);
        }

        private IrExpression NativeField(IrExpression source, string name)
        {
            if (source.Type.IsShape && owner.views[source.Type.Index].Member(name) is { } member)
                return new IrExpression.ShapeGet(source, name, member.Type);
            if (source.Type.Kind == IrTypeKind.Class)
            {
                var fields = owner.classes[source.Type.Index].Fields;
                for (var i = 0; i < fields.Length; i++)
                    if (fields[i].Name == name) return FieldRead(source, i, fields[i], here.ToString());
            }
            return KeyCall(KeyAction.Read, Fit(source, Any), Text(name));
        }

        private IrExpression ReceiveRecord(NativeRecordType record, IrExpression source, IrType target, NativePath path)
        {
            // The host's record is immutable. Expose an ordinary fresh object
            // to the program so subsequent writes cannot change the host.
            var view = (View)owner.NativeView(record.Id).Arms.Single();
            var literal = owner.Literal(view);
            var fields = owner.classes[literal.Index].Fields;
            List<IrFieldValue> values = [];
            for (var i = 0; i < record.Fields.Length; i++)
            {
                var (name, type) = record.Fields[i];
                var read = Given(new IrExpression.GetField(source, i, owner.NativeSlot(type)),
                    $"The host returned a '{record.Id.Name}' with no value for '{name}'.", TrapCode.TypeMismatch);
                values.Add(new(i, NativeCopy(false, read, type, fields[i].Type, path)));
            }
            return Fit(new IrExpression.InitializeObject(literal.Index, [.. values]), target);
        }

        private static string LiteralText(object literal) => literal switch
        {
            string text => ProjectDeclarations.StringLiteral(text),
            bool flag => flag ? "true" : "false",
            _ => ((double)literal).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        };

        private static IrExpression NativeLiteral(IrExpression value, ImmutableArray<object> literals) =>
            literals.Select(literal => Eq(value, literal switch
            {
                string text => Text(text),
                double number => Num(number),
                bool flag => new IrExpression.Boolean(flag),
                _ => throw new NotSupportedException("Unknown native literal type."),
            })).Aggregate(Or);

        private static IrExpression Given(IrExpression value, string missing, TrapCode code = TrapCode.NullDeref) =>
            value.Type.IsReference && !value.Type.IsNullable ? new IrExpression.Present(value, missing, code) : value;

        private IrStatement[] CopyElements(IrExpression source, IrType target, Func<IrExpression, IrExpression> convert)
        {
            var result = Local("result", target);
            var index = Local("index", IrType.Number);
            return [
                IrCode.If(Eq(Length(source), Num(0)), Return(new IrExpression.ArrayLiteral(target, []))),
                Set(result, new IrExpression.NewArray(target, Length(source), convert(At(source, Num(0))))),
                Set(index, Num(1)),
                While(Lt(Get(index), Length(source)),
                    Store(Get(result), Get(index), convert(At(source, Get(index)))),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(result)),
            ];
        }
    }
}
