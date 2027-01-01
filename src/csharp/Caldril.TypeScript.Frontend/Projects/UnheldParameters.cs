using System.Runtime.CompilerServices;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Projects;

// Key<T> may have a private _type?: T that only marks what the key is for.
// The declaration writer keeps that annotation so importers can make the
// same decision as the defining project about which arguments are held.
internal static class UnheldParameters
{
    internal static bool IsMark(Node member) =>
        IsUnusedField(member) && member.Parent is { Kind: Kind.ClassDeclaration } owner && member.TypeSlot is { } type &&
        owner.TypeParameters().Index().Any(parameter => Find(owner).Contains(parameter.Index) && Names(type, parameter.Item.NameSlot!.Text, null));

    private static HashSet<int> Find(Node owner)
    {
        if (owner.Kind != Kind.ClassDeclaration)
            return [];
        var marks = owner.Members().Where(IsUnusedField).ToHashSet();
        return [.. owner.TypeParameters().Index().Where(parameter => parameter.Item.NameSlot!.Text is var name && marks.Any(mark => Names(mark.TypeSlot!, name, null)) &&
            !owner.Children.Any(child => child != parameter.Item && Names(child, name, marks))).Select(static parameter => parameter.Index)];
    }

    private static bool IsUnusedField(Node member) =>
        member.Kind == Kind.PropertyDeclaration && (member.ModifierFlags() & (ModifierFlags.Private | ModifierFlags.Static)) == ModifierFlags.Private &&
        member.InitializerSlot is null && member.TypeSlot is not null && member.NameSlot is { Kind: Kind.Identifier } name &&
        member.Parent is { } owner && owner.Members().All(other => other == member || !Names(other, name.Text, null));

    private static bool Names(Node node, string name, HashSet<Node>? without)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (without?.Contains(node) == true)
            return false;
        if (node.Kind is Kind.Identifier or Kind.StringLiteral && node.Text == name)
            return true;
        foreach (var child in node.Children)
            if (Names(child, name, without))
                return true;
        return false;
    }
}
