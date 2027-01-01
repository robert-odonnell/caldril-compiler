using System.Numerics;

namespace Caldril.Hil;

// A program as it means in JavaScript, with the types TypeScript gives it. It says what happens,
// in order, and leaves out how: no slots, layouts, calling conventions or instructions.
//
// Each operation does what JavaScript does, by the ECMAScript standard, with whatever values it gets. A type is what
// TypeScript says, and nothing has made sure of it: `as number` at a sum is a hint, and two texts are put together all the
// same. What converts a value says so only where its type calls for it, and an `if` takes any value. Reading a member of
// undefined or null, calling what is no function and using a variable too early throw, as they do there.
//
// Nothing here is a rule of Caldril. What Caldril does not want is a ban (Bans.txt), asked of a finished
// program.

// What an operation can do. The comment is its meaning; there is no other description of it.
public enum OpKind
{
    // ---- variables ----

    // The value of a variable that can change, as it is now. One that never changes is used by name.
    Load,
    // Gives a variable a value.
    Store,
    // A variable comes to be. `var` was there from the start of its function, as undefined, and is left as it is. A use
    // of any other before this throws. One in a function whose parameters have expressions is another variable than a
    // parameter of its name, and starts with the value of that one, which the function's first steps give it. Where the default
    // of a parameter uses one that comes no earlier, each is declared like a variable, once it has its value. One that is IsPerTurn is a new variable in every turn of its loop, which starts
    // with the value the last one had before the loop's update.
    Declare,
    // A name of the library or of the host: `Math.PI`, `document`. It throws where nobody has it, but for one that `typeof`
    // asks for (`if there is one`), which is undefined then.
    // With Detail "binding", finds the with object or eval binding that supplies the name, or
    // none for the outer binding. Held on a load, global, store or write keeps that choice across other code.
    // With Detail "base", holds GetSuperBase for a computed read and write through Held.
    Global,

    // ---- members ----

    // o.name. Undefined where neither the object nor its prototypes have it.
    // `super`, here and in what follows: the member is looked for from the prototype of the object on whose member this code is, and
    // what the operand says is only the `this` of an accessor that is found.
    Read,
    // o[key], the key a value.
    ReadAt,
    // A read of an accessor that a class declares: it runs the accessor.
    ReadAccessor,
    // Detail says more. `define`: the member is made new, whatever the prototypes have. `name`: the program gives a value to a
    // name that nobody declares; where the global object has none, strict code throws. `fixed`: the name is a constant, an
    // import or a function's own, and this throws; outside strict code a function's own just stays what it is. `behind`: the
    // value of a member that the class declares with `accessor`, which only its getter and setter reach.
    // `first`: what a field starts with, written as any assignment is, where the settings say so.
    // `apart`: the key is one of those of a type parameter T, and the object, by its type, is never a T.
    Write,
    WriteAt,
    // A write to an accessor that a class declares: it runs the accessor.
    WriteAccessor,
    Delete,
    // "key" in o.
    Has,

    // ---- calls ----

    // Calls a function, or a method with its receiver as the first operand. Held is the function, where it was read before
    // the arguments were worked out. Without it the function is the one that Target names, and the call takes it itself:
    // nothing ran between the place where the source reads it and the call. In a CommonJS module Space is the module that
    // `require("x")` gives, where it is one of the program: it runs then, if it has not before.
    // With Detail "direct eval" the callee is a reference named eval. Only the intrinsic of this realm
    // sees the caller's bindings. In sloppy code it can also introduce names that hide outer ones.
    Call,
    New,
    // super(...)
    CallSuper,
    // f`text ${x}`. Its parts are texts, one more than there are values between them. The first argument is a list of what the
    // texts mean, with `raw`, a list of how they are written: both are frozen, and the same ones each time this place runs.
    CallTagged,
    // import("x"). Space is the module, where it is one of the program. Detail is
    // "defer" or "source" for the corresponding import calls. A Request instead
    // reads a static import, with Name the export to read or "*" for the namespace.
    Import,
    // Runs a function in an isolate of its own. What it captures is copied. The operand is the options, and Detail is how
    // they are written: the grants and limits it gets.
    Isolate,

    // ---- values ----

