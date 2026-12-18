using KnOwl.TestHosting;
using Microsoft.Extensions.Configuration;

namespace KnOwl.Tests;

/// <summary>Verifies test host isolation before any database initialization can run.</summary>
public sealed class KnOwlTestEnvironmentTests
{
    [Fact]
    public void DevelopmentRejectsAthena()
    {
        var guard = Create("dev", "Server=127.0.0.1,14335;Database=Athena");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: false));
    }

    [Fact]
    public void DevelopmentRejectsQaSqlServer()
    {
        var guard = Create("dev", "Server=127.0.0.1,14336;Database=KnOwl");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: false));
    }

    [Fact]
    public void QaRequiresDocker()
    {
        var guard = Create("qa", "Server=elys-qa-sqlserver,1433;Database=KnOwl");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: false));
    }

    [Fact]
    public void QaAcceptsOwnSqlService()
    {
        Create("qa", "Server=elys-qa-sqlserver,1433;Database=KnOwl").Validate("KnOwlDb", runningInContainer: true);
    }

    [Fact]
    public void DevelopmentAcceptsOwnMongoReplicaSet()
    {
        Create("dev", "mongodb://127.0.0.1:27019/KnOwl?authSource=KnOwl&replicaSet=elys-dev-rs")
            .Validate("KnOwlDb", mongo: true, runningInContainer: false);
    }

    [Fact]
    public void DevelopmentRejectsQaMongoReplicaSet()
    {
        var guard = Create("dev", "mongodb://127.0.0.1:27019/KnOwl?authSource=KnOwl&replicaSet=elys-qa-rs");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", mongo: true, runningInContainer: false));
    }

    private KnOwlTestEnvironment Create(string environment, string connection) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TestHosting:Environment"] = environment,
            ["ConnectionStrings:KnOwlDb"] = connection,
            ["Mongo:DatabaseName"] = "KnOwl"
        }).Build());
}
