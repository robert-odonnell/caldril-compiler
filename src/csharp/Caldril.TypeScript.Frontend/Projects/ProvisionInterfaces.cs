using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Projects;

internal static class ProvisionInterface
{
    internal const string ShapeSlot = "<>shape";
    internal const string NotAnInterface = "The type of a token is an interface with at least one member and without type parameters (CMP-TOKEN-002(1)).";

    internal static string NotPublished(ModuleTypeIdentity.Nominal identity) =>
        $"'{identity.Module.Value}' declares no provision token for its interface '{identity.Name}', so it publishes no identity that a provider can list. " +
        $"Declare the token in '{identity.Module.Value}' (CMP-TOKEN-002(1)).";
}
