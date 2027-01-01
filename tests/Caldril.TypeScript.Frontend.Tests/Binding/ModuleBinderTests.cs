using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Namespaces and ambient modules on small sources: the adapter's ModuleDeclaration shapes
// (upstream's nested chain for dotted names), module instance state, and the symbols
// bindModuleDeclaration and bindNamespaceExportDeclaration declare.
public sealed class ModuleBinderTests
{
    private static SourceFile Bind(string source)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Freeze().Items.Select(static d => d.Message)));
        var file = AstBuilder.Build("modules.ts", source, tree!);
        Binder.BindSourceFile(file);
        return file;
    }

    private static Node Module(Node root, string name) =>
        SymbolLocator.Preorder(root).First(node => node.Kind == Kind.ModuleDeclaration && node.Name()?.Text == name);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExportAssignmentSharesExportedTypeAndNamespaceIdentities(bool ambient)
    {
        const string body = "export interface Before {} export = value; export namespace After { type T = number; } export const value: number;";
        var file = Bind(ambient ? "declare module 'lib' {" + body + "}" : body);
        var exports = (ambient ? Module(file, "lib") : file).Symbol()!.Exports!;
        var assignment = exports.Get(InternalSymbolName.ExportEquals)!;
        Assert.True((assignment.Flags & SymbolFlags.NamespaceModule) != 0);
        Assert.Same(exports.Get("Before"), assignment.Exports!.Get("Before"));
        Assert.Same(exports.Get("After"), assignment.Exports.Get("After"));
        Assert.Equal(2, assignment.Exports.Count);
        Assert.Null(assignment.Exports.Get("value"));
    }

    [Fact]
    public void ADottedNamespaceIsAChainOfExportedModuleDeclarations()
    {
        var source = "namespace A.B.C { export const x = 1; }";
        var file = Bind(source);
        var a = Module(file, "A");
        var b = Module(file, "B");
        var c = Module(file, "C");
        Assert.Same(b, a.Body());
        Assert.Same(c, b.Body());
        Assert.Equal(Kind.ModuleBlock, c.Body()!.Kind);
        Assert.Equal(source.IndexOf(".B", StringComparison.Ordinal) + 1, b.Pos);   // after the dot, as upstream's parser starts it
        Assert.True(Utilities.HasSyntacticModifier(b, ModifierFlags.Export));
        Assert.Equal(Kind.NamespaceKeyword, a.OperatorKind);

        var symbolA = file.Locals()!.Get("A")!;
        Assert.Equal(SymbolFlags.ValueModule, symbolA.Flags);
        var symbolB = symbolA.Exports!.Get("B")!;
        Assert.Equal(SymbolFlags.ValueModule, symbolB.Flags);
        Assert.Same(symbolA, symbolB.Parent);
        var x = symbolB.Exports!.Get("C")!.Exports!.Get("x")!;
        Assert.Equal(SymbolFlags.BlockScopedVariable, x.Flags);
    }

    [Fact]
    public void ModuleInstanceStateDecidesValueOrNamespaceModule()
    {
        var file = Bind("namespace T { interface I {} type U = I; }\nnamespace V { export let v = 1; }\nnamespace E { export const enum K { A } }\nnamespace R { interface I {} export { I }; }");
        Assert.Equal(ModuleInstanceState.NonInstantiated, Utilities.GetModuleInstanceState(Module(file, "T")));
        Assert.Equal(SymbolFlags.NamespaceModule, file.Locals()!.Get("T")!.Flags);
        Assert.Equal(ModuleInstanceState.Instantiated, Utilities.GetModuleInstanceState(Module(file, "V")));
        Assert.Equal(SymbolFlags.ValueModule, file.Locals()!.Get("V")!.Flags);
        Assert.Equal(ModuleInstanceState.ConstEnumOnly, Utilities.GetModuleInstanceState(Module(file, "E")));
        Assert.Equal(SymbolFlags.ValueModule | SymbolFlags.ConstEnumOnlyModule, file.Locals()!.Get("E")!.Flags);
        // An export of a local interface is not instantiated (getModuleInstanceStateForAliasTarget).
        Assert.Equal(ModuleInstanceState.NonInstantiated, Utilities.GetModuleInstanceState(Module(file, "R")));
    }

    [Fact]
    public void NamespacesMergeAcrossDeclarationsAndWithClasses()
    {
        var file = Bind("namespace M { export var a = 1; }\nnamespace M { export var b = a; }\nclass K {}\nnamespace K { export var c = 1; }");
        var m = file.Locals()!.Get("M")!;
        Assert.Equal(2, m.Declarations!.Count);
        Assert.NotNull(m.Exports!.Get("a"));
        Assert.NotNull(m.Exports!.Get("b"));
        var k = file.Locals()!.Get("K")!;
        Assert.Equal(SymbolFlags.Class | SymbolFlags.ValueModule, k.Flags);
        Assert.Equal(Kind.ClassDeclaration, k.ValueDeclaration!.Kind);
        Assert.NotNull(k.Exports!.Get("c"));
    }

    [Fact]
    public void AmbientModulesAndGlobalAugmentationsAreNamedAsUpstreamNamesThem()
    {
        var script = Bind("declare module \"lib\" { export function f(): void; }\ndeclare module \"*.css\" { const s: string; }");
        var ambient = script.Locals()!.Get("\"lib\"")!;
        Assert.Equal(SymbolFlags.ValueModule, ambient.Flags);
        Assert.NotNull(ambient.Exports!.Get("f"));
        // Inside an ambient module without export declarations every declaration is exported.
        Assert.NotEqual(NodeFlags.None, Module(script, "lib").Flags & NodeFlags.ExportContext);
        Assert.Single(script.PatternAmbientModules);
        Assert.Equal(0, script.PatternAmbientModules[0].Pattern.StarIndex);

        var module = Bind("export {};\ndeclare global { interface Window { x: number } }\ndeclare module \"other\" { }");
        // In a module, both are augmentations: declared through declareModuleSymbol into the module's locals.
        Assert.Equal(SymbolFlags.NamespaceModule, module.Locals()!.Get(InternalSymbolName.Global)!.Flags);
        Assert.Equal(SymbolFlags.NamespaceModule, module.Locals()!.Get("\"other\"")!.Flags);
    }

    [Fact]
    public void ExportAsNamespaceIsBoundOnlyInDeclarationFiles()
    {
        var file = Bind("export const x = 1;\nexport as namespace Lib;");
        Assert.Null(file.GlobalExports);
        Assert.Contains(file.BindDiagnostics, static diagnostic => diagnostic.Message == "Global module exports may only appear in declaration files.");
    }

    [Fact]
    public void ImportAliasesAreLocalOrExportedAliases()
    {
        var file = Bind("namespace A { export namespace B { export var x = 1; } }\nnamespace C { import y = A.B; export import z = A; }");
        var c = Module(file, "C");
        var y = c.Locals()!.Get("y")!;
        Assert.Equal(SymbolFlags.Alias, y.Flags);
        Assert.Equal(Kind.QualifiedName, y.Declarations![0].ModuleSpecifierSlot!.Kind);
        Assert.Equal(SymbolFlags.Alias, c.Symbol()!.Exports!.Get("z")!.Flags);
        Assert.Null(file.ExternalModuleIndicator);
        // An exported import alias makes the namespace instantiated.
        Assert.Equal(SymbolFlags.ValueModule, c.Symbol()!.Flags);

        var module = Bind("import r = require(\"m\");");
        Assert.Equal(Kind.ExternalModuleReference, module.Statements()[0].ModuleSpecifierSlot!.Kind);
        Assert.NotNull(module.ExternalModuleIndicator);
    }

    [Fact]
    public void NamespaceBodiesAreControlFlowContainers()
    {
        var file = Bind("namespace N {\n  throw 0;\n  export const x = 1;\n}\nafter;");
        var statement = Module(file, "N").Body()!.Statements()[1];
        Assert.NotEqual(NodeFlags.None, statement.Flags & NodeFlags.Unreachable);
        // The module block has its own flow: code after the namespace is reachable.
        var after = SymbolLocator.Preorder(file).Last(static node => node.Kind == Kind.ExpressionStatement);
        Assert.Equal(NodeFlags.None, after.Flags & NodeFlags.Unreachable);
        Assert.NotNull(after.FlowNode);
    }
}
