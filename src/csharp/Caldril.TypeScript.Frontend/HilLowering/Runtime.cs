using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HilUnit runtimeUnit;
    private IReadOnlySet<Function> runtimeFunctions => runtimeUnit.RuntimeFunctions!;
    private IReadOnlyDictionary<string, Module> runtimeFiles => runtimeUnit.Files;
    private readonly HashSet<Module> reachedRuntime = [];
    private readonly HashSet<string> runtimeTypeFiles = new(StringComparer.Ordinal);
    private IEnumerable<string> ReachedRuntimeFiles => reachedRuntime.Select(file => file.File).Union(runtimeTypeFiles);
    private readonly List<IrStatement> runtimeStarts = [];
    private readonly Dictionary<Class, int> runtimeLayouts = [];
    private readonly Dictionary<int, IrExportedClass> runtimeExports = [];
    private ModuleTypeIdentity.Nominal? capability;
    private ModuleIdentity OutputIdentity => new(project == null ? "program" : program.Name);

    // spec: CMP-SOURCE-005(7). An implicit call and an explicit import
    // share a single start in each isolate. Collect starts even when a
    // helper is discovered after lowering the program entry.
    private void ReachRuntime(Module module)
    {
        reachable.Reach(module.File);
        if (!reachedRuntime.Add(module)) return;
        foreach (var request in module.Requests)
        {
            if (request.File == null || !runtimeFiles.TryGetValue(request.File, out var dependency))
                throw new NotYetException($"unresolved runtime import '{request.Specifier}'");
            ReachRuntime(dependency);
        }
        childModules.Add(module.Start);
        // A module with no top-level code still contributes its dependencies
        // and origin. It needs neither a call nor an empty function body.
        if (module.Start.Body.Count == 0 && !module.Start.IsAsync) return;
        runtimeStarts.Add(StartModule(module));
    }

    private Operand RuntimeDefinition(string file, string name)
    {
        var path = RuntimeModule.Identity + "/" + file;
        if (!runtimeUnit.Definitions.TryGetValue((path, name), out var definition) ||
            !runtimeFiles.TryGetValue(path, out var module) ||
            !(definition switch
            {
                Operand.Code code => module.Functions.Contains(code.Function),
                Operand.Made made => module.Classes.Contains(made.Class),
                _ => false,
            }))
            throw new NotYetException($"missing runtime definition '{file}:{name}'");
        return definition!;
    }

    // spec: CMP-HIL-022(3). The same signature serves the helper's own
    // body and every implicit caller. A helper has no import or adapter.
    private IrExpression RuntimeCall(string file, string name, IrType result, IrExpression[] arguments)
    {
        if (RuntimeDefinition(file, name) is not Operand.Code(var function) ||
            function.Parameters.Count != arguments.Length || function.Class != null)
            throw new NotYetException($"the runtime signature of '{file}:{name}'");
        ReachRuntime(runtimeFiles[function.File]);
        for (var i = 0; i < arguments.Length; i++)
        {
            var expected = Parameter(function.Parameters[i]);
            if (arguments[i].Type != expected)
                throw new NotYetException($"runtime argument {i + 1} of '{file}:{name}' ({arguments[i].Type}, expected {expected})");
        }
        if (result == IrType.Void && function.Result.Shape?.Value == Caldril.Shapes.Ty.Never)
            resultsOf[function] = IrType.Void;
        if (Result(function) != result)
            throw new NotYetException($"runtime result of '{file}:{name}' ({Result(function)}, expected {result})");
        return closures.Contains(function)
            ? new IrExpression.CallValue(ModuleClosure(function), [.. arguments], result)
            : Call(IndexOf(function), result, arguments);
    }

    // spec: VM-LOAD-009(6). The VM uses these declarations to identify
    // opaque byte storage, dictionaries and the type of a capability.
    // Only a runtime class can contribute a privileged declaration.
    private int RuntimeClass(string file, IrClass layout)
    {
        if (RuntimeDefinition(file, layout.Name) is not Operand.Made(var code))
            throw new NotYetException($"the runtime class '{file}:{layout.Name}'");
        runtimeTypeFiles.Add(code.File);
        reachable.ReachType(code.File);
        if (runtimeLayouts.TryGetValue(code, out var known)) return known;
        var index = classes.Count;
        runtimeLayouts.Add(code, index);
        classes.Add(layout with { Namespace = [code.File] });
        // spec: INTRINSIC-013(1), CMP-HIL-011(2). Only source objects
        // participate in structural projection and computed property dispatch.
        // An opaque VM layout has neither a source constructor nor members.
        if (file is "errors.ts" or "regexp.ts" or "date.ts")
        {
            indices.Add(code, index);
            ready[code] = fields.Count;
            fields.Add(new("<>class" + index, IrType.Boolean));
            slots[index] = [];
        }
        if (file == "authority.ts" || file == "byte-views.ts" ||
            file == "collections.ts" && layout.Name is "TableEntry" or "Map")
        {
            var role = runtimeUnit.Project.IntrinsicRoles.GetValueOrDefault((code.File, layout.Name));
            runtimeExports.Add(index, new(index, []) { Role = role });
        }
        return index;
    }

    private IrExports? RuntimeExports(IrExports? exports)
    {
        if (runtimeExports.Count == 0 && capability == null) return exports;
        exports ??= new([], [], []);
        return exports with
        {
            Classes = exports.Classes.AddRange(runtimeExports.Values),
            RoleInterfaces = capability == null ? exports.RoleInterfaces :
                exports.RoleInterfaces.Add(new(capability, ExportedIntrinsicTypeRole.Capability)),
        };
    }
}
