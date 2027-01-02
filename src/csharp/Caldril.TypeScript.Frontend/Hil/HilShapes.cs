using System.Collections.Immutable;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// The checker's types in the terms of the algebra of object shapes, read as JavaScript has them.
internal sealed partial class HilShapes(Checker checker, Func<Symbol, bool> isLibrary, Func<Node, Type> typeAt, Func<Symbol, bool> needsObject, Func<Symbol, string?>? className = null)
{
    // spec: CMP-HIL-006(16). Optional slots of a freshly supplied
    // literal belong to the proved instance of a generic factory.
    internal Dictionary<Node, Type> ArgumentPlaces { get; } = [];
    internal Func<Type, Projects.NativeName?>? NativeMap { get; set; }
    internal List<HilRecording.Comparison>? Comparisons { get; set; }

    // spec: CMP-HIL-009(2). A fresh array and its containing field need the same present shape.
    internal Type? ArrayContext(Node literal)
    {
        if ((ArgumentPlaces.GetValueOrDefault(literal) ?? checker.GetContextualTypeOf(literal)) is not { } offered)
            return null;
        var present = checker.GetNonNullableType(offered);
        // A fresh list can take the storage of the single array arm of
        // its context. The other arms must never force an erased list.
        if ((present.Flags & TypeFlags.Union) != 0)
        {
            if (present.Types().Where(checker.IsArrayOrTupleType).ToArray() is not [var array] ||
                !checker.IsTypeAssignableTo(checker.GetTypeAtLocation(literal), array)) return null;
            // spec: TS-ITERATION-006(22). A structural literal can fit
            // the iterable arm without being an instance of the array's
            // element class. Keep the list's inferred element storage.
            if (checker.GetElementTypeOfArrayType(array)?.Symbol is { } element &&
                (element.Flags & SymbolFlags.Class) != 0 &&
                present.Types().Any(t => t.Symbol is { Name: "Iterable" } symbol && isLibrary(symbol)) &&
                literal.ElementsList?.Any(e => e.Kind == Kind.ObjectLiteralExpression) == true)
                return null;
            return array;
        }
        // spec: CMP-HIL-012(1). A fallback can form a union with
        // the other array even when that arm supplies its context.
        return checker.IsArrayOrTupleType(present) &&
            (literal.Parent is not { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken }
             || checker.IsTypeAssignableTo(checker.GetTypeAtLocation(literal), present)) ? present : null;
    }

    internal bool IsCaptureTable(Type type) => type.Symbol?.Declarations is
            [{ Parent: { Kind: Kind.PropertySignature, NameSlot.Text: "groups", Parent: { Kind: Kind.InterfaceDeclaration } declaredBy } }] &&
            declaredBy.Symbol() is { Name: "RegExpExecArray" or "RegExpMatchArray" or "RegExpIndicesArray" } match && isLibrary(match);

    // The algebra asks only whether it is a function. Storage also needs the call signature.
    internal sealed class Callable(ImmutableArray<Ty> parameters, Ty result, bool rest) : Ty
    {
        internal ImmutableArray<Ty> Parameters => parameters;
        internal Ty Result => result;
        internal bool Rest => rest;
        internal bool Generic { get; init; }
        internal bool PublishedMethod { get; init; }
        internal bool BoundIdentity { get; init; }
        protected override int Hash() => HashCode.Combine(parameters, result, rest);
    }

    // Library interfaces such as Map describe the methods but not the contents of an instance.
    internal sealed class Builtin(string name, ImmutableArray<Ty> arguments) : Ty
    {
        internal string Name => name;
        internal ImmutableArray<Ty> Arguments => arguments;
        internal Projects.NativeName? Map { get; init; }
        protected override int Hash() => HashCode.Combine(name, arguments, Map);
    }

    internal sealed class Predicate(int position, Ty target, bool assertion) : Ty
    {
        internal bool Assertion => assertion;
        internal int Position => position;
        internal Ty Target => target;
        protected override int Hash() => HashCode.Combine(position, target, assertion);
    }

    // spec: TS-LIBRARY-001(19). The checker knows the identity of Symbol.iterator.
    // An unrelated symbol with the same description does not prove iterability.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, View> iterable = new();
    internal static bool IsIterable(Ty type) => type is Builtin { Name: "Iterable" } ||
        type is View view && iterable.TryGetValue(view, out _);

    // spec: TS-FUNCTION-012(26). The element union alone cannot say
    // which argument is the number and which one is the text.
    // Unfolding a recursive item can rebuild the sequence. Its
    // definition keeps the same identity through that operation.
    private sealed record ArrayPositions(Lazy<Ty[]>? Items, int Minimum, int Prefix, ElementFlags Flags)
    {
        internal static readonly ArrayPositions Uniform = new(null, 0, 0, ElementFlags.Rest);

        // The library format carries positions only for fixed tuples.
        internal ArrayPositions(Ty[] items) : this(new(items), items.Length, items.Length, ElementFlags.Required) { }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Ty, ArrayPositions> positions = new();

    internal static Ty[]? FixedTuple(Ty? type) =>
        type != null && positions.TryGetValue(type, out var tuple) &&
        (tuple.Flags & ElementFlags.NonRequired) == 0 ? tuple.Items?.Value : null;

    // spec: TS-FUNCTION-012(26), CMP-HIL-006(50). A rest parameter can
    // require individual positions. Match a suffix from the end of the
    // supplied arguments, including when the repeated middle is empty.
    internal static bool RestFits(Ty type, int count, Func<int, Ty, bool> accepts)
    {
        // An intersection can have array storage while requiring a
        // particular element or length. Only a declared array is uniform.
        if (!positions.TryGetValue(type, out var tuple)) return false;
        if (tuple.Items == null)
        {
            if (type.Arms.ToArray() is not [Sequence array]) return false;
            for (int i = 0; i < count; ++i)
                if (!accepts(i, array.Item)) return false;
            return true;
        }
        if ((tuple.Flags & ElementFlags.Variadic) != 0 || count < tuple.Minimum ||
            count > tuple.Prefix && (tuple.Flags & ElementFlags.Rest) == 0) return false;
        if (count == 0) return true;
        var items = tuple.Items.Value;
        for (int i = 0; i < count; ++i)
        {
            int slot = i < tuple.Prefix ? i : Math.Max(tuple.Prefix, items.Length - (count - i));
            if (slot >= items.Length || !accepts(i, items[slot])) return false;
        }
        return true;
    }

    // spec: CMP-HIL-006(52). Storage can erase a type parameter to its
    // constraint. A proof about what can be put back cannot. Use a
    // separate cache so one question cannot change another's types.
    private HilShapes? contracts;
    private bool KeepContracts { get; init; }
    internal HilShapes Contracts => contracts ??= new(checker, isLibrary, typeAt, needsObject)
        { KeepContracts = true, WritesByName = WritesByName, LinkedItems = LinkedItems };

