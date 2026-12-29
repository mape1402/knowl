using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers an operation against a known service version.</summary>
public interface IApiOperationRegistryRepository : IApiOperationRegistry
{
    Task<ApiOperationRegistration> RegisterOperation(ApiOperationRegistration operation, CancellationToken cancellationToken = default);
}
