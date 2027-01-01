using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Caldril.Backend.Ir;
using Caldril.TypeScript.Frontend.HilLowering;
using Op = Caldril.Hil.Op;

namespace Caldril.Tools.Hil;

internal static partial class Visualization
{
    // What an operation does at run time to make sure of its value.
    internal sealed record RuntimeCheck(string Kind, string? Trap, string Message);

    // Reads the checks from the typed IR that each operation made. A region is
    // lowered before its owner, whose code contains it: the first one to have a
    // node keeps it.
    private sealed class CheckReader(StorageRecording.Pass pass)
    {
        private readonly HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> properties = [];

        internal IEnumerable<RuntimeCheck> Of(Op op)
        {
            // A function can be lowered more than once, for example for two receivers.
            var found = new List<RuntimeCheck>();
            foreach (var root in pass.Code.GetValueOrDefault(op) ?? []) Walk(root, found);
            foreach (var reason in pass.Skipped.GetValueOrDefault(op) ?? []) found.Add(new("Skipped", null, reason));
            return found.Distinct();
        }

        private string Named(IrType type) => type.Kind switch
        {
            IrTypeKind.Class => pass.Classes[type.Index].Name,
            IrTypeKind.Constructed => pass.Classes[pass.ConstructedTypes[type.Index].Class].Name,
            IrTypeKind.Shape => "a record view",
            IrTypeKind.Object => "a union carrier",
            _ => type.Kind.ToString(),
        };

        private void Walk(object? node, List<RuntimeCheck> found)
        {
            if (node is null or string or IrType or IrLocal) return;
            if (node is IEnumerable many)
            {
                foreach (var item in many) Walk(item, found);
                return;
            }
            var type = node.GetType();
            if (type.IsEnum || type.Namespace != typeof(IrExpression).Namespace) return;
            if (!type.IsValueType && !seen.Add(node)) return;
            switch (node)
            {
                case IrStatement.Trap trap: found.Add(new("Checked", trap.Code.ToString(), trap.Message)); break;
                case IrExpression.Trap trap: found.Add(new("Checked", trap.Code.ToString(), trap.Message)); break;
                case IrExpression.Present present: found.Add(new("Checked", present.Code.ToString(), present.Description)); break;
                case IrExpression.CheckedInt32 whole: found.Add(new("Checked", "IntegerOverflow", whole.Description)); break;
                case IrExpression.Narrow narrow: found.Add(new("Cast", null, Named(narrow.Target))); break;
            }
            var list = properties.GetOrAdd(type, static type => [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(one => one.GetIndexParameters().Length == 0 && !one.PropertyType.IsPrimitive && !one.PropertyType.IsEnum)]);
            foreach (var property in list) Walk(property.GetValue(node), found);
        }
    }
}
