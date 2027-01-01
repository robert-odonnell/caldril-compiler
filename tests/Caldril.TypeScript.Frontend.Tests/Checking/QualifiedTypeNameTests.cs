namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class QualifiedTypeNameTests
{
    private static IEnumerable<string?> Types(string source)
    {
        var program = NativeProgramTests.Check(new { noLib = true }, ("/api.d.ts", source));
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString());
    }

    [Fact]
    public void AnAmbientModuleUsesItsOwnImportsInSignatures()
    {
        var types = Types("""
            declare module "lib" {
                export interface Box<T> { item: T }
                export function make<T>(item: Box<T>): Box<T>;
            }
            declare module "client" {
                import * as Lib from "lib";
                export const factory: typeof Lib.make;
            }
            """);
        Assert.Contains("<T>(item: Box<T>) => Box<T>", types);
        Assert.Contains("<T>(item: Lib.Box<T>) => Lib.Box<T>", types);
    }

    [Fact]
    public void MappedReturnAnnotationsKeepTheirKeySpaceAndModifiers()
    {
        var types = Types("""
            declare function record<T>(value: T): { [K in keyof any]: T };
            declare function update<T>(value: T): { -readonly [K in keyof T as K]+?: T[K] };
            """);
        Assert.Contains("<T>(value: T) => { [K in keyof any]: T; }", types);
        Assert.Contains("<T>(value: T) => { -readonly [K in keyof T as K]+?: T[K]; }", types);
    }

    [Fact]
    public void EnumMemberWithTheEnumNameDoesNotHideTheTypeInItsDisplay()
    {
        var types = Types("declare const enum E { A = 1, E = 2 }");
        Assert.Contains("E.A", types);
        Assert.Contains("E.E", types);
        Assert.DoesNotContain("globalThis.E", types);
    }

    [Fact]
    public void ALocalInterfaceHidingAGlobalRequiresGlobalThis()
    {
        var types = Types("""
            interface Event { value: number }
            declare module "events" {
                type Original = Event;
                namespace UI { interface Event { native: Original } }
            }
            """);
        Assert.Contains("globalThis.Event", types);
    }

    [Fact]
    public void ExportedImportEqualsCanNameTheReferencedClass()
    {
        var types = Types("""
            declare namespace Outer { class Box {} }
            declare namespace UI {
                export import Local = Outer.Box;
                export const x: Local;
            }
            declare const other: Outer.Box;
            """);
        Assert.Contains("Local", types);
        Assert.Contains("Outer.Box", types);
    }
}
