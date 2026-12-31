using KnOwl.Contracts.Auditing;
using KnOwl.Auditing.Storage;
using KnOwl.Documentation.Storage.EntityFramework.Auditing;
using Microsoft.Extensions.DependencyInjection;
using KnOwl.Documentation;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Documentation.Storage.EntityFramework.Data;

/// <summary>
/// EF Core context for KnOwl documentation metadata and database-backed content.
/// </summary>
public sealed class KnOwlDocumentationDbContext : DbContext
{
    private readonly KnOwlAuditContext _auditContext;

    /// <summary>Retains the options-only constructor for explicit system/background hosts.</summary>
    public KnOwlDocumentationDbContext(DbContextOptions<KnOwlDocumentationDbContext> options)
        : this(options, new KnOwlAuditContext()) { }

    /// <summary>Uses the host-scoped trusted actor and correlation for persisted operations.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlDocumentationDbContext(DbContextOptions<KnOwlDocumentationDbContext> options, KnOwlAuditContext? auditContext = null)
        : base(options)
    {
        _auditContext = auditContext ?? new KnOwlAuditContext();
        DisableAutoTransactionsForMongo();
    }

    /// <summary>Retained identifier-only operation evidence for this storage partition.</summary>
    public DbSet<KnOwlOperationAuditEntry> DocumentationOperationAudits => Set<KnOwlOperationAuditEntry>();

    public DbSet<DocumentationSpace> Spaces => Set<DocumentationSpace>();
    public DbSet<DocumentationTopic> Topics => Set<DocumentationTopic>();
    public DbSet<DocumentationPage> Pages => Set<DocumentationPage>();
    public DbSet<DocumentationPageVersion> PageVersions => Set<DocumentationPageVersion>();
    public DbSet<DocumentationAsset> Assets => Set<DocumentationAsset>();
    public DbSet<DocumentationContentBlob> ContentBlobs => Set<DocumentationContentBlob>();

    /// <summary>Commits successful operation evidence with its business changes.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ChangeTracker.DetectChanges();
        var persistence = new KnOwlAuditPersistence(this);
        persistence.Validate();
        var generated = new KnOwlDocumentationAuditMapper(this, _auditContext).Capture();
        AddRange(generated);
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        catch { persistence.Discard(generated); throw; }
    }

    /// <summary>Commits successful operation evidence with its business changes.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var persistence = new KnOwlAuditPersistence(this);
        persistence.Validate();
        var generated = new KnOwlDocumentationAuditMapper(this, _auditContext).Capture();
        AddRange(generated);
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
        catch { persistence.Discard(generated); throw; }
    }
    private void DisableAutoTransactionsForMongo()
    {
        if (Database.ProviderName?.Contains("MongoDB", StringComparison.OrdinalIgnoreCase) == true)
        {
            Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureKnOwlAudit(nameof(DocumentationOperationAudits));
        modelBuilder.HasDefaultSchema("documentation");

        modelBuilder.Entity<DocumentationSpace>(entity =>
        {
            entity.ToTable("Spaces");
            entity.HasIndex(x => x.Key).IsUnique();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasMany(x => x.Topics).WithOne(x => x.Space).HasForeignKey(x => x.SpaceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentationTopic>(entity =>
        {
            entity.ToTable("Topics");
            entity.HasIndex(x => new { x.SpaceId, x.Key }).IsUnique();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasMany(x => x.Pages).WithOne(x => x.Topic).HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentationPage>(entity =>
        {
            entity.ToTable("Pages");
            entity.HasIndex(x => new { x.TopicId, x.Key }).IsUnique();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasMany(x => x.Versions).WithOne(x => x.Page).HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentationPageVersion>(entity =>
        {
            entity.ToTable("PageVersions");
            entity.HasIndex(x => new { x.PageId, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(50).HasDefaultValue(DocPageVersionStatus.Draft);
            entity.HasMany(x => x.Assets).WithOne(x => x.PageVersion).HasForeignKey(x => x.PageVersionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentationAsset>(entity =>
        {
            entity.ToTable("Assets");
            entity.HasIndex(x => new { x.PageVersionId, x.LogicalPath }).IsUnique();
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(50);
            entity.Property(x => x.IsDownloadable).HasDefaultValue(true);
        });

        modelBuilder.Entity<DocumentationContentBlob>(entity =>
        {
            entity.ToTable("ContentBlobs");
            entity.HasKey(x => x.StorageKey);
            entity.Property(x => x.StorageKey)
                .HasMaxLength(500)
                .HasAnnotation("Mongo:ElementName", "_id");
            entity.Property(x => x.Content).IsRequired();
        });
    }
}
