using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers an operation against a known service version.</summary>
public interface IApiOperationRegistryRepository : IApiOperationRegistry
{
    Task<ApiOperationRegistration> RegisterOperation(ApiOperationRegistration operation, CancellationToken cancellationToken = default);
    /// <summary>Imports one OpenAPI document atomically using explicitly supplied schema bindings.</summary>
    Task<IReadOnlyList<ApiOperationRegistration>> ImportOpenApi(Guid serviceId, string document,
        IReadOnlyDictionary<string, ApiOperationContract> contractBindings, CancellationToken cancellationToken = default);
}
