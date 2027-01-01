namespace Caldril.Modules;

// Checked source declarations, resolved to wire indices only after the emitter has built
// the token references and nominal conformance witnesses (RMOD-PROVISIONS-001).
public sealed record ProvisionDeclaration(TokenDefinition Token, ModuleTypeIdentity.Nominal Class)
{
    public const string ConstructorName = "<>provide";
    public const string AdapterNamePrefix = "<>provide:";

    public ProvisionRow? FindRow(ModuleImage image)
    {
        var tokenIndex = 0u;
        foreach (var token in image.Tokens.Values)
        {
            if (token.Identity == Token.Identity)
                return Witness(tokenIndex);
            tokenIndex++;
        }
        foreach (var token in image.Imports.OfType<ModuleImport.Token>())
        {
            if (token.TargetIdentity == Token.Identity)
                return Witness(tokenIndex);
            tokenIndex++;
        }
        return null;

        ProvisionRow? Witness(uint reference)
        {
            ProvisionRow? fallback = null;
            for (var index = 0; index < image.InterfaceConformances.Length; index++)
            {
                var witness = image.InterfaceConformances[index];
                if (ModuleTypeIdentityComparer.Instance.Equals(image.Types[witness.Class], Class) &&
                    ModuleTypeIdentityComparer.Instance.Equals(image.Types[witness.Interface], Token.ServiceType.Identity) &&
                    image.Functions[(int)witness.Constructor.Value].Signature.Parameters.IsEmpty)
                {
                    var row = new ProvisionRow(reference, (uint)index);
                    if (image.Functions[(int)witness.Constructor.Value].Identity.Name == ConstructorName)
                        return row;
                    fallback ??= row;
                }
            }
            return fallback;
        }
    }
}
