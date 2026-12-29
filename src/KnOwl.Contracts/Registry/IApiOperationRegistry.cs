namespace KnOwl.Contracts.Registry;

/// <summary>Provides exact-version API operation inventory for a registered service.</summary>
public interface IApiOperationRegistry
{
    Task<ApiOperationRegistration?> GetOperation(Guid serviceId, string operationKey, string versionNumber, CancellationToken cancellationToken = default);
    /// <summary>Lists operations of an exact service version, or null if it is not registered.</summary>
    Task<IReadOnlyList<ApiOperationRegistration>?> ListOperations(Guid serviceId, CancellationToken cancellationToken = default);
}

/// <summary>A contract identity is explicit about its type, key and version.</summary>
public sealed record ApiOperationContract(string Type, string Key, string VersionNumber);

/// <summary>An HTTP or gRPC operation owned by a specific service version.</summary>
public sealed record ApiOperationRegistration(
    Guid Id, Guid ServiceId, string Key, string VersionNumber, string Transport,
    string? HttpMethod, string? HttpPath, string? Rpc,
    ApiOperationContract? RequestContract, ApiOperationContract? ResponseContract,
    IReadOnlyList<string> AuthenticationRequirements);
