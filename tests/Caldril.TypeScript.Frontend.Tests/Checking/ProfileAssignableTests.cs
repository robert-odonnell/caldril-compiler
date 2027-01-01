using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Exercise the checker's stricter relation alongside TypeScript's own relation.
// Supply the types of both sides directly. These are relation tests, independent of
// whether a particular use needs the proof after the HIL has established that it
// cannot write to the storage. Every program here is one TypeScript accepts with
// no diagnostic, and tsc 7.1 (--strict --noImplicitOverride, lib es2022) accepts each too. Where
// the profile refuses, it deliberately differs from TypeScript: it has no method parameter
// bivariance and no writable array or tuple covariance (03-profile.md section 3).
//
// The programs are checked against the profile's own library (lib.profile.d.ts) with the profile's
// options, as the compiler checks them, unless they say otherwise: a few use upstream's es5 lib,
// whose Array has members and which declares ReadonlyArray and Promise's `then`.
public sealed class ProfileAssignableTests
{
    private const string Animals = """
        class Animal { name: string = "animal"; }
        class Dog extends Animal { bark(): string { return "woof"; } }
        const dogs: Dog[] = [new Dog()];

        """;

    private sealed record Checked(Checker Checker, SourceFile File, string Text)
    {
        public string TextOf(Node node)
        {
            var text = Text[node.Pos..node.End];
            return text.TrimStart();
        }

        public Node Declaration(string name) =>
            Walk(File).First(n => n.Kind is Kind.TypeAliasDeclaration && n.Name()?.Text == name);

        public CheckerType DeclaredTypeOf(string name) => Checker.GetDeclaredTypeOfSymbol(Declaration(name).Symbol()!);

        private static IEnumerable<Node> Walk(Node node)
        {
            yield return node;
            foreach (var child in node.Children)
            {
                foreach (var descendant in Walk(child))
                    yield return descendant;
            }
        }
    }

