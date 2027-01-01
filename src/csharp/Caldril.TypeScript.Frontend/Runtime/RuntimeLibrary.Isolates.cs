using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Library/isolates.ts handles messages. HIL lowering supplies the closures.
public sealed partial class RuntimeLibrary
{
    private const int SendAndDelegate = 1 | 4;   // VM-PORT-001
    private const int Services = 5;              // VM-CAP-003

    private static readonly IrType Bytes = IrType.ArrayOf(IrType.U8);

    private static IrExpression Utf8Bytes(IrExpression text) => Intrinsic(IntrinsicId.StringToUtf8, Bytes, text);

    private static IrExpression Utf8Text(IrExpression bytes) => Intrinsic(IntrinsicId.StringFromUtf8, IrType.String, bytes);

    // VM-CAP-003. The manifest isolates.ts writes, from this isolate's own rights, as the VM reads it.
    public IrExpression SpawnManifest(IrExpression grants, IrExpression heapBytes, IrExpression units) =>
        Invoke("runIsolated.manifest", IrType.ArrayOf(IrType.I32), [grants, heapBytes, units], f =>
        {
            var names = f.Parameter("grants", grants.Type);
            var heap = f.Parameter("heapBytes", IrType.ArrayOf(IrType.Number));   // empty for a limit that is not given
            var allowance = f.Parameter("units", IrType.ArrayOf(IrType.Number));
            var numbers = f.Local("numbers", IrType.ArrayOf(IrType.Number));
            var words = f.Local("words", IrType.ArrayOf(IrType.I32));
            var i = f.Local("index", IrType.Number);
            var held = Enumerable.Range(1, Services).Select(static service =>
                (IrExpression)new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.GrantRights, IrType.Int32, IrScalars.I32(service))));
            return
            [
                Set(numbers, Export("runIsolated", "isolates.ts", "manifest", numbers.Type, Get(names), ArrayOf(IrType.Number, [.. held]), Get(heap), Get(allowance))),
                Set(words, ArrayOf(IrType.I32)),
                Set(i, Num(0)),
                While(Lt(Get(i), Length(Get(numbers))),
                    Do(new IrExpression.ArrayAppend(Get(words), ArrayOf(IrType.I32, new IrExpression.Convert(IrCode.At(Get(numbers), Get(i)), IrType.I32)))),
                    Set(i, Add(Get(i), Num(1)))),
                Return(Get(words)),
            ];
        });

    public static IrExpression OpenMailbox(IrType mailbox) => Intrinsic(IntrinsicId.MailboxCreate, mailbox, IrScalars.I32(64));

    // What a child is given: it can send to the mailbox and pass that on, and nothing else.
    public static IrExpression Sender(IrExpression mailbox) =>
        Intrinsic(IntrinsicId.MailboxAttenuate, mailbox.Type, mailbox, IrScalars.I32(SendAndDelegate));

    public static IrExpression ResultBytes(IrExpression text) => Utf8Bytes(text);

    // In the child: sends the question with a mailbox of its own for the answer, so requests of
    // different async functions never take each other's.
    public IrExpression AskCaller(IrExpression caller, IrExpression text) =>
        Invoke("runIsolated.ask", IrType.String, [caller, text], f =>
        {
            var to = f.Parameter("caller", caller.Type);
            var question = f.Parameter("text", IrType.String);
            var replies = f.Local("replies", caller.Type);
            var attached = f.Local("attached", IrType.ArrayOf(caller.Type));
            var answer = f.Local("answer", IrType.String);
            return
            [
                Set(replies, Intrinsic(IntrinsicId.MailboxCreate, caller.Type, IrScalars.I32(1))),
                // A capability is stored and read by the array intrinsics: the array opcodes refuse one.
                Set(attached, new IrExpression.AllocateArray(attached.Type, IrScalars.ElementsAreTraced(attached.Type), IrScalars.I32(1))),
                Do(Intrinsic(IntrinsicId.ArraySet, IrType.Void, Get(attached), IrScalars.I32(0), Sender(Get(replies)))),
                IfElse(Intrinsic(IntrinsicId.MailboxSendWith, IrType.Boolean, Get(to), Utf8Bytes(Get(question)), Get(attached)),
                    [Set(answer, Utf8Text(Intrinsic(IntrinsicId.MailboxReceive, Bytes, Get(replies))))],
                    [Set(answer, Text("!request: too many requests are waiting for the caller."))]),
                Do(Intrinsic(IntrinsicId.MailboxClose, IrType.Void, Get(replies))),
                Return(Get(answer)),
            ];
        });

    // In the caller, on a fiber of its own: tells the mailbox when the child has ended. The message
    // carries no reply mailbox, which every request does. A full mailbox is being read, so it empties.
    public IrExpression AnnounceEnd(IrExpression child, IrExpression mailbox) =>
        Invoke("runIsolated.announce", IrType.Void, [child, mailbox], f =>
        {
            var isolate = f.Parameter("child", child.Type);
            var to = f.Parameter("mailbox", mailbox.Type);
            return
            [
                Do(Intrinsic(IntrinsicId.IsolateOutcome, Bytes, Get(isolate), ArrayOf(IrType.I32, IrScalars.I32(0)), ArrayOf(IrType.String, Text(""), Text("")))),
                While(Not(Intrinsic(IntrinsicId.MailboxSend, IrType.Boolean, Get(to), ArrayOf(IrType.U8))),
                    Do(Intrinsic(IntrinsicId.FiberYield, IrType.Void))),
                new IrStatement.Return(null),
            ];
        });

    // In the caller: answers each request in turn until the child has ended.
    public IrExpression AnswerRequests(IrExpression mailbox, IrExpression onRequest, ModuleTypeReference capability) =>
        Invoke("runIsolated.answer", IrType.Void, [mailbox, onRequest], f =>
        {
            var from = f.Parameter("mailbox", mailbox.Type);
            var handler = f.Parameter("onRequest", onRequest.Type);
            var text = f.Local("text", IrType.String);
            var replies = f.Local("replies", IrType.ArrayOf(mailbox.Type));
            var answer = Export("runIsolated", "isolates.ts", "answer", IrType.String, Get(handler), Get(text));
            return
            [
                While(True,
                    Set(text, Utf8Text(Intrinsic(IntrinsicId.MailboxReceive, Bytes, Get(from)))),
                    Set(replies, Intrinsic(IntrinsicId.MailboxTakeCaps, replies.Type, new IrExpression.TypeWitness(capability, RuntimeTypeIdPurpose.ExactType))),
                    If(Eq(Length(Get(replies)), Num(0)), Break),
                    Do(Intrinsic(IntrinsicId.MailboxSend, IrType.Boolean, Intrinsic(IntrinsicId.ArrayGet, mailbox.Type, Get(replies), IrScalars.I32(0)),
                        Utf8Bytes(answer)))),
                Do(Intrinsic(IntrinsicId.MailboxClose, IrType.Void, Get(from))),
                new IrStatement.Return(null),
            ];
        });

    // VM-ISO-006(4). An outcome, not a join: a join's trap could not be caught. The fourth code cell
    // links the child to the error `failed` throws, so an uncaught one names it (CONTRACT-HOST-015(4)).
    public IrExpression IsolateResult(IrExpression child) =>
        Invoke("runIsolated.result", IrType.String, [child], f =>
        {
            var isolate = f.Parameter("child", child.Type);
            var code = f.Local("code", IrType.ArrayOf(IrType.I32));
            var details = f.Local("details", IrType.ArrayOf(IrType.String));
            var bytes = f.Local("bytes", Bytes);
            return
            [
                Set(code, ArrayOf(IrType.I32, IrScalars.I32(0), IrScalars.I32(0), IrScalars.I32(0), IrScalars.I32(0))),
                Set(details, ArrayOf(IrType.String, Text(""), Text(""))),
                Set(bytes, Intrinsic(IntrinsicId.IsolateOutcome, Bytes, Get(isolate), Get(code), Get(details))),
                If(new IrExpression.ScalarBinary(IrScalarOperator.NotEqual, IrCode.At(Get(code), Num(0)), IrScalars.I32(0), IrType.Boolean),
                    Do(Export("runIsolated", "isolates.ts", "failed", IrType.Void, IrCode.At(Get(details), Num(0)), IrCode.At(Get(details), Num(1))))),
                Return(Utf8Text(Get(bytes))),
            ];
        });
}