    // Name is the operator, or `numeric`: the value as a number, or as it is where it is a bigint. `there` throws where the value
    // is undefined or null, as a pattern of an object does before it takes anything.
    Unary,
    // Name is the operator. Detail is the kind of value it works on, as far as the types say. `count` is of `++` and `--`: a
    // value that is no bigint is made a number and never a text, and the 1 is of the same kind as the value.
    Binary,
    // === and !==
    Same,
    // == and !=, which convert first.
    LooselySame,
    // Whether a value is null or undefined.
    Absent,
    // Whether a value is undefined: what a default asks.
    Missing,
    // Whether a value that is no boolean counts as true.
    Truth,
    TypeOf,
    InstanceOf,
    // A text of parts, each converted. A part that runs code when it is converted has a text of its own, where anything
    // runs before the whole is put together.
    Text,
    // What a value is as the key of a member: a text or a symbol. An object is converted, which can run code.
    Key,
    Regex,

    // ---- making ----

    // Parts are its members in order. A spread copies every own enumerable member the object has, named by its type or not.
    // With Space, opens a namespace at this statement. It is undefined until the first such step.
    // Later declarations extend the same object. The parts name the live exports of this declaration.
    Object,
    // Parts are its items. A hole is a place that has none, not even undefined.
    Array,
    // Makes a function of its code and the variables around it. For one that a statement declares this is at the start of its
    // block. One at the top of a file or a namespace has no step: it is there before anything of the program runs.
    // "publish" in a sloppy evaluated script copies the block function to its var binding
    // when execution reaches its declaration, if the surrounding scopes allow one (Annex B.3.2).
    Function,
    // Makes a class with the functions of its members. The operands are the class it extends and the keys of its members that
    // were worked out, once: a member says which of them is its own. Target is the
    // code of its static members, which runs now; where the standard's decorators or a variable for the class come first, it
    // is a call of its own after them. One that is made each time a function or a loop runs is a new class every time, and
    // the result is that class; any other goes by its name, for its static members too.
    Class,
    // Calls the decorators of a class that is made, or of a member of it. The first operand is the class, and the second the
    // key of the member, where that is no Name. Detail says what it is, such as `class`, `static method` or `field`. Parts are
    // the decorators as they are written, and are called the last first. The class says whose rules they follow:
    //
    // The standard's proposal: each is called with what the member is worth, undefined for a field, and a context. What one
    // gives takes that one's place, and is what the next is called with.
    //
    // TypeScript's own, before that: each is called with the prototype, or the class for a static member, the key, and the
    // descriptor of the member, undefined for a field. What one gives is the descriptor that the next is called with, and the
    // last of them is what the member becomes. A part with the number of a parameter as its key is called with that in place
    // of the descriptor, and gives nothing. A part that is a member, such as `design:type`, is `Reflect.metadata(name, value)`
    // where the host has that function, and is not there where it has none. Reflect.decorate, where there is one, is called
    // with all of them in place of this.
    //
    // Those of a class are called with the class, and its name means from here on what they give. So does the result, for a
    // class that is made anew each time.
    Decorate,
    // Parts are its members, each a constant or a value worked out here.
    Enum,
    // The own enumerable members of an object, but for those whose keys are the operands after it.
    Rest,
    // The items of an iterable. `all now` takes every one here: it is what a list spreads, and something runs before the list
    // is made. For a pattern Item is the items, and the region `body` takes them: each is asked for where it is read, in
    // turn, and `2...` is a list of all that are left from there. Name says how many there can be. Where the body ends or is
    // left before the last item, the iterator is told that nobody wants the rest.
    Items,
    // <Tag ...>. The members among its parts and what they spread are its attributes; the items, and a spread that is named
    // `children`, stand between its tags. Target is the function or the class that the tag names. Without one Name is the
    // element's own name, or nothing for a fragment. Held is the function that makes it, with what it was read from as the
    // operand, where the settings name one; otherwise it is the module's (Jsx).
    Element,

    // ---- what is known ----

    // From here the value is seen as a narrower type, because a test before it said so. Nothing happens.
    Narrow,
    // `x as T`, `x!`: the program says so. Nothing happens.
    Claim,
    // The value goes to a place of another type, and the algebra of shapes cannot prove that it fits for good.
    View,

    // ---- turns ----

    // The function stops, other fibers run, and it goes on with the result.
    Await,
    // The function stops and gives a value to whoever iterates it.
    Yield,
    YieldAll,

    // ---- control ----

