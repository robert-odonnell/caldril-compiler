using Caldril.Hil;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Dictionary<(string File, string Name), ExportedIntrinsicTypeRole> IntrinsicRoles { get; } = [];
}

// spec: TS-ROLE-002(5), VM-LOAD-009(6). A role belongs to one source declaration,
// not a favourite spelling of its class. It grants no access to private intrinsics.
internal static partial class HilObject
{
    private sealed partial class Encoder
    {
        private void IntrinsicRoles() => List(project.IntrinsicRoles, entry =>
        {
            Text(entry.Key.File); Text(entry.Key.Name); Int((int)entry.Value);
        });
    }

    private sealed partial class Decoder
    {
        private void IntrinsicRoles(List<Module> modules, Dictionary<(string File, string Name), Operand> definitions)
        {
            HashSet<ExportedIntrinsicTypeRole> seen = [];
            for (var count = Count(); count > 0; count--)
            {
                var key = (File: Name(), Name: Name());
                var raw = Int();
                var role = (ExportedIntrinsicTypeRole)raw;
                if ((int)role != raw || !seen.Add(role) || !project.IntrinsicRoles.TryAdd(key, role) ||
                    string.IsNullOrEmpty(key.Name) || !modules.Any(module => module.File == key.File)) throw Bad();
                // Interfaces have no value in HIL. Recheck the part of the class
                // shape represented here. The final image checks the full ABI.
                var value = definitions.GetValueOrDefault(key);
                if (role == ExportedIntrinsicTypeRole.Capability && value == null) continue;
                if (value is not Operand.Made(var code) || code.File != key.File || code.Base != null ||
                    !modules.Any(module => module.File == key.File && module.Classes.Contains(code))) throw Bad();
                if (IntrinsicRoleShapes.IsByteStorage(role) && code.Fields.Count == 0 &&
                    code.Functions.All(f => f.Kind == FunctionKind.Constructor)) continue;
                if (role == ExportedIntrinsicTypeRole.Map &&
                    MapFields.All(name => code.Fields.Any(field => !field.IsStatic && field.Name == name))) continue;
                if (role == ExportedIntrinsicTypeRole.Providers &&
                    code.Functions.Any(f => f.Member == "count") && code.Functions.Any(f => f.Member == "at")) continue;
                throw Bad();
            }
        }

        private static readonly string[] MapFields = ["entries", "hashes", "order", "live", "slots", "used", "size", "next"];
    }
}
