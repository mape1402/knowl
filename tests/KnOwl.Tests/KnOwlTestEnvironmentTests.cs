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

    /// <summary>Requires container hosting for the human acceptance environment.</summary>
    [Fact]
    public void UatRequiresDocker()
    {
        var guard = Create("uat", "Server=elys-uat-sqlserver,1433;Database=KnOwl");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: false));
    }

    /// <summary>Accepts the isolated UAT SQL service.</summary>
    [Fact]
    public void UatAcceptsOwnSqlService()
    {
        Create("uat", "Server=elys-uat-sqlserver,1433;Database=KnOwl").Validate("KnOwlDb", runningInContainer: true);
    }

    /// <summary>Rejects QA SQL storage from a UAT host.</summary>
    [Fact]
    public void UatRejectsQaSqlService()
    {
        var guard = Create("uat", "Server=elys-qa-sqlserver,1433;Database=KnOwl");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: true));
    }

    /// <summary>Keeps QA hosts from selecting UAT storage.</summary>
    [Fact]
    public void QaRejectsUatSqlService()
    {
        var guard = Create("qa", "Server=elys-uat-sqlserver,1433;Database=KnOwl");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", runningInContainer: true));
    }

    /// <summary>Accepts the isolated authenticated UAT Mongo replica set.</summary>
    [Fact]
    public void UatAcceptsOwnMongoReplicaSet()
    {
        Create("uat", "mongodb://elys-uat-mongodb:27017/KnOwl?authSource=KnOwl&replicaSet=elys-uat-rs")
            .Validate("KnOwlDb", mongo: true, runningInContainer: true);
    }

    /// <summary>Rejects another environment's Mongo replica-set identity.</summary>
    [Fact]
    public void UatRejectsQaMongoReplicaSet()
    {
        var guard = Create("uat", "mongodb://elys-uat-mongodb:27017/KnOwl?authSource=KnOwl&replicaSet=elys-qa-rs");
        Assert.Throws<InvalidOperationException>(() => guard.Validate("KnOwlDb", mongo: true, runningInContainer: true));
    }

    private KnOwlTestEnvironment Create(string environment, string connection) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TestHosting:Environment"] = environment,
            ["ConnectionStrings:KnOwlDb"] = connection,
            ["Mongo:DatabaseName"] = "KnOwl"
        }).Build());
}
