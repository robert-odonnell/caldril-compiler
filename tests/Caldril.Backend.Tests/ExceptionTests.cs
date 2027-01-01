using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Core;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Throw, try, catch, finally and traps in the backend
// (engineering/typescript-evolution/phase-3/07-exceptions.html), built in IR.
// Where TypeScript has an equivalent, the comment above the test gives it.
// Expected output follows the Caldril TypeScript profile.
public sealed class ExceptionTests
{
    // try { console.log("before"); throw new Error("boom"); console.log("not reached"); }
    // catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
    // try { throw new Error("unbound"); } catch { console.log("caught without a binding"); }
    // console.log("after");
    // spec: VM-TRAP-003(1), VM-TRAP-012(1), VM-TRAP-012(3)
    [Fact]
    public async Task AnErrorThrownInATryIsCaughtByItsCatch()
    {
        var e = new IrLocal(0, "e", IrType.String);
        var output = await RunAsync(std => Entry(std, [e],
        [
            new IrStatement.Try(
                [Say(std, "before"), Throw("boom"), Say(std, "not reached")],
                new IrCatch(e, [Show(std, Concat(Text("caught "), Read(e)))]),
                null),
            new IrStatement.Try(
                [Throw("unbound")],
                new IrCatch(null, [Say(std, "caught without a binding")]),
                null),
            Say(std, "after"),
        ]));
        Assert.Equal("before\ncaught boom\ncaught without a binding\nafter\n", output);
    }

    // function fail(n: number): number { console.log("fail " + n); throw new Error("from fail " + n); }
    // function middle(): number {
    //   try { const value = fail(1); console.log("not reached"); return value; }
    //   finally { console.log("middle finally"); }
    // }
    // try { console.log("result " + middle()); }
    // catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
    // console.log("after");
    // spec: VM-TRAP-005(2), VM-TRAP-006(2)
    [Fact]
    public async Task AnErrorCrossesCallsAndRunsTheFinallyOfEachFrameItLeaves()
    {
        var output = await RunAsync(std =>
        {
            var e = new IrLocal(0, "e", IrType.String);
            var n = new IrLocal(0, "n", IrType.Number);
            var value = new IrLocal(0, "value", IrType.Number);
            var main = Function("main", [e], IrType.ExitCode,
            [
                new IrStatement.Try(
                    [Show(std, Concat(Text("result "), NumberText(CallTo(2, [], IrType.Number))))],
                    new IrCatch(e, [Show(std, Concat(Text("caught "), Read(e)))]),
                    null),
                Say(std, "after"),
            ]);
            var fail = Function("fail", [n], IrType.Number,
            [
                new IrStatement.Evaluate(Print(std, Concat(Text("fail "), NumberText(Read(n))))),
                new IrStatement.Throw(Concat(Text("from fail "), NumberText(Read(n)))),
            ], parameters: 1);
            var middle = Function("middle", [value], IrType.Number,
            [
                new IrStatement.Try(
                    [
                        new IrStatement.Assign(value, CallTo(1, [new IrExpression.Number(1)], IrType.Number)),
                        Say(std, "not reached"),
                        new IrStatement.Return(Read(value)),
                    ],
                    null,
                    [Say(std, "middle finally")]),
            ]);
            return Program(std, [], [main, fail, middle], []);
        });
        Assert.Equal("fail 1\nmiddle finally\ncaught from fail 1\nafter\n", output);
    }