    // Regions `then` and `else`. With a result, each ends in Give.
    If,
    // Regions `test`, `body` and `update`.
    Loop,
    // Region `body`, once for each item; Item is it. Name is `of`, `in` or `await of`. Leaving it early tells the
    // iterator that nobody wants the rest.
    ForEach,
    // Regions `case` with a test each, or `default`. One runs into the next unless it leaves.
    Switch,
    // Regions `body`, `catch` and `finally`.
    Try,
    Label,
    Break,
    Continue,
    Return,
    Throw,
    // Region `body`, where every name is first looked for as a member of the object, when it runs. Which names those are
    // is not known, so what the body says of a name holds only where the object has none like it.
    With,
    // What a region is worth. In a script made from text, Detail "statement" remembers the completion
    // value of a statement and continues. An empty statement leaves the previous value alone.
    Give,
    // Region `body`, a block that has something to dispose of, or whose bindings must stay local for eval.
    Scope,
    // The value of the variable is disposed of where the Scope around this ends, however it is left, and the last such value
    // first. How that is done is read from it here, and undefined and null need nothing. `await`: it can take a while, and the
    // function stops for it there.
    Using,
    Debugger,

    // A form that is not described yet. Name says which.
    Unsupported,
}

// What an operation takes to be so without anything having made sure. A ban can settle one of these for the whole program.
[Flags]
public enum Relies
{
    None = 0,
    // A member that a type calls data is not an accessor that runs code of the program.
    PlainMember = 1 << 0,
    // The method or accessor is the one the object's type declares: nobody changed the prototype or put another function in
    // its place, and the object was made by that class or by one derived from it.
    DeclaredMember = 1 << 1,
    // The name of the library still means the library's value.
    FixedGlobal = 1 << 2,
    // The position is inside the array: outside it the value is undefined, and the type does not say so.
    InRange = 1 << 3,
    // The key is there: where it is not the value is undefined, and the type does not say so.
    KeyPresent = 1 << 4,
    // What a test found still holds, though other code has run since.
    Unchanged = 1 << 5,
    // The object has no member that its type does not show.
    AllShown = 1 << 6,
    // An object that is made into a text or a number has the conversion that is meant.
    Converts = 1 << 7,
    // The program is right where it says so with `as` or `!`.
    ClaimHolds = 1 << 8,
    // The object can be written through this type for as long as anyone holds it.
    ViewHolds = 1 << 9,
    // A method that is read as a value is called on the object it was read from, for it uses `this`.
    HasObject = 1 << 10,
    // What is read has had its first value: a field, or a variable that a function uses.
    FirstValue = 1 << 11,
    // A function of the program that says `x is T` is right.
    PredicateHolds = 1 << 12,
    // The body gives what the overload says.
    OverloadHolds = 1 << 13,
    // A write leaves no place of an array without an item.
    NoHoles = 1 << 14,
    // A tuple has as many items as its type says.
    SameLength = 1 << 15,
    // What the library's own types say is so, where they leave something out.
    LibraryHolds = 1 << 16,
}

// What a value can be. Any and Unknown stand for all of them; Any also turns checking off.
[Flags]
public enum Kinds
{
    None = 0,
    Undefined = 1 << 0,
    Null = 1 << 1,
    Boolean = 1 << 2,
    Number = 1 << 3,
    BigInt = 1 << 4,
    String = 1 << 5,
    Symbol = 1 << 6,
    Object = 1 << 7,
    Function = 1 << 8,
    Array = 1 << 9,
    Unknown = 1 << 10,
    Any = 1 << 11,
    Absent = Undefined | Null,
    Primitive = Undefined | Null | Boolean | Number | BigInt | String | Symbol,
    Held = Object | Function | Array,
}

public sealed record TypeRef(string Text, Kinds Kinds)
{
    // Only consumers that need the members ask for them. They are not part of the written HIL.
    public Lazy<Shapes.Ty>? Shape { get; init; }
    public bool Equals(TypeRef? other) => other is not null && Text == other.Text && Kinds == other.Kinds;
    public override int GetHashCode() => HashCode.Combine(Text, Kinds);

