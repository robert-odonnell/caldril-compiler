using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-VALUE-014(1). The interpreter remembers the original
    // description and one creation site. A later change to the name
    // or message does not change that text. Do not retain the error.
    private int? errorSites;
    private bool? readsStacks;
    private bool ReadsStacks => readsStacks ??= libraryAliases.ContainsValue("JSON.stringify") || AllOps.Any(pair =>
        pair.Op.Name is "stack" or "JSON.stringify" or "globalThis.JSON.stringify" || pair.Op.Target is Target.Library { Name: "JSON.stringify" });

    private IrExpression.GetField ErrorSites() => WeakTable(ref errorSites, "<>errorSites");

    private sealed partial class FunctionLowering
    {
        private IrExpression SourceError(string name, IrExpression[] args)
        {
            var created = Error(name, args);
            if (!owner.ReadsStacks) return created;
            var saved = Local("error", created.Type);
            return new IrExpression.Let(saved, created,
                new IrExpression.Sequence([SaveStack(Get(saved), name)], Get(saved)));
        }

        private IrStatement SaveStack(IrExpression error, string name)
        {
            var message = new IrExpression.GetField(error, 0, IrType.String);
            var description = Cond(Eq(message, Text("")), Text(name), Concat(Text(name + ": "), message));
            var text = Concat(description, Concat(Text("\n    at "), constructionSite ?? Text(here.ToString())));
            return SetStack(error, text);
        }

        private IrStatement SetStack(IrExpression error, IrExpression text) =>
            Do(RuntimeLibrary.WeakEntrySet(owner.ErrorSites(), Fit(error, IrType.Object), Fit(text, Any)));

        private IrExpression StackText(IrExpression error) =>
            Fit(RuntimeLibrary.WeakEntry(owner.ErrorSites(), Fit(error, IrType.Object)), IrType.String);
    }
}
