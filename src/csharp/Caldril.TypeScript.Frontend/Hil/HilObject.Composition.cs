using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-SOURCE-009(5). The declaration text carries the tag. The
// executable facts identify the actual function and class, even for a
// private implementation returned through a public interface.
internal static partial class HilObject
{
    private sealed partial class Encoder
    {
        private void Compositions(IReadOnlyList<Module> modules)
        {
            var files = modules.Select(module => module.File).ToHashSet(StringComparer.Ordinal);
            List(project.Composers.Where(pair => files.Contains(pair.Key.File)), pair =>
            {
                Function(pair.Key);
                Int(pair.Value.Index);
                ServiceName(pair.Value.Interface);
                Text(pair.Value.ReadProperty);
            });
            List(project.Eligibility.Where(pair => files.Contains(pair.Key.Code.File)), pair =>
            {
                Class(pair.Key.Code);
                ServiceName(pair.Key.Interface);
                Text(pair.Value);
            });
        }
    }

    private sealed partial class Decoder
    {
        private void Compositions(IReadOnlyList<Module> modules)
        {
            var files = modules.Select(module => module.File).ToHashSet(StringComparer.Ordinal);
            var contracts = link.Libraries.Where(unit => dependencies.Contains(unit.Code.Name))
                .SelectMany(unit => unit.Project.Composers.Values).Select(role => role.Interface).ToHashSet();
            for (var n = Count(); n > 0; n--)
            {
                var code = Function() ?? throw Bad();
                var index = Int();
                var contract = ServiceName();
                var property = Text();
                if (!modules.Any(m => m.Functions.Contains(code)) || code.Kind != FunctionKind.Function ||
                    (uint)index >= (uint)code.Parameters.Count || contract.Name.Length == 0 ||
                    !files.Contains(contract.File) && !contracts.Contains(contract) ||
                    !project.Composers.TryAdd(code, new(index, contract, property))) throw Bad();
                contracts.Add(contract);
            }
            for (var n = Count(); n > 0; n--)
            {
                var code = Class() ?? throw Bad();
                var contract = ServiceName();
                if (!modules.Any(m => m.Classes.Contains(code)) || !contracts.Contains(contract) ||
                    !project.Eligibility.TryAdd((code, contract), Text())) throw Bad();
            }
            if (later.Count != 0) throw Bad();
        }
    }
}