    public static readonly TypeRef Boolean = new("boolean", Kinds.Boolean) { Shape = new(() => Shapes.Ty.Boolean) },
        Textual = new("string", Kinds.String) { Shape = new(() => Shapes.Ty.String) },
        Nothing = new("void", Kinds.Undefined) { Shape = new(() => Shapes.Ty.Undefined) };
    public bool IsOpen => (Kinds & (Kinds.Any | Kinds.Unknown)) != 0;
    public bool Only(Kinds kinds) => Kinds != Kinds.None && (Kinds & ~kinds) == 0;
    public bool May(Kinds kinds) => IsOpen || (Kinds & kinds) != 0;
}

// Where in the source, by line and column to read and by position, from Start to End, to compare. Form is what TypeScript
// calls what stands there, and In what that is part of.
public readonly record struct Place(string File, int Line, int Column, int Start = 0, int End = 0, string? Form = null, string? In = null)
{
    public string? Origin { get; init; }
    public override string ToString() => $"{File}:{Line}:{Column}";
}

public enum VariableKind { Parameter, Const, Let, Var, Catch, Import, This }

public sealed class Variable(string name, VariableKind kind, TypeRef type, Function owner)
{
    public string Name { get; set; } = name;
    // As the source has it, where Name tells it from another of its function. In a `with` it is looked for by this.
    public string Written { get; } = name;
    public VariableKind Kind { get; } = kind;
    public TypeRef Type { get; } = type;
    public Function Owner { get; } = owner;
    // spec: CMP-HIL-005(3,4,9). An inferred constant can carry the
    // original value to a later check, including in standalone HIL.
    public bool IsInferred { get; set; }
    // Given a value again after its first.
    public bool Changes { get; set; }
    // Used by a function made inside its own.
    public bool IsCaptured { get; set; }
    // The rest of the arguments, as an array.
    public bool IsRest { get; set; }
    // A new variable in every turn of its loop.
    public bool IsPerTurn { get; set; }
    public override string ToString() => Name;
}

public abstract record Operand
{
    public sealed record Temp(int Id, TypeRef Type) : Operand { public override string ToString() => $"%{Id}"; }
    public sealed record Named(Variable Variable) : Operand { public override string ToString() => Variable.Name; }
    // A text is in quotes, with the escapes of JSON. Half of a pair of UTF-16 units is one of them: `\uD800`.
    public sealed record Constant(string Text, Kinds Kinds) : Operand { public override string ToString() => Text.Length > 82 ? Text[..78] + "...\"" : Text; }
    // A function as a value. One that a statement declares is that of the block around; one that is an expression is what the
    // step that makes it gives, and inside itself, by a name of its own, the one that is running.
    public sealed record Code(Function Function) : Operand { public override string ToString() => "@" + Function.Name; }
    public sealed record Made(Class Class) : Operand { public override string ToString() => "class " + Class.Name; }
    // An enum, a namespace or a module as an object. A CommonJS module is what it has put in its `module.exports`. The object that
    // `import *` gives of one is another (IsNames): its `default` is that value, and its other names are the members that value has.
    public sealed record Whole(Space Space, bool IsNames = false) : Operand { public override string ToString() => IsNames ? "names of " + Space.Name : $"{Space.Kind.ToString().ToLowerInvariant()} {Space.Name}"; }
    // A key of a member that was worked out when its class was made: which of the operands of that step it is.
    public sealed record MemberKey(Class Class, int Place) : Operand { public override string ToString() => $"key {Place} of class {Class.Name}"; }
    public sealed record Outside(string Name) : Operand { public override string ToString() => Name; }

    public static readonly Operand Undefined = new Constant("undefined", Kinds.Undefined);
    // What `this` is where no function is around it: undefined in a module, the global object in a script, and in a CommonJS
    // module the object that is its `module.exports` when it starts, whatever the program puts there later.
    public static readonly Operand Globals = new Outside("globals"), Exports = new Outside("module.exports");
    public TypeRef TypeOf => this switch
    {
        Temp t => t.Type,
        Named n => n.Variable.Type,
        Constant c => new(c.Text, c.Kinds),
        Code => new("function", Kinds.Function),
        Made => new("class", Kinds.Function),
        Whole => new("object", Kinds.Object),
        _ => new("any", Kinds.Any),
    };
}

