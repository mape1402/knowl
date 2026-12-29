using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers the explicit identity and owner of an orchestration version.</summary>
public interface IBackendMapOrchestrationRegistry
{
    Task<BackendMapNode> Register(string key, string versionNumber, string ownerTeam, CancellationToken cancellationToken = default);
    /// <summary>Records a designed call between two registered orchestration versions.</summary>
    Task LinkChild(Guid parentId, Guid childId, CancellationToken cancellationToken = default);
}
