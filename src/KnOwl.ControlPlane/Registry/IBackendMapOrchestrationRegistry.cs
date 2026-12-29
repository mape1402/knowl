using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers the explicit identity and owner of an orchestration version.</summary>
public interface IBackendMapOrchestrationRegistry
{
    Task<BackendMapNode> Register(string key, string versionNumber, string ownerTeam, CancellationToken cancellationToken = default);
}
