namespace Caldril.TypeScript.Frontend.Findings;

// Rules that several areas of the compiler refuse.
internal static partial class Refusals
{
    public static readonly ProfileRule PromiseAdoption = new("promise-adoption", Out, "12.1",
        "A thenable passed for adoption must implement the PromiseLike calling convention.");

    public static readonly ProfileRule ParseIntValue = new("parse-int-value", Out, "6",
        "parseInt is called, not used as a value: xs.map(parseInt) would use each element's index as its radix.");
}
