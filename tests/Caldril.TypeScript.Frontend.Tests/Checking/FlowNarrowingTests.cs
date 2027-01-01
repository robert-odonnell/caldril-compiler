using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// The ported control-flow analysis (Checker.Flow.cs, Checker.Narrowing.cs) on small programs,
// independent of the upstream checkout: the type of a reference after each kind of guard, the
// evolving array and auto types, definite assignment and the reachability that decides inferred
// return types. Each program declares the few global interfaces the checker needs, as upstream's
// noLib tests do; the expected types are upstream's.
public sealed class FlowNarrowingTests
{
    private const string Globals = """
        interface Array<T> { length: number; push(...items: T[]): number; [n: number]: T; }
        interface Boolean { }
        interface Function { }
        interface CallableFunction extends Function { }
        interface NewableFunction extends Function { }
        interface IArguments { }
        interface Number { toFixed(): string; }
        interface Object { }
        interface RegExp { }
        interface String { length: number; }

        """;

    private static (Checker Checker, SourceFile File) Check(string source, CompilerOptions? options = null)
    {
        var text = Globals + source;
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Freeze().Items.Select(static d => d.Message)));
        var file = AstBuilder.Build("flow.ts", text, tree!);
        Binder.BindSourceFile(file);
        var checker = new Checker([file], options ?? new CompilerOptions { Strict = true });
        return (checker, file);
    }

    // The type of the occurrence-th (0-based) identifier with this name, counted from the start
    // of the program (the globals have none of the names used here).
    private static string TypeOf(string source, string name, int occurrence, CompilerOptions? options = null)
    {
        var (checker, file) = Check(source, options);
        var node = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.Identifier && n.Text == name).ElementAt(occurrence);
        return checker.TypeToString(checker.GetTypeAtLocation(node));
    }

    [Fact]
    public void SharedBranchResultsStayLocalToTheReference()
    {
        var branches = string.Concat(Enumerable.Repeat("if (b) {}\n", 120));
        var (checker, file) = Check("declare let b: boolean, x: string | number, y: string | number; " +
            "if (typeof x === 'string' && typeof y === 'number') { " + branches + "x; y; }");
        var uses = SymbolLocator.Preorder(file).Where(n => n.Kind == Kind.Identifier && n.Text is "x" or "y")
            .TakeLast(2).ToArray();
        foreach (var use in uses.Reverse().Concat(uses))
            Assert.Equal(use.Text == "x" ? "string" : "number", checker.TypeToString(checker.GetTypeAtLocation(use)));
    }

    [Fact]
    public void TypeofNarrowsBothBranches()
    {
        const string source = "declare const x: string | number;\nif (typeof x === \"string\") { x; } else { x; }";
        Assert.Equal("string", TypeOf(source, "x", 2));
        Assert.Equal("number", TypeOf(source, "x", 3));
    }

    // spec: CMP-HIL-005(1). A missing key can supply a default in Caldril.
    // Preserve the TypeScript answer for ordinary analysis.
    [Theory]
    [InlineData(false, "never")]
    [InlineData(true, "undefined")]
    public void AGuardCanSelectAMissingEntryDuringCompilation(bool compiling, string expected)
    {
        const string source = "declare const r: { [key: string]: number }; if (r['a'] === undefined) { const n = r['a'] ?? 5; }";
        var (checker, file) = Check(source);
        checker.ChecksMissingEntries = compiling;
        var read = SymbolLocator.Preorder(file).Last(n => n.Kind == Kind.ElementAccessExpression);
        Assert.Equal(expected, checker.TypeToString(checker.GetTypeAtLocation(read)));
    }

    [Fact]
    public void TruthinessRemovesUndefinedAndNull()
    {
        const string source = "declare const x: string | undefined | null;\nif (x) { x; } else { x; }";
        Assert.Equal("string", TypeOf(source, "x", 2));
        Assert.Equal("string | null | undefined", TypeOf(source, "x", 3));
    }

    [Fact]
    public void EqualityWithALiteralNarrowsToIt()
    {
        const string source = "declare const x: \"a\" | \"b\" | 1;\nif (x === \"a\") { x; } else { x; }";
        Assert.Equal("\"a\"", TypeOf(source, "x", 2));
        Assert.Equal("\"b\" | 1", TypeOf(source, "x", 3));
    }

    [Fact]
    public void ADiscriminantPropertyNarrowsTheUnion()
    {
        const string source = "type A = { kind: \"a\"; a: number } | { kind: \"b\"; b: string };\ndeclare const v: A;\nif (v.kind === \"a\") { v; } else { v; }";
        Assert.Equal("{ kind: \"a\"; a: number; }", TypeOf(source, "v", 2));
        Assert.Equal("{ kind: \"b\"; b: string; }", TypeOf(source, "v", 3));
    }

    [Fact]
    public void InstanceofNarrowsToTheClass()
    {
        const string source = "class C { c = 1; }\nclass D { d = 1; }\ndeclare const x: C | D;\nif (x instanceof C) { x; } else { x; }";
        Assert.Equal("C", TypeOf(source, "x", 2));
        Assert.Equal("D", TypeOf(source, "x", 3));
    }

    [Fact]
    public void InNarrowsByPropertyPresence()
    {
        const string source = "declare const x: { a: number } | { b: string };\nif (\"a\" in x) { x; } else { x; }";
        Assert.Equal("{ a: number; }", TypeOf(source, "x", 2));
        Assert.Equal("{ b: string; }", TypeOf(source, "x", 3));
    }

    [Fact]
    public void ATypePredicateNarrowsItsArgument()
    {
        const string source = "declare function isString(v: unknown): v is string;\ndeclare const u: string | number;\nif (isString(u)) { u; } else { u; }";
        Assert.Equal("string", TypeOf(source, "u", 2));
        Assert.Equal("number", TypeOf(source, "u", 3));
    }

    [Fact]
    public void AnAssertionCallNarrowsWhatFollows()
    {
        const string source = "declare function assert(value: unknown): asserts value;\ndeclare const x: string | null;\nassert(x);\nx;";
        Assert.Equal("string", TypeOf(source, "x", 2));
    }

    [Fact]
    public void AnOptionalChainNarrowsItsRoot()
    {
        const string source = "declare const o: { a: { b: number } } | undefined;\nif (o?.a) { o; } else { o; }";
        Assert.Equal("{ a: { b: number; }; }", TypeOf(source, "o", 2));
        Assert.Equal("{ a: { b: number; }; } | undefined", TypeOf(source, "o", 3));
    }

    [Fact]
    public void ASwitchNarrowsEachClauseAndTheDefault()
    {
        const string source = "declare const k: \"a\" | \"b\" | \"c\";\nswitch (k) { case \"a\": k; break; default: k; }";
        Assert.Equal("\"a\"", TypeOf(source, "k", 2));
        Assert.Equal("\"b\" | \"c\"", TypeOf(source, "k", 3));
    }

    [Fact]
    public void AnExhaustiveSwitchMakesTheEndOfTheFunctionUnreachable()
    {
        Assert.Equal("(k: \"a\" | \"b\") => 1 | 2", TypeOf("function f(k: \"a\" | \"b\") { switch (k) { case \"a\": return 1; case \"b\": return 2; } }", "f", 0));
        Assert.Equal("(k: \"a\" | \"b\" | \"c\") => 1 | 2 | undefined", TypeOf("function f(k: \"a\" | \"b\" | \"c\") { switch (k) { case \"a\": return 1; case \"b\": return 2; } }", "f", 0));
    }

    [Fact]
    public void ACallToANeverReturningFunctionEndsThePath()
    {
        const string source = "declare function fail(): never;\nfunction f(b: boolean) { if (b) { return 1; } fail(); }";
        Assert.Equal("(b: boolean) => number", TypeOf(source, "f", 0));
    }

    [Fact]
    public void AnEmptyArrayEvolvesWithItsPushes()
    {
        const string source = "let a = [];\na.push(1);\na.push(\"x\");\na;";
        Assert.Equal("(string | number)[]", TypeOf(source, "a", 3));
    }

    [Fact]
    public void AnAutoTypedVariableTakesItsAssignedTypes()
    {
        const string source = "let x;\nx = 1;\nx;\nx = \"s\";\nx;";
        Assert.Equal("number", TypeOf(source, "x", 2));
        Assert.Equal("string", TypeOf(source, "x", 4));
    }

    [Fact]
    public void AnAssignmentReducesTheDeclaredUnion()
    {
        const string source = "let x: string | number | boolean = 1;\nx;\nx = \"s\";\nx;";
        Assert.Equal("number", TypeOf(source, "x", 1));
        Assert.Equal("string", TypeOf(source, "x", 3));
    }

    [Fact]
    public void ALoopJoinsTheTypesOfItsBackEdges()
    {
        const string source = "declare const c: boolean;\nlet x: string | number = 1;\nwhile (c) { x; x = \"s\"; }\nx;";
        Assert.Equal("string | number", TypeOf(source, "x", 1));
        Assert.Equal("string | number", TypeOf(source, "x", 3));
    }

    [Fact]
    public void AnAliasedConditionNarrowsTheReference()
    {
        const string source = "declare const x: string | number;\nconst isString = typeof x === \"string\";\nif (isString) { x; }";
        Assert.Equal("string", TypeOf(source, "x", 2));
    }

    [Fact]
    public void ADestructuredDiscriminantNarrowsItsSiblings()
    {
        const string source = "type Action = { kind: \"A\"; payload: number } | { kind: \"B\"; payload: string };\nfunction f({ kind, payload }: Action) { if (kind === \"A\") { payload; } }";
        Assert.Equal("number", TypeOf(source, "payload", 3));
    }

    [Fact]
    public void AnUnannotatedPropertyTakesItsTypeFromTheConstructor()
    {
        const string source = "class C { x; constructor() { this.x = 1; } }\ndeclare const c: C;\nc.x;";
        Assert.Equal("number", TypeOf(source, "x", 2));
    }

    [Fact]
    public void AFunctionReturningATypeofTestInfersATypePredicate()
    {
        const string source = "const isString = (v: string | number) => typeof v === \"string\";";
        Assert.Equal("(v: string | number) => v is string", TypeOf(source, "isString", 0));
    }

    [Fact]
    public void AClosureSeesTheNarrowedTypeOfAConstAfterItsLastAssignment()
    {
        const string source = "declare const x: string | number;\nif (typeof x === \"string\") { const f = () => x; f; }";
        Assert.Equal("() => string", TypeOf(source, "f", 1));
    }

    [Fact]
    public void AFlowGraphDeeperThanTheLimitDisablesTheAnalysis()
    {
        // As upstream's largeControlFlowGraph.ts: each `data[0] = 0` is an array mutation the walk
        // recurses through, so the last reference is 2,100 deep. The limit is 2,000.
        var source = "const data = [];\n" + string.Concat(Enumerable.Repeat("data[0] = 0;\n", 2100)) + "data;";
        var (checker, file) = Check(source);
        var last = SymbolLocator.Preorder(file).Last(n => n.Kind == Kind.Identifier && n.Text == "data");
        Assert.True(checker.IsErrorTypeOf(checker.GetTypeAtLocation(last)));
        Assert.Contains(checker.Diagnostics, static d => d.Code == 2563);
    }

    [Fact]
    public void AnAssignmentInACaseClauseJoinsWithTheBypassOfTheSwitch()
    {
        // As upstream's exhaustiveSwitchStatements1.ts, with the union written out: the printer does
        // not yet print a union whose origin is `keyof O` (it prints any).
        const string source = "type K = \"a\" | \"b\" | \"c\";\nfunction ff(k: K) { switch (k) { case \"c\": k = \"a\"; } k; }";
        Assert.Equal("\"a\" | \"b\"", TypeOf(source, "k", 3));
    }

    [Fact]
    public void AVariableUsedBeforeItIsAssignedKeepsItsDeclaredType()
    {
        const string source = "let x: string;\nx;";
        Assert.Equal("string", TypeOf(source, "x", 1));
    }

    // A left operand of ?? that is falsy but not nullish makes the whole condition falsy without
    // running the right one. TypeScript follows that path from its change #65409 on. Until the pin has it, the
    // program is checked and compiled with TypeScript's narrowing (Profile/SkippedOperands.cs; SkippedOperandTests).
    [Fact]
    public void AFailedNullishCoalescingNarrowsItsLeftOperandAsThePinDoes()
    {
        const string f3 = "function f3(a: boolean | undefined, b: boolean) { if (a ?? b) { a; } else { a; } }";
        Assert.Equal("boolean | undefined", TypeOf(f3, "a", 2));
        Assert.Equal("undefined", TypeOf(f3, "a", 3));
    }

    // A region reachable only through a falsy, non-nullish left operand of ?? (#65409) is
    // unreachable in the pinned graph, where checkUnreachable skips its flow. A return, break
    // or throw there (in an IIFE inside a conditional or logical expression) is no flow effect
    // of that expression, so the reference after it keeps its type from before. The expected
    // errors are those of the pinned tsc (502a981) on this program, with the ES2022 library.
    [Fact]
    public void FlowEffectsInAShortCircuitRegionLeaveThePinnedGraphUnchanged()
    {
        const string source = """
        declare function c(): boolean;

        function iifeReturn(a: "" | "x", b: boolean) {
            const r = a ? 0 : (a ?? (b || true) ? 1 : (() => { return 2; })());
            const e: "x" = a;
            return r;
        }

        function iifeBreak(a: "" | "x", b: boolean) {
            const r = a ? 0 : (a ?? (b || true) ? 1 : (() => { for (;;) { break; } return 2; })());
            const e: "x" = a;
            return r;
        }

        function iifeThrow(a: "" | "x", b: boolean) {
            const r = a ? 0 : (a ?? (b || true) ? 1 : (() => { throw c(); })());
            const e: "x" = a;
            return r;
        }

        function directReturn(a: "" | "x", b: boolean) {
            if (a ?? (b || true)) {
                return 1;
            } else {
                return "s";
            }
        }

        function labelledBreak(a: "" | "x", b: boolean) {
            outer: for (;;) {
                if (a ?? (b || true)) {} else { break outer; }
            }
            return 0;
        }

        function logicalIife(a: "" | "x", b: boolean) {
            b && (a ?? (b || true) ? 1 : (() => { return 2; })());
            const e: true = b;
        }
        export {};
        """;
        var options = new CompilerOptions { Strict = true, AllowUnreachableCode = false, AllowUnusedLabels = false, NoImplicitReturns = true };
        var (pin, file) = Check(source, options);
        var globalLines = Globals.Count(static ch => ch == '\n');
        var errors = ProgramDiagnostics.GetSemanticDiagnostics(pin, file)
            .Select(d =>
            {
                var (line, character) = ErrorRanges.GetLineAndCharacterOfPosition(d.File!, d.Pos);
                return $"({line + 1 - globalLines},{character + 1}): TS{d.Code}";
            })
            .ToList();
        Assert.Equal(
            [
                "(4,56): TS7027", "(5,11): TS2322", "(10,56): TS7027", "(11,11): TS2322", "(16,56): TS7027",
                "(17,11): TS2322", "(25,9): TS7027", "(30,5): TS7028", "(31,41): TS7027", "(33,5): TS7027",
                "(37,43): TS7027", "(38,11): TS2322",
            ],
            errors);

        // Without a flow effect of its own, the pin continues after each expression from the
        // flow before it: the reference in `const e` reaches the function's start through the
        // assignment of `r` alone, not through a join of the expression's branches.
        foreach (var (function, name) in new[] { ("iifeReturn", "a"), ("iifeBreak", "a"), ("iifeThrow", "a"), ("logicalIife", "b") })
        {
            var declaration = SymbolLocator.Preorder(file).First(n => n.Kind == Kind.FunctionDeclaration && n.Name()?.Text == function);
            var reference = SymbolLocator.Preorder(declaration).Last(n => n.Kind == Kind.Identifier && n.Text == name);
            var flow = reference.FlowNode!;
            while ((flow.Flags & FlowFlags.Assignment) != 0)
                flow = flow.Antecedent!;
            Assert.True((flow.Flags & FlowFlags.Start) != 0, $"{function}: {flow.Flags}");
        }
    }
}