// Which function a call runs, as far as the program shows.
public abstract record Target
{
    public sealed record One(Function Function) : Target { public override string ToString() => "@" + Function.Name; }
    // A method, by the class it is declared in and those that override it. For `new`, the fields and constructors of the
    // class and of those it extends; And is what the last of them extends, where that is not known.
    public sealed record OneOf(string Method, IReadOnlyList<Function> Functions, string? And = null) : Target { public override string ToString() => Method; }
    public sealed record Library(string Name) : Target { public override string ToString() => Name; }
    // Of a package or module whose code is not part of the program. A member of a type that the package declares can also be
    // code of the program, which the package or the program put there.
    public sealed record Package(string Module, string Name) : Target { public override string ToString() => $"{Module}#{Name}"; }
    // A member of an interface or an object type: whatever object is there has it.
    public sealed record Through(string Member) : Target { public override string ToString() => Member; }
    // A function held as a value.
    public sealed record Value(Operand Held) : Target { public override string ToString() => Held.ToString()!; }
    // Nothing is known.
    public sealed record Open : Target { public override string ToString() => "?"; }

    public static Target Of(Operand called) => called is Operand.Code code ? new One(code.Function) : called.TypeOf.Kinds.HasFlag(Kinds.Any) ? new Open() : new Value(called);
}

// Text is a text for a tag: Name is how it is written, and the value what it means.
//
// Prototype is `__proto__: x` as it is written in an object: it says what the object's prototype is, where x can be one, and
// makes no member. `["__proto__"]: x` and `{ __proto__ }` make a member of that name.
public enum PartKind { Item, Member, Computed, Spread, Method, Getter, Setter, Hole, Prototype, Text }

public readonly record struct Part(PartKind Kind, string? Name, Operand Value, Operand? Key = null)
{
    // spec: TS-PATTERN-012(14). The positions of a fixed argument
    // spread, before the array's item type joins them together.
    public IReadOnlyList<TypeRef>? Positions { get; init; }
}

public sealed record Region(string Role, List<Op> Body, Operand? Test = null);

public sealed class Op(OpKind kind)
{
    public OpKind Kind { get; } = kind;
    // How the name of an Unsupported begins where the source is wrong: no JavaScript runs it either.
    public const string Invalid = "not valid JavaScript: ";
    public Operand.Temp? Result { get; set; }
    public IReadOnlyList<Operand> Operands { get; init; } = [];
    // The member, operator, label or form. A member whose name begins with [ goes by a symbol of the library, such as
    // `[Symbol.iterator]`, and one that begins with # is private. A text like either is never a name here, and is a key.
    public string? Name { get => Get<string>(Field.Name); init => Set(Field.Name, value); }
    // spec: INTRINSIC-014(2). The interpreter can still run a
    // pattern outside the VM grammar. Point to its first argument.
    public Fault? PatternError { get => Get<Fault>(Field.PatternError); init => Set(Field.PatternError, value); }
    public string? Detail { get => Get<string>(Field.Detail); set => Set(Field.Detail, value); }
    // The member of the object that a doubt is about.
    public string? Path { get => Get<string>(Field.Path); init => Set(Field.Path, value); }
    public Variable? Variable { get => Get<Variable>(Field.Variable); init => Set(Field.Variable, value); }
    public Operand.Temp? Item { get => Get<Operand.Temp>(Field.Item); init => Set(Field.Item, value); }
    // The function that a call runs, where it was read before the arguments were worked out.
    public Operand? Held { get => Get<Operand>(Field.Held); init => Set(Field.Held, value); }
    public Target? Target { get => Get<Target>(Field.Target); init => Set(Field.Target, value); }
    public IReadOnlyList<Part> Parts { get => Get<IReadOnlyList<Part>>(Field.Parts) ?? []; init => Set(Field.Parts, value); }
    public IReadOnlyList<Region> Regions { get => Get<IReadOnlyList<Region>>(Field.Regions) ?? []; init => Set(Field.Regions, value); }
    // The class that is made or decorated, or the one whose own a private name is: `#x` is another member in every class.
    public Class? Class { get => Get<Class>(Field.Class); init => Set(Field.Class, value); }
    // The enum that is made, or the module that is asked for.
    public Request? Request { get => Get<Request>(Field.Request); init => Set(Field.Request, value); }
    public Space? Space { get => Get<Space>(Field.Space); init => Set(Field.Space, value); }
    public Function? Function { get => Get<Function>(Field.Function); init => Set(Field.Function, value); }
    // What the value was before a test, a claim or a move to another place.
    public TypeRef? From { get => Get<TypeRef>(Field.From); init => Set(Field.From, value); }
    public Relies Relies { get; set; }
    // Nothing in the program says what this does: the value is `any`, or the name is only known when it runs.
    public bool IsOpen { get; init; }
    // spec: CMP-HIL-005(3). A snapshot or skipped comparison can be checked at this use.
    public bool CheckLiteral { get; set; }
    // A call of an async function that is neither awaited nor returned here: it goes on as a fiber beside this one.
    public bool StartsFiber { get; set; }
    // The library keeps the function it is given, and runs it after this code has gone on.
    public bool RunsLater { get; init; }
    // What the code of an isolate, a fiber or a later callback uses of the variables around it. An isolate has a copy
    // of them; the others share them, and only those that change are listed.
    public IReadOnlyList<Variable> Reaches { get => Get<IReadOnlyList<Variable>>(Field.Reaches) ?? []; set => Set(Field.Reaches, value); }
    public Place At { get; init; }

