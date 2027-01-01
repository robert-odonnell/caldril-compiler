using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsxFragmentTests
{
    private const string Language = """
        declare namespace JSX {
            interface Element { readonly view: true }
            interface ElementChildrenAttribute { children: {} }
        }
        """;
    private const string Renderer = """
        export const Fragment: {
            (props: { children: number }): number;
            (props: { children: string }): string;
        };
        """;

    private static JsonElement Facts(JsonElement result)
    {
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/view.tsx");
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts;
    }

    // jsxRuntimePragma.ts. The runtime pragma chooses where to resolve
    // Fragment. The jsx compiler option chooses whether to check its signature.
    [Theory]
    [InlineData("/* @jsxRuntime classic */\nimport * as React from './renderer';", "/renderer.d.ts")]
    [InlineData("/* @jsxRuntime automatic */", "/node_modules/react/jsx-runtime.d.ts")]
    public void EachOpeningUsesTheApplicableOverloadOfTheFileFactory(string prefix, string path)
    {
        const string body = "const text = <>hello</>; const count = <>{1}</>;";
        var result = NativeProgramTests.Check(new { jsx = "react", strict = true },
            ("/view.tsx", prefix + "\n" + body), (path, Renderer), ("/jsx.d.ts", Language));
        var facts = Facts(result);
        var signatures = facts.GetProperty("signatures").EnumerateArray().ToArray();
        Assert.All(signatures, row =>
        {
            Assert.Equal((int)Kind.JsxOpeningFragment, row[2].GetInt32());
            Assert.Equal(path, row[3][0].GetString());
            Assert.Equal((int)Kind.CallSignature, row[3][3].GetInt32());
        });
        Assert.Equal([Renderer.LastIndexOf("(props:", StringComparison.Ordinal),
            Renderer.IndexOf("(props:", StringComparison.Ordinal)],
            signatures.Select(row => Renderer.IndexOf('(', row[3][1].GetInt32())));
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[2].GetInt32() == (int)Kind.JsxFragment && row[3].GetString() == "JSX.Element");
    }

    // inlineJsxAndJsxFragPragmaOverridesCompilerOptions.tsx. A direct
    // Fragment import can have a signature even when JSX.Element is absent.
    [Theory]
    [InlineData("", true)]
    [InlineData("/** @jsxFrag Fragment */", true)]
    [InlineData("/** @jsxFrag null */", false)]
    public void FragmentPragmaAndMissingElementFallback(string prefix, bool callable)
    {
        const string body = "import { Fragment, h } from './renderer'; const view = <></>;";
        var result = NativeProgramTests.Check(new { jsx = "react", jsxFactory = "h", jsxFragmentFactory = "Fragment" },
            ("/view.tsx", prefix + "\n" + body),
            ("/renderer.d.ts", "export function h(): void; export function Fragment(): void;"));
        var facts = Facts(result);
        var signature = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        if (callable)
        {
            Assert.Equal("/renderer.d.ts", signature[3][0].GetString());
            Assert.Equal("(): void", signature[4].GetString());
        }
        else
            Assert.Equal(JsonValueKind.Null, signature[3].ValueKind);
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[2].GetInt32() == (int)Kind.JsxFragment && row[3].GetString() == "any");
    }

    [Theory]
    [InlineData("h", "", 17016)]
    [InlineData(null, "/* @jsx h */", 17017)]
    public void ExplicitFactoryNeedsAFragmentFactory(string? jsxFactory, string prefix, int code)
    {
        var source = prefix + "\ndeclare const React: any, h: any; const view = <></>;";
        var result = NativeProgramTests.Check(new { jsx = "react", jsxFactory }, ("/view.tsx", source));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == code);
        Assert.Equal(source.IndexOf("<>", StringComparison.Ordinal), error[2].GetInt32());
        Assert.Equal(source.LastIndexOf(';'), error[3].GetInt32());
    }

    [Fact]
    public void AWrongChildIsReportedOnTheOpeningFragment()
    {
        const string source = "import * as React from './renderer'; const view = <>{1}</>;";
        var result = NativeProgramTests.Check(new { jsx = "react", strict = true },
            ("/view.tsx", source), ("/renderer.d.ts", "export const Fragment: (props: { children: string }) => void;"),
            ("/jsx.d.ts", Language));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2322);
        Assert.Equal(source.IndexOf("<>", StringComparison.Ordinal), error[2].GetInt32());
        Assert.Equal(source.IndexOf("<>", StringComparison.Ordinal) + 2, error[3].GetInt32());
    }
}