    // Equal only when both sides were built from the very same TS type.
    // No ordinary scalar can prove a write to this slot.
    private sealed class Contract(Type type) : Ty
    {
        internal bool IsParameter => type is TypeParameter { IsThisType: false };
        protected override int Hash() => type.GetHashCode();
    }

    private readonly Dictionary<Type, Ty> known = [];
    private readonly Dictionary<Type, Ty> erasedInterfaces = [];
    private readonly Dictionary<Symbol, Ty> erasedAliases = [];

    internal Ty Of(Type type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        type = Checker.Stored(type);
        return known.TryGetValue(type, out var made) ? made : known[type] = Make(type);
    }

    // A generic type can hold a larger one of itself, and that one a larger one again. A question that asks for more
    // types than this is not decided.
    private const int Most = 4000;
    private int asked;

    // The type literal {} accepts every non-nullish value. An empty object
    // expression still makes an object, with an exact set of keys.
    internal static bool NonNullish(Checker checker, Type type) =>
        (type.Flags & TypeFlags.Object) != 0 && type.Symbol is { Flags: var flags } &&
        (flags & SymbolFlags.TypeLiteral) != 0 && checker.IsEmptyAnonymousObjectType(type);

    // spec: CMP-HIL-004(1)
    private Ty Make(Type type)
    {
        if (++asked > Most)
            throw new Pause(Pending.Budget, "The types keep growing.");
        var flags = type.Flags;
        if ((flags & TypeFlags.Never) != 0) return Ty.Never;
        if (KeepContracts && (flags & (TypeFlags.Instantiable | TypeFlags.UniqueESSymbol |
            TypeFlags.Intersection | TypeFlags.Enum)) != 0) return new Contract(type);
        if ((flags & TypeFlags.AnyOrUnknown) != 0) return Ty.Unknown;
        if ((flags & (TypeFlags.Undefined | TypeFlags.Void)) != 0) return Ty.Undefined;
        if ((flags & TypeFlags.Null) != 0) return Ty.Null;
        if ((flags & TypeFlags.Union) != 0)
        {
            // spec: TS-BYTES-006(8). Shared memory is excluded.
            // The library still declares both arms of ArrayBufferLike.
            if (className != null && type.Types() is { Count: 2 } buffers &&
                buffers.All(t => t.Symbol is { Name: "ArrayBuffer" or "SharedArrayBuffer" } symbol && isLibrary(symbol)) &&
                buffers.FirstOrDefault(t => t.Symbol?.Name == "ArrayBuffer") is { } buffer)
                return Of(buffer);
            var arms = type.Types().Select(Of).ToList();
            if (arms.Any(static arm => arm is Atom { Literal: true }) && arms.Any(static arm => arm is Atom { Literal: false }))
                arms = [.. arms.Where(static arm => arm is not Atom { Literal: bool }), Ty.Boolean];
            return Ty.Or(arms);
        }
        if ((flags & TypeFlags.StringLike) != 0) return type is LiteralType { Value: string text } ? Ty.Lit(text) : Ty.String;
        if ((flags & TypeFlags.NumberLike) != 0) return type is LiteralType { Value: double number } ? Ty.Lit(number) : Ty.Number;
        if ((flags & TypeFlags.BooleanLike) != 0) return type is LiteralType { Value: bool truth } ? Ty.Lit(truth) : Ty.Boolean;
        if ((flags & TypeFlags.BigIntLike) != 0)
            return type is LiteralType { Value: PseudoBigInt integer }
                ? Ty.Lit(System.Numerics.BigInteger.Parse(integer.ToString(), System.Globalization.CultureInfo.InvariantCulture))
                : Ty.BigInt;
        if ((flags & (TypeFlags.ESSymbol | TypeFlags.UniqueESSymbol)) != 0) return Ty.Symbol;
        if (NonNullish(checker, type))
            return Ty.Or(Ty.Object, Ty.String, Ty.Boolean, Ty.Number, Ty.BigInt, Ty.Symbol);
        if ((flags & TypeFlags.NonPrimitive) != 0) return Ty.Object;
        if ((flags & TypeFlags.Intersection) != 0)
            return Definition.OnDemand("intersection", () =>
            {
                var parts = type.Types().Select(Of).ToList();
                // spec: CMP-HIL-004(1). Keep the same present arms as KindsOf
                // when an intersection narrows the bound of a type parameter.
                if (parts.Find(static part => part.Arms.All(static arm => arm is Atom && arm != Ty.Unknown && arm != Ty.Object)) is { } primitive)
                    return type.Types().Any(t => NonNullish(checker, t))
                        ? Ty.Or(primitive.Arms.Where(static arm => arm != Ty.Null && arm != Ty.Undefined)) : primitive;
                var result = parts.Aggregate(Algebra.Meet);
                // spec: CMP-HIL-008(4). Meet creates a new view without a declaring symbol.
                if (className != null && result is View view && !made.ContainsKey(view))
                    intersections.TryAdd(view, type);
                return result;
            });
        if ((flags & TypeFlags.Object) != 0)
        {
            if (className != null && DictionaryContext(type) is { } dictionary) return dictionary;
            if (className != null && type.Symbol is { } native && Projects.NativeInterface.Is(native))
                return new Handle(native);
            // The globals as an object. The library says of some that they are of one type in the window and of another here, and
            // `Window & typeof globalThis` would be an object that cannot be.
            if (type.Symbol is { } all && all == checker.GlobalThisSymbol)
                return className == null ? Ty.Object : new Builtin("globalThis", []);
            // `Function` is an interface like another, and what has that type is a function.
            if (type.Symbol is { Name: "Provision" } token && isLibrary(token)) return Ty.Symbol;
            if (type.Symbol is { Name: "Function" } function && isLibrary(function)) return Ty.Function;
            if (className is not null && type.Alias is { Symbol: { Name: "Readonly" } readOnly,
                    TypeArguments: [{ Symbol: { Name: "Date" } date }] } && isLibrary(readOnly) && isLibrary(date))
                return new Builtin("Date", []);
            if (className is not null && type.Symbol is { Name: "Console" or "Math" or "JSON" or "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" or "Date" or "WeakMap" or "WeakSet" or "WeakRef" or "Promise" or "PromiseLike" or
                "Provider" or "Providers" or "ProviderKey" or
                "ArrayBufferView" or "ArrayBuffer" or "DataView" or "Uint8Array" or "Int8Array" or "Uint8ClampedArray" or "Uint16Array" or "Int16Array" or
                "Uint32Array" or "Int32Array" or "Float32Array" or "Float64Array" or "BigInt64Array" or "BigUint64Array" or
                "Error" or "AggregateError" or "SuppressedError" or "TypeError" or "RangeError" or "SyntaxError" or "ReferenceError" or "URIError" or "RegExp" or "RegExpExecArray" or "RegExpMatchArray" or "RegExpIndicesArray" or "RegExpStringIterator" or "Iterable" or "Iterator" or "AsyncIterable" or "AsyncIterator" or "AsyncIterableIterator" or "AsyncGenerator" or "Generator" or "MapIterator" or "SetIterator" or "ArrayIterator" or "StringIterator" or "IterableIterator" or "IteratorReturnResult" or "IteratorYieldResult" } builtin && isLibrary(builtin))
                return Definition.OnDemand(builtin.Name, () => new Builtin(builtin.Name,
                    type is TypeReference { TargetType: not null } ? [.. checker.GetTypeArguments(type).Select(Of)] : [])
                {
                    Map = builtin.Name == "ReadonlyMap" ? NativeMap?.Invoke(type) : null,
                });
            // spec: TS-SYNTAX-007(2). A tag receives the same
            // readonly array of cooked strings at each use of its site.
            if (type.Symbol is { Name: "TemplateStringsArray" } pieces && isLibrary(pieces))
                return new Sequence(Ty.String, isReadonly: true);
            if (ItemsOf(type) is { } item)
                return Definition.OnDemand("items", () => new Sequence(Of(item), isReadonly: true));
            if (checker.IsArrayOrTupleType(type))
            {
                var array = Definition.OnDemand("array", () =>
                {
                    // spec: CMP-HIL-012(6). A variadic argument stands for a sequence
                    // of positions. Its array constraint is not itself an element.
                    var items = Checker.IsGenericTupleType(type) && checker.GetIndexTypeOfType(type, checker.NumberType) is { } indexed
                        ? Of(indexed) : Ty.Or(checker.GetTypeArguments(type).Select(Of));
                    var list = new Sequence(items, checker.IsReadonlyArrayType(type) || type is TypeReference { TargetType: TupleType { Readonly: true } });
                    made[list] = type;
                    return list;
                });
                if (type is TypeReference { TargetType: TupleType tuple })
                    positions.Add(array, new(new(() => [.. checker.GetTypeArguments(type).Select(Of)]),
                        tuple.MinLength, tuple.FixedLength, tuple.CombinedFlags));
                else if (checker.IsArrayType(type))
                    positions.Add(array, ArrayPositions.Uniform);
                return array;
            }
            if (className is not null && checker.GetSignaturesOfType(type, SignatureKind.Call) is [var signature])
                return Definition.OnDemand("call", () => new Callable(
                    // spec: TS-FUNCTION-009(13). A default consumes undefined before the body sees the parameter.
                    PromiseResolver(signature) ? [Ty.Unknown] : [.. signature.Parameters.Select(p =>
                        Of(p.ValueDeclaration is { Kind: Kind.Parameter, InitializerSlot: not null }
                            ? checker.GetOptionalType(checker.GetTypeOfSymbol(p), false) : checker.GetTypeOfSymbol(p)))],
                    Of(checker.GetReturnTypeOfSignature(signature)), Checker.SignatureHasRestParameter(signature))
                {
                    // spec: TS-LINK-023(9). The provider binds the method
                    // before the caller supplies its type argument.
                    Generic = signature.TypeParameters is { Count: > 0 },
                    PublishedMethod = signature.Declaration is { Kind: Kind.MethodSignature } method &&
                        Utilities.FindAncestor(method, static n => n is SourceFile) is SourceFile { IsDeclarationFile: true },
                    BoundIdentity = signature.TypeParameters is [var binder] && signature.Parameters.Count > 0 && checker.GetReturnTypeOfSignature(signature) == binder &&
                        signature.Parameters.All(p => checker.GetTypeOfSymbol(p) == binder),
                });
            // spec: TS-GENERIC-002(21). Each visit to a generic
            // method creates a fresh parameter. With no constraint
            // its interface has the same storage on the next visit.
            if (className is not null && type is TypeReference { TargetType: { } definition } &&
                type.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Interface) != 0 &&
                checker.GetTypeArguments(type) is [TypeParameter parameter] && checker.GetBaseConstraintOfType(parameter) is null &&
                checker.GetSignaturesOfType(type, SignatureKind.Construct).Count == 0 &&
                checker.GetSignaturesOfType(type, SignatureKind.Call).Count == 0)
            {
                if (!erasedInterfaces.TryGetValue(definition, out var erased))
                    erasedInterfaces.Add(definition, erased = Definition.OnDemand("object", () => View(type)));
                return erased;
            }
            // spec: TS-GENERIC-002(21). A named object alias can
            // return the same alias at the fresh parameter of a method.
            // Reuse its erased view as for a named interface.
            if (className is not null && type.Alias is { Symbol: var alias, TypeArguments: [TypeParameter argument] } &&
                checker.GetBaseConstraintOfType(argument) is null &&
                checker.GetSignaturesOfType(type, SignatureKind.Construct).Count == 0 &&
                checker.GetSignaturesOfType(type, SignatureKind.Call).Count == 0)
            {
                if (!erasedAliases.TryGetValue(alias, out var erased))
                    erasedAliases.Add(alias, erased = Definition.OnDemand("object", () => View(type)));
                return erased;
            }
            if (className != null && OverloadStorage(type) is { } overload) return overload;
            return checker.GetSignaturesOfType(type, SignatureKind.Call).Count + checker.GetSignaturesOfType(type, SignatureKind.Construct).Count > 0
                ? Ty.Function : Definition.OnDemand("object", () => View(type));
        }
        return checker.GetBaseConstraintOfType(type) is { } constraint && constraint != type ? Of(constraint) : Ty.Unknown;
    }