    // An operation usually needs just one of these fields, for example a name on a
    // read or a variable on a load. Keep several in an array in the order of their bits.
    private enum Field
    {
        Name, Detail, Path, Variable, Item, Held, Target, Parts, Regions, Class, Function, From, Reaches, Space, Request, PatternError,
    }

    private ushort present;
    private object? fields;

    private T? Get<T>(Field field) where T : class
    {
        var bit = 1U << (int)field;
        if ((present & bit) == 0) return null;
        if (present == bit) return (T?)fields;
        return (T?)((object?[])fields!)[BitOperations.PopCount(present & (bit - 1))];
    }

    private void Set(Field field, object? value)
    {
        var bit = 1U << (int)field;
        if ((present & bit) == 0 && value is null) return;
        var index = BitOperations.PopCount(present & (bit - 1));
        if (present == 0 || present == bit)
            fields = value;
        else if ((present & bit) != 0)
            ((object?[])fields!)[index] = value;
        else if (BitOperations.IsPow2((uint)present))
            fields = index == 0 ? new[] { value, fields } : new[] { fields, value };
        else
        {
            var old = (object?[])fields!;
            var grown = new object?[old.Length + 1];
            Array.Copy(old, grown, index);
            grown[index] = value;
            Array.Copy(old, index, grown, index + 1, old.Length - index);
            fields = grown;
        }
        present |= (ushort)bit;
    }

    // Marks a step that TypeScript adds, and that the source does not have: what it says of the types of a decorated member, and
    // the function that makes an element.
    public const string Added = "added";

    // What it calls: its target, or each of the decorators.
    public IEnumerable<Target> Calls => Kind == OpKind.Decorate ? Parts.Where(static part => part.Kind == PartKind.Item).Select(static part => Target.Of(part.Value)) : Target is { } target ? [target] : [];

    // Operand order and multiplicity matter to flow and capture analysis.
    public UseList Uses => new(Operands, Parts, (Target as Target.Value)?.Held, Held);

    // Whether it makes something that takes memory.
    public bool Allocates => Kind is OpKind.Object or OpKind.Array or OpKind.Function or OpKind.Class or OpKind.New or OpKind.Rest or OpKind.Items or OpKind.Text or OpKind.Regex or OpKind.Element ||
        Kind == OpKind.Binary && Detail == "text";
}

// Fields is the code that makes the fields of a new object: it runs when the object is there, which is where the constructor
// starts or where `super(...)` is done, unless the class says that its constructor calls it. Static is that of the class's
// own fields and blocks.
public enum FunctionKind { Module, Function, Arrow, Method, Constructor, Getter, Setter, Fields, Static }

