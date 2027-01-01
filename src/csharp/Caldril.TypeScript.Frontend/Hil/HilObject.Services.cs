using Caldril.Hil;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-TOKEN-002, CMP-TOKEN-004. A token is defined in one object.
// Both registration and discovery refer to the checked declaration, including
// when it is visible through an intermediate library's re-export.
internal static partial class HilObject
{
    private sealed partial class Encoder
    {
        private void ServiceName(HilProject.ServiceName name) { Text(name.File); Text(name.Name); }

        private void ServiceContracts()
        {
            Flag(project.Effectful);
            List(project.LocalServices.Values, service =>
            {
                ServiceName(service.Key); ServiceName(service.Interface); Shape(service.Shape);
            });
            List(project.LocalProviders, registration =>
            {
                ServiceName(registration.Service.Key); Class(registration.Code); At(registration.At);
            });
        }
    }

    private sealed partial class Decoder
    {
        private readonly HashSet<string> dependencies = new(StringComparer.Ordinal);
        private readonly Dictionary<HilProject.ServiceName, HilProject.ServiceToken> available = [];
        private HilProject.ServiceName ServiceName() => new(Name(), Name());

        private void ServiceContracts(string name, List<ModuleDeclarationScope> scopes)
        {
            var files = scopes.Select(scope => name + "/" + scope.Name).ToHashSet(StringComparer.Ordinal);
            project.Effectful = Flag();
            foreach (var library in link.Libraries)
                if (dependencies.Contains(library.Code.Name))
                    foreach (var (key, service) in library.Project.LocalServices)
                        available.Add(key, service);
            for (var remaining = Count(); remaining > 0; remaining--)
            {
                var key = ServiceName();
                var contract = ServiceName();
                if (!files.Contains(key.File) || key.Name.Length == 0 || contract.Name.Length == 0 ||
                    !files.Contains(contract.File) && !available.Values.Any(t => t.Interface == contract)) throw Bad();
                var service = project.AddService(key, contract, Shape() ?? throw Bad());
                project.LocalServices.Add(key, service);
                available.Add(key, service);
            }
            var pairs = new HashSet<(HilProject.ServiceName, Class)>();
            for (var remaining = Count(); remaining > 0; remaining--)
            {
                var service = available[ServiceName()];
                var code = Class() ?? throw Bad();
                var at = At();
                if (project.Effectful || !files.Contains(code.File) || code.File != at.File || !pairs.Add((service.Key, code)))
                    throw Bad();
                project.LocalProviders.Add((service, code, at));
            }
        }

        private Target.Library LibraryCall()
        {
            var target = new Target.Library(Name());
            if (target.Name == "providers") project.Discovery.Add(target, available[ServiceName()]);
            return target;
        }

        private void ValidateProviders(List<Module> modules, List<((string File, string Name) Key, Operand Value)> definitions)
        {
            foreach (var (_, code, at) in project.LocalProviders)
                if (!modules.Any(module => module.File == code.File && module.Classes.Contains(code) &&
                    module.Start.Body.Any(op => op.Target is Target.Library { Name: "provide" } && op.At == at)) ||
                    !definitions.Any(entry => entry.Key.File == code.File && entry.Value is Operand.Made made && made.Class == code))
                    throw Bad();
        }
    }
}
