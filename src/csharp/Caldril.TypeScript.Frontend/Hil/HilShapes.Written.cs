using System.Globalization;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Operand = Caldril.Hil.Operand;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// What is written into the objects of a program, by the type it is written through.
internal sealed partial class HilShapes
{
    // An item of an array, an entry of a dictionary, and any member at all.
    internal const string Items = "[]", Entries = "[*]", Any = "*";

    private Dictionary<string, HashSet<(Type Owner, Type Value, bool IsOwn, string? Key)>> WritesByName { get; init; } = new(StringComparer.Ordinal);
    private readonly Dictionary<Ty, Type> made = new(ReferenceEqualityComparer.Instance);

    // spec: CMP-HIL-009(3), TS-LINK-007(3). Record the linked stores in
    // the same terms as local ones. Only shapes cross a checker boundary.
    private readonly HashSet<Function> surveyed = [];
    private HashSet<(Ty Receiver, Ty Item)> LinkedItems { get; init; } = [];
    private readonly ParameterWrites linkedCalls = new();

    internal void IncludeWrites(Operand imported)
    {
        if (linkedCalls.FunctionOf(imported) is { } function) IncludeWrites(function);
        else if (imported is Operand.Made type)
            foreach (var init in type.Class.Functions)
                if (init.Kind == FunctionKind.Constructor) IncludeWrites(init);
    }

