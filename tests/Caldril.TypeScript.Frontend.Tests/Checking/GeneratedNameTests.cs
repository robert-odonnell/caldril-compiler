namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class GeneratedNameTests
{
    private const string BaseClass = "declare class B { static read(): number; }\n";
    private const string StaticRead = "class C extends B { static n = super.read(); }";

    private static string[] Collisions(string source, string target = "es2021")
    {
        var result = NativeProgramTests.Check(new { target, noLib = true },
            ("/lib.ts", "export class Marker {}"), ("/test.ts", BaseClass + source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.Empty(result.GetProperty("files")[1].GetProperty("facts").GetProperty("errors").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/test.ts" && row[1].GetInt32() == 2818)
            .Select(row => (BaseClass + source)[row[2].GetInt32()..row[3].GetInt32()]).ToArray();
    }

    [Theory]
    [InlineData("es5")]
    [InlineData("es2015")]
    [InlineData("es2021")]
    public void DownlevelStaticSuperReservesReflectInEnclosingScopes(string target)
    {
        Assert.Equal(["Reflect", "Reflect"], Collisions("""
            export {};
            var Reflect = null;
            class C extends B {
                static n = (() => { let Reflect = 1; return super["read"](); })();
                static { super.read(); }
            }
            """, target));
    }

    [Theory]
    [InlineData("es2022")]
    [InlineData("esnext")]
    public void NativeStaticInitializersDoNotReserveReflect(string target) =>
        Assert.Empty(Collisions("export {}; var Reflect = null; " + StaticRead, target));

    [Theory]
    [InlineData("var Reflect = null; ")]
    [InlineData("export {}; declare const Reflect: unknown; ")]
    [InlineData("export {}; (class Reflect {}); (function Reflect() {}); ")]
    [InlineData("import type { Marker as Reflect } from './lib'; ")]
    [InlineData("import { type Marker as Reflect } from './lib'; ")]
    public void GlobalAmbientTypeOnlyAndUnrelatedScopesDoNotCollide(string prefix) =>
        Assert.Empty(Collisions(prefix + StaticRead));

    [Fact]
    public void ImportAliasAndClassExpressionNamesHaveDifferentVisibility()
    {
        Assert.Equal(["Marker as Reflect"], Collisions("import { Marker as Reflect } from './lib'; " + StaticRead));
        Assert.Equal(["Reflect"], Collisions("const x = class Reflect extends B { static { super.read(); } };"));
        Assert.Empty(Collisions("export {}; let Reflect = 1; class C extends B { static f() { super.read(); } }"));
    }
}