    private static Checked Check(string source, bool upstreamLib = false)
    {
        if (upstreamLib && !UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        var text = Animals + source;
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.NotNull(tree);
        Assert.False(diagnostics.HasErrors);
        var file = AstBuilder.Build("test.ts", text, tree);
        Binder.BindSourceFile(file);
        IEnumerable<SourceFile> libs = upstreamLib
            ? UpstreamLibs.Load("es5", null).Where(static lib => lib.File is not null).Select(static lib => lib.File!)
            : [ProfileLibrary.Instance.File];
        var checker = new Checker([.. libs, file], CompilerOptions.Profile);
        var errors = checker.GetDiagnostics(file);
        Assert.True(errors.Count == 0, "TypeScript refuses the program: " + string.Join("; ", errors.Select(static d => $"TS{d.Code}: {d.Flatten()}")));
        return new Checked(checker, file, text);
    }

    private static void AssertRefused(string source, string at, string rules, bool upstreamLib = false)
    {
        var program = Check(source, upstreamLib);
        var refusals = Refusals(program);
        var location = Assert.Single(refusals.Select(r => r.At).Distinct());
        Assert.True(program.TextOf(location).StartsWith(at, StringComparison.Ordinal), Describe(program, refusals));
        Assert.Equal(rules.Split(", ").Order(StringComparer.Ordinal), refusals.Select(r => r.Cause).Order(StringComparer.Ordinal));
    }

    // A type inferred from several expressions has no assignment site for
    // the conversion of each operand. Ask about the actual types inferred
    // by TypeScript before and after the join.
    private static void CheckRelation(Checked program, ProfileRules rule)
    {
        var source = program.DeclaredTypeOf("Source");
        var target = program.DeclaredTypeOf("Destination");
        var checker = program.Checker;
        Assert.True(checker.IsTypeAssignableTo(source, target));
        Assert.False(checker.IsTypeProfileAssignableTo(source, target, rule),
            $"{checker.TypeToString(source)} as {checker.TypeToString(target)}");
    }

    private static void AssertAccepted(string source, bool upstreamLib = false)
    {
        var program = Check(source, upstreamLib);
        var refusals = Refusals(program);
        Assert.True(refusals.Length == 0, Describe(program, refusals));
    }

    private sealed record Difference(Node At, string Cause, string Message);

    private static ImmutableArray<Difference> Refusals(Checked program)
    {
        var checker = program.Checker;
        var differences = new List<Difference>();
        foreach (var site in checker.AssignmentSites.ToArray())
            CheckSite(site);
        foreach (var node in SymbolLocator.Preorder(program.File))
        {
            if (node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression)
            {
                foreach (var argument in checker.ArgumentSites(node))
                    CheckSite(argument);
                foreach (var (parameter, constraint) in checker.ConstraintSites(node))
                    if (parameter != null && checker.BroadenedArray(node, parameter, constraint) is { } site)
                        CheckSite(site);
            }
        }
        return [.. differences.DistinctBy(d => (d.At, d.Cause))];

        void CheckSite(Checker.AssignmentSite site)
        {
            var source = site.Expression == null ? site.Source : checker.ProfileArrayAllocations(site.Expression, site.Source);
            if (source == site.Target) return;
            foreach (var rule in new[] { ProfileRules.WritableArrays, ProfileRules.WritableTuples, ProfileRules.MethodParameters })
                if (!checker.IsTypeProfileAssignableTo(source, site.Target, rule))
                    differences.Add(new(site.ErrorNode, rule.ToString(),
                        $"{checker.TypeToString(source)} as {checker.TypeToString(site.Target)}"));
        }
    }

    private static string Describe(Checked program, ImmutableArray<Difference> refusals) =>
        $"{refusals.Length} refusals: " + string.Join("; ", refusals.Select(r => $"at '{program.TextOf(r.At)}' ({r.Cause}): {r.Message}"));

    // spec: 03-profile.html §§3,6. An unused constrained parameter cannot
    // write to the array, for inferred and explicit type arguments alike.
    [Theory]
    [InlineData("addTo(dogs);")]
    [InlineData("addTo<Dog[]>(dogs);")]
    public void UnusedArrayParameterIsReadOnly(string call) =>
        AssertAccepted("function addTo<T extends Animal[]>(xs: T): void { }\n" + call);

    // spec: 03-profile.html §3. Writable array covariance at every kind of site the checker relates as assignable: the
    // profile refuses each at the assignment recorded by the checker.
    [Theory]
    [InlineData("const animals: Animal[] = dogs;", "animals")] // a variable's initializer
    [InlineData("function feed(animals: Animal[]): void { }\nfeed(dogs);", "dogs")] // an argument
    [InlineData("function all(): Animal[] { return dogs; }", "return dogs")] // a return
    [InlineData("async function all(): Promise<Animal[]> { return dogs; }", "return dogs")] // an async function's awaited return
    [InlineData("let animals: Animal[] = [];\nanimals = dogs;", "animals")] // an assignment
    [InlineData("class Zoo { animals: Animal[] = []; }\nnew Zoo().animals = dogs;", "new Zoo().animals")] // a property assignment
    [InlineData("class Zoo { animals: Animal[] = dogs; }", "animals")] // a field's initializer
    [InlineData("function feed(animals: Animal[] = dogs): void { }", "animals")] // a parameter's default
    [InlineData("const o: { pets: Animal[] } = { pets: dogs };", "o:")] // into an object literal's property
    [InlineData("let xs: Animal[] = [];\nlet n: number = 0;\n[xs, n] = [dogs, 1];", "xs")] // a destructuring assignment's element
    [InlineData("const f: () => Animal[] = () => dogs;", "f:")] // into an arrow function's body
    [InlineData("function put<T>(xs: T[], x: T): void { }\nput(dogs, new Animal());", "dogs")] // an argument at an inferred T = Animal
    [InlineData("function addTo<T extends Animal[]>(xs: T): void { xs.push(new Animal()); }\naddTo(dogs);", "addTo")] // an inferred type argument's constraint
    [InlineData("function addTo<T extends Animal[]>(xs: T): void { xs.push(new Animal()); }\naddTo<Dog[]>(dogs);", "Dog[]")] // a written type argument's constraint
    [InlineData("interface Holder<T extends Animal[]> { items: T; }\nlet h: Holder<Dog[]> | null = null;", "Dog[]")] // a type reference's argument
    [InlineData("const numbers: number[] = [1, 2];\nconst values: (number | string)[] = numbers;", "values")] // primitives' arrays too
    [InlineData("const pair: [Dog, Dog] = [new Dog(), new Dog()];\nconst view: Animal[] = pair;", "view")] // a writable tuple as a writable array
    [InlineData("const inner = [new Dog()];\nconst rows: Animal[][] = [inner];", "rows:")] // the nested array is shared
    // A fresh literal and a variable of one generic type, in both orders: the literal's covariant
    // comparison is not cached where the variable's would find it.
    [InlineData("function f<T, U extends T>(u: U, us: U[]): void { const a: T[] = [u]; const b: T[] = us; }", "b")]
    [InlineData("function f<T, U extends T>(u: U, us: U[]): void { const b: T[] = us; const a: T[] = [u]; }", "b")]
    public void WritableArraysAreInvariant(string source, string at) => AssertRefused(source, at, nameof(ProfileRules.WritableArrays));

    // Where the checker's union reduction widens a value's type without an assignability check:
    // `Dog[] | Animal[]` reduces to `Animal[]`, so each of these holds an alias of `dogs` as an
    // `Animal[]`. The profile relates each operand to the type it takes.
    [Theory]
    [InlineData("function pick(c: boolean, animals: Animal[]): void { const all = c ? dogs : animals; type Source = typeof dogs; type Destination = typeof all; }")]
    [InlineData("function pick(maybe: Dog[] | undefined, animals: Animal[]): void { const all = maybe ?? animals; type Source = NonNullable<typeof maybe>; type Destination = typeof all; }")]
    [InlineData("function both(animals: Animal[]): void { const all = [dogs, animals]; type Source = typeof dogs; type Destination = typeof all[number]; }")]
    [InlineData("function either(c: boolean, animals: Animal[]) { if (c) { return dogs; } return animals; } type Source = typeof dogs; type Destination = ReturnType<typeof either>;")]
    [InlineData("const either = (c: boolean, animals: Animal[]) => c ? dogs : animals; type Source = typeof dogs; type Destination = ReturnType<typeof either>;")]
    public void UnionReductionIsNotAConversion(string source) => CheckRelation(Check(source), ProfileRules.WritableArrays);

    [Theory]
    [InlineData("const pair: [Dog, Dog] = [new Dog(), new Dog()];\nconst view: [Animal, Animal] = pair;", "view")]
    [InlineData("const pair: [Dog, number] = [new Dog(), 1];\nfunction show(p: [Animal, number]): void { }\nshow(pair);", "pair")]
    public void WritableTuplesAreInvariant(string source, string at) => AssertRefused(source, at, nameof(ProfileRules.WritableTuples));

    // A method, method signature or constructor taking a narrower parameter type than the type it
    // is used as: TypeScript relates the parameters both ways, the profile contravariantly.
    [Theory]
    [InlineData("interface Handler { handle(a: Animal): string; }\nclass DogHandler implements Handler { handle(d: Dog): string { return d.bark(); } }", "DogHandler", "Handler")]
    [InlineData("class Keeper { feed(a: Animal): string { return a.name; } }\nclass DogKeeper extends Keeper { override feed(d: Dog): string { return d.bark(); } }", "DogKeeper", "Keeper")]
    [InlineData("class Keeper { feed(other: this, a: Animal): string { return a.name; } }\nclass DogKeeper extends Keeper { override feed(other: this, d: Dog): string { return d.bark(); } }", "DogKeeper", "Keeper")]
    public void DerivedClassMethodsMustAcceptBaseArguments(string source, string derived, string parent) =>
        CheckRelation(Check(source + $"\ntype Source = {derived}; type Destination = {parent};"), ProfileRules.MethodParameters);

    [Theory]
    [InlineData("interface A { m(x: Animal): void; }\ninterface B extends A { m(x: Dog): void; }", "B")] // interface extends
    [InlineData("interface AnimalSink { put(a: Animal): void; }\ninterface DogSink { put(d: Dog): void; }\nfunction use(s: DogSink): AnimalSink { return s; }", "return s")]
    [InlineData("interface Handler { handle(a: Animal): string; }\nconst h: Handler = { handle(d: Dog): string { return d.bark(); } };", "h:")] // an object literal's method
    [InlineData("interface Visitor { visit?(a: Animal): void; }\nconst v: Visitor = { visit(d: Dog): void { } };", "v:")] // an optional method
    [InlineData("interface Box<T> { get(): T; set(value: T): void; }\nfunction widen(b: Box<Dog>): Box<Animal> { return b; }", "return b")] // a type argument whose variance a method decides
    [InlineData("class Base { constructor(a: Animal) { } }\nclass Derived extends Base { constructor(d: Dog) { super(d); } }\nconst make: typeof Base = Derived;", "make")] // a class constructor
    public void MethodParametersAreNotBivariant(string source, string at) => AssertRefused(source, at, nameof(ProfileRules.MethodParameters));

    // Both rules refuse it on their own, and both are named.
    [Fact]
    public void EachRuleThatRefusesIsNamed() =>
        AssertRefused("interface AnimalsSink { put(xs: Animal[]): void; }\ninterface DogsSink { put(xs: Dog[]): void; }\nfunction use(s: DogsSink): AnimalsSink { return s; }",
            "return s", "MethodParameters, WritableArrays");

    // What both accept: fresh literals (nothing else refers to them), readonly tuples, methods
    // that take wider parameters, covariant type parameters (results and callback parameters),
    // contravariant ones, identical types, and class instances as their bases.
    [Theory]
    [InlineData("const a: Animal[] = [new Dog(), new Dog()];")]
    [InlineData("const a: Animal[] = [...dogs];")]
    [InlineData("function feed(animals: Animal[]): void { }\nfeed([new Dog()]);")]
    [InlineData("const pair: [Animal, Animal] = [new Dog(), new Dog()];")]
    [InlineData("const nested: Animal[][] = [[new Dog()]];")]
    [InlineData("const o: { pets: Animal[] } = { pets: [new Dog()] };")]
    [InlineData("function many(): Animal[] { return [new Dog()]; }")]
    [InlineData("function pick(first: boolean): Animal[] { return first ? [new Dog()] : [new Animal()]; }")]
    [InlineData("const empty: Animal[] = [];")]
    [InlineData("function rest(...xs: Animal[]): void { }\nrest(new Dog(), new Dog());\nrest(...dogs);")]
    [InlineData("function pair(...xs: [Animal, Animal]): void { }\npair(new Dog(), new Dog());")]
    [InlineData("const pair: [Dog, Dog] = [new Dog(), new Dog()];\nconst view: readonly [Animal, Animal] = pair;")]
    [InlineData("const same: Dog[] = dogs;\nconst a: Animal = new Dog();")]
    [InlineData("interface DogSink { put(d: Dog): string; }\nclass AnimalPen implements DogSink { put(a: Animal): string { return a.name; } }")]
    [InlineData("class Keeper { feed(a: Animal): string { return a.name; } }\nclass DogKeeper extends Keeper { override feed(a: Animal): string { return \"dog\"; } }\nconst k: Keeper = new DogKeeper();")]
    [InlineData("interface Reader<T> { get(): T; }\nfunction widen(r: Reader<Dog>): Reader<Animal> { return r; }")]
    [InlineData("interface Source<T> { forEach(f: (x: T) => void): void; }\nfunction widen(s: Source<Dog>): Source<Animal> { return s; }")]
    [InlineData("interface Sink<T> { put(value: T): void; }\nfunction narrow(s: Sink<Animal>): Sink<Dog> { return s; }")]
    [InlineData("class Base { constructor(a: Animal) { } }\nclass Derived extends Base { constructor(a: Animal) { super(a); } }\nconst make: typeof Base = Derived;")]
    [InlineData("function first<T extends Animal>(xs: T[]): T | undefined { return undefined; }\nconst d: Dog | undefined = first(dogs);")]
    [InlineData("interface Handler { handle: (a: Animal) => string; }\nconst h: Handler = { handle: (a: Animal): string => a.name };")]
    [InlineData("function pick(c: boolean): void { const all = c ? [new Dog()] : [new Animal()]; const one = c ? new Dog() : new Animal(); const n = c ? 1 : 2; }")]
    [InlineData("function either(c: boolean) { if (c) { return [new Dog()]; } return [new Animal()]; }")]
    [InlineData("function pick(c: boolean, more: Animal[]): void { const all = c ? dogs : dogs; const mixed = [new Dog(), new Animal()]; const copy = [...dogs, ...more]; }")]
    public void BothAccept(string source) => AssertAccepted(source);

    // Polymorphic `this` is exempt from ProfileAssignable and related as TypeScript relates it
    // (14, item 21): a subclass whose methods take or return `this` stays assignable to its base,
    // as an initializer, an argument, a return, through `implements` and `extends`, and with
    // `this` in a callback's parameter or in a parameter that also has other members.
    [Theory]
    [InlineData("class Builder { name: string = \"\"; setName(n: string): this { this.name = n; return this; } }\nclass Fancy extends Builder { color: string = \"\"; setColor(c: string): this { this.color = c; return this; } }\nconst b: Builder = new Fancy().setColor(\"red\").setName(\"x\");")] // a fluent subclass
    [InlineData("class Shape { same(other: this): boolean { return this === other; } }\nclass Circle extends Shape { r: number = 1; }\nconst s: Shape = new Circle();")] // a `this` parameter
    [InlineData("class Shape { same(other: this): boolean { return this === other; } }\nclass Circle extends Shape { r: number = 1; override same(other: this): boolean { return this.r === other.r; } }\nfunction draw(s: Shape): void { }\ndraw(new Circle());")] // an override taking `this`, as an argument
    [InlineData("class Shape { same(other: this): boolean { return this === other; } }\nclass Circle extends Shape { r: number = 1; }\nfunction make(): Shape { return new Circle(); }")] // a return
    [InlineData("class Node2 { each(f: (self: this) => void): this { f(this); return this; } }\nclass Leaf extends Node2 { size: number = 1; }\nconst n: Node2 = new Leaf();")] // `this` in a callback's parameter
    [InlineData("class Node2 { merge(other: this | null): this { return this; } }\nclass Leaf extends Node2 { size: number = 1; }\nconst n: Node2 = new Leaf();")] // `this` in a union
    [InlineData("interface Comparable { compareTo(other: this): number; }\nclass Version implements Comparable { major: number = 1; compareTo(other: this): number { return this.major - other.major; } }\nconst c: Comparable = new Version();")] // an interface's `this`
    public void PolymorphicThisRelatesAsTypeScriptRelatesIt(string source) => AssertAccepted(source);

    // With upstream's es5 lib: Array has members (the variance comparison falls back to them only
    // for the error), ReadonlyArray is declared, and Promise's `then` takes callbacks.
    [Fact]
    public void WithUpstreamsLibWritableArraysAreInvariant() =>
        AssertRefused("const animals: Animal[] = dogs;", "animals", nameof(ProfileRules.WritableArrays), upstreamLib: true);

    // A spread's elements, which need Array's number index signature to be typed (the profile's
    // library declares none, so a spread's elements are `any` there).
    [Fact]
    public void WithUpstreamsLibASpreadIsNotAConversion() =>
        CheckRelation(Check("""
            function both(rows: Dog[][], more: Animal[][]): void {
                const all = [...rows, ...more];
                type Source = typeof rows[number];
                type Destination = typeof all[number];
            }
            """, upstreamLib: true), ProfileRules.WritableArrays);

    [Theory]
    [InlineData("const view: readonly Animal[] = dogs;")]
    [InlineData("const views: ReadonlyArray<Dog> = dogs;\nconst wider: ReadonlyArray<Animal> = views;")]
    [InlineData("function widen(p: Promise<Dog>): Promise<Animal> { return p; }")]
    [InlineData("const a: Animal[] = [new Dog()];\nconst n: number = a.push(new Animal());")]
    public void WithUpstreamsLibBothAccept(string source) => AssertAccepted(source, upstreamLib: true);

    // The checker's own relations stay upstream's: after the profile check refuses `Dog[]` as
    // `Animal[]` and `Box<Dog>` as `Box<Animal>`, the assignable relation still relates them, and
    // the profile relation's variances are its own.
    [Fact]
    public void UpstreamsRelationIsUnchanged()
    {
        var program = Check("""
            interface Box<T> { get(): T; set(value: T): void; }
            type DogBox = Box<Dog>;
            type AnimalBox = Box<Animal>;
            type Dogs = Dog[];
            type Animals = Animal[];
            """);
        var c = program.Checker;
        Assert.Empty(Refusals(program));
        foreach (var (source, target) in new[] { ("DogBox", "AnimalBox"), ("Dogs", "Animals") })
        {
            var s = program.DeclaredTypeOf(source);
            var t = program.DeclaredTypeOf(target);
            Assert.False(c.IsTypeProfileAssignableTo(s, t), $"{source} as {target}");
            Assert.True(c.IsTypeAssignableTo(s, t), $"{source} as {target}, upstream");
            Assert.True(c.IsTypeProfileAssignableTo(s, s));
        }
        var box = program.DeclaredTypeOf("DogBox").Target()!;
        Assert.Equal(new[] { VarianceFlags.Covariant }, c.GetVariances(box));
        Assert.False(c.IsTypeProfileAssignableTo(program.DeclaredTypeOf("AnimalBox"), program.DeclaredTypeOf("DogBox")));
    }
}
