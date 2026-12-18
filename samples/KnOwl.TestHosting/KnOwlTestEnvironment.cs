using System.Data.Common;
using Microsoft.Extensions.Configuration;

namespace KnOwl.TestHosting;

/// <summary>Rejects test host storage outside the explicitly selected KnOwl environment.</summary>
public sealed class KnOwlTestEnvironment(IConfiguration configuration)
{
    public void Validate(string connectionName, bool mongo = false, bool? runningInContainer = null)
    {
        var environment = configuration["TestHosting:Environment"];
        if (string.IsNullOrEmpty(environment)) return;
        if (environment is not ("dev" or "qa")) throw new InvalidOperationException("Expected test environment dev or qa.");
        var container = runningInContainer ?? string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);
        if ((environment == "qa") != container) throw new InvalidOperationException("Use dotnet for development and Docker for QA test hosting.");
        var connection = configuration.GetConnectionString(connectionName) ?? throw new InvalidOperationException("Missing test storage connection.");
        if (mongo)
        {
            var uri = new Uri(connection);
            var expectedHost = container ? $"elys-{environment}-mongodb" : "127.0.0.1";
            var expectedPort = container ? 27017 : 27019;
            if (uri.AbsolutePath != "/KnOwl" || configuration["Mongo:DatabaseName"] != "KnOwl" ||
                uri.Host != expectedHost || uri.Port != expectedPort ||
                !uri.Query.Contains($"replicaSet=elys-{environment}-rs", StringComparison.Ordinal) ||
                !uri.Query.Contains("authSource=KnOwl", StringComparison.Ordinal))
                throw new InvalidOperationException("Test Mongo storage must use KnOwl in the selected environment.");
        }
        else
        {
            var values = new DbConnectionStringBuilder { ConnectionString = connection };
            var database = values.TryGetValue("Database", out var name) ? name : values.TryGetValue("Initial Catalog", out name) ? name : null;
            var server = values.TryGetValue("Server", out var host) ? host : values.TryGetValue("Data Source", out host) ? host : null;
            var expectedServer = container ? $"elys-{environment}-sqlserver,1433" : "127.0.0.1,14335";
            if (!Equals(database, "KnOwl") || !Equals(server, expectedServer))
                throw new InvalidOperationException("Test SQL storage must use KnOwl in the selected environment.");
        }
    }
}
