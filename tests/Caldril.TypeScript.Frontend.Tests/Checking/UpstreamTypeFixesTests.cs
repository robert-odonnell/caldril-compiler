using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Upstream checker fixes ported after the pinned revision (502a981), each named by its upstream
// commit in the header of the file it changes. Every program is checked against the profile's own
// library with the profile's options, as the compiler checks them, and the result asserted is
// upstream's after the fix.
public sealed class UpstreamTypeFixesTests
{
    private static (string Text, IReadOnlyList<CheckerDiagnostic> Errors) Check(string source)
    {
        var (_, _, errors) = CheckProgram(source);
        return (source, errors);
    }

    private static (Checker Checker, SourceFile File, IReadOnlyList<CheckerDiagnostic> Errors) CheckProgram(string source)
    {
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.False(diagnostics.HasErrors);
        var file = AstBuilder.Build("test.ts", source, tree);
        Binder.BindSourceFile(file);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile);
        return (checker, file, checker.GetDiagnostics(file));
    }

    // The type of each named variable or alias as upstream's .types baselines print it.
    private static void AssertTypes(string source, params (string Name, string Type)[] expected)
    {
        var (checker, file, errors) = CheckProgram(source);
        Assert.True(errors.Count == 0, "TypeScript refuses the program: " + Describe((source, errors)));
        foreach (var (name, type) in expected)
        {
            var declaration = Walk(file).First(n => n.Kind is Kind.VariableDeclaration or Kind.TypeAliasDeclaration && n.Name()?.Text == name);
            var t = declaration.Kind is Kind.TypeAliasDeclaration
                ? checker.GetDeclaredTypeOfSymbol(declaration.Symbol()!)
                : checker.GetTypeAtLocation(declaration.Name()!);
            Assert.Equal(type, checker.TypeToString(t, null, TypeFormatFlags.NoTruncation));
        }
    }

    private static IEnumerable<Node> Walk(Node node)
    {
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var descendant in Walk(child))
                yield return descendant;
        }
    }

    private static string Describe((string Text, IReadOnlyList<CheckerDiagnostic> Errors) program) =>
        string.Join("; ", program.Errors.Select(d => $"at '{program.Text[d.Pos..d.End].Trim()}' TS{d.Code}: {d.Flatten()}"));

    private static void AssertAccepted(string source)
    {
        var program = Check(source);
        Assert.True(program.Errors.Count == 0, "TypeScript refuses the program: " + Describe(program));
    }

    // Each refused declaration's name, in order, reported with TS2322.
    private static void AssertRefusedAt(string source, params string[] names)
    {
        var program = Check(source);
        Assert.True(program.Errors.Select(d => (d.Code, program.Text[d.Pos..d.End].Trim())).SequenceEqual(names.Select(n => (2322, n))), Describe(program));
    }

    // Upstream 298282deda (#65658): an enum member intersected with the plain literal of the same
    // value is the enum member, not never.
    [Fact]
    public void AnEnumMemberIntersectedWithItsLiteralIsTheMember() =>
        AssertAccepted("""
            enum Mode { Read = "read", Write = "write" }
            const m: Mode & "read" = Mode.Read;
            """);

    // Upstream's own test, enumLiteralIntersections.ts, with its two @ts-expect-error lines
    // asserted as the errors they expect.
    [Fact]
    public void EnumLiteralIntersections() =>
        AssertRefusedAt("""
            enum A {
                One = 1,
                Two = "2",
            }

            const a: "2" = A.Two;
            const b: 1 = A.One;

            type Extant1 = A.One & 1;
            type Extant2 = A.Two & "2";
            type ExtantAny1 = A & 1;
            type ExtantAny2 = A & "2";

            const numericMember: Extant1 = A.One;
            const stringMember: Extant2 = A.Two;
            const numericEnum: ExtantAny1 = A.One;
            const stringEnum: ExtantAny2 = A.Two;

            const literalFirst: "2" & A.Two = A.Two;
            const union: A & (0 | "2") = A.Two;
            const mismatch: A & (0 | "2") = A.One;
            const plainString: ExtantAny2 = "2";
            """, "mismatch", "plainString");

    // Upstream eebb8dc407 (#63905): a mapped type over `keyof T` stays homomorphic where an earlier
    // `keyof T extends ...` check makes its constraint a substitution type, so it distributes over
    // a union T.
    [Fact]
    public void AMappedTypeAfterAKeyofCheckDistributesOverAUnion() =>
        AssertAccepted("""
            interface P { kind: "p"; a: number }
            interface Q { kind: "q"; c: boolean }
            type Boxed<T> = keyof T extends string ? { [K in keyof T]: [T[K]] } : never;
            const y: Boxed<P | Q> = { kind: ["p"], a: [1] };
            """);

    // Upstream's own test, mappedTypeNotMistakenlyHomomorphic2.ts, with its .types baseline. The
    [Fact]
    public void MappedTypeNotMistakenlyHomomorphic2() =>
        AssertTypes("""
            type KeyMap<T> = keyof T extends PropertyKey ? { [K in keyof T]: K } : never;
            type X = KeyMap<number>;

            type U = { a?: number; b: string } | { b: string; readonly c: boolean };
            type MapStringOnly<T> = keyof T extends string ? { [K in keyof T]: [T[K]] } : never;
            type Y = MapStringOnly<U>;
            """,
            ("X", "number"),
            ("Y", "{ a?: [number | undefined] | undefined; b: [string]; } | { b: [string]; readonly c: [boolean]; }"));

    // Upstream's own test, mappedTypeHomomorphismWithPriorKeyofTChecks1.ts, with its .types
    // baseline: the first form distributes, the two whose mapped type is not over `keyof T` do not.
    [Fact]
    public void MappedTypeHomomorphismWithPriorKeyofTChecks1() =>
        AssertTypes("""
            type SharedUnionFieldsDeep1<T> = [T] extends [unknown[]]
              ? 1 extends T["length"]
                ? [T[0]]
                : T
              : keyof T extends infer CommonKeys
              ? ([CommonKeys] extends [never] ? true : false) extends false
                ? {
                    [Key in keyof T]: SharedUnionFieldsDeep1<T[Key]>;
                  }
                : {}
              : T;

            declare const actual1: SharedUnionFieldsDeep1<
              { tuple: [number] } | { tuple: [number, string] }
            >;

            type SharedUnionFieldsDeep2<T> = [T] extends [unknown[]]
              ? 1 extends T["length"]
                ? [T[0]]
                : T
              : keyof T extends infer CommonKeys
              ? ([CommonKeys] extends [never] ? true : false) extends false
                ? keyof T extends infer Keys extends PropertyKey
                  ? {
                      [Key in Keys]: SharedUnionFieldsDeep2<T[Key & keyof T]>;
                    }
                  : never
                : {}
              : T;

            declare const actual2: SharedUnionFieldsDeep2<
              { tuple: [number] } | { tuple: [number, string] }
            >;

            type SharedUnionFieldsDeepMappedType3<T, K extends keyof T = keyof T> = {
              [Key in K]: SharedUnionFieldsDeep3<T[Key]>;
            } & unknown;

            type SharedUnionFieldsDeep3<T> = [T] extends [unknown[]]
              ? 1 extends T["length"]
                ? [T[0]]
                : T
              : keyof T extends infer CommonKeys
              ? ([CommonKeys] extends [never] ? true : false) extends false
                ? SharedUnionFieldsDeepMappedType3<T>
                : {}
              : T;

            declare const actual3: SharedUnionFieldsDeep3<
              { tuple: [number] } | { tuple: [number, string] }
            >;
            """,
            ("actual1", "{ tuple: [number]; } | { tuple: [number, string]; }"),
            ("actual2", "{ tuple: [number]; }"),
            ("actual3", "{ tuple: [number]; }"));

    // Each error as upstream's .errors.txt baselines print it: position, code and message chain.
    private static List<string> Errors(string source)
    {
        var (_, _, errors) = CheckProgram(source);
        return [.. errors.Select(static d =>
        {
            var (line, character) = ErrorRanges.GetLineAndCharacterOfPosition(d.File!, d.Pos);
            return $"({line + 1},{character + 1}): TS{d.Code}: {d.Flatten()}";
        })];
    }

    // Upstream 7fd47c1447 (#65777): relating a generic source signature to a generic target keeps
    // the target's own type parameters, instead of the canonical signature that replaced each
    // unconstrained one with its original. The original could be the type parameter a nested
    // signature's return captures, so a mismatch was accepted. Upstream's own test,
    // genericSignatureTypeParameterCapture.ts, with its baseline's three errors.
    [Fact]
    public void GenericSignatureTypeParameterCapture() =>
        Assert.Equal(
            [
                """
                (12,11): TS2322: Type 'X<string>' is not assignable to type 'Y<string>'.
                  The types returned by 'h(...)' are incompatible between these types.
                    Type '[X<M>, string]' is not assignable to type '[Y<M>, string | M]'.
                      Type at position 0 in source is not compatible with type at position 0 in target.
                        Type 'X<M>' is not assignable to type 'Y<M>'.
                          The types returned by 'h(...)' are incompatible between these types.
                            Type '[X<M>, M]' is not assignable to type '[Y<M>, string | M]'.
                              Type at position 1 in source is not compatible with type at position 1 in target.
                                Type 'M' is not assignable to type 'string | M'.
                """,
                """
                (30,11): TS2322: Type 'SourceOuter<0>' is not assignable to type 'TargetOuter<0>'.
                  The types returned by 'outer(...).inner(...)' are incompatible between these types.
                    Type 'T' is not assignable to type 'T'. Two different types with this name exist, but they are unrelated.
                      'T' could be instantiated with an arbitrary type which could be unrelated to 'T'.
                """,
                """
                (54,11): TS2322: Type 'SourceOuter<0>' is not assignable to type 'TargetOuter<0>'.
                  The types returned by 'outer(...).middle(...).inner(...)' are incompatible between these types.
                    Type 'Bound' is not assignable to type 'T'.
                      'T' could be instantiated with an arbitrary type which could be unrelated to 'Bound'.
                """,
            ],
            Errors("""
                // Relating generic signatures must keep the type parameters of different signatures distinct.

                namespace returnsOuter {
                    // The h of X<M> returns the M of the enclosing h.
                    interface X<T> {
                        h<M>(a: M, b: T): [X<M>, T];
                    }
                    interface Y<T> {
                        h<M>(a: M, b: T): [Y<M>, M | string];
                    }
                    declare let x: X<string>;
                    const y: Y<string> = x; // Error
                }

                namespace sourceReturnsOuter {
                    // The source's inner returns the T of outer, the target's inner returns its own T.
                    interface SourceOuter<Tag> {
                        outer<T>(value: T, tag: Tag): SourceInner<T, Tag>;
                    }
                    interface TargetOuter<Tag> {
                        outer<T>(value: T, tag: Tag): TargetInner<T, Tag>;
                    }
                    interface SourceInner<A, Tag> {
                        inner<T>(value: T, tag: Tag): A;
                    }
                    interface TargetInner<A, Tag> {
                        inner<T>(value: T, tag: Tag): T;
                    }
                    declare let source: SourceOuter<0>;
                    const target: TargetOuter<0> = source; // Error
                }

                namespace boundByOuter {
                    // Bound is constrained to the T of outer, and the source's inner returns Bound.
                    interface SourceOuter<Tag> {
                        outer<T>(value: T, tag: Tag): SourceMiddle<T, Tag>;
                    }
                    interface TargetOuter<Tag> {
                        outer<T>(value: T, tag: Tag): TargetMiddle<T, Tag>;
                    }
                    interface SourceMiddle<A, Tag> {
                        middle<Bound extends A>(value: Bound, tag: Tag): SourceInner<Bound, Tag>;
                    }
                    interface TargetMiddle<A, Tag> {
                        middle<Bound extends A>(value: Bound, tag: Tag): TargetInner<Bound, Tag>;
                    }
                    interface SourceInner<A, Tag> {
                        inner<T>(value: T, captured: A, tag: Tag): A;
                    }
                    interface TargetInner<A, Tag> {
                        inner<T>(value: T, captured: A, tag: Tag): T;
                    }
                    declare let source: SourceOuter<0>;
                    const target: TargetOuter<0> = source; // Error
                }

                namespace boundBySibling {
                    // B is constrained to A in both signatures.
                    interface Source<K> {
                        backward<A, B extends A>(value: A, sub: B, key: K): B;
                    }
                    interface Target<K> {
                        backward<A, B extends A>(value: A, sub: B, key: K): A;
                    }
                    declare let source: Source<0>;
                    const target: Target<0> = source;
                }
                """));

    // Upstream 091247c9f5 (#65555): the base constraint walk stops at a repeated recursion identity
    // only where the type's ID is not lower than the frame's, so walking down a 10-level indexed
    // access chain into its object types, which share T's identity, still finds Box. Upstream
    // reported a false TS2339 on `x.b` and `y.b` when f was checked first. Upstream's own test,
    // deepIndexedAccessChainConstraint.ts, which its baselines check without errors.
    [Fact]
    public void DeepIndexedAccessChainConstraint() =>
        AssertAccepted("""
            // Resolving the base constraint of a 10-level indexed access chain steps
            // through nested object types that share the type parameter's recursion
            // identity. Checking f resolves typeof victim while T's base constraint is
            // uncached; in both victim and lone, base constraints resolve to Box (65508).

            interface Box { a: Box; b: string }

            const f: typeof victim = <U extends Box>(x: U, y: { b: string }) => x.b;

            function victim<T extends Box>(
                x: T,
                y: T["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]
            ): string {
                return x.b + y.b;
            }

            function lone<U extends Box>(y: U["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]["a"]): string {
                return y.b;
            }
            """);
}
