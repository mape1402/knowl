using System.Text.Json;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class ApiOperationRegistryRepository(KnOwlDbContext db) : IApiOperationRegistryRepository
{
    public async Task<ApiOperationRegistration> RegisterOperation(ApiOperationRegistration operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Validate(operation);
        if (!await db.Set<ServiceVersion>().AnyAsync(x => x.Id == operation.ServiceId, cancellationToken))
            throw new InvalidOperationException("The owning service version does not exist.");
        if (await db.Set<ApiOperationVersion>().AnyAsync(x => x.ServiceId == operation.ServiceId && x.Key == operation.Key && x.VersionNumber == operation.VersionNumber, cancellationToken))
            throw new InvalidOperationException("This service operation version is already registered.");
        var entity = new ApiOperationVersion
        {
            ServiceId = operation.ServiceId, Key = operation.Key, VersionNumber = operation.VersionNumber,
            Transport = operation.Transport, HttpMethod = operation.HttpMethod, HttpPath = operation.HttpPath, Rpc = operation.Rpc,
            RequestContractJson = operation.RequestContract is null ? null : JsonSerializer.Serialize(operation.RequestContract),
            ResponseContractJson = operation.ResponseContract is null ? null : JsonSerializer.Serialize(operation.ResponseContract),
            AuthenticationRequirementsJson = JsonSerializer.Serialize(operation.AuthenticationRequirements)
        };
        db.Add(entity);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This service operation version is already registered.", error); }
        return ToRegistration(entity);
    }

    public async Task<ApiOperationRegistration?> GetOperation(Guid serviceId, string operationKey, string versionNumber, CancellationToken cancellationToken = default)
    {
        if (serviceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.", nameof(serviceId));
        RequireText(operationKey, 100, nameof(operationKey));
        RequireText(versionNumber, 64, nameof(versionNumber));
        var entity = await db.Set<ApiOperationVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.ServiceId == serviceId && x.Key == operationKey && x.VersionNumber == versionNumber, cancellationToken);
        return entity is not null && entity.Key == operationKey && entity.VersionNumber == versionNumber ? ToRegistration(entity) : null;
    }

    private static ApiOperationRegistration ToRegistration(ApiOperationVersion entity)
        => new(entity.Id, entity.ServiceId, entity.Key, entity.VersionNumber, entity.Transport, entity.HttpMethod, entity.HttpPath, entity.Rpc,
            entity.RequestContractJson is null ? null : JsonSerializer.Deserialize<ApiOperationContract>(entity.RequestContractJson),
            entity.ResponseContractJson is null ? null : JsonSerializer.Deserialize<ApiOperationContract>(entity.ResponseContractJson),
            JsonSerializer.Deserialize<string[]>(entity.AuthenticationRequirementsJson) ?? throw new InvalidOperationException("Operation authentication is missing."));

    private static void Validate(ApiOperationRegistration operation)
    {
        if (operation.ServiceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.");
        RequireText(operation.Key, 100, nameof(operation.Key));
        RequireText(operation.VersionNumber, 64, nameof(operation.VersionNumber));
        if (operation.Transport == "http")
        {
            RequireText(operation.HttpMethod, 16, nameof(operation.HttpMethod));
            RequireText(operation.HttpPath, 1000, nameof(operation.HttpPath));
            if (!operation.HttpPath!.StartsWith('/') || operation.Rpc is not null) throw new ArgumentException("An HTTP operation needs a path and no RPC.");
        }
        else if (operation.Transport == "grpc")
        {
            RequireText(operation.Rpc, 300, nameof(operation.Rpc));
            if (operation.HttpMethod is not null || operation.HttpPath is not null) throw new ArgumentException("A gRPC operation needs an RPC and no HTTP method or path.");
        }
        else throw new ArgumentException("Transport must be http or grpc.");
        ArgumentNullException.ThrowIfNull(operation.AuthenticationRequirements);
        foreach (var auth in operation.AuthenticationRequirements) RequireText(auth, 300, nameof(operation.AuthenticationRequirements));
        ValidateContract(operation.RequestContract);
        ValidateContract(operation.ResponseContract);
    }

    private static void ValidateContract(ApiOperationContract? contract)
    {
        if (contract is null) return;
        RequireText(contract.Type, 32, nameof(contract.Type));
        RequireText(contract.Key, 100, nameof(contract.Key));
        RequireText(contract.VersionNumber, 64, nameof(contract.VersionNumber));
    }

    private static void RequireText(string? value, int maximum, string parameter)
    {
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Length > maximum)
            throw new ArgumentException($"Specify a non-blank value without surrounding spaces of at most {maximum} characters.", parameter);
    }
}
