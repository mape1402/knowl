using Microsoft.Extensions.Configuration;

namespace KnOwl.TestHosting;

/// <summary>Provides nonsensitive deployment identity for test host readiness verification.</summary>
public sealed class KnOwlTestHostIdentity(IConfiguration configuration)
{
    public string Environment { get; } = configuration["TestHosting:Environment"] ?? "unmanaged";
    public string Database { get; } = "KnOwl";
    public string Candidate { get; } = configuration["TestHosting:Candidate"] ?? "development";
    public string SourceCommit { get; } = configuration["TestHosting:SourceCommit"] ?? "working-tree";
    public string Role { get; } = configuration["TestHosting:Role"] ?? "sample";
}
