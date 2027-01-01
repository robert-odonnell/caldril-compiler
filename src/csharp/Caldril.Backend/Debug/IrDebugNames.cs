using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Debug;

// The names a debugger needs and the module does not carry (CMP-IR-015): each emitted
// function's named locals by slot, with how the source declared them, and each laid-out class's
// field names by ordinal. They are written beside the module as an `.rdbg` sidecar in the format
// CMP-DRIVER-005 defines ("rdbg 3").
//
// - Functions are keyed by their emitted function index (templates have none: the VM stamps them
//   at load) and named by their identity's path: namespace segments, then the owning class for a
//   member, then the function's own name, joined by '.'.
// - A local is listed when it has a name, in slot order, as `arg`, `let` or `mut` from
//   IrLocal.Kind. A frontend that states its functions' variables (IrFunction.Variables) has those
//   listed instead, each with its place and the code in which it holds a value.
// - A generic body has no index of its own, so it is keyed by its name and the source position its
//   code starts at, which each body the VM stamps from it keeps. Two that agree in both are left out.
// - A class is listed when this module lays it out from source: not an imported module's class, a
//   closure environment, a capture cell, or a class the backend synthesizes itself (async
//   lowering's). It is named as the VM's loader names it, module, namespace, name and a backtick
//   arity for a generic class, and its fields by their ordinal in IrClass.Fields, the layout order.
//   A struct this module declares is listed the same way, after the classes.
public sealed record IrDebugNames(string Module, ImmutableArray<IrFunctionDebugNames> Functions, ImmutableArray<IrTypeDebugNames> Types)
{
    public const string FileExtension = ".rdbg";

    public ImmutableArray<IrGenericDebugNames> Generics { get; init; } = [];

    public ImmutableArray<IrModuleFileDebugNames> Files { get; init; } = [];

    // The frontend's program (its classes are the ones the source declared) and the program as
    // emitted, after the backend's own lowering.
    // emittedFunction gives each function as the module emits it (a linked member's adapter is a
    // free function of its own name).
    internal static IrDebugNames Collect(ExecutableProgram declared, ExecutableProgram emitted, ModuleImage image,
        Func<int, IrFunction> emittedFunction, List<ImmutableArray<IrLocalDebugName>> variables, List<ImmutableArray<IrLocalDebugName>> templateVariables,
        bool preservesLocals)
    {
        var functions = new List<IrFunctionDebugNames>(emitted.Functions.Length);
        for (var index = 0; index < emitted.Functions.Length; index++)
        {
            var function = emittedFunction(index);
            var locals = !preservesLocals ? [] : declared.StatesVariables ? variables[index] : function.Locals.Where(static local => local.Name.Length != 0)
                .OrderBy(static local => local.Index)
                .Select(static local => new IrLocalDebugName((uint)local.Index, local.Name, local.Kind))
                .ToImmutableArray();
            functions.Add(new IrFunctionDebugNames((uint)index, function.DebugName ?? FunctionName(emitted, function), locals) { Source = SourceOf(function) });
        }
        var types = ImmutableArray.CreateBuilder<IrTypeDebugNames>();
        var origins = OriginSection.Index(image);
        foreach (var @class in declared.Classes)
        {
            if (@class.ImportedDefinition is not null || @class.ClosureBody is not null || @class.IsCell)
                continue;
            // CMP-DRIVER-005(12). A literal can use one Boolean per optional
            // member instead of packing several presence bits in one field.
            var fields = @class.Fields.Select((field, ordinal) => new IrFieldDebugName((uint)ordinal, field.DisplayName ?? field.Name)
            {
                Presence = field.Presence ?? (@class.IsLiteral && field.AssignedFlag is int flag ? (flag, 1) : null),
                Type = field.WrittenType,
            }).Where(static field => field.Name.Length != 0).ToImmutableArray();
            if (fields.IsEmpty)
                continue;
            // A frontend's display name, when the loader names the class otherwise (Ir/Records.cs).
            types.Add(new IrTypeDebugNames(@class.DisplayName ?? TypeName(declared, @class, origins), fields));
        }
        // spec: CMP-DRIVER-005(12)
        foreach (var (type, names) in declared.LinkedFieldNames)
            types.Add(new IrTypeDebugNames(type, [.. names.Select(static (name, ordinal) => new IrFieldDebugName((uint)ordinal, name))]));
        return new IrDebugNames(emitted.Identity.Value,
            [.. functions.OrderBy(static function => function.FunctionIndex)], types.ToImmutable())
        {
            Files = [.. declared.ModuleVariables.Select(file => new IrModuleFileDebugNames(declared.SourceNames[file.Source], file))],
            Generics = [.. templateVariables.Select((locals, index) => (Locals: locals, Template: emitted.Templates[index], image.Templates[index].Body.DebugSpans))
                .Where(static template => (!template.Locals.IsEmpty || SourceOf(template.Template) != default) && !template.DebugSpans.IsEmpty)
                .Select(static template => new IrGenericDebugNames(template.DebugSpans[0].Source.Start, template.Template.Name, template.Locals) { Source = SourceOf(template.Template) })
                .GroupBy(static generic => (generic.Start, generic.Name)).Where(static group => group.Count() == 1).Select(static group => group.Single())],
        };
    }

