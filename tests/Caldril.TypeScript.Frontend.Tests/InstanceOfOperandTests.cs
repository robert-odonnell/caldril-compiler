namespace Caldril.TypeScript.Frontend.Tests;

// The left operand of `instanceof` (03-profile.md section 3, "`x instanceof C`"): TypeScript's
// rule, checkInstanceOfExpression's, refuses it (TS2358) only when every member of its type is a
// primitive. The profile's type layer used to admit only its own list of carriers, so an instance
// of another project's class (`new Point() instanceof Point`, the first wave's statics finding),
// an array, a Map and a union of an interface with a primitive were refused. The right operand
// still names the class or its compile-time alias (section 9).
public sealed class InstanceOfOperandTests
{
    private static Task<TypeScriptLibrary> ShapesAsync() =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("point.ts", """
            export class Point { x = 1; }
            export class Box<T> { constructor(readonly v: T) {} }
            """), ("facade.ts", """
            import { Point } from "./point.ts";
            export const P = Point;
            """));

    [Fact]
    public async Task AnyObjectTypedLeftOperandIsTested()
    {
        var shapes = await ShapesAsync();
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [shapes], [("app.ts", """
            import { Box, Point } from "Shapes/point.ts";
            import { P } from "Shapes/facade.ts";
            class Q { y = 2; }
            interface Named { name: string }
            function named(n: Named | string): boolean { return n instanceof Q; }
            const xs: number[] = [1];
            console.log(new Point() instanceof Point, new P() instanceof P, new Box(1) instanceof Box, new Point() instanceof Q, new Q() instanceof Point);
            console.log(xs instanceof Q, new Map<string, number>() instanceof Point, named("a"), named({ name: "n" }));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true true false false\nfalse false false false\n", run.StandardOutput);
    }

    // The nearest invalid case: a union all of whose members are primitives, against an imported class.
    [Fact]
    public async Task AWhollyPrimitiveLeftOperandIsRefused()
    {
        var shapes = await ShapesAsync();
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [shapes.Module], ("app.ts", """
            import { Point } from "Shapes/point.ts";
            function f(n: number | string): boolean { return n instanceof Point; }
            console.log(f(1));
            """));
        Assert.False(compilation.Succeeded);
        Assert.Equal(
            ["TS2358: The left-hand side of an 'instanceof' expression must be of type 'any', an object type or a type parameter."],
            TypeScriptProjects.Messages(compilation));
    }
}