    // try {
    //   try { throw new Error("first"); }
    //   catch (e) {
    //     try { throw new Error("second"); } catch (e2) { if (e2 instanceof Error) console.log("inner " + e2.message); }
    //     if (e instanceof Error) console.log("rethrowing " + e.message);
    //     throw e;
    //   }
    // } catch (e) { if (e instanceof Error) console.log("outer " + e.message); }
    // spec: VM-TRAP-007(2)
    [Fact]
    public async Task ARethrowKeepsTheErrorItsCatchCaughtAfterANestedCatch()
    {
        var e = new IrLocal(0, "e", IrType.String);
        var e2 = new IrLocal(1, "e2", IrType.String);
        var outer = new IrLocal(2, "outer", IrType.String);
        var output = await RunAsync(std => Entry(std, [e, e2, outer],
        [
            new IrStatement.Try(
                [
                    new IrStatement.Try(
                        [Throw("first")],
                        new IrCatch(e,
                        [
                            new IrStatement.Try(
                                [Throw("second")],
                                new IrCatch(e2, [Show(std, Concat(Text("inner "), Read(e2)))]),
                                null),
                            Show(std, Concat(Text("rethrowing "), Read(e))),
                            new IrStatement.Rethrow(e),
                        ]),
                        null),
                ],
                new IrCatch(outer, [Show(std, Concat(Text("outer "), Read(outer)))]),
                null),
        ]));
        Assert.Equal("inner second\nrethrowing first\nouter first\n", output);
    }

    // function run(fail: boolean): void {
    //   try { console.log("try"); if (fail) throw new Error("x"); console.log("try end"); }
    //   catch (e) { console.log("catch"); }
    //   finally { console.log("finally"); }
    //   console.log("after");
    // }
    // run(false); run(true);
    // try { try { throw new Error("escapes"); } finally { console.log("inner finally"); } }
    // catch (e) { if (e instanceof Error) console.log("outer catch " + e.message); }
    // try { try { throw new Error("first"); } catch (e) { console.log("catch throws"); throw new Error("from catch"); }
    //       finally { console.log("finally after catch"); } }
    // catch (e) { if (e instanceof Error) console.log("outer " + e.message); }
    // try { try { throw new Error("original"); } finally { console.log("finally throws"); throw new Error("replacement"); } }
    // catch (e) { if (e instanceof Error) console.log("outer " + e.message); }
    // spec: VM-TRAP-006(1), VM-TRAP-006(2), CMP-IR-027(1)
    [Fact]
    public async Task FinallyRunsAfterTheTryOrCatchAndBeforeTheErrorMovesOn()
    {
        var output = await RunAsync(std =>
        {
            var e = new IrLocal(0, "e", IrType.String);
            var fail = new IrLocal(0, "fail", IrType.Boolean);
            var caught = new IrLocal(1, "e", IrType.String);
            var main = Function("main", [e], IrType.ExitCode,
            [
                new IrStatement.Evaluate(CallTo(1, [new IrExpression.Boolean(false)], IrType.Void)),
                new IrStatement.Evaluate(CallTo(1, [new IrExpression.Boolean(true)], IrType.Void)),
                new IrStatement.Try(
                    [new IrStatement.Try([Throw("escapes")], null, [Say(std, "inner finally")])],
                    new IrCatch(e, [Show(std, Concat(Text("outer catch "), Read(e)))]),
                    null),
                new IrStatement.Try(
                    [
                        new IrStatement.Try(
                            [Throw("first")],
                            new IrCatch(null, [Say(std, "catch throws"), Throw("from catch")]),
                            [Say(std, "finally after catch")]),
                    ],
                    new IrCatch(e, [Show(std, Concat(Text("outer "), Read(e)))]),
                    null),
                new IrStatement.Try(
                    [new IrStatement.Try([Throw("original")], null, [Say(std, "finally throws"), Throw("replacement")])],
                    new IrCatch(e, [Show(std, Concat(Text("outer "), Read(e)))]),
                    null),
            ]);
            var run = Function("run", [fail, caught], IrType.Void,
            [
                new IrStatement.Try(
                    [
                        Say(std, "try"),
                        new IrStatement.If(Read(fail), [Throw("x")], []),
                        Say(std, "try end"),
                    ],
                    new IrCatch(caught, [Say(std, "catch")]),
                    [Say(std, "finally")]),
                Say(std, "after"),
            ], parameters: 1);
            return Program(std, [], [main, run], []);
        });
        Assert.Equal(
            "try\ntry end\nfinally\nafter\n" +
            "try\ncatch\nfinally\nafter\n" +
            "inner finally\nouter catch escapes\n" +
            "catch throws\nfinally after catch\nouter from catch\n" +
            "finally throws\nouter replacement\n",
            output);
    }

