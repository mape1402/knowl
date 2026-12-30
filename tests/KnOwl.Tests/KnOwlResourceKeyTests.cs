using KnOwl.Contracts.Authorization;

namespace KnOwl.Tests;

/// <summary>Protects the persisted ownership-key contract shared by host entry points.</summary>
public sealed class KnOwlResourceKeyTests
{
    /// <summary>Each supported ownership root has a distinct stable namespace and canonical identifier.</summary>
    [Theory]
    [InlineData(KnOwlResourceKind.EventDefinition, "event")]
    [InlineData(KnOwlResourceKind.CommandDefinition, "command")]
    [InlineData(KnOwlResourceKind.SchemaType, "schema-type")]
    [InlineData(KnOwlResourceKind.MetadataField, "metadata-field")]
    [InlineData(KnOwlResourceKind.DocumentationSpace, "documentation-space")]
    public void RootKeyIsStable(KnOwlResourceKind kind, string segment)
    {
        var id = Guid.Parse("AABBCCDD-1111-2222-3333-444455556666");
        Assert.Equal($"knowl/{segment}/aabbccdd111122223333444455556666", new KnOwlResourceKeyFactory().Create(kind, id));
    }

    /// <summary>An unsupported kind cannot silently collide with an existing ownership namespace.</summary>
    [Fact]
    public void UnknownKindIsRejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new KnOwlResourceKeyFactory().Create((KnOwlResourceKind)999, Guid.NewGuid()));

    /// <summary>Both legacy command halves inherit the same command-definition owner as unified command artifacts.</summary>
    [Theory]
    [InlineData(KnOwl.Contracts.Artifacts.ContractArtifactType.Event, "event")]
    [InlineData(KnOwl.Contracts.Artifacts.ContractArtifactType.Command, "command")]
    [InlineData(KnOwl.Contracts.Artifacts.ContractArtifactType.CommandRequest, "command")]
    [InlineData(KnOwl.Contracts.Artifacts.ContractArtifactType.CommandReply, "command")]
    public void ArtifactKeyPreservesLegacyCommandOwnership(KnOwl.Contracts.Artifacts.ContractArtifactType kind, string segment)
    {
        var id = Guid.NewGuid();
        Assert.Equal($"knowl/{segment}/{id:N}", new KnOwlResourceKeyFactory().Create(kind, id));
    }
}
