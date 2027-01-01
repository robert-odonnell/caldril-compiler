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

// The ported relater (Checking/Relater.cs, Relater.Worker.cs): variances, discriminants, weak
// types, excess properties, private members, and the error chains checkTypeRelatedTo reports,
// with upstream's codes and messages. The sources are written here; the lib is upstream's
// lib.d.ts, read in place.
public sealed class RelaterTests
{
    private sealed class Program(Checker checker, SourceFile file)
    {
        public Checker Checker { get; } = checker;

        public SourceFile File { get; } = file;

        public Node Declaration(string name) =>
            Walk(File).First(n => n.Kind is Kind.VariableDeclaration or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.ClassDeclaration && n.Name()?.Text == name);

        public CheckerType TypeOf(string name) => Checker.GetTypeAtLocation(Declaration(name).Name()!);

        public CheckerType DeclaredTypeOf(string name) => Checker.GetDeclaredTypeOfSymbol(Declaration(name).Symbol()!);

        public Node Initializer(string name) => Declaration(name).Initializer()!;

        public Node Identifier(string text) => Walk(File).Last(n => n.Kind == Kind.Identifier && n.Text == text);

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

    private static Program Check(string source)
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.False(diagnostics.HasErrors);
        var file = AstBuilder.Build("test.ts", source, tree);
        Binder.BindSourceFile(file);
        var libs = UpstreamLibs.Load("es5", null);
        var files = libs.Where(static lib => lib.File is not null).Select(static lib => lib.File!).Append(file).ToList();
        var checker = new Checker(files, new CompilerOptions { Strict = true });
        return new Program(checker, file);
    }