public sealed class Function(int id, string name, FunctionKind kind, string file)
{
    // Original JavaScript for Function.prototype.toString, where available.
    public ReadOnlyMemory<char> Source { get; init; }
    public int Id { get; } = id;
    // The one name it has here. What the program gets when it asks for `f.name` is Called: null where that is the key it is
    // put under, which is worked out when the program runs.
    public string Name { get; set; } = name;
    public string? Called { get; init; } = "";
    // A member of a class: its name, or the key it has where that was worked out. A static one is a member of the class, and any
    // other of its prototype.
    public string? Member { get; set; }
    public Operand? Key { get; set; }
    public bool IsStatic { get; init; }
    // A statement declares it.
    public bool IsDeclared { get; init; }
    // An expression that has a name: inside it that name is the function itself, and nothing changes that.
    public bool HasOwnName { get; init; }
    // `f.length`: how many parameters come before the first with a default or the rest.
    public int Length { get; set; }
    // How many of its first steps take its parameters. A call of a generator runs these, and what is after them waits for `next`.
    public int ParameterSteps { get; set; }
    // Direct eval can read and capture the surrounding bindings and change mutable ones. A name from
    // outside a sloppy function can instead mean a variable introduced here at run time.
    public bool HasDirectEval { get; set; }
    // Outside strict code this is the global object where a call has none, and an object where it is no object.
    public bool IsStrict { get; init; } = true;
    // `arguments[0]` and the first parameter are one place: outside strict code, where every parameter is no more than a name.
    public bool SharesArguments { get; init; }
    public FunctionKind Kind { get; } = kind;
    public string File { get; } = file;
    public bool IsAsync { get; set; }
    // The function it is written in.
    public Function? Within { get; init; }
    public bool IsGenerator { get; init; }
    public Class? Class { get; init; }
    public TypeRef Result { get; set; } = TypeRef.Nothing;
    // A function expression supplied directly to a void callback parameter.
    public bool IsVoidArgument { get; set; }
    public List<Variable> Parameters { get; } = [];
    public List<Variable> Captures { get; } = [];
    public List<Op> Body { get; } = [];

    // spec: CMP-HIL-014(1), TS-FUNCTION-009(13)
    public bool UsesReceiver() => Program.Walk(Body).Any(step =>
        step.Variable?.Kind == VariableKind.This ||
        step.Uses.Any(v => v is Operand.Named { Variable.Kind: VariableKind.This }) ||
        step.Regions.Any(r => r.Test is Operand.Named { Variable.Kind: VariableKind.This }) ||
        step.Function?.Captures.Any(v => v.Kind == VariableKind.This) == true);

    // Values that moved to a place of another type, and that the algebra proved to fit for good.
    public int ProvenViews { get; set; }
    public Effects Effects { get; } = new();
    public Place At { get; init; }
}

// Whose rules the decorators of a class follow: the proposal for the standard, by which they are worked out before the class
// is made, or those of `experimentalDecorators`, by which they are worked out after it, member by member.
public enum DecoratorRules { Standard, Experimental }

// What a type says of a field. It is made by the code of the fields, and one that is abstract or only declared by none. One
// that is an accessor is a getter and a setter, and its value is behind them.
public sealed record Field(string Name, TypeRef Type, bool IsStatic, bool IsReadonly)
{
    public Operand? Key { get; set; }
    public bool IsAccessor { get; init; }
    // spec: TS-CLASS-008(5). Reserve storage without creating a property.
    public bool IsAbstract { get; init; }
    // How many of the class's functions stand before it. An accessor is made with them, in the order they are written.
    public int After { get; init; }
}

public sealed class Class(string name, string file)
{
    // Original JavaScript for Function.prototype.toString, where available.
    public ReadOnlyMemory<char> Source { get; init; }
    public string Name { get; set; } = name;
    // What the program gets for `C.name`.
    public string Called { get; init; } = "";
    public string File { get; } = file;
    public Operand? Base { get; set; }
    // Where it or a member of it has any.
    public DecoratorRules? Decorators { get; set; }
    // Made each time the function or the loop around it runs, and another class each time.
    public bool IsMadeAnew { get; init; }
    public string? BaseText { get; set; }
    // Of a generic class that extends another one: its own type, with the inherited members at the types that its base's
    // arguments give them. The base itself knows such a member only as its own type parameter.
    public TypeRef? Own { get; set; }
    // TS-JSON-002(4), TS-LIBRARY-011(34). Visibility for VM output only.
    public HashSet<string> NonPublicMembers { get; } = new(StringComparer.Ordinal);
    public List<Field> Fields { get; } = [];
    // The constructor calls the code of the fields itself, where `useDefineForClassFields` is off and it has parameters that are
    // fields: those come first.
    public bool CallsFields { get; init; }
    public List<Function> Functions { get; } = [];
    // spec: TS-CLASS-010(5). Signatures inherited by implementations.
    // No function is installed on the prototype for these declarations.
    public List<Function> AbstractMembers { get; } = [];
}

