using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilShapes
{
    // A handle retains the declaring symbol even where two interfaces have the same members.
    internal sealed class Handle : Caldril.Shapes.Ty
    {
        internal Handle(Symbol owner) => Owner = owner;
        internal Handle(NativeName name) => Name = name;
        internal Symbol? Owner { get; }
        internal NativeName? Name { get; }
        protected override int Hash() => Name?.GetHashCode() ?? Owner!.GetHashCode();
    }
}

internal sealed partial class HilProject
{
    internal List<IrForeignType> Foreign { get; } = [];

    // spec: VM-NATIVE-001(1). A handle is an instance of the host's nominal
    // interface. It cannot be made from the fields of a JavaScript object.
    internal IrType Handle(Symbol owner) => Handle(NativeType(owner));

    internal IrType Handle(HilShapes.Handle handle) => Link == null ? Handle(handle.Owner!)
        : Handle(NativeType(handle.Name ?? NativeName(handle.Owner!)));

    internal IrType Handle(NativeName id) => Handle(NativeType(id));

    internal ExportedType NativeType(NativeName id)
    {
        var declaration = NativeDeclaration(id) ?? throw new NotSupportedException($"Unknown native interface '{id.File}/{id.Name}'.");
        var type = declaration.Contract.TypeOf(project.ModuleName, [id.File], id.Name);
        return new ExportedType(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(type.Module, type.Namespace), type.Name, SymbolDeclarationKind.Type, 0),
            type, new ExportedTypeBody.Closed(default), new ExportedTypeDescriptor(ExportedTypeKind.Interface, null, [], [], [], null), default);
    }

    private IrType Handle(ExportedType type)
    {
        var foreign = new IrForeignType(type, []) { IsNativeInterface = true };
        var index = Foreign.FindIndex(other => other.IsNativeInterface && other.Definition == foreign.Definition);
        if (index >= 0) return IrType.ForeignOf(index);
        Foreign.Add(foreign);
        return IrType.ForeignOf(Foreign.Count - 1);
    }
}