    // A program checked with the profile's library and options, for the profile programs of the
    // upstream fixes ported after the pin; it needs no upstream checkout.
    private static Program CheckWithProfileLibrary(string source)
    {
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var parsed = ParsedSources.Parse([new("test.ts", source)], diagnostics);
        Assert.False(diagnostics.HasErrors);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile);
        new CheckedProgram(checker, parsed.Files).Complete();
        return new Program(checker, file);
    }

    private static string Flatten(CheckerDiagnostic diagnostic, int indent = 0)
    {
        var text = new string(' ', indent * 2) + "TS" + diagnostic.Code + ": " + diagnostic.Message;
        foreach (var next in diagnostic.MessageChain ?? [])
            text += "\n" + Flatten(next, indent + 1);
        return text;
    }

    // The program's diagnostics, each as its code, the source text it spans and its flattened message.
    private static List<string> Errors(Program p) =>
        [.. p.Checker.GetDiagnostics(p.File).Select(d => $"TS{d.Code} {p.File.SourceText[d.Pos..d.End]}: {d.Flatten()}")];

    [Fact]
    public void VariancesAreMeasuredWithMarkerTypes()
    {
        var p = Check("""
            interface Reader<T> { read(): T }
            interface Writer<T> { write: (value: T) => void }
            interface Both<T> { map: (value: T) => T }
            interface Unused<T> { size: number }
            interface Annotated<in out T> { size: number }
            """);
        var c = p.Checker;
        Assert.Equal([VarianceFlags.Covariant], c.GetVariances(p.DeclaredTypeOf("Reader")));
        Assert.Equal([VarianceFlags.Contravariant], c.GetVariances(p.DeclaredTypeOf("Writer")));
        Assert.Equal([VarianceFlags.Invariant], c.GetVariances(p.DeclaredTypeOf("Both")));
        Assert.Equal([VarianceFlags.Independent], c.GetVariances(p.DeclaredTypeOf("Unused")));
        Assert.Equal([VarianceFlags.Invariant], c.GetVariances(p.DeclaredTypeOf("Annotated")));
    }

    [Fact]
    public void TypeArgumentsAreRelatedByVariance()
    {
        var p = Check("""
            interface Writer<T> { write: (value: T) => void }
            declare let narrow: Writer<string>;
            declare let wide: Writer<string | number>;
            """);
        var c = p.Checker;
        Assert.True(c.IsTypeAssignableTo(p.TypeOf("wide"), p.TypeOf("narrow")));
        Assert.False(c.IsTypeAssignableTo(p.TypeOf("narrow"), p.TypeOf("wide")));
    }

    [Fact]
    public void AnObjectIsRelatedToADiscriminatedUnionByItsDiscriminants()
    {
        var p = Check("""
            type Shape = { kind: "circle"; radius: number } | { kind: "square"; side: number };
            declare let either: { kind: "circle" | "square"; radius: number; side: number };
            declare let neither: { kind: "circle" | "square"; radius: number };
            declare let shape: Shape;
            """);
        var c = p.Checker;
        Assert.True(c.IsTypeAssignableTo(p.TypeOf("either"), p.TypeOf("shape")));
        Assert.False(c.IsTypeAssignableTo(p.TypeOf("neither"), p.TypeOf("shape")));
    }

    [Fact]
    public void ALargeUnionGetsAKeyProperty()
    {
        var members = string.Join(" | ", Enumerable.Range(0, 12).Select(static i => $"{{ tag: \"t{i}\"; value{i}: number }}"));
        var p = Check($$"""
            type Tagged = {{members}};
            declare let t: Tagged;
            """);
        var c = p.Checker;
        var union = p.TypeOf("t");
        Assert.Equal("tag", c.GetKeyPropertyName(union));
        var member = c.GetConstituentTypeForKeyType(union, c.GetStringLiteralType("t7"));
        Assert.NotNull(member);
        Assert.Equal("{ tag: \"t7\"; value7: number; }", c.TypeToString(member));
        Assert.Null(c.GetConstituentTypeForKeyType(union, c.GetStringLiteralType("t99")));
    }

    [Fact]
    public void AnObjectLiteralDiscriminatesItsContextualType()
    {
        var p = Check("""
            type Handler = { kind: "num"; run: (value: number) => void } | { kind: "str"; run: (value: string) => void };
            const handler: Handler = { kind: "str", run: arg => {} };
            """);
        Assert.Equal("string", p.Checker.TypeToString(p.Checker.GetTypeAtLocation(p.Identifier("arg"))));
    }

    [Fact]
    public void AMissingPropertyIsReportedWithWhereItIsDeclared()
    {
        var p = Check("""
            interface Point { x: number; y: number }
            const corner = { x: 0 };
            declare let point: Point;
            """);
        // (Not `origin`: lib.dom.d.ts declares a global `origin`, and with the statement checks a
        // script-level `const origin` is reported as a redeclaration, TS2451, as upstream does.)
        var c = p.Checker;
        var errorNode = p.Initializer("corner");
        Assert.False(c.CheckTypeAssignableTo(p.TypeOf("corner"), p.TypeOf("point"), errorNode, null));
        var diagnostic = Assert.Single(c.Diagnostics);
        Assert.Equal("TS2741: Property 'y' is missing in type '{ x: number; }' but required in type 'Point'.", Flatten(diagnostic));
        var related = Assert.Single(diagnostic.RelatedInformation ?? []);
        Assert.Equal("'y' is declared here.", related.Message);
        Assert.Equal(2728, related.Code);
    }

    [Fact]
    public void AnExcessPropertyIsReportedOnTheProperty()
    {
        var p = Check("""
            interface Point { x: number; y: number }
            declare let point: Point;
            const literal = { x: 0, y: 1, z: 2 };
            """);
        var c = p.Checker;
        var literal = p.Initializer("literal");
        var fresh = c.CheckExpression(literal);
        Assert.False(c.CheckTypeAssignableTo(fresh, p.TypeOf("point"), literal, null));
        var diagnostic = Assert.Single(c.Diagnostics);
        Assert.Equal("TS2353: Object literal may only specify known properties, and 'z' does not exist in type 'Point'.", Flatten(diagnostic));
        Assert.Equal("z", diagnostic.Node!.Text);
    }

    [Fact]
    public void NestedPropertyIncompatibilitiesAreJoinedIntoADottedName()
    {
        var p = Check("""
            declare let source: { outer: { inner: string } };
            declare let target: { outer: { inner: number } };
            """);
        var c = p.Checker;
        Assert.False(c.CheckTypeAssignableTo(p.TypeOf("source"), p.TypeOf("target"), p.Declaration("source"), null));
        var diagnostic = Assert.Single(c.Diagnostics);
        Assert.Equal("""
            TS2322: Type '{ outer: { inner: string; }; }' is not assignable to type '{ outer: { inner: number; }; }'.
              TS2200: The types of 'outer.inner' are incompatible between these types.
                TS2322: Type 'string' is not assignable to type 'number'.
            """.ReplaceLineEndings("\n"), Flatten(diagnostic));
    }

    [Fact]
    public void AWeakTypeNeedsACommonProperty()
    {
        var p = Check("""
            interface Options { verbose?: boolean; depth?: number }
            declare let unrelated: { colour: string };
            declare let options: Options;
            """);
        var c = p.Checker;
        Assert.False(c.IsTypeAssignableTo(p.TypeOf("unrelated"), p.TypeOf("options")));
        Assert.False(c.CheckTypeAssignableTo(p.TypeOf("unrelated"), p.TypeOf("options"), p.Declaration("unrelated"), null));
        Assert.Equal("TS2559: Type '{ colour: string; }' has no properties in common with type 'Options'.", Flatten(Assert.Single(c.Diagnostics)));
    }

    [Fact]
    public void PrivatePropertiesAreRelatedByTheirOrigin()
    {
        var p = Check("""
            class First { private secret = 1; }
            class Second { private secret = 1; }
            declare let first: First;
            declare let second: Second;
            declare let again: First;
            """);
        var c = p.Checker;
        Assert.True(c.IsTypeAssignableTo(p.TypeOf("again"), p.TypeOf("first")));
        Assert.False(c.CheckTypeAssignableTo(p.TypeOf("second"), p.TypeOf("first"), p.Declaration("second"), null));
        Assert.Equal("""
            TS2322: Type 'Second' is not assignable to type 'First'.
              TS2442: Types have separate declarations of a private property 'secret'.
            """.ReplaceLineEndings("\n"), Flatten(Assert.Single(c.Diagnostics)));
    }

    [Fact]
    public void ASignatureReturnIncompatibilityIsReportedForTheMethod()
    {
        var p = Check("""
            declare let source: { make(): string };
            declare let target: { make(): number };
            """);
        var c = p.Checker;
        Assert.False(c.CheckTypeAssignableTo(p.TypeOf("source"), p.TypeOf("target"), p.Declaration("source"), null));
        Assert.Equal("""
            TS2322: Type '{ make(): string; }' is not assignable to type '{ make(): number; }'.
              TS2201: The types returned by 'make()' are incompatible between these types.
                TS2322: Type 'string' is not assignable to type 'number'.
            """.ReplaceLineEndings("\n"), Flatten(Assert.Single(c.Diagnostics)));
    }

    // Upstream 96ed74dfd2 (#65754): a cached relation between generic type references is keyed by
    // their type arguments, and a type argument that is neither a type parameter nor free of type
    // variables (T | null) is written out in full, so Pair<U, E> to Pair<T | null, E> no longer
    // finds the cached result of Pair<T, E> to Pair<T | null, E>.
    [Fact]
    public void ACachedGenericReferenceRelationIsKeyedByEveryTypeArgument()
    {
        var p = CheckWithProfileLibrary("""
            interface Pair<A, B> { readonly a: A; readonly b: B; }
            function f<T, U, E>(l: Pair<T, E>, r: Pair<U, E>): T | null {
              const ok: Pair<T | null, E> = l; const bad: Pair<T | null, E> = r; return bad.a; }
            """);
        var error = Assert.Single(Errors(p));
        Assert.StartsWith("TS2322 bad: Type 'Pair<U, E>' is not assignable to type 'Pair<T | null, E>'.", error);
    }

    // Upstream's own case for the same change (tests/cases/compiler/canonicalTypeReferences.ts).
    [Fact]
    public void CanonicalTypeReferences()
    {
        var p = CheckWithProfileLibrary("""
            interface Pair<A, B> {
              readonly a: A;
              readonly b: B;
            }
            function f<T, U, E>(left: Pair<T, E>, right: Pair<U, E>): T | null {
              const ok: Pair<T | null, E> = left;
              const bad: Pair<T | null, E> = right; // Error
              return bad.a;
            }
            const n: number | null = f<number, string, boolean>(
              { a: 1, b: true },
              { a: "not a number", b: true }
            );
            if (n !== null) {
              n.toFixed();
            }
            function g<T, U, E>(
              left: Pair<T, E>,
              right: Pair<U, E>,
              pick: { (p: Pair<T | null, E>): 1; (p: unknown): 2 },
            ): void {
              const two: 2 = pick(right);
              const one: 1 = pick(left);
            }
            interface Box<A> {
              readonly a: A;
            }
            function f2<T, U extends T, V>(u: Box<U>, v: Box<V>) {
              const ok: Box<T> = u;
              const bad: Box<V> = u; // Error
            }
            interface Coll<K, V> {
              group(f: (key: K) => unknown): Flipped<unknown, Coll<K, V>>;
            }
            interface Flipped<K, V> extends Coll<K, V> {
              flip: Flipped<V, K>;
            }
            declare let a: Flipped<"x", string>;
            let b: Flipped<"x", "y"> = a;
            """);
        Assert.Equal(
            [
                "TS2322 bad: Type 'Pair<U, E>' is not assignable to type 'Pair<T | null, E>'.\n  Type 'U' is not assignable to type 'T | null'.",
                "TS2322 bad: Type 'Box<U>' is not assignable to type 'Box<V>'.\n  Type 'U' is not assignable to type 'V'.\n    'V' could be instantiated with an arbitrary type which could be unrelated to 'U'.",
            ],
            Errors(p));
    }

    // Upstream ce2c30e3a5 (#65914): a union's key property map keys an enum literal by its value's
    // plain literal, so Code.One and 1 share a key, the key is a duplicate, and `kind === 1` narrows
    // to both members rather than to Code.One's alone.
    [Fact]
    public void AnEnumLiteralAndALiteralOfTheSameValueShareADiscriminantKey()
    {
        var p = CheckWithProfileLibrary("""
            enum Code { One = 1, Two }
            type Other = {kind:2}|{kind:3}|{kind:4}|{kind:5}|{kind:6}|{kind:7}|{kind:8}|{kind:9};
            type Ev = { kind: Code.One; tag: "enum" } | { kind: 1; tag: "number" } | Other;
            function read(e: Ev): string { if (e.kind === 1) { const t: "number" = e.tag; return t; } return ""; }
            """);
        Assert.Equal(
            ["TS2322 t: Type '\"enum\" | \"number\"' is not assignable to type '\"number\"'.\n  Type '\"enum\"' is not assignable to type '\"number\"'."],
            Errors(p));
    }

    // Upstream's own case for the same change (tests/cases/compiler/duplicateDiscriminantValues.ts).
    [Fact]
    public void DuplicateDiscriminantValues()
    {
        var p = CheckWithProfileLibrary("""
            enum Code {
                One = 1,
                Two,
            }
            type Other =
                | { kind: 2; }
                | { kind: 3; }
                | { kind: 4; }
                | { kind: 5; }
                | { kind: 6; }
                | { kind: 7; }
                | { kind: 8; }
                | { kind: 9; }
                ;
            type EventData = { kind: Code.One; "tag": "enum"; } | { kind: 1; "tag": "number"; } | Other;
            function readTag(event: EventData) {
                if (event["kind"] === 1) {
                    const tag: "number" = event.tag;  // Error
                }
            }
            """);
        Assert.Equal(
            ["TS2322 tag: Type '\"enum\" | \"number\"' is not assignable to type '\"number\"'.\n  Type '\"enum\"' is not assignable to type '\"number\"'."],
            Errors(p));
    }
}