public enum SpaceKind { Enum, Namespace, Module }

// Names that are used through one object. Those of an enum are given by the step that makes it, those of a module are what it
// exports, and those of a namespace are here.
public sealed class Space(string name, SpaceKind kind, string file)
{
    public string Name { get; } = name;
    public SpaceKind Kind { get; } = kind;
    // The module it is, or the one that it is in.
    public string File { get; } = file;
    public List<Export> Exports { get; } = [];
}

// Another module that one asks for: the file of the program, or none where it is not part of it. An import that is only of
// types asks for nothing.
// The phase is null for ordinary evaluation. A deferred request evaluates only
// async dependencies until its namespace is read. Source asks the host for the
// module source object. Attributes belong to the request, even for re-exports.
public sealed record Request(string Specifier, string? File, string? Phase = null, IReadOnlyList<ImportAttribute>? Attributes = null);
public sealed record ImportAttribute(string Name, string Value);

// A name that others can import. Value is what it means here: a variable is seen as it is now, whoever reads it. One that
// comes from another module has the request, and what it is there: `*` is the module itself. The name `*` stands for every
// name of the other but `default`, where this module has none like it, and `=` for all that the module is.
public sealed record Export(string Name, Operand? Value, Request? From = null, string? Of = null);

// A name that a script gives to every other. `var`, functions, enums and namespaces are members of the global object too, and
// the member and the name are one place, whoever writes to it. `let`, `const` and classes are no members of it.
public sealed record Global(string Name, Operand Value, bool IsMember);

// What TypeScript says is wrong at a place, with its number, such as TS2322, where it has one.
public sealed record Fault(string? Code, string Message, Place At);

// What JSX becomes. With a Source its functions come from that module, which is asked for like any other: Factory(type,
// members, key), where `children` is a member too, and Fragment for the type of a fragment. More than one child makes a list, and
// the function is then `jsxs` in place of `jsx`. Without a Source it is Factory(type, members or null, ...children), which each
// element has with it.
public sealed record Jsx(string? Source, string Factory, string Fragment);

public sealed record Module(string File, Function Start)
{
    // It as an object, whose members are what it exports.
    public Space Space { get; } = new(File, SpaceKind.Module, File);
    // In the order in which they are run, each before this one.
    public List<Request> Requests { get; } = [];
    public List<Export> Exports { get; } = [];
    public List<Global> Globals { get; } = [];
    public Jsx? Jsx { get; set; }
    // It imports and exports nothing: its variables and functions are there for every other script.
    public bool IsScript { get; init; }
    // It runs as a CommonJS module: what it exports are members of `module.exports`, another asks for it with `require`, and
    // the names `module`, `exports`, `require`, `__filename` and `__dirname` are its own.
    public bool IsCommonJs { get; init; }
    public List<Class> Classes { get; } = [];
    public List<Function> Functions { get; } = [];
    // What TypeScript itself says is wrong with it. The HIL is made all the same.
    public List<Fault> Errors { get; } = [];
    // Why JavaScript refuses the file before anything of it runs, which is a SyntaxError for whoever asks for it. It is looked for in
    // files of JavaScript only.
    public Fault? Refusal { get; set; }
}

// A script made from text can use the enclosing method's super, new.target and private names.
// An ordinary script has none of these. Strictness passes through a direct call to eval.
public sealed record ScriptContext(bool Strict = false, bool InFunction = false, bool Method = false,
    bool Derived = false, bool Initializer = false, IReadOnlyDictionary<string, Class>? Private = null);

public sealed record Program(string Name, IReadOnlyList<Module> Modules)
{
    // Where the HIL does not do what the source does, once and in its order, as far as the compiler can tell.
    public List<string> Differences { get; } = [];
    // Where the parser refuses a source. What the program has of it is what could be read around that.
    public List<(Place At, string Message)> Refused { get; } = [];

    public IEnumerable<Function> Functions => Modules.SelectMany(static m => m.Functions);

    public static IEnumerable<Op> Walk(IEnumerable<Op> ops)
    {
        foreach (var op in ops)
        {
            yield return op;
            foreach (var region in op.Regions)
                foreach (var inner in Walk(region.Body))
                    yield return inner;
        }
    }

    public IEnumerable<(Function Function, Op Op)> Ops => Functions.SelectMany(static f => Walk(f.Body).Select(op => (f, op)));
}
