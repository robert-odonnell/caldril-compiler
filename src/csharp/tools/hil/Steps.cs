using System.Text;
using Caldril.Hil;

namespace Caldril.Tools.Hil;

// Every step of the files that are counted, by what a ban can ask of it (Traits) and by its place in the source: what the
// productions tool needs to say which forms of the grammar a ban touches. For each file its name, how many steps it has,
// and each of them as its kind, start and length; then an empty name, and the kinds.
internal sealed class Steps : IDisposable
{
    private readonly BinaryWriter to;
    private readonly Dictionary<string, int> kinds = [];

    internal Steps(string path) => to = new(File.Create(path), Encoding.UTF8);

    internal void Add(Caldril.Hil.Program program, Func<string, bool> counts)
    {
        var steps = program.Ops.Where(at => counts(at.Op.At.File)).ToLookup(static at => at.Op.At.File, static at => at.Op);
        foreach (var file in program.Modules.Select(static module => module.File).Where(counts))
        {
            to.Write($"{program.Name}/{file}");
            var here = steps[file].ToList();
            to.Write7BitEncodedInt(here.Count);
            foreach (var op in here)
            {
                var kind = string.Join('\n', Traits.Of(op));
                if (!kinds.TryGetValue(kind, out var id)) kinds[kind] = id = kinds.Count;
                to.Write7BitEncodedInt(id);
                to.Write7BitEncodedInt(op.At.Start);
                to.Write7BitEncodedInt(Math.Max(0, op.At.End - op.At.Start));
            }
        }
    }

    public void Dispose()
    {
        to.Write("");
        to.Write7BitEncodedInt(kinds.Count);
        foreach (var kind in kinds.Keys) to.Write(kind);
        to.Dispose();
    }
}
