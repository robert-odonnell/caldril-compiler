using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<Function> abstractMethods = [];

    private IEnumerable<Function> Contracts(Class c)
    {
        foreach (var group in c.AbstractMembers.GroupBy(m => (m.Member, m.Kind)))
        {
            var member = group.Count() == 1 ? group.First() : Overloaded([.. group]);
            abstractMethods.Add(member);
            captures[member] = [];
            links[member] = [];
            yield return member;
        }
    }

    // spec: TS-CLASS-025(2)
    // Overloads share one virtual entry. Pass the positions where their
    // signatures differ in boxes. The call checks its own overload result.
    private static Function Overloaded(Function[] methods)
    {
        var first = methods[0];
        if (methods.Any(m => m.Parameters.Any(p => p.IsRest)))
            throw new NotYetException("an overloaded abstract method with rest arguments");
        TypeRef open = new("unknown", Kinds.Unknown) { Shape = new(() => Caldril.Shapes.Ty.Unknown) };
        var result = new Function(first.Id, first.Name, first.Kind, first.File)
        {
            Class = first.Class, Member = first.Member, At = first.At,
            Result = methods.All(m => m.Result == first.Result) ? first.Result : open,
        };
        var count = methods.Max(m => m.Parameters.Count);
        for (int i = 0; i < count; ++i)
        {
            var type = methods.All(m => i < m.Parameters.Count && m.Parameters[i].Type == first.Parameters[i].Type)
                ? first.Parameters[i].Type : open;
            result.Parameters.Add(new($"argument {i + 1}", VariableKind.Parameter, type, result));
        }
        return result;
    }
}