    internal void IncludeWrites(Function root)
    {
        if (surveyed.Contains(root)) return;
        var pending = new Stack<Function>([root]);
        while (pending.TryPop(out var function))
        {
            if (!surveyed.Add(function)) continue;
            // spec: CMP-HIL-006(12). A constant that holds its own
            // literal is no second name for an object made elsewhere.
            HashSet<Operand> literals = [];
            HashSet<Caldril.Hil.Variable> own = [];
            foreach (var op in Program.Walk(function.Body))
            {
                if (op is { Kind: OpKind.Array or OpKind.Object, Result: { } literal }) literals.Add(literal);
                else if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } local, Operands: [var first] } && literals.Contains(first)) own.Add(local);
                if (op is { Kind: OpKind.WriteAt, Operands: [var owner, _, var input] } && !IsOwn(owner)) Store(owner, input);
                if (op.Kind != OpKind.Call) continue;
                switch (op.Target)
                {
                    case Target.One one: pending.Push(one.Function); break;
                    case Target.OneOf group:
                        foreach (var method in group.Functions) pending.Push(method);
                        break;
                    case Target.Value value when linkedCalls.FunctionOf(value.Held) is { } code: pending.Push(code); break;
                    case Target.Library { Name: "Array.push" or "Array.unshift" or "Array.splice" or "Array.fill" } call
                        when op.Operands is [var list] && !IsOwn(list):
                        foreach (var part in call.Name == "Array.splice" ? op.Parts.Skip(2) :
                            call.Name == "Array.fill" ? op.Parts.Take(1) : op.Parts)
                            Store(list, part.Value, part.Kind == PartKind.Spread);
                        break;
                }
            }

            bool IsOwn(Operand list) => list is Operand.Named { Variable: var held } && own.Contains(held);
        }

        void Store(Operand receiver, Operand input, bool spread = false)
        {
            if (receiver.TypeOf.Shape?.Value is not { } shape) return;
            var value = StoredType(input, keepLiterals: false);
            if (spread) value = value.Arms.ToArray() is [Sequence elements] ? elements.Item : Ty.Unknown;
            foreach (var list in shape.Arms.OfType<Sequence>()) LinkedItems.Add((list.Item, value));
        }
    }

    // spec: CMP-HIL-006(49). Linked writes and local alternatives ask
    // about the same value. A constant has a kind but no attached shape.
    internal static Ty StoredType(Operand input, bool keepLiterals = true)
    {
        if (keepLiterals && input is Operand.Constant constant)
        {
            var text = constant.Text;
            switch (constant.Kinds)
            {
                case Kinds.String when text is ['"', .., '"']: return Ty.Lit(HilBuilder.Unescaped(text));
                case Kinds.Boolean when text is "true" or "false": return Ty.Lit(text == "true");
                case Kinds.Number when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number):
                    return Ty.Lit(number);
                case Kinds.BigInt when text.EndsWith('n') && System.Numerics.BigInteger.TryParse(text.AsSpan(0, text.Length - 1),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer): return Ty.Lit(integer);
            }
        }
        return input.TypeOf.Shape?.Value ?? input.TypeOf.Kinds switch
        {
            Kinds.Number => Ty.Number, Kinds.String => Ty.String, Kinds.Boolean => Ty.Boolean,
            Kinds.BigInt => Ty.BigInt, Kinds.Null => Ty.Null, Kinds.Undefined => Ty.Undefined,
            _ => Ty.Unknown,
        };
    }

    // spec: CMP-HIL-008(4). Two arms can have the same keys but
    // different declarations and property storage.
    private readonly Dictionary<Ty, Type> intersections = new(ReferenceEqualityComparer.Instance);
    internal Type? Origin(Ty shape) => made.GetValueOrDefault(shape) ?? intersections.GetValueOrDefault(shape);

    internal void Writes(string name, Type owner, Type value, string? key = null) =>
        (WritesByName.TryGetValue(name, out var known) ? known : WritesByName[name] = []).Add((owner, value, checker.GetPropertyOfType(owner, name) is { } member && IsOfItsClass(checker.GetTypeOfSymbol(member)), key));

    // spec: CMP-HIL-004(5), CMP-HIL-006(12). A constraint describes what
    // can be read. Writing back must also preserve the caller's T, even if
    // erasing it made the two layouts identical. Use the same ownership
    // and write evidence, including for items removed from a shared list.
    private (string Reason, string? Path)? ParameterWrite(Type source, Type target, Ownership ownership, Func<bool> isOnlyRead,
        Func<bool>? writesBack)
    {
        if (source is TypeParameter { IsThisType: true }) source = checker.GetBaseConstraintOfType(source) ?? source;
        var exact = Contracts;
        try
        {
            var risk = exact.Asked(source, target, ownership, BreaksParameter);
            if (risk?.Reason == CanWrite && (isOnlyRead() || writesBack?.Invoke() == true))
                risk = exact.Asked(source, target, ownership, BreaksParameter, true);
            return risk?.Reason == CanWrite ? (IsWrittenSo, risk.Value.Path) : null;
        }
        catch (Exception error) when (exact.IsUndecided(error)) { return ("cannot be decided", null); }

        bool BreaksParameter(Ty from, Ty to, Member? member)
        {
            var held = from switch
            {
                View row when member != null => row.Facts.Named(member.Key)?.Type,
                View row => row.Tail.Value,
                Sequence list => list.Item,
                _ => null,
            };
            return held?.Arms.Any(a => a is Contract { IsParameter: true }) == true &&
                exact.IsWritten(from, to, member);
        }
    }

    // Whether the second type lets something be written there that the first does not take. `element.textContent = null` is
    // taken, and leaves an empty text.
    private bool CanBeWritten(Ty source, Ty target, Member? member) => !IsEmpty(source) && (member is null || made.GetValueOrDefault(source) is not { } from || made.GetValueOrDefault(target) is not { } to ||
        checker.GetPropertyOfType(from, member.Key.Name) is not { } had || checker.GetPropertyOfType(to, member.Key.Name) is not { } shown || checker.GetWriteTypeOfSymbol(had) is var taken && taken == checker.GetTypeOfSymbol(had) ||
        !checker.IsTypeAssignableTo(checker.GetWriteTypeOfSymbol(shown), taken));

    // `[]` where nothing says what it is for: whoever has it under that type gets nothing out of it.
    private static bool IsEmpty(Ty source) => source is Sequence { Item: var item } && item == Ty.Never;

    // Whether something is written through the second type, or one that the object can have come to from there, that does not
    // belong in the first. A type that the algebra put together is only known by the names of its members.
    private bool IsWritten(Ty source, Ty target, Member? member)
    {
        if (IsEmpty(source)) return false;
        var (from, to, name) = (made.GetValueOrDefault(source), made.GetValueOrDefault(target), member is not null ? member.Key.Name : target is Sequence ? Items : Entries);
        var had = from is null || member is null ? null : checker.GetPropertyOfType(from, name);
        var isSame = had is not null && to is not null && checker.GetPropertyOfType(to, name) is { } shown && checker.GetDistinctRootSymbols(had).Intersect(checker.GetDistinctRootSymbols(shown)).Any();
        var held = had is not null ? Of(checker.GetWriteTypeOfSymbol(had)) : source is Sequence list ? list.Item : (source as View)?.Tail.Value;
        if (held != null && target is Sequence into && LinkedItems.Any(write =>
            !Safety.Subset(write.Item, held) &&
            (Safety.Subset(into.Item, write.Receiver) || Safety.Subset(write.Receiver, into.Item)))) return true;
        return new[] { name, Any }.Any(under => WritesByName.TryGetValue(under, out var all) && all.Any(one => !(one.IsOwn && isSame) && !Fits(one.Value) && !FitsNamed(one.Key, one.Value) && (to is null || Reaches(to, one.Owner))));

        // spec: CMP-HIL-006(12). A record behind a dictionary takes an entry written by the name of one of its fields, where the
        // value belongs in that field. Any other name would add a field to it.
        bool FitsNamed(string? key, Type value) => key is not null && member is null && source is View { Tail.Value: null } && from is not null &&
            checker.GetPropertyOfType(from, key) is { } field && !checker.IsReadonlySymbol(field) && (value.Flags & TypeFlags.Any) == 0 &&
            Safety.Subset(Of(value), Of(checker.GetWriteTypeOfSymbol(field)));

        // Different calls may instantiate the same T differently. Only
        // the local use walk can prove that this write has the same T.
        bool Fits(Type value) => held != null && (value.Flags & TypeFlags.Any) == 0 &&
            !(KeepContracts && value is TypeParameter) && Safety.Subset(Of(value), held);
    }

    // Whether an object of one type can be in the hands of code that has it as the other.
    private bool Reaches(Type type, Type owner)
    {
        if ((owner.Flags & TypeFlags.Instantiable) != 0) owner = checker.GetBaseConstraintOfType(owner) ?? owner;
        if (type == owner) return true;
        (type, owner) = (checker.GetPermissiveInstantiation(type), checker.GetPermissiveInstantiation(owner));
        return checker.IsTypeAssignableTo(type, owner) || checker.IsTypeAssignableTo(owner, type);
    }

    // Whether a type is written with the type parameters of a class around it. What its code does is right for every T, and
    // so for the one that the object was made with, whatever another name for the object says.
    private bool IsOfItsClass(Type type, int depth = 0)
    {
        if (!checker.CouldContainTypeVariables(type) || depth > 4) return false;
        if (type is TypeParameter parameter) return parameter.IsThisType || parameter.Symbol?.Declarations is { Count: > 0 } declared && declared[0].Parent is { Kind: Kind.ClassDeclaration or Kind.ClassExpression or Kind.InterfaceDeclaration };
        var parts = (type.Flags & TypeFlags.UnionOrIntersection) != 0 ? type.Types() : type is TypeReference { TargetType: not null } ? checker.GetTypeArguments(type) : [];
        var open = parts.Where(checker.CouldContainTypeVariables).ToList();
        return open.Count > 0 && open.TrueForAll(part => IsOfItsClass(part, depth + 1));
    }
}
