namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly Dictionary<Class, Operand> classNames = [];
    private readonly Dictionary<(Op, Part), Class> classProperties = [];

    // A computed property supplies the name of its anonymous class before
    // static initialization runs. Keep that key for the object literal too.
    private void ClassNames()
    {
        foreach (var f in program.Functions)
        {
            Dictionary<int, Class>? made = null;
            foreach (var op in Program.Walk(f.Body))
            {
                if (op.Kind == OpKind.Class && op.Result != null)
                    (made ??= [])[op.Result.Id] = op.Class!;
                if (op.Kind != OpKind.Object) continue;
                foreach (var part in op.Parts)
                {
                    if (part.Key == null) continue;
                    var code = part.Value switch
                    {
                        Operand.Made m => m.Class,
                        Operand.Temp t => made?.GetValueOrDefault(t.Id),
                        _ => null
                    };
                    if (code is not { Called: "" }) continue;
                    classNames[code] = part.Key;
                    classProperties[(op, part)] = code;
                }
            }
        }
    }
}
