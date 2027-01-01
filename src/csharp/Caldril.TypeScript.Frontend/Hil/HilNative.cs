using Caldril.TypeScript.Frontend.Library;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Dictionary<Target.Package, IntrinsicFunctions.Row> Intrinsics { get; } = new(ReferenceEqualityComparer.Instance);
    internal ExportedType NativeType(Symbol symbol) => NativeType(NativeName(symbol));
}
