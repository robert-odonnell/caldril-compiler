using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Repairs and their validation (Repairs/RepairSession.cs; the back-half design, sections 2.6 and
// 2.7): a repair is valid when its diagnostic is gone from the edited program and nothing is new.
public sealed class RepairSessionTests
{
    private const string Shapes = "export class Shape { side = 1; }\nexport const square = new Shape();";

    private static async Task<RepairSession> SessionAsync(string main, params (string Path, string Text)[] others) =>
        new(new TypeScriptProject("App", [new("main.ts", main), .. others.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))],
            "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });

    private static RepairBudget Budget(int compilations = 50) => new(compilations);

    private static Repair Named(RepairSession session, string name) => Assert.Single(session.Repairs, repair => repair.Name == name);

    private static string MainText(RepairBatch batch) => batch.Files[0].Text;

    // spec: CMP-DRIVER-009(1), CMP-DRIVER-009(2)
    [Fact]
    public async Task ARepairThatRemovesItsErrorIsTheFix()
    {
        var session = await SessionAsync("import { square } from \"./shape.ts\";\nvar s = square;\nconsole.log(s.side);", ("shape.ts", Shapes));
        var repair = Assert.Single(session.Repairs);
        Assert.Equal("main.ts:2:5/let", repair.Id);
        Assert.Contains("A var declaration is not in Caldril at level 4", repair.Finding.Message, StringComparison.Ordinal);
        Assert.Equal(RepairState.Valid, session.Check(repair, Budget()).State);
        Assert.True(session.IsTheFix(repair, Budget()));
        var batch = session.Apply([repair], Budget());
        Assert.Contains("\nlet s = square;", MainText(batch), StringComparison.Ordinal);
        Assert.True(session.With(batch.Files).Compilation.Succeeded);
        // Its edits are places in the first text.
        var stale = Assert.Throws<ArgumentException>(() => session.With(batch.Files).Check(repair, Budget()));
        Assert.Contains("Ask for the repairs again", stale.Message, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-009(2). The repair keeps the meaning only where 'substr' and 'slice' cannot differ.
    [Theory]
    [InlineData("s.substr(1, 2)", "s.slice(1, 1 + 2)", true)]
    [InlineData("s.substr(1)", "s.slice(1)", true)]
    [InlineData("s.substr(n, 2)", "s.slice(n, n + 2)", false)]
    public async Task AValidRepairThatMayChangeTheMeaningIsNotTheFix(string call, string repaired, bool isTheFix)
    {
        var session = await SessionAsync($"const s = \"abcd\"; const n = 1;\nconsole.log({call}, n);");
        var repair = Named(session, "substr-slice");
        Assert.Equal(RepairState.Valid, session.Check(repair, Budget()).State);
        Assert.Equal(isTheFix, session.IsTheFix(repair, Budget()));
        Assert.Contains(repaired, MainText(session.Apply([repair], Budget())), StringComparison.Ordinal);
    }

    // The same error twice in one expression, and errors before and after the edits: each
    // keeps its place, so repairing one is not hidden or blocked by the others.
    [Fact]
    public async Task OtherErrorsKeepTheirPlaces()
    {
        var session = await SessionAsync("""
            const s = "abcd";
            debugger;
            const twice: string = s.substr(1, 2) + s.substr(1, 2);
            debugger; debugger;
            console.log(twice);
            """);
        var repairs = session.Repairs;
        Assert.Equal(["main.ts:3:23/substr-slice", "main.ts:3:40/substr-slice"], repairs.Select(static repair => repair.Id));
        Assert.All(repairs, repair => Assert.Equal(RepairState.Valid, session.Check(repair, Budget()).State));
        var batch = session.Apply(repairs, Budget());
        Assert.Equal(repairs, batch.Applied);
        Assert.Empty(session.With(batch.Files).Repairs);
        Assert.Equal(3, session.With(batch.Files).Compilation.Diagnostics.ErrorCount);
    }

    // TypeScript errors precede level restrictions.
    // spec: CMP-HIL-001(1), CMP-DRIVER-009(2)
    [Fact]
    public async Task AnErrorThatAnotherOneHidIsNew()
    {
        var session = await SessionAsync("class A {} const a = A(); var n = 1;");
        var result = session.Check(Named(session, "insert-new"), Budget());
        Assert.Equal(RepairState.Declined, result.State);
        Assert.Contains("A var declaration", Assert.Single(result.New).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARepairThatBringsUpAnErrorIsDeclined()
    {
        var session = await SessionAsync("class A {} const n: number = A();");
        var repair = Named(session, "insert-new");
        var result = session.Check(repair, Budget());
        Assert.Equal(RepairState.Declined, result.State);
        Assert.Equal("TS2322", Assert.Single(result.New).ExternalCode);
        Assert.False(session.IsTheFix(repair, Budget()));
        var batch = session.Apply([repair], Budget());
        Assert.Empty(batch.Applied);
        Assert.Equal(session.Files.AsEnumerable(), batch.Files);
        Assert.Equal(result.Reason, Assert.Single(batch.Left).Reason);
    }

    // Two places name different types for one variable. What is left is told why.
    [Fact]
    public async Task ConflictingRepairsAreNotCombined()
    {
        var session = await SessionAsync("interface A { v: number | string } interface B { v: number | string } const o = { v: 1 }; const a: A = o; const b: B = o; a.v = \"x\"; b.v = \"y\"; console.log(o.v);");
        Assert.Equal(["annotate", "annotate"], session.Repairs.Select(static repair => repair.Name));
        var batch = session.Apply(session.Repairs, Budget());
        Assert.Single(batch.Applied);
        Assert.Contains("the same text", Assert.Single(batch.Left).Reason, StringComparison.Ordinal);
    }

    // Either remaining TypeScript error prevents the level check. Fixing both exposes var.
    [Fact]
    public async Task RepairsThatHoldAloneButNotTogetherAreNotAllApplied()
    {
        const string main = "class A {} const a = A(); const b = A(); var n = 1;";
        var session = await SessionAsync(main);
        var both = session.Repairs;
        Assert.Equal(2, both.Length);
        Assert.All(both, repair => Assert.Equal(RepairState.Valid, session.Check(repair, Budget()).State));
        var batch = session.Apply(both, Budget());
        Assert.Equal([both[0]], batch.Applied);
        Assert.Equal(both[1], Assert.Single(batch.Left).Repair);
        Assert.Equal(main.Replace("a = A()", "a = new A()", StringComparison.Ordinal), MainText(batch));
    }

    // spec: CMP-DRIVER-009(2)
    [Fact]
    public async Task WhatTheBudgetDoesNotReachIsNeverTheFix()
    {
        var session = await SessionAsync("console.log(\"abcd\".substr(1));");
        var repair = Assert.Single(session.Repairs);
        Assert.Equal(RepairState.NotChecked, session.Check(repair, Budget(0)).State);
        Assert.False(session.IsTheFix(repair, Budget(0)));
        Assert.Empty(session.Apply([repair], Budget(0)).Applied);
        // A later request with a budget checks it.
        Assert.Equal(RepairState.Valid, session.Check(repair, Budget(1)).State);
    }

    // spec: CMP-DRIVER-009(1)
    [Fact]
    public async Task AProgramThatReachesALimitValidatesNothing()
    {
        var session = await SessionAsync("""
            type Grow<N extends number, A extends unknown[] = []> = A["length"] extends N ? A : Grow<N, [...A, 0]>;
            const big: Grow<5000> = [];
            console.log("abcd".substr(1), big);
            """);
        Assert.All(session.Repairs, repair => Assert.Equal(RepairState.Declined, session.Check(repair, Budget()).State));
        Assert.False(session.Compilation.Succeeded);
    }

    [Fact]
    public async Task AByteOrderMarkIsKept()
    {
        var source = TypeScriptSourceFile.FromBytes("main.ts", [0xEF, 0xBB, 0xBF, .. "console.log(\"abcd\".substr(1));"u8]);
        var session = RepairSession.OfSource(new("main", [source], "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        var batch = session.Apply(session.Repairs, Budget());
        Assert.Equal("console.log(\"abcd\".slice(1));", MainText(batch));
        Assert.Equal(3, batch.Files[0].BomLength);
    }

    [Theory]
    [InlineData(0, 3, 0, 3, true)]      // before the edits
    [InlineData(20, 25, 23, 28, true)]  // after both: +4, -1
    [InlineData(4, 20, 4, 23, true)]    // around both
    [InlineData(5, 9, 5, 13, true)]     // the insertion became its start
    [InlineData(5, 9, 9, 13, true)]     // or is before it
    [InlineData(5, 9, 5, 9, false)]
    [InlineData(10, 13, 14, 16, false)] // is the replaced text
    [InlineData(11, 20, 15, 23, false)] // begins inside it
    [InlineData(10, 20, 14, 23, true)]  // begins where it begins
    public void ARangeMovesThroughEdits(int start, int end, int movedStart, int movedEnd, bool expected)
    {
        var source = new SourceId(1);
        SourceSpan Span(int from, int to) => new(source, from, to - from);
        var edits = SourceEdits.None.With([new(Span(5, 5), "new "), new(Span(10, 13), "ab")])!;
        Assert.Equal(expected, edits.Moves(Span(start, end), Span(movedStart, movedEnd)));
    }
}
