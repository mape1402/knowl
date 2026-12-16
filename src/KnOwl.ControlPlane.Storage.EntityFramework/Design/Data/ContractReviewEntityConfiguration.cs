using KnOwl.ControlPlane.Design.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;

/// <summary>Maps durable review snapshots without a cascading dependency on mutable source metadata.</summary>
public sealed class ContractReviewEntityConfiguration : IEntityTypeConfiguration<ContractReview>
{
    public void Configure(EntityTypeBuilder<ContractReview> entity)
    {
        entity.ToTable("ContractReviews");
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.Kind, x.VersionId, x.RequestedAtUtc });
        entity.HasIndex(x => new { x.Application, x.Decision, x.RequestedAtUtc });
        entity.Property(x => x.Revision).IsConcurrencyToken();
        entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.Operation).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.SourceStatus).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.TargetStatus).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.Decision).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.Application).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.ContractKey).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
        entity.Property(x => x.VersionNumber).HasMaxLength(13).IsRequired();
        entity.Property(x => x.ContentHash).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Fingerprint).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Provenance).HasMaxLength(100).IsRequired();
        entity.Property(x => x.RequestedBy).HasMaxLength(256).IsRequired();
        entity.Property(x => x.DecidedBy).HasMaxLength(256);
        entity.Property(x => x.ClosedBy).HasMaxLength(256);
        entity.Property(x => x.DecisionReason).HasMaxLength(2000);
        entity.Property(x => x.AbortReason).HasMaxLength(2000);
        entity.Property(x => x.ApplicationNote).HasMaxLength(2000);
    }
}
