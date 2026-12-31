using KnOwl.Contracts.Auditing;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Auditing.Storage;

/// <summary>Applies the same identifier-only model to each host-owned persistence partition.</summary>
internal static class KnOwlAuditModelExtensions
{
    /// <summary>Uses a distinct table per context while retaining evidence after product resources are deleted.</summary>
    internal static void ConfigureKnOwlAudit(this ModelBuilder builder, string table)
    {
        builder.Entity<KnOwlOperationAuditEntry>(entity =>
        {
            entity.ToTable(table, "knowl_audit");
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Id).ValueGeneratedNever();
            entity.Property(entry => entry.ActorId).HasMaxLength(128).IsRequired();
            entity.Property(entry => entry.Action).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.ResourceType).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.ResourceId).HasMaxLength(128).IsRequired();
            entity.Property(entry => entry.ResourceKey).HasMaxLength(192);
            entity.Property(entry => entry.ViewPermission).HasMaxLength(128).IsRequired();
            entity.Property(entry => entry.VersionId).HasMaxLength(128);
            entity.Property(entry => entry.ArtifactId).HasMaxLength(128);
            entity.Property(entry => entry.Result).HasMaxLength(16).IsRequired();
            entity.Property(entry => entry.OccurredAtUtc)
                .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
            entity.HasIndex(entry => entry.OccurredAtUtc);
            entity.HasIndex(entry => new { entry.ResourceKey, entry.OccurredAtUtc });
            entity.HasIndex(entry => entry.CorrelationId);
        });
    }
}
