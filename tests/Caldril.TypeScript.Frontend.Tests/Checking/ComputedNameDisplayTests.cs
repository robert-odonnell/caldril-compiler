using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ComputedNameDisplayTests
{
    private static (Checker Checker, SourceFile File) Check(string source)
    {
        var diagnostics = new DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([new("/main.ts", source)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        var checker = new Checker(program.Files, new CompilerOptions { Target = "ESNext", Strict = false },
            moduleHost: new(_ => null));
        var file = program.Files[0];
        Assert.Empty(checker.GetDiagnostics(file));
        return (checker, file);
    }

    // conformance/classes/classExpressions/classWithStaticFieldInParameterBindingPattern{,.3}.ts
    [Theory]
    [InlineData("class { static x = 1 }", "class {    static x = 1;}", "class { static x = 1; }")]
    [InlineData("class extends C { static x = 1 }",
        "class extends C {    static x = 1;}", "class extends C { static x = 1; }")]
    [InlineData("class K{static y=2; static x:number=1;}",
        "class K {    static y = 2;    static x: number = 1;}", "class K { static y = 2; static x: number = 1; }")]
    public void ClassMembersInBindingNamesUseTheSelectedWriter(string expression, string type, string signature)
    {
        var (checker, file) = Check("class C {} (({ [" + expression + ".x]: b = '' }) => {})();");
        var call = Assert.Single(TypeWriter.Nodes(file), n => n.Kind == Kind.CallExpression);
        var function = call.Expression()!;
        Assert.Equal("({ [" + type + ".x]: b }?: any) => void",
            checker.TypeToString(checker.GetTypeAtLocation(function), function, TypeFormatFlags.NoTruncation));
        Assert.Equal("({ [" + signature + ".x]: b }?: any): void",
            checker.SignatureToString(checker.GetResolvedSignatureAt(call)));
    }

    private static string[] Types(Kind kind, params (string Path, string Text)[] sources)
    {
        var result = NativeProgramTests.Check(new { strict = true, target = "ESNext", module = "ESNext", noLib = true }, sources);
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var files = result.GetProperty("files");
        var facts = files[files.GetArrayLength() - 1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray()
            .Where(row => row[2].GetInt32() == (int)kind)
            .Select(row => row[3].GetString()!).ToArray();
    }

    // compiler/declarationEmitComputedPropertyName1.ts
    [Fact]
    public void WrittenNestedTypeKeepsLiteralBracketsWhileInferredMembersUseTheResolvedName()
    {
        var types = Types(Kind.CallExpression, ("/main.ts", """
            declare function create<T>(): T;
            const c = create<{ data: { ["key"]: string }; ["key"]: string }>();
            """));
        Assert.Equal("{ data: { [\"key\"]: string; }; key: string; }", Assert.Single(types));
    }

    // compiler/declarationEmitPartialReuseComputedProperty.ts
    [Theory]
    [InlineData("import { make, key } from './keys';", "() => { [key]: number; }")]
    [InlineData("import { make } from './keys'; const key = 'shadow';", "() => { stored: number; }")]
    public void ReturnedAssertionKeepsOnlyKeysVisibleAtTheDestination(string imports, string expected)
    {
        var types = Types(Kind.Identifier,
            ("/keys.ts", "export const key = 'stored'; export const make = () => null! as { [key]: number };"),
            ("/main.ts", imports + " export const result = make;"));
        Assert.Equal(expected, types[^1]);
    }

    // compiler/uniqueSymbolPropertyDeclarationEmit.ts
    [Fact]
    public void ImportedValueQualifiesTheUniqueSymbolDeclaredInItsType()
    {
        var types = Types(Kind.ObjectLiteralExpression,
            ("/keys.ts", "export declare const Keys: { readonly item: unique symbol };"),
            ("/main.ts", "import { Keys as k } from './keys'; export const x = { [k.item]: 1 };"));
        Assert.Equal("{ [k.item]: number; }", Assert.Single(types));
    }

    // compiler/declarationEmitMappedTypeTemplateTypeofSymbol.ts
    [Fact]
    public void NamespaceImportCanNameTheKeyOfAnExpandedMappedType()
    {
        var types = Types(Kind.CallExpression,
            ("/keys.ts", "export declare const key: unique symbol; export declare function make(): { [K in typeof key]: true };"),
            ("/main.ts", "import * as api from './keys'; export const x = api.make();"));
        Assert.Equal("{ [api.key]: true; }", Assert.Single(types));
    }

    // compiler/declarationEmitComputedPropertyNameEnum1.ts
    [Theory]
    [InlineData("", "{ x?: { a: 0; }; }")]
    [InlineData(" | undefined", "{ x?: { a: 0; } | undefined; }")]
    public void InaccessibleKeyFallsBackToTheWrittenOptionalPropertyType(string suffix, string expected)
    {
        var types = Types(Kind.ObjectLiteralExpression,
            ("/api.ts", "export enum E { A = 'a', B = 'b' } export type T = { x?: { [E.A]: 0 }" + suffix + " };"),
            ("/main.ts", "import type { T } from './api'; export const x = { ...({} as T) };"));
        Assert.Equal(expected, types[0]);
    }

    // compiler/noFlakyDeclarationEmitVariableMatchesInScopeOrder.ts
    [Fact]
    public void ATypeOnlyGlobalDoesNotBecomeAPropertyOfGlobalThis()
    {
        var types = Types(Kind.CallExpression,
            ("/keys.d.ts", """
                interface Keys { readonly key: unique symbol }
                declare const keys: Keys;
                declare function make(): { [keys.key]: 1 };
                """),
            ("/main.ts", "export const obj = make();"));
        Assert.Equal("{ [Keys.key]: 1; }", Assert.Single(types));
    }
}
