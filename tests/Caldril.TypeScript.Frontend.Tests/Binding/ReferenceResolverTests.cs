using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The ported reference resolver (binder/referenceresolver.go) over the binder's symbols and
// the lexical name resolver, without checker hooks.
public sealed class ReferenceResolverTests
{
    private static SourceFile Bind(string source)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Freeze().Items.Select(static d => d.Message)));
        var file = AstBuilder.Build("references.ts", source, tree!);
        Binder.BindSourceFile(file);
        return file;
    }

    private static ReferenceResolver Resolver(SourceFile file) =>
        new(new ReferenceResolverHooks(), Utilities.IsExternalOrCommonJSModule(file) ? new SymbolTable() : file.Locals());

    private static Node Reference(SourceFile file, string name) =>
        SymbolLocator.Preorder(file).Last(node => node.Kind == Kind.Identifier && node.Text == name && node.Parent!.Kind == Kind.ExpressionStatement);

    [Theory]
    [InlineData("export default undefined;", true)]
    [InlineData("export default item.value;", true)]
    [InlineData("export default lib.ns.member;", true)]
    [InlineData("export = lib.ns.member;", true)]
    [InlineData("export default item['value'];", false)]
    [InlineData("export default getItem().value;", false)]
    public void ExportAssignmentAliasesFollowEntityNameSyntax(string text, bool alias)
    {
        var file = Bind(text);
        var assignment = Assert.Single(file.Statements());
        Assert.Equal(alias, ReferenceResolver.IsAliasSymbolDeclaration(assignment));
        var symbol = assignment.Symbol()!;
        Assert.Equal(alias ? SymbolFlags.Alias : SymbolFlags.Property, symbol.Flags);
        Assert.Same(alias && !assignment.IsExportEquals ? null : assignment, symbol.ValueDeclaration);
    }

    [Theory]
    [InlineData("@dec method(dec: number) {}")]
    [InlineData("method(@dec x: number, dec: number) {}")]
    public void DecoratorsResolveOutsideTheMethodParameters(string method)
    {
        var file = Bind($"declare const dec: any; class C {{ {method} }}");
        var decorator = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.Decorator);
        var declaration = Resolver(file).GetReferencedValueDeclaration(decorator.Expression()!);
        Assert.Same(file.Locals()!.Get("dec")!.ValueDeclaration, declaration);
    }

    [Fact]
    public void ClassDecoratorTypesResolveOutsideTheClass()
    {
        var file = Bind("type T = number; @dec(1 as T) class C<T> {}");
        var decorator = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.Decorator);
        var reference = Assert.Single(SymbolLocator.Preorder(decorator), n => n.Kind == Kind.Identifier && n.Text == "T");
        var resolver = new NameResolver { Globals = file.Locals()! };
        Assert.Same(file.Locals()!.Get("T"), resolver.Resolve(reference, "T", SymbolFlags.Type, isUse: true, excludeGlobals: false));
    }

    [Fact]
    public void ModuleAttributesCannotSeeTheBodyOfTheModule()
    {
        var file = Bind("type Format = 'outer'; declare module '*.db' with { type: Format } { export type Format = 'inner'; }");
        var module = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.ModuleDeclaration);
        var reference = Assert.Single(SymbolLocator.Preorder(module.ModuleAttributesSlot!), n => n.Kind == Kind.Identifier && n.Text == "Format");
        var resolver = new NameResolver { Globals = file.Locals()! };
        Assert.Same(file.Locals()!.Get("Format"), resolver.Resolve(reference, "Format", SymbolFlags.Type, isUse: true, excludeGlobals: false));
        Assert.Null(resolver.Resolve(reference, "Format", SymbolFlags.Type, isUse: true, excludeGlobals: true));
    }

    [Fact]
    public void AnExportedNamespaceMemberIsReferencedThroughItsNamespace()
    {
        var file = Bind("namespace N { export var x = 1; export function f() {} x; f; }");
        var resolver = Resolver(file);
        var n = SymbolLocator.Preorder(file).First(static node => node.Kind == Kind.ModuleDeclaration);
        Assert.Same(n, resolver.GetReferencedExportContainer(Reference(file, "x"), prefixLocals: false));
        // A function has a local of its own, so it is prefixed only when asked.
        Assert.Null(resolver.GetReferencedExportContainer(Reference(file, "f"), prefixLocals: false));
        Assert.Same(n, resolver.GetReferencedExportContainer(Reference(file, "f"), prefixLocals: true));
    }

    [Fact]
    public void AModuleExportIsReferencedThroughTheFile()
    {
        var file = Bind("export function f() {}\nexport let v = 1;\nf;\nv;");
        var resolver = Resolver(file);
        Assert.Null(resolver.GetReferencedExportContainer(Reference(file, "f"), prefixLocals: false));
        Assert.Same(file, resolver.GetReferencedExportContainer(Reference(file, "f"), prefixLocals: true));
        Assert.Same(file, resolver.GetReferencedExportContainer(Reference(file, "v"), prefixLocals: false));
    }

    [Fact]
    public void ImportsAndValueDeclarationsAreFound()
    {
        var file = Bind("import { a } from \"m\";\nimport type { b } from \"m\";\nlet v = 1;\nfunction g() {}\nnamespace g { export var y = 1; }\na;\nb;\nv;\ng;");
        var resolver = Resolver(file);
        Assert.Equal(Kind.ImportSpecifier, resolver.GetReferencedImportDeclaration(Reference(file, "a"))!.Kind);
        Assert.Null(resolver.GetReferencedImportDeclaration(Reference(file, "b")));
        Assert.Equal(Kind.VariableDeclaration, resolver.GetReferencedValueDeclaration(Reference(file, "v"))!.Kind);
        Assert.Equal([Kind.FunctionDeclaration, Kind.ModuleDeclaration], resolver.GetReferencedValueDeclarations(Reference(file, "g")).Select(static d => d.Kind));
    }
}
