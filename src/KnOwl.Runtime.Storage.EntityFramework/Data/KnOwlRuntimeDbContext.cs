using KnOwl.Contracts.Auditing;
using KnOwl.Auditing.Storage;
using KnOwl.Runtime.Storage.EntityFramework.Auditing;
using Microsoft.Extensions.DependencyInjection;
using KnOwl.Contracts.Distribution;
using KnOwl.Contracts.Security;
using KnOwl.Runtime.Core;
using KnOwl.Runtime.Distribution;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Runtime.Storage.EntityFramework.Data;

/// <summary>
/// EF Core database context for KnOwl Runtime metadata storage.
/// </summary>
public sealed class KnOwlRuntimeDbContext : DbContext
{
    private readonly KnOwlAuditContext _auditContext;

    /// <summary>Retains the options-only constructor for explicit system/background hosts.</summary>
    public KnOwlRuntimeDbContext(DbContextOptions<KnOwlRuntimeDbContext> options)
        : this(options, new KnOwlAuditContext()) { }

    /// <summary>Uses the host-scoped trusted actor and correlation for persisted operations.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlRuntimeDbContext(DbContextOptions<KnOwlRuntimeDbContext> options, KnOwlAuditContext? auditContext = null)
        : base(options)
    {
        _auditContext = auditContext ?? new KnOwlAuditContext();
        DisableAutoTransactionsForMongo();
    }

    /// <summary>Retained identifier-only operation evidence for this storage partition.</summary>
    public DbSet<KnOwlOperationAuditEntry> RuntimeOperationAudits => Set<KnOwlOperationAuditEntry>();

    /// <summary>
    /// Contract artifacts deployed to this runtime node.
    /// </summary>
    public DbSet<RuntimeContractArtifact> RuntimeContractArtifacts => Set<RuntimeContractArtifact>();

    /// <summary>
    /// Control Plane nodes trusted by this runtime node.
    /// </summary>
    public DbSet<RuntimeDesignNode> RuntimeDesignNodes => Set<RuntimeDesignNode>();

    /// <summary>Commits successful operation evidence with its business changes.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ChangeTracker.DetectChanges();
        var persistence = new KnOwlAuditPersistence(this);
        persistence.Validate();
        var generated = new KnOwlRuntimeAuditMapper(this, _auditContext).Capture();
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
        var generated = new KnOwlRuntimeAuditMapper(this, _auditContext).Capture();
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

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureKnOwlAudit(nameof(RuntimeOperationAudits));
        modelBuilder.Entity<RuntimeContractArtifact>(entity =>
        {
            entity.ToTable("RuntimeContractArtifacts");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.ArtifactType, x.ContractKey, x.VersionNumber }).IsUnique();
            entity.HasIndex(x => x.SourceReleaseId);
            entity.HasIndex(x => new { x.ArtifactType, x.ContractKey, x.DeployedAtUtc });
            entity.Property(x => x.ArtifactType)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ContractKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(13).IsRequired();
            entity.Property(x => x.PayloadSchemaJson).IsRequired();
            entity.Property(x => x.ContentHash).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<RuntimeDesignNode>(entity =>
        {
            entity.ToTable("RuntimeDesignNodes");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Key).IsUnique();
            entity.HasIndex(x => x.InboundClientId);
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.EndpointBaseUri).HasMaxLength(500);
            entity.Property(x => x.RemoteRuntimeNodeId).HasMaxLength(100);
            entity.Property(x => x.DistributionMode)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(x => x.InboundClientId).HasMaxLength(200).IsRequired();
            entity.Property(x => x.InboundKeyId).HasMaxLength(200).IsRequired();
            entity.Property(x => x.InboundSecretHash).HasMaxLength(500).IsRequired();
            entity.Property(x => x.InboundAllowedScopes).HasMaxLength(500).IsRequired();
            entity.Property(x => x.InboundCredentialStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .HasDefaultValue(ConnectionCredentialStatus.Missing)
                .IsRequired();
            entity.Property(x => x.InboundLastFailureReason).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.OutboundClientId).HasMaxLength(200).IsRequired();
            entity.Property(x => x.OutboundKeyId).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ProtectedOutboundSecret).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.OutboundRequestedScopes).HasMaxLength(500).IsRequired();
            entity.Property(x => x.OutboundCredentialStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .HasDefaultValue(ConnectionCredentialStatus.Missing)
                .IsRequired();
            entity.Property(x => x.Description).HasMaxLength(2000);
            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .HasDefaultValue(RuntimeDesignNodeStatus.Pending)
                .IsRequired();
            entity.Property(x => x.IsEnabled).HasDefaultValue(false);
        });
    }
}

