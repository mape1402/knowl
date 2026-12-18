using System.Data.Common;

namespace KnOwl.ReviewProviderChecks;

/// <summary>Limits workstation provider qualification to KnOwl in the selected shared environment.</summary>
public sealed class ProviderCheckStorageGuard
{
    public void Validate(string provider, string connection, string environment)
    {
        if (environment is not ("dev" or "qa")) throw new InvalidOperationException("Select dev or qa.");
        if (provider == "sql")
        {
            var values = new DbConnectionStringBuilder { ConnectionString = connection };
            var port = environment == "dev" ? 14335 : 14336;
            if (!values.TryGetValue("Database", out var database) || !Equals(database, "KnOwl") ||
                !values.TryGetValue("Server", out var server) || !Equals(server, $"127.0.0.1,{port}"))
                throw new InvalidOperationException("Provider checks require KnOwl SQL in the selected environment.");
        }
        else if (provider == "mongo")
        {
            var uri = new Uri(connection);
            var port = environment == "dev" ? 27019 : 27020;
            if (uri.Host != "127.0.0.1" || uri.Port != port || uri.AbsolutePath != "/KnOwl" ||
                !uri.Query.Contains("authSource=KnOwl", StringComparison.Ordinal) ||
                !uri.Query.Contains($"replicaSet=elys-{environment}-rs", StringComparison.Ordinal))
                throw new InvalidOperationException("Provider checks require KnOwl Mongo in the selected environment.");
        }
        else throw new InvalidOperationException("Expected sql or mongo.");
    }
}
