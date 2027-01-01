using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<IrInterface> serviceInterfaces = [];
    private readonly List<ProvisionDeclaration> registrations = [];

    // spec: CMP-TOKEN-002(1), CMP-TOKEN-004(3). Two tokens can name the
    // same interface. Publish it once and witness it once per provider.
    private void PrepareProviders(HilProject links)
    {
        // Each object has its own shape ids. Use the view of the first
        // declaration for every witness of that same nominal interface.
        var types = new Dictionary<ModuleTypeIdentity.Nominal, (IrType Interface, IrType View)>();
        foreach (var service in links.Services.Values)
        {
            var name = (ModuleTypeIdentity.Nominal)service.Token.ServiceType.Identity;
            if (types.ContainsKey(name)) continue;
            var view = TypeOf(service.Shape);
            if (!view.IsShape) throw new NotYetException($"a service without an object interface ({name.Name})");
            types.Add(name, (IrType.InterfaceOf(serviceInterfaces.Count), view));
            var slot = new IrInterfaceSlot(ProvisionInterface.ShapeSlot, [], view) { StatesShape = true };
            serviceInterfaces.Add(new(name.Name, [slot]) { Namespace = name.Namespace.Segments });
        }
        foreach (var (service, code, at) in links.Providers)
        {
            var id = ClassIndex(code);
            if (!publishedClasses.Any(item => item.Class == id))
            {
                var factory = new FunctionLowering(this, program.Modules.First(module => module.File == code.File).Start);
                functions.Add(factory.ProviderConstructor(code, id));
                publishedClasses.Add(new(id, [.. code.Fields.Where(f => f.IsReadonly && !f.IsStatic).Select(f => FieldName(f.Name, code))]));
            }
            var provider = classes[id];
            var contract = (ModuleTypeIdentity.Nominal)service.Token.ServiceType.Identity;
            var (type, view) = types[contract];
            registrations.Add(new(service.Token, new(new(program.Name), new(provider.Namespace), provider.Name, 0)));
            if (provider.Implementations.Any(entry => entry.Interface == type)) continue;
            var name = $"{ProvisionDeclaration.AdapterNamePrefix}{contract.Module.Value}:{string.Join("/", contract.Namespace.Segments)}:{contract.Name}:{ProvisionInterface.ShapeSlot}";
            var self = new IrLocal(0, "this", IrType.Of(id));
            Converts(self.Type, view, at);
            var method = new IrFunction(name, IrFunctionKind.Method, id, 0, [self], view,
                [new IrStatement.Return(new IrExpression.ToShape(Get(self), view))]) { StatesShape = true };
            classes[id] = provider with { Implementations = provider.Implementations.Add(new(type, [functions.Count])) };
            functions.Add(method);
        }
    }

    // spec: CMP-IR-032(2). Derived instances inherit the base provider's
    // conversion. The dynamic structural dispatch still sees each override.
    private void InheritProviderInterfaces()
    {
        if (publishedInterfaceCount == 0) return;
        for (var i = 1; i < classes.Count; ++i)
        {
            var child = classes[i];
            if (child.Base is not { } parent) continue;
            foreach (var inherited in classes[parent].Implementations)
                if (inherited.Interface.IsInterface && inherited.Interface.Index < publishedInterfaceCount &&
                    !child.Implementations.Any(entry => entry.Interface == inherited.Interface))
                    child = child with { Implementations = child.Implementations.Add(inherited) };
            classes[i] = child;
        }
    }

    // spec: CMP-TOKEN-003(1). Provider metadata is a value supplied by the
    // VM. Collection operations and key construction are ordinary HIL bodies.
    private Class ProviderClass(string name)
    {
        if (RuntimeDefinition("providers.ts", name) is not Operand.Made(var code))
            throw new NotYetException($"missing runtime provider class '{name}'");
        ReachRuntime(runtimeFiles[code.File]);
        return code;
    }

    private bool IsProviders(IrType type) => type.Kind == IrTypeKind.Class &&
        runtimeUnit.Definitions.TryGetValue((Caldril.TypeScript.Runtime.RuntimeModule.Identity + "/providers.ts", "Providers"),
            out var definition) && definition is Operand.Made(var code) &&
        indices.TryGetValue(code, out var index) && type.Index == index;

    private sealed partial class FunctionLowering
    {
        // spec: CMP-TOKEN-004(2). The host supplies no arguments. Keep the
        // ordinary constructor's defaults, rest handling and base initialization.
        internal IrFunction ProviderConstructor(Class code, int index)
        {
            var receiver = Local("this", IrType.Of(index));
            RequireClass(code);
            Initialize(code, Get(receiver), []);
            body.Add(new IrStatement.Return(null));
            return new(ProvisionDeclaration.ConstructorName, IrFunctionKind.Constructor, index, 0, [.. locals], IrType.Void, [.. body])
                { Namespace = [code.File] };
        }

        // spec: CMP-TOKEN-003(1). The token fixes the service view at the
        // call to create. All providers share the runtime storage for metadata.
        private bool ProviderCall(Op op, Target.Library target)
        {
            if (owner.project is not { } links) return false;
            if (target.Name == "provide" && links.Providers.Any(p => p.At == op.At)) return true;
            if (links.Discovery.TryGetValue(target, out var service))
            {
                Gives(op, owner.RuntimeCall("providers.ts", "providers", TypeOf(op.Result!.Type),
                    [new IrExpression.ProviderData(service.Token)]));
                return true;
            }
            if (target.Name.Split('.') is not [var name, var member] || name is not ("Providers" or "Provider" or "ProviderKey") ||
                op.Operands is not [var receiver]) return false;
            var self = target.Name == "ProviderKey.fromText" ? null : Receiver(receiver);
            var call = ProviderMethod(self, name, member, Arguments(op));
            Gives(op, Fit(call, TypeOf(op.Result!.Type)));
            return true;
        }

        // spec: TS-TOKEN-010(7). A loop and an explicit call dispatch
        // to the same checked methods in the runtime object.
        private IrExpression.Call ProviderMethod(IrExpression? self, string name, string member, params IrExpression[] arguments)
        {
            var code = owner.ProviderClass(name);
            var method = code.Functions.Find(f => f.IsStatic == (self == null) && f.Kind == FunctionKind.Method && f.Member == member)
                ?? throw new NotYetException($"the provider method {name}.{member}");
            return Invoke(method, self, arguments);
        }
    }
}