    private static IrFunctionSource SourceOf(IrFunction function) => new(function.SourceName, function.Span, function.IsAdapter);

    private static string FunctionName(ExecutableProgram program, IrFunction function)
    {
        var path = function.Kind is IrFunctionKind.Free or IrFunctionKind.Closure || function.Owner is null
            ? function.Namespace.IsDefault ? [] : function.Namespace
            : [.. Namespace(program.Classes[function.Owner.Value]), program.Classes[function.Owner.Value].Name];
        return string.Join('.', path.Append(function.Name));
    }

    private static ImmutableArray<string> Namespace(IrClass @class) => @class.Namespace.IsDefault ? [] : @class.Namespace;

    // spec: RMOD-ORIGINS-001, VM-DIAG-013(8)
    // Match the VM's nominal display name. The object file owns the source
    // class even though this executable lays it out and holds its field names.
    private static string TypeName(ExecutableProgram program, IrClass @class, Dictionary<string, ModuleOrigin> origins)
    {
        var path = Namespace(@class);
        var module = program.Identity.Value;
        var prefix = 0;
        if (!path.IsEmpty && origins.TryGetValue(path[0], out var origin))
        {
            module = origin.Identity.Value;
            prefix = module.Length + 1;
        }
        var text = new StringBuilder(module);
        foreach (var segment in path)
        {
            text.Append('.').Append(segment.AsSpan(prefix));
            prefix = 0;
        }
        text.Append('.').Append(@class.Name);
        if (@class.TypeParameterCount != 0)
            text.Append('`').Append(@class.TypeParameterCount.ToString(CultureInfo.InvariantCulture));
        return text.ToString();
    }

