using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Each reached IR helper has one local definition in the executable. Reserve
// its index before lowering its body so nested calls can use the same table.
public sealed partial class RuntimeLibrary
{
    // The one quiet NaN the VM stores (.NET's double.NaN has the sign bit set).
    private static double NaN => BitConverter.Int64BitsToDouble(0x7FF8000000000000);

    private readonly Func<int> reserve;
    private readonly Action<int, IrFunction> define;
    private readonly Dictionary<string, int> indices = new(StringComparer.Ordinal);
    private readonly Dictionary<int, IrFunction?> definitions = [];

    public RuntimeLibrary(Func<int> reserve, Action<int, IrFunction> define)
    {
        ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(define);
        this.reserve = reserve;
        this.define = define;
    }

    internal Action<int>? HelperUsed { get; init; }

    // A call of the helper `name`, defined by `definition` the first time.
    // The definition declares its parameters on the builder and returns the
    // body.
    private IrExpression Invoke(string name, IrType result, IrExpression[] arguments, Func<IrFunctionBuilder, IEnumerable<IrStatement>> definition, bool isAsync = false, bool isReaction = false)
    {
        if (!indices.TryGetValue(name, out var index))
        {
            // Reserve the index first: a definition may call other helpers,
            // which are then numbered after it.
            index = reserve();
            indices.Add(name, index);
            definitions.Add(index, null);
            var builder = new IrFunctionBuilder(name, result);
            var body = definition(builder).ToArray();
            var function = builder.Build(body) with { IsAsync = isAsync || isReaction, IsReaction = isReaction };
            if (function.ParameterCount != arguments.Length)
                throw new InvalidOperationException($"{name} takes {function.ParameterCount} arguments, not {arguments.Length}.");
            definitions[index] = function;
            define(index, function);
        }
        var parameters = definitions[index]?.Parameters.ToArray();
        if (parameters is not null)
        {
            if (parameters.Length != arguments.Length)
                throw new ArgumentException($"{name} takes {parameters.Length} arguments, not {arguments.Length}.");
            for (var position = 0; position < arguments.Length; position++)
            {
                if (arguments[position].Type != parameters[position].Type)
                    throw new ArgumentException($"Argument {position} of {name} is a {arguments[position].Type.Kind}, not a {parameters[position].Type.Kind}.");
            }
        }
        HelperUsed?.Invoke(index);
        return Call(index, result, arguments);
    }

    // Remaining IR operations delegate the throw to the shared TypeScript runtime.
    private IrStatement FailRange(string message) =>
        Do(Export("RangeError", "errors.ts", "failRange", IrType.Void, Text(message)));

    private IrStatement FailType(string message) =>
        Do(Export("TypeError", "errors.ts", "failType", IrType.Void, Text(message)));

    // ToIntegerOrInfinity: NaN is 0, an infinity stays, anything else is
    // truncated toward zero. Adding 0 turns -0 into 0: a search returns this position.
    private static IrExpression ToIntegerOrInfinity(IrLocal value) =>
        Cond(Ne(Get(value), Get(value)), Num(0), Add(Trunc(Get(value)), Num(0)));
}
