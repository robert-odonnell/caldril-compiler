using Caldril.TypeScript.Frontend.Projects;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal List<TokenDefinition> Symbols { get; } = [];

    // spec: CMP-TOKEN-002(1), TS-TOKEN-006(9). Only a declaration
    // creating one ordinary symbol has a stable key across projects.
    private string? BindingType(Node declaration, Checker checker)
    {
        if (declaration is not { Kind: Kind.VariableDeclaration, NameSlot: { Kind: Kind.Identifier } name,
            InitializerSlot: { } value }) return null;
        if (TokenSyntax.IsOrdinarySymbol(SkipParentheses(value), checker.GetSymbolAtLocationOf, Builtin))
            return "unique symbol";
        if (declaration.Symbol() is { } symbolOfBinding && NamesProviders(checker, symbolOfBinding))
            return "typeof providers";
        // The profile library names the view without a buffer argument.
        if (checker.GetTypeAtLocation(name).Symbol is { } symbol && Builtin(symbol) &&
            Enum.TryParse<ByteViewKind>(symbol.Name, out var kind) && Enum.IsDefined(kind) && kind.ToString() == symbol.Name)
            return symbol.Name;
        return null;
    }

    private bool Builtin(Symbol symbol) => symbol.Declarations is { Count: > 0 } declarations &&
        declarations.All(n => GetSourceFileOfNode(n) is { } file && HilBuilder.IsLibraryFile(file.FileName) &&
            !layout.Files.Any(item => item.File == file) && !IsLinked(file));

    // spec: CMP-HIL-024(5)
    internal void ExportSymbol(Node declaration, string file, string name, Checker checker)
    {
        if (declaration.InitializerSlot is not { } value ||
            !TokenSyntax.IsOrdinarySymbol(SkipParentheses(value), checker.GetSymbolAtLocationOf, Builtin)) return;
        var identity = new SymbolIdentity(new SymbolOwnerIdentity.Namespace(new ModuleIdentity(project.ModuleName),
            new ModuleNamespace([file])), name, SymbolDeclarationKind.Token, 0);
        Symbols.Add(new(identity, new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void),
            ModuleNullability.Oblivious), TokenKind.SymbolDeclaration));
    }
}
