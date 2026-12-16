using System.Security.Cryptography;
using System.Text;
using KnOwl.Contracts.Artifacts;

namespace KnOwl.ControlPlane.Application.Distribution.Artifacts;

/// <summary>Preserves the published artifact identity hash independently of review metadata.</summary>
public sealed class ContractArtifactFingerprint
{
    public string Compute(ContractArtifact artifact)
    {
        var canonical = string.Join('\n', artifact.ArtifactType, artifact.DefinitionId, artifact.VersionId,
            artifact.ContractKey.Trim(), artifact.VersionNumber.Trim(), artifact.PayloadSchemaJson.Trim());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
