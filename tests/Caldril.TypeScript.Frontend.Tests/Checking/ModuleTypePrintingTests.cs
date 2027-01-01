using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ModuleTypePrintingTests
{
    private static JsonElement Printed(string use, params (string Path, string Text)[] declarations)
        => PrintedIn("/project/app/use.ts", use, declarations);

    private static JsonElement PrintedIn(string path, string use, params (string Path, string Text)[] declarations)
    {
        var result = NativeProgramTests.Check(new { noLib = true }, [.. declarations, (path, use)]);
        var facts = result.GetProperty("files")[declarations.Length].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts;
    }

    [Theory]
    [InlineData("/project/app/local.ts", "./local")]
    [InlineData("/project/lib/index.d.ts", "../lib")]
    [InlineData("/project/feature/item.ts", "../feature/item")]
    [InlineData("/project/node_modules/@types/team__units/index.d.ts", "@team/units")]
    public void ForeignModuleObjectsUseTheLocationOfTheTypeQuery(string path, string specifier)
    {
        var facts = Printed($"declare const moduleValue: typeof import(\"{specifier}\");",
            (path, "export const answer = 1;"));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == $"typeof import(\"{specifier}\")");
    }

    [Fact]
    public void AmbientModulesUseTheirDeclaredSpecifier()
    {
        var facts = Printed("declare const api: typeof import('device');",
            ("/project/ambient.d.ts", "declare module 'device' { export const answer: number; }"));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "typeof import(\"device\")");
    }

    [Fact]
    public void NamespaceImportsAreScopedToTheirAmbientModule()
    {
        var facts = PrintedIn("/project/app/data.d.ts", """
            declare module "device" { export const answer: number; }
            declare module "client" { import * as Device from "device"; export const api: typeof Device; }
            """);
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("typeof import(\"device\")", types);
        Assert.Contains("typeof Device", types);
    }

    [Fact]
    public void UnimportedAliasesRetainTheirDefiningModule()
    {
        var facts = Printed("""
            import { State } from "../state";
            declare const s: State;
            const value = s.current;
            const snapshot = s.snapshot;
            """,
            ("/project/locale.d.ts", "export type Locale = { language: string };"),
            ("/project/state.d.ts", "import { Locale } from './locale'; export interface State { current: Locale; snapshot: { value: Locale } }"));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "import(\"../locale\").Locale");
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "{ value: import(\"../locale\").Locale; }");
    }

    [Fact]
    public void AVisibleRenamedImportIsShorterThanAnImportType()
    {
        var facts = Printed("import { Box as Local } from '../box'; declare const value: Local;",
            ("/project/box.ts", "export interface Box { item: number }"));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row => row[3].GetString() == "Local");
    }

    [Fact]
    public void AReexportMergedWithANamespaceCanStillNameTheClass()
    {
        var facts = Printed("import { Factory } from '../api'; const item = new Factory();",
            ("/project/box.ts", "export class Box {}"),
            ("/project/api.ts", "export { Box as Factory } from './box'; export declare namespace Factory { type Item = string }"));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row => row[3].GetString() == "Factory");
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row => row[3].GetString() == "typeof Factory");
    }

    [Fact]
    public void AnExportAssignmentCanNameTheContainerOfANamespaceMember()
    {
        var facts = PrintedIn("/project/app/use.d.ts", """
            export = API;
            export as namespace API;
            declare namespace API { interface Box { n: number } }
            declare global { interface Widget { value: API.Box } }
            """);
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "import(\"./use\").Box");
    }

    [Fact]
    public void AttributesOfAnAmbientModuleAreSortedForDisplay()
    {
        var facts = PrintedIn("/project/app/data.d.ts", """
            declare module "*.sqlite" with { type: "sqlite", embed: "true" } { export const answer: number; }
            """);
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "typeof import(\"*.sqlite\", { with: { embed: \"true\", type: \"sqlite\" } })");
    }

    [Fact]
    public void QuotedMethodNamesCannotTurnIntoConstructSignatures()
    {
        var facts = Printed("""
            const generic = { new<T>(x: T): T { return x; } };
            const quoted = { 'new'(x: number) { return x; } };
            const computed = { ['new'](x: string) { return x; } };
            const property = { new: 123 };
            const stringKey = { '#notPrivate': 0 };
            """);
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("{ \"new\"<T>(x: T): T; }", types);
        Assert.Contains("{ 'new'(x: number): number; }", types);
        Assert.Contains("{ \"new\"(x: string): string; }", types);
        Assert.Contains("{ new: number; }", types);
        Assert.Contains("{ '#notPrivate': number; }", types);
    }

    [Fact]
    public void ALocalImportEqualsNamePrecedesAnOuterNamespaceName()
    {
        var facts = PrintedIn("/project/app/widgets.d.ts", """
            declare namespace Source { interface Props<T> { item: T } }
            declare namespace UI {
                import Local = Source;
                interface Widgets { a: Local.Props<string> }
            }
            declare const elsewhere: Source.Props<number>;
            """);
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("Local.Props<string>", types);
        Assert.Contains("Source.Props<number>", types);
    }

    [Fact]
    public void ConstraintsCanReferToLaterRenamedTypeParameters()
    {
        var facts = Printed("""
            interface Box<T> { value: T }
            declare function pair<P extends Box<T>, T>(p: P): T;
            function outer<T>() { const copy = pair; }
            """);
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        Assert.Contains("<P extends Box<T>, T>(p: P) => T", types);
        Assert.Contains("<P extends Box<T_1>, T_1>(p: P) => T_1", types);
        Assert.DoesNotContain("<P extends Box<T>, T_1>(p: P) => T_1", types);
    }

    [Fact]
    public void SignatureDisplayUsesNoEnclosingNamespaceOrRelativePath()
    {
        var facts = Printed("""
            namespace Service { export class Result {} }
            const result = new Service.Result();
            declare function load(): typeof import("../device");
            const device = load();
            """,
            ("/project/device.ts", "export const answer = 1;"));
        var signatures = facts.GetProperty("signatures");
        Assert.Equal("new (): Result", signatures[0][4].GetString());
        Assert.Equal("(): typeof import(\"/project/device\")", signatures[1][4].GetString());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == "typeof import(\"../device\")");
    }
}
