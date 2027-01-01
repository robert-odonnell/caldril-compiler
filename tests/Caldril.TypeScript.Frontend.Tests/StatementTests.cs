namespace Caldril.TypeScript.Frontend.Tests;

// The statements beyond slice 1's, from TypeScript source (engineering/typescript-evolution/
// phase-3/15-lowering-exceptions-and-statements.html): `switch` with fallthrough and `default`,
// `do…while`, labels with labelled `break` and `continue`, the comma operator, and the small forms
// the slices refused. Expected output follows Caldril's TypeScript profile.
public sealed class StatementTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4)
    {
        var run = await Toolchain.RunAtLevelAsync(level switch
        {
            TestLevel.Level2 => Toolchain.Level2.Value,
            TestLevel.Level3 => Toolchain.Level3.Value,
            _ => Toolchain.Level4.Value,
        }, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task AClosureReadsTheAssignmentMadeAfterItsCreation() =>
        Assert.Equal("1\n", await RunAsync("let y: number; const read = () => y; y = 1; console.log(read());", TestLevel.Level3));

    // The value is compared with `===` (by value for strings and numbers, so NaN matches no case
    // and -0 matches 0; by identity for objects); the run enters at the case that matches, or
    // else at `default` wherever it stands. Only an empty clause falls through (TS7029).
    [Fact]
    public async Task ASwitchFallsThroughFromTheClauseItEnters()
    {
        var output = await RunAsync("""
            function classify(s: string): number {
              let r = 0;
              switch (s) {
                case "a":
                case "b":
                  r += 10;
                  break;
                default:
                case "c":
                  r += 1000;
              }
              return r;
            }
            console.log(classify("a"));
            console.log(classify("b"));
            console.log(classify("c"));
            console.log(classify("z"));
            function none(x: number): string {
              let r = "unchanged";
              switch (x) { case 1: r = "one"; }
              return r;
            }
            console.log(none(5));
            function flag(b: boolean): string { switch (true) { case b: return "yes"; default: return "no"; } }
            console.log(flag(true));
            console.log(flag(false));
            class P { }
            function which(p: P, first: P, second: P): number {
              switch (p) { case first: return 1; case second: return 2; }
              return 0;
            }
            const p1 = new P();
            const p2 = new P();
            console.log(which(p2, p1, p2));
            console.log(which(new P(), p1, p2));
            function nan(x: number): string { switch (x) { case 0 / 0: return "NaN matched"; case 0: return "zero"; default: return "other"; } }
            console.log(nan(0 / 0));
            console.log(nan(-0));
            """);
        Assert.Equal("10\n10\n1000\n1000\nunchanged\nyes\nno\n2\n0\nother\nzero\n", output);
    }

    // `break` in a switch leaves the switch, `continue` the enclosing loop; switches nest. The
    // case expressions are evaluated in source order, skipping `default`, and only until one
    // matches.
    [Fact]
    public async Task ASwitchsCasesAreEvaluatedInOrderUntilOneMatches()
    {
        var output = await RunAsync("""
            let log = "";
            for (let i = 0; i < 6; i++) {
              switch (i % 3) {
                case 0:
                  continue;
                case 1:
                  log = log + "one" + i + " ";
                  break;
                default:
                  switch (i) {
                    case 2: log = log + "inner2 "; break;
                    default: log = log + "inner" + i + " ";
                  }
              }
              log = log + "end" + i + " ";
            }
            console.log(log);
            class Log {
              text: string = "";
              at(n: number): number { this.text = this.text + n + " "; return n; }
            }
            function pick(log: Log, v: number): string {
              switch (v) {
                case log.at(1): return "one";
                case log.at(2): return "two";
                default: return "other";
                case log.at(3): return "three";
              }
            }
            const first = new Log();
            console.log(pick(first, 2) + ": " + first.text);
            const second = new Log();
            console.log(pick(second, 9) + ": " + second.text);
            """);
        Assert.Equal("one1 end1 inner2 end2 one4 end4 inner5 end5 \ntwo: 1 2 \nother: 1 2 3 \n", output);
    }

    // `break L` and `continue L` reach past inner loops, through a finally (which runs), and
    // across nested labels; a labelled block is left by `break L`, while an unlabelled `break`
    // in it leaves the enclosing loop.
    [Fact]
    public async Task LabelledJumpsLeaveAndContinueTheStatementTheyName()
    {
        var output = await RunAsync("""
            function search(target: number): string {
              let found = "none";
              outer: for (let i = 0; i < 4; i++) {
                for (let j = 0; j < 4; j++) {
                  try {
                    if (i * j === target) { found = i + "," + j; break outer; }
                    if (j > i) continue outer;
                  } finally {
                    console.log("visit " + i + j);
                  }
                }
              }
              return found;
            }
            console.log(search(2));
            let i = 0;
            let s = "";
            A: B: for (; i < 5; i++) {
              if (i === 1) continue A;
              if (i === 3) continue B;
              if (i === 4) break A;
              s = s + i;
            }
            console.log(s + " " + i);
            let w = 0;
            while (w < 5) {
              w++;
              block: {
                if (w === 3) break;
                if (w === 1) break block;
                console.log("in block " + w);
              }
              console.log("after block " + w);
            }
            let k = 0;
            D: do {
              k++;
              for (let j = 0; j < 3; j++) { if (j === 1) continue D; console.log("k" + k + " j" + j); }
            } while (k < 3);
            console.log(k);
            const ok = 1 > 0;
            L: if (ok) { console.log("in if"); if (ok) break L; console.log("not reached"); }
            """, TestLevel.Level2);
        Assert.Equal("visit 00\nvisit 01\nvisit 10\nvisit 11\nvisit 12\n1,2\n02 4\nafter block 1\nin block 2\nafter block 2\nk1 j0\nk2 j0\nk3 j0\n3\nin if\n", output);
    }

    // The body runs once before the condition is first tested; `continue` goes to the
    // condition. A `const` in the body is a new binding on each turn.
    [Fact]
    public async Task ADoWhileRunsItsBodyBeforeTheCondition()
    {
        var output = await RunAsync("""
            let once = 0;
            do { once++; } while (once > 100);
            console.log(once);
            function countdown(n: number): number {
              let steps = 0;
              do {
                steps++;
                if (n === 2) { n -= 2; continue; }
                n--;
              } while (n > 0);
              return steps;
            }
            console.log(countdown(4));
            console.log(countdown(0));
            let readers: () => number = () => -1;
            let r = 0;
            do {
              const seen = r;
              if (r === 1) readers = () => seen;
              r++;
            } while (r < 3);
            console.log(readers());
            """);
        Assert.Equal("1\n3\n1\n1\n", output);
    }

    // The comma operator evaluates its left operand for its effect, then its right one, in a
    // `for` head or as a value. (The old lowering kept only the first operand in a `for` head:
    // it printed 0 instead of 3.)
    [Fact]
    public async Task ACommaInAForHeadRunsBothOperands()
    {
        var output = await RunAsync("""
            let n = 0;
            for (let i = 0; i < 3; i++, n++) { }
            console.log(n);
            let i = 0;
            let j = 0;
            for (i = 0, j = 5; i < 3; i++) { }
            console.log(j);
            let a = 0;
            let b = 10;
            for (; a < b; a++, b--) { }
            console.log(a + " " + b);
            let c = 0;
            const value = (c++, c * 10);
            console.log(value);
            let m = 0;
            while ((m++, m < 4)) { console.log("m " + m); }
            console.log((console.log("left first"), 1));
            """);
        Assert.Equal("3\n5\n5 5\n10\nm 1\nm 2\nm 3\nleft first\n1\n", output);
    }

    // A variable declared without an initializer (the checker refuses reading it before an
    // assignment, TS2454), `debugger` (nothing to do without a debugger), and the type-only
    // `interface` and `type` declarations.
    [Fact]
    public async Task SmallStatementFormsRun()
    {
        var output = await RunAsync("""
            let x: number;
            const big = 3 > 2;
            if (big) { x = 1; } else { x = 2; }
            console.log(x);
            let label: string;
            switch (x) {
              case 1: label = "one"; break;
              default: label = "other";
            }
            console.log(label);
            for (let k = 0; k < 2; k++) {
              let step: number;
              step = k * 10;
              console.log(step);
            }
            debugger;
            interface Point { x: number; y: number }
            type Count = number;
            const count: Count = 7;
            console.log(count);
            """, TestLevel.Level2);
        Assert.Equal("1\none\n0\n10\n7\n", output);
    }

    // CMP-HIL-006(11). Jumping to the second clause skips initialization.
    [Fact]
    public async Task AnotherClauseCannotReadOrWriteTheBinding()
    {
        const string source = "const n = 1 + 1; switch (n) { case 1: let x = 1; break; case 2: x = 5; console.log(x); }";
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal([64, 83], compilation.Diagnostics.Items.Select(d => d.Span.Start));
        Assert.All(compilation.Diagnostics.Items, d =>
        {
            Assert.Equal("x", source[d.Span.Start..d.Span.End]);
            Assert.Equal("Using 'x' from another switch clause is not in Caldril at level 4. Declare it before the switch or give each clause its own block and binding.", d.Message);
        });
    }

    [Theory]
    [InlineData("switch (1 + 1) { case 1: break; default: break; default: break; }", "TS1113: A 'default' clause cannot appear more than once in a 'switch' statement.")]
    [InlineData("const n = 1 + 1; switch (n) { case \"a\": break; }", "TS2678: Type 'string' is not comparable to type 'number'.")]
    [InlineData("L: { continue L; }", "TS1115: A 'continue' statement can only jump to a label of an enclosing iteration statement.")]
    [InlineData("L: L: while (true) { break L; }", "TS1114: Duplicate label 'L'.")]
    [InlineData("P: while (true) { break Q; }", "TS1116: A 'break' statement can only jump to a label of an enclosing statement.")]
    [InlineData("L: for (let i = 0; i < 2; i++) { const f = () => { continue L; }; }", "TS1107: Jump target cannot cross function boundary.")]
    [InlineData("let z: number; console.log(z);", "TS2454: Variable 'z' is used before being assigned.")]
    [InlineData("const q = (1, 2);", "TS2695: Left side of comma operator is unused and has no side effects.")]
    public async Task MisplacedJumpsAndCasesAreRefused(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }
    // Each turn of a `for` has its own copy of every `let` its head declares, the
    // names of a pattern included.
    [Theory]
    [InlineData("let [i, j] = [0, 5]")]
    [InlineData("let { i, j } = { i: 0, j: 5 }")]
    [InlineData("let { a: i, b: { c: j } } = { a: 0, b: { c: 5 } }")]
    [InlineData("let [i, j = 5] = [0] as [number, number?]")]
    [InlineData("let [i] = [0], j = 5")]
    public async Task APatternInAForHeadIsBoundAfreshEachTurn(string head)
    {
        var loop = $"for ({head}; i < 3; i++) {{ fs.push(() => i * 10 + j); j++; STOP }}";
        var program = $$"""
            const fs: (() => number)[] = [];
            function shown(): string { const s = fs.map(f => f()).join(); fs.length = 0; return s; }
            {{loop.Replace("STOP", "", StringComparison.Ordinal)}}
            console.log(shown());
            function* turns(): Generator<number, void, void> { {{loop.Replace("STOP", "yield i;", StringComparison.Ordinal)}} }
            for (const n of turns()) console.log(n);
            console.log(shown());
            async function run(): Promise<void> { {{loop.Replace("STOP", "await Promise.resolve();", StringComparison.Ordinal)}} }
            await run();
            console.log(shown());
            """;
        Assert.Equal("6,17,28\n0\n1\n2\n6,17,28\n6,17,28\n", await RunAsync(program));
    }

    // The first turn has a copy too, so a closure made in the head's initializer
    // keeps the value the initializer left, and its own writes stay with it.
    [Theory]
    [InlineData("let i = 0, f = () => i", "", "0,0,1,0,2,0")]
    [InlineData("let i = 0, f = () => i", "i += 0.5;", "0.5,0,2,0")]
    [InlineData("let i = 0, f = () => i++", "", "0,0,1,1,2,2")]
    [InlineData("let [i, f] = [0, () => 7], g = () => i", "f = g;", "0,0,1,0,2,0")]
    public async Task AClosureInAForInitializerKeepsTheInitialValue(string head, string step, string expected)
    {
        var loop = $"for ({head}; i < 3; i++) {{ {step} fs.push(() => i, f); STOP }}";
        Assert.Equal($"{expected}\n{expected}\n", await RunAsync($$"""
            const fs: (() => number)[] = [];
            {{loop.Replace("STOP", "", StringComparison.Ordinal)}}
            console.log(fs.map(f => f()).join());
            fs.length = 0;
            function* turns(): Generator<number, void, void> { {{loop.Replace("STOP", "yield i;", StringComparison.Ordinal)}} }
            for (const n of turns()) {}
            console.log(fs.map(f => f()).join());
            """));
    }
}
