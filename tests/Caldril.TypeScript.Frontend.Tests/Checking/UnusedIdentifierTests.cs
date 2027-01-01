namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class UnusedIdentifierTests
{
    private static (int Code, string Span)[] Unused(string source, bool locals = true, bool parameters = true)
    {
        var result = NativeProgramTests.Check(new { noLib = true, noUnusedLocals = locals, noUnusedParameters = parameters },
            ("/a.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[1].GetInt32() is 6133 or 6138 or 6192 or 6196 or 6198 or 6199 or 6205)
            .Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    [Fact]
    public void LocalsAndParametersAreIndependent()
    {
        const string source = "export function f<T>(unused: number, _quiet: number) { let x = 0; x = 1; }";
        Assert.Empty(Unused(source, false, false));
        Assert.Equal([(6133, "x")], Unused(source, true, false));
        Assert.Equal([(6196, "T"), (6133, "unused")], Unused(source, false, true));
    }

    [Fact]
    public void InvalidCallsStillReadTypeArguments()
    {
        const string source = "import { f, C } from './missing'; type T = number; type U = number; f<T>(); new C<U>();";
        Assert.Empty(Unused(source));
    }

    [Fact]
    public void ObjectLiteralAccessorsCheckTheirOwnParameters()
    {
        const string source = "export const obj = { set x(value: number) {} };";
        Assert.Equal([(6133, "value")], Unused(source, false, true));
    }

    [Fact]
    public void FragmentsReadBothClassicFactoryImports()
    {
        var result = NativeProgramTests.Check(new
        {
            noLib = true, noUnusedLocals = true, jsx = "react", jsxFactory = "element", jsxFragmentFactory = "fragment",
        }, ("/a.tsx", "import { element, fragment } from './renderer'; export const view = <></>;"));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() is 6133 or 6192 or 2874);
    }

    [Theory]
    [InlineData("react", true)]
    [InlineData("preserve", false)]
    public void OnlyClassicReactRequiresTheFactoryInScope(string jsx, bool missing)
    {
        var result = NativeProgramTests.Check(new { noLib = true, jsx }, ("/a.tsx", "export const view = <div />;"));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var reports = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 2874);
        if (missing)
            Assert.Equal(21, Assert.Single(reports)[2].GetInt32());
        else
            Assert.Empty(reports);
    }

    [Fact]
    public void SelfReferencesDoNotHideUnusedLocals()
    {
        const string source = "function f() { f(); } interface I { next: I; } export function id<T>(x: T) { return x; }";
        Assert.Equal([(6133, "f"), (6196, "I")], Unused(source));
    }

    [Fact]
    public void GroupsUseTheWholeRange()
    {
        const string source = "import { x, y } from './m'; const a = 0, b = 1; export function f<T, U>({ p, q }: any) {}";
        Assert.Equal([(6192, "import { x, y } from './m';"), (6199, "const a = 0, b = 1"),
            (6205, "<T, U>"), (6198, "{ p, q }")], Unused(source));
    }

    [Fact]
    public void PrivateWritesAndReadsAreDistinct()
    {
        const string source = """
            export class C {
                private x = 0;
                private y = 1;
                private z = 2;
                constructor(private p: number) {}
                f() { this.x = 3; return this.y + this["z"]; }
            }
            """;
        Assert.Equal([(6133, "x"), (6138, "p")], Unused(source));
    }

    [Fact]
    public void BrandTestsAndDestructuringReadPrivateFields()
    {
        const string source = """
            export class C {
                #brand: undefined;
                private x = 0;
                private y = 1;
                hasBrand(value: any) { return #brand in value; }
                read() {
                    const { x } = this;
                    let y: number;
                    ({ y } = this);
                    return x + y;
                }
            }
            """;
        Assert.Empty(Unused(source));
    }

    [Fact]
    public void RestExclusionsAndOverloadParametersAreUsed()
    {
        const string source = """
            export function f(text: string): string;
            export function f(value: any) {
                const { removed, ...kept } = value;
                return kept.name;
            }
            """;
        Assert.Empty(Unused(source));
    }
}
