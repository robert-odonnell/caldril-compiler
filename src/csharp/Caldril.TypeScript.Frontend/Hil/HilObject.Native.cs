using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

internal static partial class HilObject
{
    private sealed partial class Encoder
    {
        private void NativeName(NativeName name) { Text(name.File); Text(name.Name); }

        // spec: CMP-NATIVE-001(5), CMP-NATIVE-004
        private void NativeContracts()
        {
            List(project.LocalNatives.Values, declaration =>
            {
                NativeName(declaration.Id);
                var contract = declaration.Contract;
                Text(contract.Library); w.Write(contract.Version); List(contract.Grants, Text); Text(contract.Namespace);
                List(declaration.Bases, NativeName);
                List(declaration.Members.Values, operation =>
                {
                    Text(operation.Name); Int((int)operation.Kind); Flag(operation.IsStatic); Flag(operation.Rest); Int(operation.Required);
                    List(operation.Parameters, NativeParameter); NativeValue(operation.Result);
                });
            });
            List(project.NativeRecords.Values, record =>
            {
                NativeName(record.Id); Text(record.Namespace); List(record.Fields, NativeParameter);
            });
        }

        private void NativeParameter(NativeParameter parameter) { Text(parameter.Name); NativeValue(parameter.Value); }

        private void NativeValue(NativeValue value)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            Int((int)value.Kind);
            switch (value.Kind)
            {
                case NativeKind.Number: List(value.Literals, n => w.Write((double)n)); break;
                case NativeKind.String: List(value.Literals, s => Text((string)s)); break;
                case NativeKind.Boolean: List(value.Literals, b => Flag((bool)b)); break;
                case NativeKind.Handle or NativeKind.Map or NativeKind.Record: NativeName(value.Id); break;
                case NativeKind.Array or NativeKind.Optional or NativeKind.Nullable or NativeKind.Dictionary: NativeValue(value.Element); break;
                case NativeKind.Tuple or NativeKind.Union: List(value.Parts, NativeValue); break;
                case NativeKind.Object or NativeKind.Void: break;
                default: throw new InvalidDataException("Unknown native position.");
            }
        }

