using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private static IrLocalKind DeclaredAs(Variable variable) => variable.Kind switch
    {
        VariableKind.This or VariableKind.Parameter => IrLocalKind.Parameter,
        VariableKind.Const or VariableKind.Import => IrLocalKind.Let,
        _ => IrLocalKind.Mutable,
    };

    private readonly Dictionary<int, HashSet<Caldril.Shapes.View>> literalSources = [];
    private readonly Dictionary<IrField, Func<string?>> writtenFields = new(ReferenceEqualityComparer.Instance);

    private IrType LiteralType(int index, Caldril.Shapes.View view)
    {
        if (project?.DebugMemberType != null)
        {
            if (!literalSources.TryGetValue(index, out var sources)) literalSources.Add(index, sources = []);
            sources.Add(view);
        }
        return IrType.Of(index);
    }

    // spec: CMP-DRIVER-005(12). Do not let debug callbacks change field
    // equality during layout. A shared layout has one sidecar entry, so
    // omit a member's written type when its source declarations disagree.
    private void NameLiteralFields(Func<Caldril.Shapes.View, string, string?> written)
    {
        foreach (var (index, sources) in literalSources)
        {
            var literal = classes[index];
            classes[index] = literal with
            {
                Fields = [.. literal.Fields.Select(field => field with { WrittenType = () => CommonType(field.Name) })],
            };

            string? CommonType(string name)
            {
                string? common = null;
                foreach (var view in sources)
                {
                    var type = written(view, name);
                    if (type == null || common != null && type != common) return null;
                    common = type;
                }
                return common;
            }
        }
    }

    // spec: CMP-DRIVER-005(11). Module variables already have an assignment
    // flag each. Give the debugger its path from the state to the file's fields.
    // spec: CMP-HIL-026(4)
    private ImmutableArray<IrModuleVariables> ModuleNames(IrLocal state, List<IrStatement> setup)
    {
        if (project?.Debug != true) return [];
        if (project.DebugMemberType is { } writtenType) NameLiteralFields(writtenType);
        // Field identity is shared by every derived layout. Attach callbacks
        // once all storage comparisons and inherited slot choices are final.
        if (writtenFields.Count != 0)
            foreach (var index in indices.Values)
                if (classes[index] is { } type && type.Fields.Any(writtenFields.ContainsKey))
                    classes[index] = type with
                    {
                        Fields = [.. type.Fields.Select(field => writtenFields.TryGetValue(field, out var written)
                            ? field with { WrittenType = written } : field)],
                    };
        var names = new List<(string File, IrModuleVariable Variable)>();
        foreach (var (binding, slot) in kept)
            if (!project.HiddenModuleBindings.Contains(binding))
                names.Add((binding.Owner.File, new(binding.Written, DeclaredAs(binding), slot.Value, 1, slot.IsThere)
                    { Type = project.DebugTypes.GetValueOrDefault(binding) }));
        foreach (var ((type, name), slot) in statics)
        {
            if (type.Called.Length == 0 || !project.FieldTypes.TryGetValue((type, name, true), out var written)) continue;
            var field = type.Fields.First(f => f.IsStatic && f.Name == name);
            names.Add((type.File, new(type.Called + "." + name, field.IsReadonly ? IrLocalKind.Let : IrLocalKind.Mutable,
                slot, 1, fields[slot].AssignedFlag) { Type = written }));
        }
        if (names.Count == 0) return [];
        var files = ImmutableArray.CreateBuilder<IrModuleVariables>();
        var stage = fields.Count;
        fields.Add(new("<>stage", IrType.Number));
        setup.Add(new IrStatement.SetField(Get(state), stage, Num(1)));
        foreach (var group in names.GroupBy(entry => entry.File))
        {
            var at = fields.Count;
            fields.Add(new("<>file", state.Type.OrNull()));
            setup.Add(new IrStatement.SetField(Get(state), at, new IrExpression.Inject(Get(state), state.Type.OrNull())));
            files.Add(new(project.Source(group.Key), at, stage,
                [.. group.Select(entry => entry.Variable).OrderBy(variable => variable.Field)]));
        }
        return files.ToImmutable();
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-IR-014(1). Attribute only the instructions made by
        // this operation. A nested region already has its own places.
        // spec: CMP-HIL-026(2)
        private void Step(Op op)
        {
            var enclosing = owner.current;
            if (op.At.File != null) owner.current = (op.At, op);
            var start = body.Count;
            EmitStep(op);
            ShareErasedTables(op);
            // Restore only on success. A refusal belongs to the inner step.
            owner.current = enclosing;
            Locate(op, start);
            if (owner.recording is not { } pass || !pass.Includes(op)) return;
            ObserveStorage(op, pass);
            pass.Emits(op, op.Result is { } result ? results.GetValueOrDefault(result.Id) : null, body.Skip(start));
        }

        // spec: CMP-HIL-026(2). Source positions also belong in ordinary modules.
        private void Locate(Op op, int start)
        {
            if (start == body.Count || owner.project?.Span(op.At) is not { } span) return;
            for (var i = start; i < body.Count; i++)
            {
                var statement = body[i];
                if (statement.Span != null) continue;
                var located = body[i] = statement with { Span = span };
                // spec: TS-ITERATION-001(11). The resume builder distinguishes a
                // yield from a return by the identity of the statement.
                if (statement is not IrStatement.Return) continue;
                if (pauses.Remove(statement)) pauses.Add(located);
                if (delegated.Remove(statement)) delegated.Add(located);
            }
        }

        // spec: CMP-IR-015(3), CMP-DRIVER-005(12). Only source variables
        // have names. A closure reads a captured cell through its environment.
        // spec: CMP-HIL-026(3)
        private IrFunction NamedFunction(IrFunction made, Dictionary<IrLocal, int>? frame = null)
        {
            // spec: CONTRACT-HOST-004(9). Only the program's top-level driver
            // is named main in the image. Keep the source name for debugging.
            if (made.Name == "main") made = made with { Name = "<>main" };
            // spec: TS-ASSIGN-024(21). A blank key can name a method.
            // The VM needs a nonblank label independent of the key.
            if (string.IsNullOrWhiteSpace(made.Name)) made = made with { Name = "<>function" + function.Id };
            // spec: CMP-IR-014(1). The function covers its prologue and async machinery.
            made = made with { Span = owner.project?.Span(function.At) };
            if (owner.project?.NamesFunctions != true) return made;
            var sourceName = function.Kind switch
            {
                FunctionKind.Module when owner.project.IsEntry(function.File) => "main",
                FunctionKind.Method when function.Class != null && function.Member != null => function.Member,
                _ => owner.project.Names.GetValueOrDefault(function),
            };
            if (!owner.project.Debug) return made with { SourceName = sourceName };
            var names = ImmutableArray.CreateBuilder<IrVariable>();
            // The hidden first argument of a closure is its environment.
            // A captured this already has a path through that environment.
            var receiver = receiverArgument ?? (environment == null && !function.IsStatic ? self : null);
            if (receiver != null && frame?.TryGetValue(receiver, out var slot) == true)
                names.Add(new("this", IrLocalKind.Parameter, 0, [0, slot]) { IsHeldOnEntry = true });
            else if (receiver != null && receiver.Index < made.ArgumentCount && made.Locals[receiver.Index] == receiver)
                names.Add(new("this", IrLocalKind.Parameter, receiver.Index, []) { IsHeldOnEntry = true });
            foreach (var (binding, local) in variables)
                if (!shared.ContainsKey(binding)) Add(binding, local, []);
            foreach (var (binding, cell) in shared) Add(binding, cell, [0]);
            if (environment != null && self != null)
                for (var i = 0; i < environment.Captures.Count; i++)
                {
                    var binding = environment.Captures[i];
                    Add(binding, self, Shared(binding) || owner.forward.Contains(binding) ? [i, 0] : [i]);
                }
            return made with
            {
                Variables = names.ToImmutable(),
                SourceName = sourceName,
            };

            void Add(Variable binding, IrLocal local, ImmutableArray<int> path)
            {
                if (binding.Written.Length == 0 || local.Index >= made.Locals.Length || made.Locals[local.Index] != local) return;
                // A generator restores its registers conditionally. The closure
                // keeps the authoritative slots across every suspension.
                var index = local.Index;
                if (frame != null && frame.TryGetValue(local, out var field))
                {
                    index = 0;
                    path = [0, field, .. path];
                }
                names.Add(new(binding.Written, DeclaredAs(binding), index, path)
                {
                    IsHeldOnEntry = index < made.ArgumentCount,
                    Type = owner.project.DebugTypes.GetValueOrDefault(binding),
                    Scope = binding.Owner == function ? owner.project.Scopes.GetValueOrDefault(binding) : null,
                    Declaration = frame != null && binding.Owner == function
                        ? owner.project.Declarations.GetValueOrDefault(binding) : null,
                });
            }
        }
    }
}