    // function nested(): number {
    //   try { try { console.log("inner try"); return 1; } finally { console.log("inner finally"); } }
    //   finally { console.log("outer finally"); }
    // }
    // console.log("nested = " + nested());
    // let i = 0;
    // while (i < 5) {
    //   try { i = i + 1; if (i === 2) continue; if (i === 4) break; console.log("body " + i); }
    //   finally { console.log("finally " + i); }
    // }
    // console.log("done " + i);
    // function early(): number { let x = 1; try { return x; } finally { x = 2; console.log("x = " + x); } }
    // console.log("early = " + early());
    // function fromCatch(): number {
    //   try { throw new Error("e"); } catch (e) { return 7; } finally { console.log("fromCatch finally"); }
    // }
    // console.log("fromCatch = " + fromCatch());
    // spec: VM-TRAP-006(1), VM-TRAP-006(2)
    [Fact]
    public async Task BreakContinueAndReturnRunEveryFinallyTheyLeave()
    {
        var output = await RunAsync(std =>
        {
            var i = new IrLocal(0, "i", IrType.Number);
            var x = new IrLocal(0, "x", IrType.Number);
            var e = new IrLocal(0, "e", IrType.String);
            var main = Function("main", [i], IrType.ExitCode,
            [
                new IrStatement.Evaluate(Print(std, Concat(Text("nested = "), NumberText(CallTo(1, [], IrType.Number))))),
                new IrStatement.Assign(i, new IrExpression.Number(0)),
                new IrStatement.Loop(Compare(IrBinaryOperator.Less, Read(i), 5),
                [
                    new IrStatement.Try(
                        [
                            new IrStatement.Assign(i, new IrExpression.Binary(IrBinaryOperator.Add, Read(i), new IrExpression.Number(1), IrType.Number)),
                            new IrStatement.If(Compare(IrBinaryOperator.Equal, Read(i), 2), [new IrStatement.Continue()], []),
                            new IrStatement.If(Compare(IrBinaryOperator.Equal, Read(i), 4), [new IrStatement.Break()], []),
                            new IrStatement.Evaluate(Print(std, Concat(Text("body "), NumberText(Read(i))))),
                        ],
                        null,
                        [new IrStatement.Evaluate(Print(std, Concat(Text("finally "), NumberText(Read(i)))))]),
                ], []),
                new IrStatement.Evaluate(Print(std, Concat(Text("done "), NumberText(Read(i))))),
                new IrStatement.Evaluate(Print(std, Concat(Text("early = "), NumberText(CallTo(2, [], IrType.Number))))),
                new IrStatement.Evaluate(Print(std, Concat(Text("fromCatch = "), NumberText(CallTo(3, [], IrType.Number))))),
            ]);
            var nested = Function("nested", [], IrType.Number,
            [
                new IrStatement.Try(
                    [
                        new IrStatement.Try(
                            [Say(std, "inner try"), new IrStatement.Return(new IrExpression.Number(1))],
                            null,
                            [Say(std, "inner finally")]),
                    ],
                    null,
                    [Say(std, "outer finally")]),
            ]);
            var early = Function("early", [x], IrType.Number,
            [
                new IrStatement.Assign(x, new IrExpression.Number(1)),
                new IrStatement.Try(
                    [new IrStatement.Return(Read(x))],
                    null,
                    [
                        new IrStatement.Assign(x, new IrExpression.Number(2)),
                        new IrStatement.Evaluate(Print(std, Concat(Text("x = "), NumberText(Read(x))))),
                    ]),
            ]);
            var fromCatch = Function("fromCatch", [e], IrType.Number,
            [
                new IrStatement.Try(
                    [Throw("e")],
                    new IrCatch(e, [new IrStatement.Return(new IrExpression.Number(7))]),
                    [Say(std, "fromCatch finally")]),
            ]);
            return Program(std, [], [main, nested, early, fromCatch], []);
        });
        Assert.Equal(
            "inner try\ninner finally\nouter finally\nnested = 1\n" +
            "body 1\nfinally 1\nfinally 2\nbody 3\nfinally 3\nfinally 4\ndone 4\n" +
            "x = 2\nearly = 1\n" +
            "fromCatch finally\nfromCatch = 7\n",
            output);
    }

