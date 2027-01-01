using System.Collections.Immutable;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Dictionary<NativeName, NativeRecordType> NativeRecords { get; } = [];

    // spec: CMP-NATIVE-001(2,4,5). Include unused declarations in the object.
    // Only operations named by calls become machine imports.
    private static void DeclareMembers(NativeTypes types, Symbol symbol, NativeDeclaration declaration)
    {
        var owner = NativeInterface.Declaration(symbol);
        var id = declaration.Id;
        if (owner.Kind == Kind.InterfaceDeclaration)
        {
            Add(new(id, "", false, false, 0, [], NativeValue.Handle(id)) { Kind = NativeMemberKind.Factory });
            foreach (var member in owner.Members()) Member(member, false);
        }
        else if (owner.Kind == Kind.TypeAliasDeclaration)
        {
            var (key, value) = types.NativeMapCrossing(symbol);
            foreach (var operation in declaration.MapOperations(key, value)) Add(operation);
        }
        if (NativeStatics.Statement(symbol) is { } statement)
            foreach (var member in NativeStatics.MembersOf(statement)!.Members()) Member(member, true);

        void Add(NativeOperation operation)
        {
            if (!declaration.Members.TryAdd(operation.Name, operation))
                throw new SourceRefusal(owner, $"The native interface '{symbol.Name}' has more than one '{operation.Name}' member.");
        }

        void Member(Node member, bool isStatic)
        {
            if (member.Kind == Kind.IndexSignature)
            {
                var (key, item) = types.NativeIndexCrossing(member, out var problem)
                    ?? throw new SourceRefusal(member, problem!);
                var index = new NativeParameter("key", key);
                Add(new(id, "get", false, false, 1, [index], item) { Kind = NativeMemberKind.IndexRead });
                if (!HasSyntacticModifier(member, ModifierFlags.Readonly))
                    Add(new(id, "set", false, false, 2, [index, new("value", item)], NativeValue.Void) { Kind = NativeMemberKind.IndexWrite });
                return;
            }
            var name = member.NameSlot!.Text;
            if (member.Kind is Kind.PropertySignature or Kind.GetAccessor or Kind.SetAccessor)
            {
                var value = types.NativePropertyCrossing(member, out var reason)
                    ?? throw new SourceRefusal(member, reason!);
                if (member.Kind != Kind.SetAccessor) Add(new(id, name, isStatic, false, 0, [], value) { Kind = NativeMemberKind.Getter });
                if (member.Kind == Kind.SetAccessor ||
                    member.Kind == Kind.PropertySignature && !HasSyntacticModifier(member, ModifierFlags.Readonly))
                    Add(new(id, "set:" + name, isStatic, false, 1, [new("value", value)], NativeValue.Void) { Kind = NativeMemberKind.Setter });
                return;
            }
            var parameters = member.Parameters();
            var rest = parameters is [.., { DotDotDotTokenSlot: not null }];
            var args = parameters.Select(p => new NativeParameter(p.NameSlot!.Text,
                types.NativeParameterCrossing(p, out var issue)
                    ?? throw new SourceRefusal(p, issue!))).ToImmutableArray();
            var result = types.NativeResultCrossing(member, out var error);
            if (error != null) throw new SourceRefusal(member, error);
            Add(new(id, name, isStatic, rest, parameters.Count(p => p.QuestionTokenSlot == null && p.DotDotDotTokenSlot == null),
                args, result ?? NativeValue.Void));
        }
    }
}
