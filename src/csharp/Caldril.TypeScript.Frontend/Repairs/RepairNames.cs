namespace Caldril.TypeScript.Frontend;

// The names of the repairs the compiler offers: the last part of a repair's id
// (RepairSession.cs), which people type and scripts keep, so a name is never reused.
internal static class RepairNames
{
    public const string SideEffectImport = "side-effect-import";
    public const string RemoveExtends = "remove-extends";
    public const string InsertNew = "insert-new";
    public const string SubstrSlice = "substr-slice";
    public const string CodePoints = "code-points";
    public const string Copy = "copy";
    public const string Let = "let";
    public const string StrictEquality = "strict-equality";
    public const string Truthy = "truthy";
    public const string Presence = "presence";
    public const string Nullish = "nullish";
    public const string Annotate = "annotate";
}