    // An error caught inside a finally leaves the error that ran the finally
    // pending; and a finally that runs on a break or return is outside the
    // tries the jump leaves, so an error it raises passes their catches by.
    //
    // try { try { throw new Error("A"); }
    //       finally { try { throw new Error("B"); } catch (b) { if (b instanceof Error) console.log("finally caught " + b.message); } } }
    // catch (a) { if (a instanceof Error) console.log("outer " + a.message); }
    // try { while (true) { try { try { break; } catch (e) { console.log("inner catch"); } }
    //                      finally { console.log("finally on break"); throw new Error("from finally"); } } }
    // catch (e) { if (e instanceof Error) console.log("outside " + e.message); }
    // function returns(): number {
    //   try { try { return 1; } catch (e) { console.log("inner catch"); } }
    //   finally { console.log("finally on return"); throw new Error("instead of returning"); }
    //   return 2;
    // }
    // try { console.log("returned " + returns()); } catch (e) { if (e instanceof Error) console.log("outside " + e.message); }
    // spec: VM-TRAP-007(2), VM-TRAP-004(2)
    [Fact]
    public async Task AFinallyIsProtectedOnlyByTheTriesAroundItsStatement()
    {
        var output = await RunAsync(std =>
        {
            var a = new IrLocal(0, "a", IrType.String);
            var b = new IrLocal(1, "b", IrType.String);
            var e = new IrLocal(2, "e", IrType.String);
            var main = Function("main", [a, b, e], IrType.ExitCode,
            [
                new IrStatement.Try(
                    [
                        new IrStatement.Try(
                            [Throw("A")],
                            null,
                            [new IrStatement.Try([Throw("B")], new IrCatch(b, [Show(std, Concat(Text("finally caught "), Read(b)))]), null)]),
                    ],
                    new IrCatch(a, [Show(std, Concat(Text("outer "), Read(a)))]),
                    null),
                new IrStatement.Try(
                    [
                        new IrStatement.Loop(new IrExpression.Boolean(true),
                        [
                            new IrStatement.Try(
                                [new IrStatement.Try([new IrStatement.Break()], new IrCatch(e, [Say(std, "inner catch")]), null)],
                                null,
                                [Say(std, "finally on break"), Throw("from finally")]),
                        ], []),
                    ],
                    new IrCatch(e, [Show(std, Concat(Text("outside "), Read(e)))]),
                    null),
                new IrStatement.Try(
                    [Show(std, Concat(Text("returned "), NumberText(CallTo(1, [], IrType.Number))))],
                    new IrCatch(e, [Show(std, Concat(Text("outside "), Read(e)))]),
                    null),
            ]);
            var unused = new IrLocal(0, "e", IrType.String);
            var returns = Function("returns", [unused], IrType.Number,
            [
                new IrStatement.Try(
                    [
                        new IrStatement.Try(
                            [new IrStatement.Return(new IrExpression.Number(1))],
                            new IrCatch(unused, [Say(std, "inner catch")]),
                            null),
                    ],
                    null,
                    [Say(std, "finally on return"), Throw("instead of returning")]),
                new IrStatement.Return(new IrExpression.Number(2)),
            ]);
            return Program(std, [], [main, returns], []);
        });
        Assert.Equal(
            "finally caught B\nouter A\n" +
            "finally on break\noutside from finally\n" +
            "finally on return\noutside instead of returning\n",
            output);
    }

