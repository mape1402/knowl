using KnOwl.Documentation.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KnOwl.ControlPlaneHost.Sample.Configuration;

/// <summary>Scaffolds documentation migrations from the sample model without starting a host or opening a database connection.</summary>
public sealed class KnOwlDocumentationDbContextFactory : IDesignTimeDbContextFactory<KnOwlDocumentationDbContext>
{
    /// <inheritdoc />
    public KnOwlDocumentationDbContext CreateDbContext(string[] args)
    {
        const string sampleConnectionString = "Server=(localdb)\\mssqllocaldb;Database=KnOwlControlPlaneSample;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<KnOwlDocumentationDbContext>().UseSqlServer(sampleConnectionString,
            sql => sql.MigrationsAssembly(typeof(Program).Assembly.GetName().Name)).Options;
        return new KnOwlDocumentationDbContext(options);
    }
}
