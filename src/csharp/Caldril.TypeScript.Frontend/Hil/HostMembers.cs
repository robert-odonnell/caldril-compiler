using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    private Op HostMember(Op op, Symbol? declaration)
    {
        if (declaration != null) Project?.HostProperty(op, declaration);
        return op;
    }
}

internal sealed partial class HilProject
{
    internal Target.Package HostMethod(Symbol owner, Node method, bool isStatic)
    {
        // A method belongs to the interface which declared it.
        var declared = isStatic ? owner : method.Parent!.Symbol() ?? owner;
        return NativeCall(declared, method.NameSlot!.Text, method, isStatic);
    }

    internal void HostProperty(Op op, Symbol symbol)
    {
        if (op.Kind is not (OpKind.Read or OpKind.Write or OpKind.Global) ||
            symbol.ValueDeclaration is not { Kind: Kind.PropertySignature or Kind.GetAccessor or Kind.SetAccessor } declaration)
            return;
        var isStatic = NativeStatics.IsOwner(declaration.Parent!);
        var declared = isStatic ? declaration.Parent!.Parent!.Symbol() : declaration.Parent!.Symbol();
        if (declared != null && (isStatic || NativeInterface.Is(declared)))
            NativeProperties.Add(op, NativeMember(declared,
                (op.Kind == OpKind.Write ? "set:" : "") + declaration.NameSlot!.Text, declaration, isStatic));
    }
}