        private void NativeUse(NativeOperation operation) { NativeName(operation.Owner); Text(operation.Name); }
    }

    private sealed partial class Decoder
    {
        private NativeName NativeName() => new(Name(), Name());

        private void NativeContracts(string name, List<ModuleDeclarationScope> scopes, string[] dependencies)
        {
            var files = scopes.Select(scope => name + "/" + scope.Name).ToHashSet(StringComparer.Ordinal);
            var needed = new HashSet<string>(dependencies, StringComparer.Ordinal);
            foreach (var item in link.Libraries.AsEnumerable().Reverse())
                if (needed.Contains(item.Code.Name))
                    needed.UnionWith(item.Dependencies);
            foreach (var unit in link.Libraries.Where(unit => needed.Contains(unit.Code.Name)))
                foreach (var declaration in unit.Project.LocalNatives.Values)
                    project.LinkedNatives.Add(declaration.Id, declaration);
            for (var count = Count(); count > 0; count--)
            {
                var id = NativeName();
                var contract = new NativeInterface(Name(), r.ReadUInt32(), [.. List(Name)], Text());
                var bases = List(NativeName);
                var declaration = new NativeDeclaration(id, contract, [.. bases]);
                if (!files.Contains(id.File) || id.Name.Length == 0 || contract.Library.Length == 0 ||
                    bases.Distinct().Count() != bases.Count || bases.Contains(id) ||
                    !project.LocalNatives.TryAdd(id, declaration)) throw Bad();
                for (var remaining = Count(); remaining > 0; remaining--)
                {
                    var memberName = Name();
                    var kind = (NativeMemberKind)Int();
                    var operation = new NativeOperation(id, memberName, Flag(), Flag(), Int(), [.. List(NativeParameter)], NativeValue()) { Kind = kind };
                    if (!Enum.IsDefined(kind) || operation.IsFactory != (memberName.Length == 0) ||
                        (uint)operation.Required > (uint)operation.Parameters.Length ||
                        kind is not NativeMemberKind.Method && (operation.Rest || operation.Required != operation.Parameters.Length) ||
                        kind == NativeMemberKind.Getter && (!operation.Parameters.IsEmpty || operation.Result.Kind == NativeKind.Void) ||
                        kind == NativeMemberKind.Setter && (operation.Parameters.Length != 1 || operation.Result.Kind != NativeKind.Void || !memberName.StartsWith("set:", StringComparison.Ordinal)) ||
                        kind == NativeMemberKind.IndexRead && (memberName != "get" || operation.IsStatic || operation.Parameters.Length != 1 || operation.Result.Kind == NativeKind.Void) ||
                        kind == NativeMemberKind.IndexWrite && (memberName != "set" || operation.IsStatic || operation.Parameters.Length != 2 || operation.Result.Kind != NativeKind.Void) ||
                        operation.Rest && operation.Parameters is not [.., { Value.Kind: NativeKind.Array or NativeKind.Tuple }] ||
                        operation.IsFactory && (operation.IsStatic || operation.Rest || !operation.Parameters.IsEmpty ||
                            operation.Result.Kind != NativeKind.Handle || operation.Result.Id != id) ||
                        !declaration.Members.TryAdd(operation.Name, operation)) throw Bad();
                }
            }
            for (var count = Count(); count > 0; count--)
            {
                var id = NativeName();
                var record = new NativeRecordType(id, Text(), [.. List(NativeParameter)]);
                if (!files.Contains(id.File) || id.Name.Length == 0 ||
                    record.Fields.Select(f => f.Name).Distinct(StringComparer.Ordinal).Count() != record.Fields.Length ||
                    !project.NativeRecords.TryAdd(id, record)) throw Bad();
            }
            var visiting = new HashSet<NativeName>();
            var checkedBases = new HashSet<NativeName>();
            foreach (var declaration in project.LocalNatives.Values)
            {
                CheckBases(declaration);
                if (declaration.Members.Values.Any(member => member.Kind == NativeMemberKind.Map))
                {
                    if (!declaration.Bases.IsEmpty || declaration.Members.GetValueOrDefault("get") is not
                        { Parameters: [var key], Result: { Kind: NativeKind.Optional } result }) throw Bad();
                    var protocol = declaration.MapOperations(key.Value, result.Element);
                    if (protocol.Length != declaration.Members.Count ||
                        protocol.Any(m => declaration.Members.GetValueOrDefault(m.Name)?.Matches(m) != true)) throw Bad();
                }
                else if (!declaration.IsInterface &&
                    (!declaration.Bases.IsEmpty || declaration.Members.Values.Any(member => member.HasReceiver))) throw Bad();
                foreach (var operation in declaration.Members.Values)
                {
                    foreach (var parameter in operation.Parameters) Check(parameter.Value, true);
                    // A map's own fromEntries factory returns an opaque
                    // handle. The fixed protocol above checks that owner.
                    if (operation.Result.Kind != NativeKind.Void && !(declaration.IsMap && operation.IsStatic))
                        Check(operation.Result);
                }
            }
            foreach (var record in project.NativeRecords.Values)
                foreach (var field in record.Fields) Check(field.Value);

            void CheckBases(NativeDeclaration declaration)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (checkedBases.Contains(declaration.Id)) return;
                if (!visiting.Add(declaration.Id)) throw Bad();
                foreach (var owner in declaration.Bases)
                {
                    if (project.NativeDeclaration(owner) is not { IsInterface: true } parent) throw Bad();
                    if (project.LocalNatives.ContainsKey(owner)) CheckBases(parent);
                }
                visiting.Remove(declaration.Id);
                checkedBases.Add(declaration.Id);
            }

            void Check(NativeValue value, bool parameter = false)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (value.Kind == NativeKind.Void || !parameter && value.Kind == NativeKind.Object ||
                    value.Kind == NativeKind.Handle && project.NativeDeclaration(value.Id)?.IsInterface != true ||
                    value.Kind == NativeKind.Map && project.NativeDeclaration(value.Id)?.IsMap != true ||
                    value.Kind == NativeKind.Record && !project.NativeRecords.ContainsKey(value.Id) &&
                        !link.Libraries.Any(u => needed.Contains(u.Code.Name) && u.Project.NativeRecords.ContainsKey(value.Id)) ||
                    value.Absent && value.Element.Absent ||
                    value.Kind == NativeKind.Tuple && value.Parts.IsEmpty ||
                    value.Kind == NativeKind.Union && value.Parts.Length < 2 ||
                    value.Kind == NativeKind.Dictionary && value.Element is not { Kind: NativeKind.Tuple, Parts: [{ Kind: NativeKind.String }, _] })
                    throw Bad();
                foreach (var item in value.Parts) Check(item, parameter && value.Absent);
            }
        }

        private NativeParameter NativeParameter() => new(Name(), NativeValue());
        private NativeValue NativeValue()
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++depth > 256) throw Bad();
            var kind = (NativeKind)Int();
            NativeValue result = kind switch
            {
                NativeKind.Number => new(kind) { Literals = [.. List<object>(() => r.ReadDouble())] },
                NativeKind.String => new(kind) { Literals = [.. List<object>(Name)] },
                NativeKind.Boolean => new(kind) { Literals = [.. List<object>(() => Flag())] },
                NativeKind.Handle or NativeKind.Map or NativeKind.Record => new(kind) { Id = NativeName() },
                NativeKind.Array or NativeKind.Optional or NativeKind.Nullable or NativeKind.Dictionary => new(kind) { Parts = [NativeValue()] },
                NativeKind.Tuple or NativeKind.Union => new(kind) { Parts = [.. List(NativeValue)] },
                NativeKind.Object or NativeKind.Void => new(kind),
                _ => throw Bad(),
            };
            depth--;
            return result;
        }

        private NativeOperation NativeUse() => project.NativeDeclaration(NativeName())?.Members.GetValueOrDefault(Name()) ?? throw Bad();

        private HilShapes.Builtin MapShape()
        {
            var declaration = project.NativeDeclaration(NativeName()) ?? throw Bad();
            var arguments = List(Required);
            if (arguments.Count != 2 || !declaration.IsMap) throw Bad();
            if (!project.LocalNatives.ContainsKey(declaration.Id)) project.ImportedMaps.Add(declaration.Id);
            return new HilShapes.Builtin("ReadonlyMap", [.. arguments]) { Map = declaration.Id };
        }

        private Target.Package NativeCall()
        {
            var operation = NativeUse();
            if (operation.Kind is not (NativeMemberKind.Factory or NativeMemberKind.Method)) throw Bad();
            var target = new Target.Package(project.NativeDeclaration(operation.Owner)!.Contract.Library, operation.Symbol);
            project.NativeCalls.Add(target, operation);
            return target;
        }
    }
}