    // spec: CMP-DRIVER-005(2)
    // The sidecar's text, byte for byte the format of CMP-DRIVER-005: the version line, the module
    // and the SHA-256 of its bytes, each type with its fields, then each function with its locals. A
    // name with a line break in it cannot be written, and has no record.
    public string Render(ReadOnlySpan<byte> moduleBytes)
    {
        var text = new StringBuilder();
        text.Append("rdbg 3\n");
        text.Append("module ").Append(Module).Append('\n');
        text.Append("bytes ").Append(Convert.ToHexStringLower(SHA256.HashData(moduleBytes))).Append('\n');
        foreach (var type in Types.Where(static type => IsWritable(type.DisplayName)))
        {
            text.Append("type ").Append(type.DisplayName).Append('\n');
            foreach (var field in type.Fields.Where(static field => IsWritable(field.Name)))
            {
                text.Append(CultureInfo.InvariantCulture, $"  field {field.Ordinal} {field.Name}\n");
                if (field.Presence is { } presence)
                    text.Append(CultureInfo.InvariantCulture, $"    present {presence.Field} {(uint)presence.Bit}\n");
                AppendType(field.Type);
            }
        }
        // spec: CMP-DRIVER-005(11)
        foreach (var (path, file) in Files.Where(static file => IsWritable(file.Path)))
        {
            text.Append(CultureInfo.InvariantCulture, $"file {file.Field} {file.Stage} {path}\n");
            foreach (var variable in file.Variables)
            {
                text.Append(CultureInfo.InvariantCulture, $"  {Keyword(variable.Kind)} {variable.Field} {variable.Ordinal}");
                if (variable.Assigned is { } assigned)
                    text.Append(CultureInfo.InvariantCulture, $".{assigned}");
                text.Append(' ').Append(variable.Name).Append('\n');
                AppendType(variable.Type);
            }
        }
        foreach (var function in Functions)
        {
            text.Append(CultureInfo.InvariantCulture, $"fn {function.FunctionIndex} {(IsWritable(function.Name) ? function.Name : "<name>")}\n");
            AppendSource(function.Source, function.Name);
            AppendLocals(function.Locals);
        }
        foreach (var generic in Generics.Where(static generic => IsWritable(generic.Name)))
        {
            text.Append(CultureInfo.InvariantCulture, $"generic {generic.Start} {generic.Name}\n");
            AppendSource(generic.Source, generic.Name);
            AppendLocals(generic.Locals);
        }
        return text.ToString();

        void AppendLocals(ImmutableArray<IrLocalDebugName> locals)
        {
            foreach (var local in locals)
            {
                text.Append("  ").Append(Keyword(local.Kind)).Append(CultureInfo.InvariantCulture, $" {local.Slot}");
                foreach (var field in local.Fields)
                    text.Append(CultureInfo.InvariantCulture, $".{field}");
                text.Append(' ').Append(local.Name);
                foreach (var range in local.Ranges)
                    text.Append(CultureInfo.InvariantCulture, $" {range.Start}-{range.End}");
                text.Append('\n');
                AppendType(local.Type);
            }
        }

        // spec: CMP-DRIVER-005(12)
        void AppendType(Func<string?>? type)
        {
            if (type?.Invoke() is { Length: > 0 } written && IsWritable(written))
                text.Append("    type ").Append(written).Append('\n');
        }

        void AppendSource(IrFunctionSource source, string emitted)
        {
            if (source.Name is { } name && name != emitted && IsWritable(name))
                text.Append("  name ").Append(name).Append('\n');
            if (source.Span is { } span)
                text.Append(CultureInfo.InvariantCulture, $"  span {span.Start}-{span.Start + span.Length}\n");
            if (source.IsAdapter)
                text.Append("  adapter\n");
        }

        static string Keyword(IrLocalKind kind) => kind switch
        {
            IrLocalKind.Parameter => "arg",
            IrLocalKind.Mutable => "mut",
            _ => "let",
        };

        static bool IsWritable(string name) => !name.Any(char.IsControl);
    }
}

public sealed record IrFunctionDebugNames(uint FunctionIndex, string Name, ImmutableArray<IrLocalDebugName> Locals)
{
    public IrFunctionSource Source { get; init; }
}

// What a call stack calls the function, the source it is written in, and whether it only runs another.
public readonly record struct IrFunctionSource(string? Name, IrSpan? Span, bool IsAdapter);

// A generic function's body: its name, and the byte of its source that its code starts at.
public sealed record IrGenericDebugNames(uint Start, string Name, ImmutableArray<IrLocalDebugName> Locals)
{
    public IrFunctionSource Source { get; init; }
}

public sealed record IrLocalDebugName(uint Slot, string Name, IrLocalKind Kind)
{
    // The fields to read from the slot's object, in turn, to reach the value (IrVariable.Fields).
    public ImmutableArray<int> Fields { get; init; } = [];

    public Func<string?>? Type { get; init; }   // IrVariable.Type

    // The code in which it holds a value; empty, the whole function.
    public ImmutableArray<IrCodeRange> Ranges { get; init; } = [];
}

// The instructions from Start up to End, in bytes of the function's code.
public readonly record struct IrCodeRange(uint Start, uint End);

// A source file, by its stored name, and its top-level variables.
public sealed record IrModuleFileDebugNames(string Path, IrModuleVariables Variables);

public sealed record IrTypeDebugNames(string DisplayName, ImmutableArray<IrFieldDebugName> Fields);

public sealed record IrFieldDebugName(uint Ordinal, string Name)
{
    public (int Field, int Bit)? Presence { get; init; }   // IrField.Presence

    public Func<string?>? Type { get; init; }   // IrField.WrittenType
}
