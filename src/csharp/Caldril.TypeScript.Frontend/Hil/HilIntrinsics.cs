using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Findings;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    private readonly Dictionary<Symbol, IntrinsicFunctions.Row> declared = [];

    // spec: INTRINSIC-004(3). Only a declaration matching the public row
    // may select an intrinsic. A local with the same name is ordinary code.
    // spec: CMP-HIL-022(4)
    internal void DeclaredIntrinsics()
    {
        if (Project is null) return;
        foreach (var file in files)
        foreach (var declaration in file.Statements())
        {
            if (declaration.Kind != Kind.FunctionDeclaration || MarkerTags.IntrinsicTag(declaration) is not { } name) continue;
            if (IntrinsicFunctions.Of(declaration) is not { } row)
                throw new SourceRefusal(declaration, $"'{name}' is not an intrinsic a TypeScript function can declare.",
                    Refusals.DeclaredIntrinsicFunction);
            if (!IntrinsicFunctions.IsDeclaration(declaration) || declaration.BodySlot != null ||
                HasSyntacticModifier(declaration, ModifierFlags.Export | ModifierFlags.Async) ||
                declaration.Symbol() is not { Declarations.Count: 1 } symbol ||
                (row.IsGeneric ? !Project.IsRuntimeLibrary || declaration.TypeParameters() is not [{ NameSlot.Text: "T" }]
                    : declaration.TypeParameters().Count != 0) ||
                declaration.Parameters().Count != row.Written.Length || !Matches(declaration.TypeSlot, row.Result) ||
                !declaration.Parameters().Zip(row.Written).All(pair =>
                    pair.First is { PostfixTokenSlot: null, InitializerSlot: null, DotDotDotTokenSlot: null } &&
                    Matches(pair.First.TypeSlot, pair.Second.Type)))
                throw new SourceRefusal(declaration, $"Declare the intrinsic '{name}' once as a private ambient function with signature {row.Form}.",
                    Refusals.DeclaredIntrinsicFunction);
            declared.Add(symbol, row);
        }

        bool Matches(Node? annotation, string type)
        {
            if (annotation == null) return false;
            var written = string.Concat(SourceText(annotation).Where(c => !char.IsWhiteSpace(c)));
            var required = IntrinsicFunctions.TypeScriptType(type).Replace(" ", "", StringComparison.Ordinal);
            if (written != required && !written.Split('|').Order(StringComparer.Ordinal).SequenceEqual(
                    required.Split('|').Order(StringComparer.Ordinal))) return false;
            return !required.Contains("Uint8Array", StringComparison.Ordinal) || Bytes(annotation);
        }

        bool Bytes(Node node) => node.Kind == Kind.Identifier && node.Text == "Uint8Array" &&
            checker.GetSymbolAtLocationOf(node) is { } symbol && IsLibrary(symbol) &&
            Declarations(symbol).All(d => !own.Contains(GetSourceFileOfNode(d)!)) || node.Children.Any(Bytes);
    }

    private Target.Package IntrinsicTarget(Symbol symbol, IntrinsicFunctions.Row row)
    {
        var target = new Target.Package("intrinsic", symbol.Name);
        Project!.Intrinsics.Add(target, row);
        return target;
    }
}
