using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Projects;

// The static members of a native interface, and the root handle (03-profile.html section 8.9).
// A program needs no handle to call a static:
//
//     /** @library sample.run
//      *  @grants run */
//     export declare const IRun: { describe(name: string): boolean; };
//
// The constant stands beside the interface of its name, with the same tags, or alone. It has no
// value: 'IRun.describe(name)' is a direct host call. 'create<IRun>()' asks the host for a handle.
// A module can export the profile's 'create' ('export { create };'), so a library offers it beside
// its interfaces; an import of it, under any name or through a namespace, is the same 'create'.
internal static class NativeStatics
{
    // The variable statement that declares the symbol's statics, or null when it has none.
    internal static Node? Statement(Symbol? symbol) =>
        symbol?.ValueDeclaration is { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.VariableStatement } statement } &&
            NativeInterface.HasLibrary(statement) ? statement : null;

    // Whether an object type declares static members.
    internal static bool IsOwner(Node type) =>
        type is { Kind: Kind.TypeLiteral, Parent: { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.VariableStatement } statement } } && NativeInterface.HasLibrary(statement);

    // The declared members; null unless the statement declares one constant by an object type.
    internal static Node? MembersOf(Node statement) =>
        statement.DeclarationListSlot is { DeclarationsList: [{ } declaration] } list && (list.Flags & NodeFlags.Const) != 0 &&
        HasSyntacticModifier(statement, ModifierFlags.Ambient) && declaration.Name()?.Kind == Kind.Identifier &&
        declaration.Initializer() is null && declaration.Type() is { Kind: Kind.TypeLiteral } members ? members : null;

    // The static 'fromEntries', which makes a handle from a copy of an object's entries, as declared.
    internal static Node? FromEntries(Symbol? symbol) => Statement(symbol) is { } statement && MembersOf(statement) is { } members
        ? members.Members().FirstOrDefault(static member => member.Kind == Kind.MethodSignature && member.Name()?.Text == "fromEntries") : null;

    // The static a call names ('IRun.describe(...)', 'kernel.IRun.describe(...)'), with its owner.
    internal static (Symbol Owner, Node Method)? Called(Node callee, Func<Node, Symbol?> symbolAt)
    {
        if (callee.Kind != Kind.PropertyAccessExpression || Named(callee.Expression()!, symbolAt) is not { } owner ||
            MembersOf(Statement(owner)!) is not { } members)
            return null;
        return members.Members().FirstOrDefault(member => member.Name()?.Text == callee.Name()?.Text) is { } method ? (owner, method) : null;
    }

    // The statics constant an expression names, itself or through a module namespace.
    internal static Symbol? Named(Node expression, Func<Node, Symbol?> symbolAt)
    {
        var name = expression.Kind == Kind.PropertyAccessExpression ? expression.Name() : expression;
        return name?.Kind == Kind.Identifier && symbolAt(name) is { } symbol && Statement(symbol) is not null ? symbol : null;
    }

    // The checker owning this compilation supplies the ambient declaration.
    // A local function or a merged declaration with the same name is unrelated.
    internal static bool IsFactory(Symbol? symbol) =>
        symbol is { Name: "create", Declarations: [{ Kind: Kind.FunctionDeclaration } declaration] } &&
        GetSourceFileOfNode(declaration)?.FileName is "lib.caldril.d.ts" or "lib.profile.d.ts";

    // Section 8.9 permits exporting the host factory alongside native declarations.
    internal static bool CanExport(Symbol symbol, Node specifier) =>
        IsFactory(symbol) && GetSourceFileOfNode(specifier)!.Statements().Any(NativeInterface.HasLibrary);
}