    private View View(Type type)
    {
        List<Member> named = [];
        // An element of JSX is made once, and whoever holds it only reads it. The types of React leave that out.
        var isElement = type.Symbol is { Name: "ReactElement" or "ReactPortal" } || type.Symbol is { Name: "Element", Parent.Name: "JSX" };
        foreach (var symbol in checker.GetPropertiesOf(type))
        {
            var declared = symbol.Declarations ?? [];
            // spec: CMP-EMIT-013(1). A private identifier is not a structural
            // member. The binder's internal key contains a process-local class id.
            if (symbol.Name.StartsWith(InternalSymbolName.Prefix + "#", StringComparison.Ordinal) ||
                declared.Any(static node => node.NameSlot?.Kind == Kind.PrivateIdentifier ||
                    (node.ModifierFlags() & (ModifierFlags.Private | ModifierFlags.Protected)) != 0))
                continue;
            var kind = declared.Any(static node => node.Kind == Kind.MethodSignature || node.Kind == Kind.MethodDeclaration && Utilities.IsClassLike(node.Parent!)) ? MemberKind.Method
                : declared.Any(static node => Utilities.IsClassLike(node.Parent!) &&
                    (node.Kind is Kind.GetAccessor or Kind.SetAccessor || (node.ModifierFlags() & ModifierFlags.Accessor) != 0))
                    ? MemberKind.ClassAccessor : MemberKind.Data;
            // spec: TS-STATIC-010(6). A mapped property can hold
            // an ordinary function supplied by the program.
            if (className is not null && (type.ObjectFlags & ObjectFlags.Mapped) != 0 && kind == MemberKind.Method)
                kind = MemberKind.Data;
            // A generic class has one method body. Use that declaration's
            // open signature for its slot. Instantiating zip<U> again on
            // Seq<[T, U]> would unfold fresh binders forever at publication.
            // Each call still carries its own instantiated result.
            var field = className != null && kind == MemberKind.Method &&
                declared is [{ Kind: Kind.MethodDeclaration, Parent: { Kind: Kind.ClassDeclaration } owner } genericMethod] &&
                owner.TypeParameters().Count != 0 && genericMethod.TypeParameters().Count != 0 &&
                genericMethod.Symbol() is { } original ? checker.GetTypeOfSymbol(original) : checker.GetTypeOfSymbol(symbol);
            // spec: TS-CLASS-003(1). An interface accessor can be
            // implemented by a single data slot. It must transport every
            // setter input, even when the getter promises a narrower type.
            if (kind == MemberKind.Data &&
                declared.Any(static n => n.Kind is Kind.GetAccessor or Kind.SetAccessor && n.Parent?.Kind is Kind.InterfaceDeclaration or Kind.TypeLiteral))
            {
                // The union describes the physical slot. The view
                // relation checks the getter and setter independently.
                if (className != null && declared.Any(static n => n.Kind == Kind.SetAccessor) &&
                    checker.GetWriteTypeOfSymbol(symbol) is var writtenField && writtenField != field)
                    field = checker.GetUnionType([field, writtenField]);
                kind = MemberKind.Accessor;
            }
            // Use the same context as the fresh array itself, even when the member
            // inferred from an empty initializer has no element type.
            if (className is not null && declared is [{ Kind: Kind.PropertyAssignment, InitializerSlot: { Kind: Kind.ArrayLiteralExpression } array }] &&
                ArrayContext(array) is { } context)
                field = context;
            // A fresh field must also hold later writes through its declared union.
            if (className is not null && declared is [{ Kind: Kind.PropertyAssignment, InitializerSlot: { } initial }] &&
                checker.GetContextualTypeOf(initial) is { } place && (place.Flags & TypeFlags.Union) != 0 &&
                Of(place).Arms.All(static arm => arm is Atom))
                field = place;
            // spec: TS-LINK-007(3). The anonymous result of a generic
            // function uses the producer's open slot. Input positions,
            // dictionaries and named interfaces keep their own layout.
            // spec: CMP-HIL-011(1,2). Method signatures in imported
            // interfaces use that same open result representation.
            var slot = className != null && declared is [{ Kind: Kind.PropertySignature, TypeSlot: { } annotation }] &&
                Utilities.FindAncestor(annotation, static n => n.Kind is Kind.Parameter or Kind.FunctionDeclaration or
                    Kind.MethodDeclaration or Kind.MethodSignature or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration) is
                    { Kind: Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.MethodSignature } &&
                Utilities.FindAncestor(annotation, static n => n is SourceFile) is SourceFile { IsDeclarationFile: true } &&
                checker.GetTypeFromTypeNode(annotation) is TypeParameter { IsThisType: false } parameter &&
                checker.GetBaseConstraintOfType(parameter) == null ? Ty.Unknown : Of(field);
            var keyKind = symbol.Name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal) ? KeyKind.Symbol : KeyKind.Text;
            named.Add(new(new Key(symbol.Name, keyKind), slot,
                (symbol.Flags & SymbolFlags.Optional) != 0, isElement || checker.IsReadonlySymbol(symbol) || kind == MemberKind.Method, kind));
        }
        // Reserve storage for optional properties even if the literal omits them.
        // An empty slot does not yet contribute an own key.
        if (className is not null && IsLiteral(type) && type.Symbol?.Declarations is [var literal] &&
            literal.Parent?.Kind != Kind.SpreadAssignment &&
            (ArgumentPlaces.GetValueOrDefault(literal) ?? checker.GetContextualTypeOf(literal)) is { } contextType &&
            checker.GetNonNullableType(contextType) is { } written && (written.Flags & TypeFlags.Object) != 0 &&
            !checker.IsArrayOrTupleType(written))
            foreach (var property in checker.GetPropertiesOf(written))
                if ((property.Flags & SymbolFlags.Optional) != 0 && !property.Name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal) &&
                    named.TrueForAll(m => m.Key.Name != property.Name))
                    named.Add(new(new Key(property.Name), Ty.Unknown, true));
        var index = checker.GetIndexInfosOf(type).FirstOrDefault(static info => (info.KeyType.Flags & (TypeFlags.StringLike | TypeFlags.NumberLike)) != 0);
        // spec: TS-ARRAY-012(7). A numeric index and a length describe
        // an array-like view, not dictionary storage. The actual value
        // may still have a Symbol.iterator or numbered fields.
        if (className != null && index != null && (index.KeyType.Flags & TypeFlags.Number) != 0 &&
            named is [{ Key.Name: "length", Kind: MemberKind.Data, Optional: false, Type: var size }] && size == Ty.Number &&
            !checker.GetIndexInfosOf(type).Any(static i => (i.KeyType.Flags & TypeFlags.String) != 0))
            index = null;
        // spec: CMP-HIL-008(1), CMP-HIL-009(6). The constraint on E may
        // have a string index even when an actual E has only named and
        // symbol keys. Keep a view over keyof E open until its keys are
        // known, so an existing record retains its layout and identity.
        // A partial map needs its dictionary for keys inserted later.
        if (className != null && index != null && checker.IsGenericMappedType(type) &&
            checker.GetHomomorphicTypeVariable(type) != null &&
            (Checker.GetMappedTypeModifiers(type) & MappedTypeModifiers.IncludeOptional) == 0)
            index = null;
        // spec: INTRINSIC-014(5)
        // Named captures have the same gaps as numbered ones, including their spans.
        var bound = index is null ? null : Of(index.ValueType);
        if (className is not null && bound is not null && IsCaptureTable(type))
            bound = Ty.Or([bound, Ty.Undefined]);
        // spec: TS-SYNTAX-016(7). The numeric index signature of
        // an enum describes only its reverse entries. The same object
        // also stores named members whose values can be numbers.
        if (className is not null && type.Symbol is { } enumeration && (enumeration.Flags & SymbolFlags.Enum) != 0)
            return new View(named.DistinctBy(static member => member.Key), Tail.Computed(Ty.Unknown, false));
        if (className is not null && type.Symbol?.Declarations is [{ Kind: Kind.ObjectLiteralExpression, PropertiesList: { } parts } copy] &&
            parts.Any(static p => p.Kind == Kind.SpreadAssignment))
            named = InCopyOrder(named, copy, parts);
        var lineage = LineageOf(type.Symbol);
        var view = new View(named.DistinctBy(static member => member.Key), index is not null ? Tail.Computed(bound!, !index.IsReadonly) : (IsLiteral(type) || className is not null && type.Symbol is { Declarations: [{ Kind: Kind.ObjectLiteralExpression }] }) ? Tail.Exact : Tail.Open,
            className: className is not null && type.Symbol is { } own ? className(own) : lineage.IsEmpty ? null : lineage[0])
        { Lineage = lineage, Erased = !lineage.IsEmpty && type is TypeReference { TargetType: not null } && checker.GetTypeArguments(type).Count > 0 };
        if (className is not null && named.Exists(static m => m.Key.Kind == KeyKind.Symbol) &&
            checker.GetPropertyNameForKnownSymbolName("iterator") is { } each &&
            checker.GetPropertyOfType(type, each) is { } method && (method.Flags & SymbolFlags.Optional) == 0 &&
            checker.GetSignaturesOfType(checker.GetTypeOfSymbol(method), SignatureKind.Call).Count > 0)
            iterable.Add(view, view);
        if (className is not null && named.Exists(static m => m.Key.Name == "then"))
            RecordPromiseLike(view, type);
        made[view] = type;
        return view;
    }

    // The type of an object literal that spreads nothing. The object has no other member when it is made.
    private static bool IsLiteral(Type type) => type.Symbol is { Declarations: [{ Kind: Kind.ObjectLiteralExpression } literal] } && (literal.PropertiesList ?? []).TrueForAll(static property => property.Kind != Kind.SpreadAssignment);

    // The classes above that the library has.
    private readonly HashSet<string> ofLibrary = [];

    // spec: CMP-HIL-006(14). A global variable and a protocol can
    // share a name. Only a constructor returning that declaration gives
    // the interface a nominal identity. In particular, the global
    // Iterator protocol differs from the abstract iterator base class.
    private bool ConstructedInterface(Symbol symbol) =>
        (symbol.Flags & SymbolFlags.Variable) != 0 && isLibrary(symbol) &&
        checker.GetSignaturesOfType(checker.GetTypeOfSymbol(symbol), SignatureKind.Construct)
            .Any(signature => checker.GetReturnTypeOfSignature(signature).Symbol == symbol);

    private ImmutableArray<string> LineageOf(Symbol? symbol)
    {
        var chain = ImmutableArray.CreateBuilder<string>();
        while (symbol is not null && chain.Count < 50)
        {
            if ((symbol.Flags & SymbolFlags.Class) == 0)
            {
                Above(symbol);
                return chain.ToImmutable();
            }
            // spec: TS-ASSIGN-006(1). A meet keeps the lineage,
            // even when neither operand alone names the resulting view.
            chain.Add(className?.Invoke(symbol) ?? Named(symbol));
            var extends = symbol.Declarations?.SelectMany(static node => node.HeritageClausesList ?? []).FirstOrDefault(static clause => clause.OperatorKind == Kind.ExtendsKeyword);
            if (extends?.TypesList?.FirstOrDefault()?.ExpressionSlot is not { } written || !Utilities.IsClassLike(extends.Parent!))
                return chain.ToImmutable();
            if (checker.GetSymbolAtLocationOf(written) is not { } next)
                return [];
            symbol = (next.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAlias(next) : next;
        }
        return chain.ToImmutable();

        // spec: CMP-EMIT-013(1). Checker symbol ids increase for the
        // lifetime of the process. A declaration's logical source location
        // is the same after an inspection and in a fresh compiler.
        static string Named(Symbol symbol)
        {
            if ((symbol.ValueDeclaration ?? symbol.Declarations?.FirstOrDefault()) is not { } declaration ||
                Utilities.GetSourceFileOfNode(declaration) is not { } file)
                return $"{symbol.Name}#{symbol.Parent?.Name}";
            return FormattableString.Invariant($"{symbol.Name}#{file.FileName}@{declaration.Pos}");
        }

        // The classes of the library are interfaces, and one can extend several. An interface that extends a class is only
        // ever an object of that class.
        void Above(Symbol symbol)
        {
            if ((symbol.Flags & SymbolFlags.Interface) == 0) return;
            if (ConstructedInterface(symbol))
            {
                chain.Add(Named(symbol));
                ofLibrary.Add(chain[^1]);
            }
            foreach (var type in checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(symbol)))
                if (type.Symbol is { } wider && !chain.Contains(Named(wider)) && chain.Count < 50)
                    if ((wider.Flags & SymbolFlags.Class) != 0) chain.AddRange(LineageOf(wider));
                    else Above(wider);
        }
    }

    // Whether every member the object can have when it is copied is one the type names.
    internal bool ShowsAll(Type type)
    {
        asked = 0;
        try { return Of(type).Arms.All(static arm => arm is Atom && arm != Ty.Unknown && arm != Ty.Object || arm is Sequence || arm is View { Tail.Kind: TailKind.Exact or TailKind.Dictionary }); }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }

    // What a View says of an object that its place takes for one of a class.
    internal const string IsStandIn = "was not made by the class its place names";

    // Whether an object that this class did not make goes where the class is named. It has the members that the class shows,
    // and what runs behind them is its own.
    internal bool StandsIn(Type source, Type target)
    {
        asked = 0;
        try { return StandsIn(Of(source), Of(target)); }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }

    private bool StandsIn(Ty source, Ty target)
    {
        var shown = target.Arms.SelectMany(static arm => arm.Arms).OfType<View>().ToList();
        return shown.Count > 0 && shown.TrueForAll(static view => view.ClassName is not null) && source.Arms.SelectMany(static arm => arm.Arms).OfType<View>()
            .Any(held => !shown.Exists(view => held.Lineage.Contains(view.ClassName!) || ofLibrary.Contains(view.ClassName!) && held.ClassName is { } own && ofLibrary.Contains(own)));
    }

    // The member that is an accessor of the source's class, and plain data by the type of its new place. The algebra takes
    // it, for the value fits; but whoever reads it there runs code that the type does not speak of.
    private (string Reason, string? Path)? Runs(Ty source, Ty target)
    {
        HashSet<(Ty, Ty)> seen = [];
        if (Walk(source, target) is var (reason, path)) return (reason, path.Length > 0 ? path : null);
        // Nothing that was met on the way is in doubt either, wherever it is met again.
        plain.UnionWith(seen);
        return null;

        (string Reason, string Path)? Walk(Ty source, Ty target)
        {
            if (source == target || source is Atom || target is Atom || plain.Contains((source, target)) || !seen.Add((source, target))) return null;
            if (StandsIn(source, target)) return (IsStandIn, "");
            var places = target.Arms.SelectMany(static arm => arm.Arms).ToList();
            foreach (var to in places)
                foreach (var from in source.Arms.SelectMany(static arm => arm.Arms))
                {
                    // What is a place of its own is not taken for another.
                    if (from != to && places.Contains(from)) continue;
                    if (from is Sequence many && to is Sequence each && Walk(many.Item, each.Item) is var (inside, beyond)) return (inside, "[]" + (beyond.Length > 0 ? "." + beyond : ""));
                    if (from is not View held || to is not View shown || held == shown) continue;
                    foreach (var member in shown.Ordered)
                    {
                        if (!held.Facts.Members.TryGetValue(member.Key, out var had)) continue;
                        if (had.Kind == MemberKind.ClassAccessor && member.Kind == MemberKind.Data) return ("runs code where the type shows data", member.Key.ToString());
                        if (Walk(had.Type, member.Type) is var (deeper, below)) return (deeper, below.Length == 0 ? member.Key.ToString() : member.Key + (below[0] == '[' ? "" : ".") + below);
                    }
                }
            return null;
        }
    }

    private readonly HashSet<(Ty, Ty)> plain = [];

    // The member that a path of an answer names, as the source has it.
    private static Member? Named(Ty type, string path)
    {
        Member? found = null;
        foreach (var step in path.Split('.').Skip(1))
        {
            var name = step.TrimEnd('[', ']');
            found = type.Arms.SelectMany(static arm => arm.Arms).OfType<View>().SelectMany(static view => view.Ordered).FirstOrDefault(member => member.Key.ToString() == name);
            if (found is null) return null;
            type = found.Type;
            for (var at = name.Length; at < step.Length && type.Arms.SelectMany(static arm => arm.Arms).OfType<Sequence>().FirstOrDefault() is { } list; at += 2)
                type = list.Item;
        }
        return found;
    }

    private Type? ItemsOf(Type target)
    {
        target = checker.GetNonNullableType(target);
        if ((target.Flags & TypeFlags.Union) != 0)
        {
            var arms = target.Types().Select(ItemsOf).ToList();
            return arms.All(item => item == arms[0]) ? arms[0] : null;
        }
        return target is TypeReference { TargetType: not null } && target.Symbol is { Name: "Iterable" or "ConcatArray" or "ArrayLike" } symbol && isLibrary(symbol) && checker.GetTypeArguments(target) is [var item, ..] ? item : null;
    }

    // spec: CMP-HIL-011(3,4). ArrayLike<T> reads by position. A source
    // with only a length does not promise a type for any hidden items.
    // An iterable, when present, supplies the items before length is read.
    private Type? ReadItems(Type source, Type target)
    {
        if (checker.GetIterationTypesOfIterable(source, IterationUse.ForOf, null).YieldType is { } yielded)
            return yielded;
        target = checker.GetNonNullableType(target);
        bool Fits(Type type) => type.Symbol is { Name: "ArrayLike" } symbol && isLibrary(symbol) &&
            checker.IsTypeAssignableTo(source, type);
        if ((target.Flags & TypeFlags.Union) != 0 ? !target.Types().Any(Fits) : !Fits(target)) return null;
        return checker.GetIndexTypeOfType(source, checker.NumberType) ?? checker.UnknownType;
    }

    // spec: CMP-HIL-011(3,4). A structural iterable can have the same
    // contract as Iterable<T>. Verify the entire surface before reducing
    // the check to the element type. An extra field or an iterator with
    // its own result or input contract still requires the ordinary view.
    private Type? IterationOnly(Type type)
    {
        if ((type.Flags & TypeFlags.Object) == 0 || type.Symbol is { Flags: var flags } && (flags & SymbolFlags.Class) != 0 ||
            checker.GetPropertiesOf(type) is not [var member] || (member.Flags & SymbolFlags.Method) == 0 ||
            member.Name != checker.GetPropertyNameForKnownSymbolName("iterator") ||
            checker.GetIndexInfosOf(type).Count != 0 || checker.GetSignaturesOfType(type, SignatureKind.Call).Count != 0 ||
            checker.GetSignaturesOfType(type, SignatureKind.Construct).Count != 0 ||
            SignaturesOf(member) is not [{ Parameters.Count: 0 } method] ||
            checker.GetReturnTypeOfSignature(method) is not TypeReference { Symbol: { Name: "Iterator" } symbol } result ||
            !isLibrary(symbol) || checker.GetTypeArguments(result) is not [var item, ..] arguments ||
            arguments.Skip(1).Any(static part => (part.Flags & TypeFlags.Any) == 0)) return null;
        return item;
    }

    // spec: CMP-HIL-006(16). Reserve only the absent optional data
    // slots. Run the shared-view check for every surviving member.
    internal bool AcceptsRemoved(Type source, Type target, Key[] removed)
    {
        asked = 0;
        try
        {
            if (Of(source).Arms.ToArray() is not [View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact } from] ||
                Of(target).Arms.ToArray() is not [View { ClassName: null, Tail.Kind: TailKind.Open } to] ||
                Hides(source, target) != null || Takes(source, target, false) != null) return false;
            var absent = to.Ordered.Where(m => m.Optional && m.Kind == MemberKind.Data &&
                removed.Contains(m.Key) && !from.Keys.Contains(m.Key)).ToArray();
            var answer = Safety.Assign(new View(from.Ordered.Concat(absent)), to, Ownership.Shared);
            return absent.Length > 0 && answer.Status == Status.Proven;
        }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }

    internal const string NewWithoutOptional = "is new, without an optional member of the place";

    // spec: CMP-HIL-006(14). What `new C()` gives is an object of C and of no class derived from it, so that an optional
    // member C does not declare is absent for good. Everything else is asked as for an object that others can reach.
    internal bool LacksOptional(Type source, Type target)
    {
        asked = 0;
        try
        {
            if (Of(source).Arms.ToArray() is not [View from] || Of(target).Arms.ToArray() is not [View { ClassName: null, Tail.Kind: TailKind.Open } to] ||
                Hides(source, target) != null) return false;
            var absent = to.Ordered.Where(m => m is { Optional: true, Readonly: true } && !from.Keys.Contains(m.Key)).ToHashSet();
            return absent.Count > 0 && Safety.Assign(from, new View(to.Ordered.Where(m => !absent.Contains(m)), to.Tail), Ownership.Shared).Status == Status.Proven;
        }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }

    // Null where the value fits the place for good, and otherwise what is in doubt.
    // spec: CMP-HIL-004(5)
    internal (string Reason, string? Path)? Doubt(Type source, Type target, Ownership ownership, Func<bool> isOnlyRead,
        Func<bool>? writesBack = null)
    {
        try
        {
            if (Hides(source, target) is { } hook) return (hook, null);
            var method = Takes(source, target, false);
            if (method?.Reason is HasAny or NeedsMore or LosesObject) return method;
            var shape = Asked(source, target, ownership, CanBeWritten);
            // Whoever gets it only reads it, and what remains is what it leads to.
            var isRead = shape?.Reason is CanWrite or CanTakeAway && isOnlyRead();
            if (isRead) shape = Asked(source, target, ownership, CanBeWritten, isRead);
            if (shape?.Reason is CanWrite or CanTakeAway && Asked(source, target, ownership, IsWritten, isRead) is var (reason, path))
                return (reason switch { CanWrite => IsWrittenSo, CanTakeAway => "is taken away", _ => reason }, path);
            if (shape?.Reason is null or CanWrite or CanTakeAway && ownership != Ownership.Whole &&
                (WritesByName.Count != 0 || LinkedItems.Count != 0) && checker.CouldContainTypeVariables(source) &&
                ParameterWrite(source, target, ownership, isOnlyRead, writesBack) is { } conflict) return conflict;
            // What could go wrong and does not is said only where nothing does.
            return shape is null || method?.Reason == IsGiven && shape.Value.Reason is CanWrite or CanTakeAway ? method : shape;
        }
        catch (Exception error) when (IsUndecided(error)) { return ("cannot be decided", null); }
    }

    // spec: CMP-HIL-006(14). After the safety decision, distinguish
    // missing class identity from a possibly hidden optional member.
    internal string ExplainView(Type source, Type target, string reason)
    {
        if (reason != HiddenOptional) return reason;
        asked = 0;
        try { return Runs(Of(source), Of(target))?.Reason == IsStandIn ? IsStandIn : reason; }
        catch (Exception error) when (IsUndecided(error)) { return reason; }
    }

    internal const string IsWrittenSo = "is written as another type";

    // An object with a `then` is a promise to `await`, whatever its type shows, and `for await` asks for an async iterator first.
    private string? Hides(Type source, Type target)
    {
        var places = Objects(target);
        if (places.Count == 0) return null;
        if (!places.Exists(one => Has(one, "then")) && Objects(source).Exists(one => Has(one, "then"))) return "hides a `then`";
        return checker.GetPropertyNameForKnownSymbolName("iterator") is { } each && checker.GetPropertyNameForKnownSymbolName("asyncIterator") is { } later && places.Exists(one => Has(one, each)) && !places.Exists(one => Has(one, later)) && Objects(source).Exists(one => Has(one, later)) ? "hides an async iterator" : null;

        bool Has(Type type, string hook) => (type.Flags & TypeFlags.AnyOrUnknown) == 0 && checker.GetPropertyOfType(checker.GetApparentType(type), hook) is { } member && SignaturesOf(member).Count > 0;
    }

    private const string HiddenOptional = "may have a member its source does not mention";
    internal const string ReadonlySource = "is readonly where it comes from, and can be written here";
    private const string UnstatedWrite = "can be written here, which its source does not say";
    internal const string CanChange = "can change through another name";
    internal const string CanWrite = "can be written as another type here";
    internal const string CanTakeAway = "can be taken away here";

    // Only propagate the shared storage and hidden optional member refusals.
    internal (string Reason, string? Path)? SharedView(Type from, Type to, bool read)
    {
        // A missing optional member on an open source can be present with
        // another type. Reading it is enough, even in a read-only callback.
        if (!IsLiteral(from) && !checker.IsArrayOrTupleType(from) && !checker.IsArrayOrTupleType(to) &&
            checker.GetIndexInfosOf(from).Count == 0)
            foreach (var member in checker.GetPropertiesOf(to))
                if ((member.Flags & SymbolFlags.Optional) != 0 && !isLibrary(member) &&
                    checker.GetPropertyOfType(from, member.Name) == null)
                    return (HiddenOptional, member.Name);
        var risk = Doubt(from, to, Ownership.Shared, () => read);
        return risk?.Reason switch
        {
            CanWrite or IsWrittenSo or HiddenOptional => risk,
            ReadonlySource or UnstatedWrite when !read => risk,
            _ => null,
        };
    }

    // An object of one class is never one of another that neither extends, so those of a union are no place for it.
    private Type Without(Type source, Type target)
    {
        if ((target.Flags & TypeFlags.Union) == 0) return target;
        var held = Objects(source);
        // spec: CMP-NATIVE-001(1). A handle and an ordinary record or
        // class occupy distinct runtime domains. A write to an unrelated
        // arm cannot affect the object whose type is being checked.
        if (held.Count > 0 && target.Types().Any(IsNative) && target.Types().Any(IsOrdinary))
        {
            if (held.TrueForAll(IsNative))
                return checker.GetUnionType([.. target.Types().Where(t => !IsOrdinary(t))]);
            if (held.TrueForAll(IsOrdinary))
            {
                var remaining = checker.GetUnionType([.. target.Types().Where(t => !IsNative(t))]);
                if (checker.IsTypeAssignableTo(source, remaining)) target = remaining;
                if ((target.Flags & TypeFlags.Union) == 0) return target;
            }
        }
        if (held.Count == 0 || !held.TrueForAll(IsOfClass)) return target;
        var others = target.Types().Where(arm => IsOfClass(arm) && !held.Exists(one => checker.IsTypeAssignableTo(one, arm) || checker.IsTypeAssignableTo(arm, one))).ToHashSet();
        // An object of a class is no dictionary either: TypeScript gives an index signature to the type of a literal only.
        foreach (var arm in target.Types())
            if (!IsOfClass(arm) && arm.Symbol is { Flags: var flags } && (flags & (SymbolFlags.TypeLiteral | SymbolFlags.Interface)) != 0 &&
                checker.GetIndexInfosOf(arm).Count != 0 && checker.GetPropertiesOfType(arm).Count == 0 &&
                !held.Exists(one => checker.IsTypeAssignableTo(one, arm)) && held.TrueForAll(one => target.Types().Any(other => other != arm && checker.IsTypeAssignableTo(one, other))))
                others.Add(arm);
        return others.Count == 0 ? target : checker.GetUnionType([.. target.Types().Where(arm => !others.Contains(arm))]);

        bool IsOfClass(Type type) => type.Symbol is { } symbol && ((symbol.Flags & SymbolFlags.Class) != 0 || ConstructedInterface(symbol));
        static bool IsNative(Type type) => (type.Flags & TypeFlags.Object) != 0 && Projects.NativeInterface.Is(type.Symbol);
        static bool IsOrdinary(Type type) => (type.Flags & TypeFlags.Object) != 0 && !IsNative(type);
    }

    // What a type can be besides a primitive.
    private static List<Type> Objects(Type type) => [.. ((type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type]).Where(static arm => (arm.Flags & TypeFlags.Primitive) == 0)];

    // The types keep growing, or one is made of itself with nothing in between, which TypeScript puts up with. What was
    // half made is forgotten, so that the next question starts afresh.
    private bool IsUndecided(Exception error)
    {
        if (error is not (Pause or InvalidOperationException or ArgumentException)) return false;
        known.Clear();
        made.Clear();
        plain.Clear();
        return true;
    }

    private (string Reason, string? Path)? Asked(Type source, Type target, Ownership ownership, Func<Ty, Ty, Member?, bool> isWritten, bool isRead = false,
        HashSet<(Type, Type)>? sequences = null)
    {
        asked = 0;
        // The same objects by the same types, and at most a text or nothing besides.
        if (Objects(source) is { Count: > 0 } held && held.TrueForAll(static one => (one.Flags & TypeFlags.AnyOrUnknown) == 0) && held.ToHashSet().SetEquals(Objects(target))) return null;
        // spec: CMP-HIL-011(3,4). A set or generator supplied as
        // Iterable<T> is not an array and cannot be written as one.
        // Keep the normal element obligations, including nested aliases.
        if ((target.Flags & TypeFlags.Union) != 0 &&
            checker.GetNonNullableType(source) is { Symbol: { Name: "Set" or "ReadonlySet" or "Generator" } collection } iterable &&
            isLibrary(collection) && checker.IsTypeAssignableTo(source, target) &&
            target.Types().Where(t => t.Symbol is { Name: "Iterable" } symbol && isLibrary(symbol)).ToArray() is [var protocol] &&
            checker.IsTypeAssignableTo(iterable, protocol) &&
            target.Types().All(t => t == protocol || checker.IsArrayType(t) || (t.Flags & TypeFlags.Nullable) != 0))
            return Asked(iterable, protocol, Ownership.Shared, isWritten);
        // spec: CMP-HIL-011(3). Several of these protocols, or one of them or nothing, also only give their items. Every
        // one that a source fits has to take the items of that source. An async one that it fits needs the full question.
        if ((target.Flags & TypeFlags.Union) != 0 && checker.IsTypeAssignableTo(source, target))
        {
            var protocols = target.Types().Where(static t => (t.Flags & TypeFlags.Nullable) == 0).ToArray();
            var supplied = ((source.Flags & TypeFlags.Union) != 0 ? source.Types() : [source])
                .Where(static t => (t.Flags & TypeFlags.Nullable) == 0).ToArray();
            if (supplied.Length != 0 && protocols.All(t => t.Symbol is { Name: "Iterable" or "AsyncIterable" } symbol && isLibrary(symbol)) &&
                supplied.All(one => protocols.Where(t => checker.IsTypeAssignableTo(one, t)).ToArray() is { Length: > 0 } fits &&
                    fits.All(static t => t.Symbol is { Name: "Iterable" }) && ReadItems(one, fits[0]) != null))
            {
                foreach (var one in supplied)
                    foreach (var reader in protocols)
                        if (one != reader && checker.IsTypeAssignableTo(one, reader) &&
                            Asked(one, reader, Ownership.Shared, isWritten, sequences: sequences) is { } wrong) return wrong;
                return null;
            }
        }
        // What only gives its items needs only the items to fit.
        if ((ItemsOf(target) ?? (source.Symbol is { Name: "Iterable" } iterableName && isLibrary(iterableName)
                ? IterationOnly(target) : null)) is { } wanted &&
            ReadItems(source, target) is { } given)
        {
            if (given == wanted) return null;
            // Recursive iterable contracts can lead back to the same pair.
            sequences ??= [];
            if (!sequences.Add((source, target))) return null;
            if (sequences.Count > Most) throw new Pause(Pending.Budget, "The types keep growing.");
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return Asked(given, wanted, Ownership.Shared, isWritten, sequences: sequences);
        }
        // A typed array is over one kind of buffer or another, and nothing is written there.
        if (source is TypeReference { TargetType: not null } && target is TypeReference { TargetType: not null } && source.Symbol == target.Symbol && source.Symbol is { } buffer && isLibrary(buffer) && buffer.Name.EndsWith("Array", StringComparison.Ordinal) && buffer.Name.Length > 5 && buffer.Name != "ReadonlyArray")
            return null;
        var place = Of(Without(source, target));
        if (place.Arms.Any(static arm => arm is View { Tail.Kind: TailKind.Exact }))
            place = Ty.Or(place.Arms.Select(static arm => arm is View { Tail.Kind: TailKind.Exact } ? Algebra.Remove(arm, false) : arm));
        var tops = isRead ? place.Arms.SelectMany(static arm => arm.Arms).ToHashSet(ReferenceEqualityComparer.Instance) : null;
        var actual = Of(source);
        var answer = Safety.AssignWhere(actual, place, ownership, tops is null ? isWritten : (from, to, member) => !tops.Contains(to) && isWritten(from, to, member));
        Comparisons?.Add(new(actual, place, ownership, answer));
        if (answer.Status == Status.Proven)
            return Runs(Of(source), place);
        // An optional member of the place that the source says nothing of: some object of that type may have it, as something else.
        if (answer.Status == Status.Check || answer.Error is { Reason: Reason.Transient } error &&
            source.Symbol is { Flags: var flags } && (flags & SymbolFlags.Class) != 0 &&
            Named(Of(source), error.Path) == null && Named(place, error.Path) is { Optional: true, Readonly: true })
            return (HiddenOptional, null);
        return (answer.Error?.Reason switch
        {
            null => "decided when it runs",
            // Where the place does not let the member be written either, it is what the member has that can be: the array behind a readonly name.
            Reason.SharedWrite when Named(Of(source), answer.Error.Path) is { Readonly: true } && Named(place, answer.Error.Path) is not { Readonly: true } => ReadonlySource,
            // The types are the same but for undefined, so what the place adds is that the member can be missing.
            Reason.SharedWrite when Named(Of(source), answer.Error.Path) is { Optional: false } && Algebra.Structural(answer.Error.Actual, Ty.Or(answer.Error.Expected.Arms.Where(static arm => arm != Ty.Undefined))) => CanTakeAway,
            Reason.SharedWrite => CanWrite,
            Reason.Silent => UnstatedWrite,
            Reason.Transient => CanChange,
            Reason.Visibility => "shows members its source does not",
            Reason.Unresolved => "cannot be decided",
            _ => "does not fit by the algebra",
        }, answer.Error?.Path is { Length: > 2 } at ? MemberPath(at[1..].TrimStart('.')) : null);
    }

    // Shape keys include the declaration identity of a unique symbol. Keep
    // that for comparisons, but show the TypeScript name in diagnostics.
    private string MemberPath(string path)
    {
        const string prefix = "[Symbol:" + InternalSymbolName.Prefix + "@";
        var start = 0;
        while ((start = path.IndexOf(prefix, start, StringComparison.Ordinal)) >= 0)
        {
            var end = path.IndexOf(']', start + prefix.Length);
            if (end < 0) break;
            var key = path[(start + "[Symbol:".Length)..end];
            var split = key.IndexOf('@', InternalSymbolName.Prefix.Length + 1);
            if (split < 0) break;
            var name = key[(InternalSymbolName.Prefix.Length + 1)..split];
            var shown = checker.GetPropertyNameForKnownSymbolName(name) == key ? $"[Symbol.{name}]" : $"[{name}]";
            path = path[..start] + shown + path[(end + 1)..];
            start += shown.Length;
        }
        return path;
    }
}