    // A loop inside a finally body may break and continue within it; a
    // break or return out of a try/catch with no finally needs no copy.
    //
    // for (let i = 0; i < 2; i = i + 1) {
    //   try { if (i === 1) break; console.log("try " + i); } catch (e) { console.log("never"); }
    //   finally { let j = 0; while (true) { j = j + 1; if (j === 1) continue; if (j > 2) break; console.log("inner " + j); } }
    // }
    [Fact]
    public async Task LoopsInsideAFinallyBreakAndContinueWithinIt()
    {
        var i = new IrLocal(0, "i", IrType.Number);
        var j = new IrLocal(1, "j", IrType.Number);
        var e = new IrLocal(2, "e", IrType.String);
        var output = await RunAsync(std => Entry(std, [i, j, e],
        [
            new IrStatement.Assign(i, new IrExpression.Number(0)),
            new IrStatement.Loop(Compare(IrBinaryOperator.Less, Read(i), 2),
            [
                new IrStatement.Try(
                    [
                        new IrStatement.If(Compare(IrBinaryOperator.Equal, Read(i), 1), [new IrStatement.Break()], []),
                        new IrStatement.Evaluate(Print(std, Concat(Text("try "), NumberText(Read(i))))),
                    ],
                    new IrCatch(e, [Say(std, "never")]),
                    [
                        new IrStatement.Assign(j, new IrExpression.Number(0)),
                        new IrStatement.Loop(new IrExpression.Boolean(true),
                        [
                            new IrStatement.Assign(j, new IrExpression.Binary(IrBinaryOperator.Add, Read(j), new IrExpression.Number(1), IrType.Number)),
                            new IrStatement.If(Compare(IrBinaryOperator.Equal, Read(j), 1), [new IrStatement.Continue()], []),
                            new IrStatement.If(Compare(IrBinaryOperator.Greater, Read(j), 2), [new IrStatement.Break()], []),
                            new IrStatement.Evaluate(Print(std, Concat(Text("inner "), NumberText(Read(j))))),
                        ], []),
                    ]),
            ],
            [new IrStatement.Assign(i, new IrExpression.Binary(IrBinaryOperator.Add, Read(i), new IrExpression.Number(1), IrType.Number))]),
            Say(std, "done"),
        ]));
        Assert.Equal("try 0\ninner 2\ninner 2\ndone\n", output);
    }

