// Adapted from microsoft/TypeScript 502a981, compiler/inferTypeParameterConstraints.ts
// compiler/inferConditionalConstraintMappedMember.ts and compiler/ramdaToolsNoInfinite.ts.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ConditionalInferenceTests
{
    [Fact]
    public void OuterParameterInstantiatesTheInferredConstructorConstraint()
    {
        const string text = """
            declare class Base<V> { protected value(): V; }
            declare class Derived<V> extends Base<V> { child: boolean; }
            type Factory<V, P extends Base<V>> = new () => P;
            type Instance<V, T> = T extends Factory<V, infer P> ? P : never;
            declare const result: Instance<number, Factory<number, Derived<number>>>;
            result.child;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("Derived<number>", analysis.TypeAt("main.ts", text.LastIndexOf("result", StringComparison.Ordinal))?.Display);
        Assert.Equal("boolean", analysis.TypeAt("main.ts", text.LastIndexOf("child", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void InferredMappedMemberIsConstrainedByTheCheckedKeyRange()
    {
        const string text = """
            type Keys<T> =
                { [K in keyof T]: string extends K ? never : K } extends { [P in keyof T]: infer U }
                    ? U : never;
            type Selected<T> = Pick<T, Keys<T>>;
            declare const indexed: Keys<{ [key: string]: string; foo: string; bar: 'baz' }>;
            const check: never = indexed;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("never", analysis.TypeAt("main.ts", text.LastIndexOf("indexed", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void AnAnyHeadDoesNotEraseTheTailOfAGenericTuple()
    {
        const string text = """
            type Tail<T extends any[]> =
                ((...t: T) => any) extends ((_: any, ...tail: infer Rest) => any) ? Rest : [];
            type HasTail<T extends any[]> = T extends [] | [any] ? false : true;
            type Last<T extends any[]> = {
                0: Last<Tail<T>>;
                1: T[0];
            }[HasTail<T> extends true ? 0 : 1];
            declare const last: Last<[1, 2, 3]>;
            const check: 3 = last;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("3", analysis.TypeAt("main.ts", text.LastIndexOf("last", StringComparison.Ordinal))?.Display);
    }
}
