using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Hil;

// A closed schema. There are no CLR type names, checker ids or executable
// deserializers in the input. A dependent pins the entire file.
internal static partial class HilObject
{
    internal const int Version = 4;
    private const int Limit = 128 * 1024 * 1024;

    internal sealed record Header(string Name, int Level, string Runtime, Dictionary<string, string> Dependencies,
        string Digest, int Length, ReadOnlyMemory<byte> Payload);

    internal static byte[] Write(HilLink link, int level, string runtime)
    {
        var unit = link.Libraries[^1];
        var project = unit.Project;
        using var raw = new MemoryStream();
        using var writer = new BinaryWriter(raw);
        new Encoder(writer, project, link).Unit(unit);
        if (raw.Length > Limit) throw new InvalidDataException("HIL object exceeds the size limit.");
        using var bytes = new MemoryStream();
        using var header = new BinaryWriter(bytes);
        header.Write("RHIL"u8);
        header.Write(Version);
        header.Write(level);
        header.Write((int)raw.Length);
        header.Write(unit.Code.Name);
        header.Write(runtime);
        header.Write(unit.Dependencies.Length);
        foreach (var name in unit.Dependencies)
        {
            header.Write(name);
            header.Write(link.Pins[name]);
        }
        // Keep the object bytes canonical on desktop and browser. Compression
        // belongs to transport. The body shares repeated text by index.
        header.Write(raw.GetBuffer().AsSpan(0, (int)raw.Length));
        if (bytes.Length > Limit - SHA256.HashSizeInBytes) throw new InvalidDataException("HIL object exceeds the size limit.");
        // A direct reference has no parent pin. Detect damage to it as well.
        header.Write(SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length)));
        return bytes.ToArray();
    }

    // Read the graph before decoding any bodies. Foreign rows are meaningful
    // only after all the exact dependency objects have been installed.
    internal static Header Read(ReadOnlyMemory<byte> file)
    {
        const int hash = SHA256.HashSizeInBytes;
        if (file.Length is < 17 + hash or > Limit || !file.Span.StartsWith("RHIL"u8))
            throw new InvalidDataException("Invalid HIL object header or size.");
        var contents = file[..^hash];
        using var input = Open(contents);
        using var reader = new BinaryReader(input);
        input.Position = 4;
        if (reader.ReadInt32() != Version) throw new InvalidDataException("Unknown HIL object version.");
        if (!SHA256.HashData(contents.Span).AsSpan().SequenceEqual(file.Span[^hash..]))
            throw new InvalidDataException("Damaged HIL object.");
        var level = reader.ReadInt32();
        var length = reader.ReadInt32();
        if (level is < 2 or > 4 || length is < 1 or > Limit)
            throw new InvalidDataException("Invalid HIL level or length.");
        var name = reader.ReadString();
        var runtime = reader.ReadString();
        var count = reader.ReadInt32();
        if (string.IsNullOrWhiteSpace(name) || count < 0 || count > contents.Length / 64)
            throw new InvalidDataException("Invalid HIL module or dependency count.");
        Dictionary<string, string> dependencies = new(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var dependency = reader.ReadString();
            var digest = reader.ReadString();
            if (string.IsNullOrWhiteSpace(dependency) || digest.Length != hash * 2 ||
                !dependencies.TryAdd(dependency, digest))
                throw new InvalidDataException("Invalid HIL dependency.");
        }
        if (input.Length - input.Position != length) throw new InvalidDataException("Invalid HIL object length.");
        return new(name, level, runtime, dependencies, Convert.ToHexString(SHA256.HashData(file.Span)),
            length, contents[(int)input.Position..]);
    }

    private static MemoryStream Open(ReadOnlyMemory<byte> bytes) =>
        MemoryMarshal.TryGetArray(bytes, out var slice)
            ? new MemoryStream(slice.Array!, slice.Offset, slice.Count, false)
            : new MemoryStream(bytes.ToArray(), false);

    internal static List<ModuleDeclarationScope> ReadScopes(Header header)
    {
        using var input = new BinaryReader(Open(header.Payload));
        return new Decoder(input, new HilLink()).Scopes();
    }

    internal static void Load(HilLink link, Header header, string runtime)
    {
        if (header.Runtime != runtime)
            throw new InvalidDataException($"Wrong HIL runtime for '{header.Name}'.");
        var level = header.Level;
        using var reader = new BinaryReader(Open(header.Payload));
        var unit = new Decoder(reader, link).Unit(header.Name, level, [.. header.Dependencies.Keys]);
        if (Verifier.Check(unit.Code, link.VerifiedFunctions) is [var problem, ..]) throw new InvalidDataException(problem);
        foreach (var (_, op) in unit.Code.Ops)
            foreach (var refusal in Bans.Refusals(op, level))
                throw new InvalidDataException($"HIL level {level} forbids {refusal.Name} at {op.At}.");
        if (!unit.Project.VerifyStarts(unit.Code, link))
            throw new InvalidDataException($"Incorrect HIL initialization effect for '{header.Name}'.");
        link.VerifiedFunctions.UnionWith(unit.Code.Functions);
        link.Pins.Add(unit.Code.Name, header.Digest);
        link.Libraries.Add(unit);
    }

    // Lists and function bodies are filled after the owning identities exist.
    // A dependency's ids address its pinned table, never a clone of its graph.
    private sealed partial class Encoder(BinaryWriter w, HilProject project, HilLink link)
    {
        private readonly Dictionary<object, int> ids = new(ReferenceEqualityComparer.Instance);
        private readonly Queue<Action> later = [];
        private void Int(int value) => w.Write7BitEncodedInt(value);
        private void Flag(bool value) => w.Write(value);
        // Zero is null, an even code references an earlier string, and
        // an odd code introduces UTF-16 code units, including lone surrogates.
        private readonly Dictionary<string, int> texts = new(StringComparer.Ordinal);
        private void Text(string? value)
        {
            if (value == null) { Int(0); return; }
            if (texts.TryGetValue(value, out var number)) { Int(number); return; }
            texts.Add(value, (texts.Count + 1) * 2);
            Int(checked(value.Length * 2 + 1));
            if (BitConverter.IsLittleEndian) w.Write(MemoryMarshal.AsBytes(value.AsSpan()));
            else foreach (var unit in value) w.Write((ushort)unit);
        }
        private void List<T>(IEnumerable<T> items, Action<T> write)
        {
            var list = items as IReadOnlyCollection<T> ?? items.ToArray();
            Int(list.Count);
            foreach (var item in list) write(item);
        }
        private void Ref<T>(T? value, Action<T> write) where T : class
        {
            if (value == null) { Int(0); return; }
            if (ids.TryGetValue(value, out var id)) { Int(id); return; }
            if (link.Foreign.TryGetValue(value, out var other))
            {
                Int(1); Text(other.Name); Int(other.Id); return;
            }
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            Int(2);
            ids.Add(value, ids.Count + 3);
            write(value);
        }

        internal void Unit(HilUnit unit)
        {
            List(unit.Scopes, scope => { Text(scope.Name); Text(scope.Text); });
            NativeContracts();
            ServiceContracts();
            List(unit.Code.Modules, Module);
            List(unit.Definitions, entry => { Text(entry.Key.File); Text(entry.Key.Name); Value(entry.Value); });
            while (later.TryDequeue(out var fill)) fill();
            Compositions(unit.Code.Modules);
            IntrinsicRoles();
        }

        private void Span(IrSpan? span)
        {
            Flag(span.HasValue);
            if (span is not { } s) return;
            Int(s.Source); Int((int)s.Start); Int((int)s.Length);
            var (line, column) = project.CheckPosition(s);
            Int((int)line); Int((int)column);
        }
        private void At(Place p)
        {
            Text(p.File); Int(p.Line); Int(p.Column); Int(p.Start); Int(p.End);
            Text(p.Form); Text(p.In); Text(p.Origin); Span(project.Span(p));
        }
        private void Request(Request? request) => Ref(request, x =>
        {
            if (x.Attributes != null || x.Phase != null) throw new NotSupportedException("Phased or attributed HIL import.");
            Text(x.Specifier); Text(x.File); At(project.ImportSites.GetValueOrDefault(x));
        });
        private void Export(Export e) { Text(e.Name); Value(e.Value); Request(e.From); Text(e.Of); }
        private void Module(Module m)
        {
            if (m.IsCommonJs || m.IsScript || m.Jsx != null || m.Globals.Count != 0 || m.Errors.Count != 0 || m.Refusal != null)
                throw new NotSupportedException($"Cannot publish HIL for '{m.File}' as an ES module.");
            Text(m.File); Function(m.Start);
            Ref(m.Space, space => later.Enqueue(() => List(space.Exports, Export)));
            later.Enqueue(() =>
            {
                List(m.Requests, Request); List(m.Exports, Export); List(m.Classes, Class); List(m.Functions, Function);
            });
        }
        private void Space(Space? space) => Ref(space, s =>
        {
            Text(s.Name); Int((int)s.Kind); Text(s.File);
            later.Enqueue(() => List(s.Exports, Export));
        });
        private void Variable(Variable? variable) => Ref(variable, v =>
        {
            Text(v.Written); Int((int)v.Kind); Type(v.Type); Function(v.Owner); Text(v.Name);
            Flag(v.IsInferred); Flag(v.Changes); Flag(v.IsCaptured); Flag(v.IsRest); Flag(v.IsPerTurn);
            Text(project.DebugTypes.GetValueOrDefault(v)?.Invoke()); Flag(project.HiddenModuleBindings.Contains(v));
            Span(project.Scopes.GetValueOrDefault(v)); Span(project.Declarations.GetValueOrDefault(v));
        });
        private void Function(Function? function) => Ref(function, f =>
        {
            Int(f.Id); Text(f.Name); Int((int)f.Kind); Text(f.File); Text(f.Called);
            Flag(f.IsStatic); Flag(f.IsDeclared); Flag(f.HasOwnName); Flag(f.IsStrict); Flag(f.SharesArguments);
            Function(f.Within); Flag(f.IsGenerator); Class(f.Class); At(f.At);
            Text(project.Names.GetValueOrDefault(f));
            later.Enqueue(() =>
            {
                Text(f.Member); Value(f.Key); Int(f.Length); Int(f.ParameterSteps); Flag(f.HasDirectEval);
                Flag(f.IsAsync); Type(f.Result); Flag(f.IsVoidArgument); Int(f.ProvenViews);
                List(f.Parameters, Variable); List(f.Captures, Variable); List(f.Body, Op);
            });
        });
        private void Class(Class? type) => Ref(type, c =>
        {
            Text(c.Name); Text(c.File); Text(c.Called); Flag(c.IsMadeAnew); Flag(c.CallsFields);
            later.Enqueue(() =>
            {
                Value(c.Base); Text(c.BaseText); Type(c.Own); Int(c.Decorators == null ? 0 : (int)c.Decorators + 1);
                List(c.NonPublicMembers, Text);
                List(c.Fields, f =>
                {
                    Text(f.Name); Type(f.Type); Flag(f.IsStatic); Flag(f.IsReadonly); Value(f.Key);
                    Flag(f.IsAccessor); Flag(f.IsAbstract); Int(f.After);
                    Text(project.FieldTypes.GetValueOrDefault((c, f.Name, f.IsStatic))?.Invoke());
                });
                List(c.Functions, Function); List(c.AbstractMembers, Function);
            });
        });
    }

    private sealed partial class Decoder(BinaryReader r, HilLink link)
    {
        private readonly Queue<Action> later = [];
        private readonly List<object?> rows = [];
        private HilProject project = null!;
        private int depth;
        private int Int() => r.Read7BitEncodedInt();
        private bool Flag() => r.ReadByte() switch { 0 => false, 1 => true, _ => throw Bad() };
        private static InvalidDataException Bad() => new("Invalid HIL object record.");
        private int Count()
        {
            var n = Int();
            return n >= 0 && n <= r.BaseStream.Length - r.BaseStream.Position ? n : throw Bad();
        }
        private readonly List<string> texts = [];
        private string? Text()
        {
            var code = Int();
            if (code == 0) return null;
            if (code < 0) throw Bad();
            if ((code & 1) == 0) return code / 2 <= texts.Count ? texts[code / 2 - 1] : throw Bad();
            if (code - 1 > r.BaseStream.Length - r.BaseStream.Position) throw Bad();
            var value = string.Create(code / 2, r, static (chars, input) =>
            {
                if (BitConverter.IsLittleEndian) input.BaseStream.ReadExactly(MemoryMarshal.AsBytes(chars));
                else for (var i = 0; i < chars.Length; i++) chars[i] = (char)input.ReadUInt16();
            });
            texts.Add(value);
            return value;
        }
        private string Name() => Text() ?? throw Bad();
        private List<T> List<T>(Func<T> read)
        {
            var items = new List<T>();
            for (int i = Count(); i > 0; i--) items.Add(read());
            return items;
        }
        private T? Ref<T>(Func<T> read) where T : class
        {
            var id = Int();
            if (id == 0) return null;
            if (id == 1)
            {
                var origin = Name();
                if (!dependencies.Contains(origin)) throw Bad();
                var foreign = link.Rows[origin][Int()];
                if (foreign is Variable { IsCaptured: false } v)
                {
                    if (origin == Runtime.RuntimeModule.Identity) throw Bad();
                    v.IsCaptured = true;
                }
                return (T)(foreign ?? throw Bad());
            }
            if (id != 2) return (T)(rows[id - 3] ?? throw Bad());
            if (++depth > 256) throw Bad();
            int slot = rows.Count;
            rows.Add(null);
            var value = read();
            rows[slot] = value;
            depth--;
            return value;
        }

        internal List<ModuleDeclarationScope> Scopes()
        {
            var scopes = List(() => new ModuleDeclarationScope(Name(), Name()));
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var scope in scopes)
                if (!paths.Add(scope.Name) || Path.GetExtension(scope.Name).ToLowerInvariant() is not (".ts" or ".tsx") ||
                    scope.Name.Contains('\\') || scope.Name.Split('/').Any(part => part is "" or "." or "..")) throw Bad();
            return scopes;
        }

        internal HilUnit Unit(string name, int level, string[] dependencies)
        {
            var scopes = Scopes();
            project = new(new TypeScriptProject(name, [], null, [])) { ObjectSpans = [], Level4 = level == 4 };
            // The runtime is pinned separately by the header. Explicit
            // imports of its public files use the same table as any other edge.
            if (link.Runtime is { } runtime) this.dependencies.Add(runtime.Code.Name);
            this.dependencies.UnionWith(dependencies);
            foreach (var unit in link.Libraries.AsEnumerable().Reverse())
                if (this.dependencies.Contains(unit.Code.Name))
                    this.dependencies.UnionWith(unit.Dependencies);
            NativeContracts(name, scopes, dependencies);
            ServiceContracts(name, scopes);
            var modules = List(Module);
            if (modules.Count == 0 || modules.Count != scopes.Count ||
                !modules.Select(m => m.File).ToHashSet().SetEquals(scopes.Select(s => name + "/" + s.Name))) throw Bad();
            var definitions = List(() => (Key: (Name(), Name()), Value: Value() ?? throw Bad()));
            while (later.TryDequeue(out var fill)) fill();
            ValidateProviders(modules, definitions);
            Compositions(modules);
            var bindings = definitions.ToDictionary(e => e.Key, e => e.Value);
            IntrinsicRoles(modules, bindings);
            if (r.BaseStream.Position != r.BaseStream.Length) throw Bad();
            link.Rows.Add(name, rows);
            for (var i = 0; i < rows.Count; i++)
                if (rows[i] is Caldril.Hil.Function or Caldril.Hil.Class or Caldril.Hil.Variable or Caldril.Hil.Space or Caldril.Hil.Request)
                    link.Foreign.Add(rows[i]!, (name, i));
            return new(new(name, modules), scopes, bindings, project, dependencies) { ReferencedModules = this.dependencies };
        }

        private IrSpan? Span()
        {
            if (!Flag()) return null;
            var span = new IrSpan(Int(), (uint)Int(), (uint)Int());
            project.ObjectPositions[span] = ((uint)Int(), (uint)Int());
            return span;
        }
        private Place At()
        {
            var p = new Place(Text()!, Int(), Int(), Int(), Int(), Text(), Text()) { Origin = Text() };
            if (Span() is { } span) project.ObjectSpans![p] = span;
            return p;
        }
        private Request? Request() => Ref(() =>
        {
            var x = new Request(Name(), Text());
            project.ImportSites.Add(x, At());
            return x;
        });
        private Export Export() => new(Name(), Value(), Request(), Text());
        private Module Module()
        {
            var m = new Module(Name(), Function() ?? throw Bad());
            if (Ref(() => { later.Enqueue(() => m.Space.Exports.AddRange(List(Export))); return m.Space; }) != m.Space) throw Bad();
            later.Enqueue(() =>
            {
                m.Requests.AddRange(List(() => Request() ?? throw Bad())); m.Exports.AddRange(List(Export));
                m.Classes.AddRange(List(() => Class() ?? throw Bad())); m.Functions.AddRange(List(() => Function() ?? throw Bad()));
            });
            return m;
        }
        private Space? Space() => Ref(() =>
        {
            var space = new Space(Name(), (SpaceKind)Int(), Name());
            later.Enqueue(() => space.Exports.AddRange(List(Export)));
            return space;
        });
        private Variable? Variable() => Ref(() =>
        {
            var v = new Variable(Name(), (VariableKind)Int(), Type() ?? throw Bad(), Function() ?? throw Bad())
            {
                Name = Name(), IsInferred = Flag(), Changes = Flag(), IsCaptured = Flag(), IsRest = Flag(), IsPerTurn = Flag(),
            };
            if (Text() is { } type) project.DebugTypes[v] = () => type;
            if (Flag()) project.HiddenModuleBindings.Add(v);
            if (Span() is { } scope) project.Scopes[v] = scope;
            if (Span() is { } declaration) project.Declarations[v] = declaration;
            return v;
        });
        private Function? Function() => Ref(() =>
        {
            var f = new Function(Int(), Name(), (FunctionKind)Int(), Name())
            {
                Called = Text(), IsStatic = Flag(), IsDeclared = Flag(), HasOwnName = Flag(), IsStrict = Flag(),
                SharesArguments = Flag(), Within = Function(), IsGenerator = Flag(), Class = Class(), At = At(),
            };
            project.Names.Add(f, Text());
            later.Enqueue(() =>
            {
                f.Member = Text(); f.Key = Value(); f.Length = Int(); f.ParameterSteps = Int(); f.HasDirectEval = Flag();
                f.IsAsync = Flag(); f.Result = Type() ?? throw Bad(); f.IsVoidArgument = Flag(); f.ProvenViews = Int();
                f.Parameters.AddRange(List(() => Variable() ?? throw Bad()));
                f.Captures.AddRange(List(() => Variable() ?? throw Bad())); f.Body.AddRange(List(Op));
            });
            return f;
        });
        private Class? Class() => Ref(() =>
        {
            var c = new Class(Name(), Name()) { Called = Name(), IsMadeAnew = Flag(), CallsFields = Flag() };
            later.Enqueue(() =>
            {
                c.Base = Value(); c.BaseText = Text(); c.Own = Type(); var rule = Int();
                if (rule != 0) c.Decorators = (DecoratorRules)(rule - 1);
                c.NonPublicMembers.UnionWith(List(Name));
                c.Fields.AddRange(List(() =>
                {
                    var f = new Field(Name(), Type() ?? throw Bad(), Flag(), Flag())
                    {
                        Key = Value(), IsAccessor = Flag(), IsAbstract = Flag(), After = Int(),
                    };
                    if (Text() is { } type) project.FieldTypes[(c, f.Name, f.IsStatic)] = () => type;
                    return f;
                }));
                c.Functions.AddRange(List(() => Function() ?? throw Bad()));
                c.AbstractMembers.AddRange(List(() => Function() ?? throw Bad()));
            });
            return c;
        });
    }
}