    // Caldril's assert raises AssertFail, which is not the program's error code,
    // so no catch or finally the backend emits sees it (14 item
    // 26): the run ends with it. Until error codes were module-scoped, a catch caught it as an
    // error with the message "".
    // spec: VM-TRAP-005(1), VM-TRAP-014(2)
    [Fact]
    public async Task ARillAssertFailureIsNotCaught()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var e = new IrLocal(0, "e", IrType.String);
            return Program(std, [], [Function("main", [e], IrType.ExitCode,
            [
                new IrStatement.Try(
                    [new IrStatement.Evaluate(new IrExpression.Intrinsic(IntrinsicId.Assert, [new IrExpression.Boolean(false)], IrType.Void))],
                    new IrCatch(e, [Say(std, "caught")]),
                    [Say(std, "finally")]),
                Say(std, "after"),
            ])], []);
        });
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.StartsWith("trap AssertFail", run.StandardError, StringComparison.Ordinal);
    }

    // function deep(): void { try { throw new Error("unhandled boom"); } finally { console.log("cleanup"); } }
    // console.log("start"); deep(); console.log("not reached");
    //
    // The VM reports the error's code, its message and the
    // raise site's stack (VM-TRAP-008, VM-TRAP-012(4)).
    // spec: VM-TRAP-008(1), VM-TRAP-012(4)
    [Fact]
    public async Task AnUncaughtErrorRunsTheFinallyThenEndsTheRunWithItsMessage()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var main = Function("main", [], IrType.ExitCode,
                [Say(std, "start"), new IrStatement.Evaluate(CallTo(1, [], IrType.Void)), Say(std, "not reached")]);
            var deep = Function("deep", [], IrType.Void,
                [new IrStatement.Try([Throw("unhandled boom")], null, [Say(std, "cleanup")])]);
            return Program(std, [], [main, deep], []);
        });
        Assert.Equal("start\ncleanup\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.NotEqual(0, run.ExitCode);
        // The program's own error code: a program without an
        // error class declares Error, with no payload, in its own namespace.
        Assert.StartsWith("trap program.Error: unhandled boom", run.StandardError, StringComparison.Ordinal);
        Assert.Contains("deep", run.StandardError);
    }

    // A trap is a bug: neither the catch nor the finally around it runs, in
    // its own frame or in a caller's, and the host receives its code and
    // message. TypeScript has no equivalent: a failed `x!` or `as` does not
    // fail at all in JavaScript (the profile's Q6 / P-4).
    // spec: VM-TRAP-002(3), VM-TRAP-002(4), VM-TRAP-012(4)
    [Fact]
    public async Task ATrapIsNeitherCaughtNorCleanedUpAfter()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var e = new IrLocal(0, "e", IrType.String);
            var main = Function("main", [e], IrType.ExitCode,
            [
                new IrStatement.Try(
                    [Say(std, "calling"), new IrStatement.Evaluate(CallTo(1, [], IrType.Void)), Say(std, "not reached")],
                    new IrCatch(e, [Say(std, "caught in main")]),
                    [Say(std, "finally in main")]),
                Say(std, "after"),
            ]);
            var callee = Function("callee", [e], IrType.Void,
            [
                new IrStatement.Try(
                    [new IrStatement.Trap(TrapCode.NullDeref, "value was null")],
                    new IrCatch(e, [Say(std, "caught in callee")]),
                    [Say(std, "finally in callee")]),
            ]);
            return Program(std, [], [main, callee], []);
        }, expectedTrap: "NullDeref");
        Assert.Equal("calling\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("NullDeref", run.StandardError);
        Assert.Contains("value was null", run.StandardError);
    }

    // const n = true ? 1 : trap; console.log(n); then false ? 2 : trap.
    [Fact]
    public async Task ATrapInExpressionPositionTrapsOnlyWhenReached()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var n = new IrLocal(0, "n", IrType.Number);
            return Entry(std, [n],
            [
                new IrStatement.Assign(n, new IrExpression.Conditional(new IrExpression.Boolean(true), new IrExpression.Number(1),
                    new IrExpression.Trap(IrType.Number, TrapCode.TypeMismatch, "not reached"))),
                new IrStatement.Evaluate(Print(std, NumberText(Read(n)))),
                new IrStatement.Assign(n, new IrExpression.Conditional(new IrExpression.Boolean(false), new IrExpression.Number(2),
                    new IrExpression.Trap(IrType.Number, TrapCode.TypeMismatch, "value is not a Circle"))),
                new IrStatement.Evaluate(Print(std, NumberText(Read(n)))),
            ]);
        }, expectedTrap: "TypeMismatch");
        Assert.Equal("1\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("TypeMismatch", run.StandardError);
        Assert.Contains("value is not a Circle", run.StandardError);
    }

    // The IR verifier refuses what the IR does not define, before any module is
    // written. A finally that ends with return, break or continue would
    // override the completion that ran it (JavaScript lets it discard a pending
    // error); the IR refuses it.
    // spec: CMP-IR-008(1)
    // spec: CMP-IR-008(2)
    // spec: CMP-IR-008(3)
    // spec: CMP-IR-008(4)
    // spec: CMP-IR-008(5)
    [Fact]
    public async Task UnsupportedFormsAreRefusedByTheVerifier()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var e = new IrLocal(0, "e", IrType.String);
        var n = new IrLocal(0, "n", IrType.Number);

        void Refused(string expected, IrType result, ImmutableArray<IrLocal> locals, ImmutableArray<IrStatement> body)
        {
            var function = Function("main", locals, IrType.ExitCode, [new IrStatement.Evaluate(CallTo(1, [], result))]);
            var refused = Function("refused", locals, result, body);
            var error = Assert.Throws<CompilerInvariantException>(() => ModuleEmitter.Emit(Program(std, [], [function, refused], [])));
            Assert.Contains(expected, error.Message);
        }

        Refused("cannot leave a finally body", IrType.Number, [],
            [new IrStatement.Try([], new IrCatch(null, []), [new IrStatement.Return(new IrExpression.Number(1))])]);
        Refused("cannot leave a finally body", IrType.Void, [n],
        [
            new IrStatement.Loop(new IrExpression.Boolean(true),
                [new IrStatement.Try([], null, [new IrStatement.Break()])], []),
        ]);
        Refused("cannot leave a finally body", IrType.Void, [n],
        [
            new IrStatement.Loop(new IrExpression.Boolean(true),
                [new IrStatement.Try([], null, [new IrStatement.Try([new IrStatement.Continue()], null, [])])], []),
        ]);
        Refused("must be inside the catch that binds it", IrType.Void, [e],
            [new IrStatement.Try([new IrStatement.Rethrow(e)], new IrCatch(e, []), null)]);
        Refused("must be inside the catch that binds it", IrType.Void, [e],
            [new IrStatement.Try([], new IrCatch(e, []), [new IrStatement.Rethrow(e)])]);
        Refused("needs a catch, a finally, or both", IrType.Void, [], [new IrStatement.Try([], null, null)]);
        Refused("must be a String", IrType.Void, [], [new IrStatement.Throw(new IrExpression.Number(1))]);
        Refused("must be a String", IrType.Void, [n], [new IrStatement.Try([], new IrCatch(n, []), null)]);
        Refused("cannot raise AssertFail", IrType.Void, [], [new IrStatement.Trap(TrapCode.AssertFail, "an error is not a trap")]);
        Refused("cannot raise None", IrType.Void, [], [new IrStatement.Trap(TrapCode.None, "no code")]);
    }

    private static async Task<string> RunAsync(Func<LinkedModule, ExecutableProgram> build, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.EmitAndRunAsync(build, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static ExecutableProgram Entry(LinkedModule std, ImmutableArray<IrLocal> locals, ImmutableArray<IrStatement> body) =>
        Program(std, [], [Function("main", locals, IrType.ExitCode, body)], []);

    private static IrFunction Function(
        string name, ImmutableArray<IrLocal> locals, IrType result, ImmutableArray<IrStatement> body, int parameters = 0) =>
        new(name, IrFunctionKind.Free, null, parameters, locals, result, body);

    private static IrStatement.Evaluate Say(LinkedModule std, string text) =>
        new IrStatement.Evaluate(Print(std, Text(text)));

    private static IrStatement.Evaluate Show(LinkedModule std, IrExpression text) =>
        new IrStatement.Evaluate(Print(std, text));

    private static IrStatement.Throw Throw(string message) => new IrStatement.Throw(Text(message));

    private static IrExpression.String Text(string text) => new IrExpression.String(text);

    private static IrExpression.Local Read(IrLocal local) => new IrExpression.Local(local);

    private static IrExpression.Call CallTo(int function, ImmutableArray<IrExpression> arguments, IrType result) =>
        new IrExpression.Call(new IrCallee.Function(function), arguments, result);

    private static IrExpression.Intrinsic Concat(IrExpression left, IrExpression right) =>
        new IrExpression.Intrinsic(IntrinsicId.StringConcat, [left, right], IrType.String);

    private static IrExpression.Intrinsic NumberText(IrExpression value) =>
        new IrExpression.Intrinsic(IntrinsicId.SourceNumberToString, [value], IrType.String);

    private static IrExpression.Binary Compare(IrBinaryOperator comparison, IrExpression left, double right) =>
        new IrExpression.Binary(comparison, left, new IrExpression.Number(right), IrType.Boolean);
}
