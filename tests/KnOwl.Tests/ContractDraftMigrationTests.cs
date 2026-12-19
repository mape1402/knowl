using KnOwl.ControlPlaneHost.Sample.Configuration;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Tests;

/// <summary>Prevents SQL sample startup from diverging from the draft-capable storage model.</summary>
public sealed class ContractDraftMigrationTests
{
    [Fact]
    public void SampleMigrationSnapshotMatchesCurrentStorageModel()
    {
        using var context = new KnOwlDbContextFactory().CreateDbContext([]);
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
