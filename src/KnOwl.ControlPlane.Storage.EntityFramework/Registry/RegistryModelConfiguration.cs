using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal static class RegistryModelConfiguration
{
    internal static void ConfigureRegistry(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoundedContextVersion>(entity =>
        {
            entity.ToTable("BoundedContextVersions");
            entity.HasIndex(x => new { x.Key, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.OwnerTeam).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Lifecycle).HasConversion<string>().HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<ServiceVersion>(entity =>
        {
            entity.ToTable("ServiceVersions");
            entity.HasIndex(x => new { x.BoundedContextId, x.Key, x.VersionNumber }).IsUnique();
            entity.HasAlternateKey(x => new { x.Id, x.BoundedContextId });
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.OwnerTeam).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Lifecycle).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne<BoundedContextVersion>().WithMany().HasForeignKey(x => x.BoundedContextId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceEnvironment>(entity =>
        {
            entity.ToTable("ServiceEnvironments");
            entity.HasIndex(x => new { x.ServiceId, x.EnvironmentId }).IsUnique();
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<RuntimeEnvironment>().WithMany().HasForeignKey(x => x.EnvironmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ContractOwnerAssignment>(entity =>
        {
            entity.ToTable("ContractOwnerAssignments", table => table.HasCheckConstraint(
                "CK_ContractOwnerAssignments_OneContractVersion",
                "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL " +
                "AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR " +
                "([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL " +
                "AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)"));
            entity.HasIndex(x => new { x.ContractType, x.ContractVersionId }).IsUnique();
            entity.Property(x => x.ContractType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne<EventVersion>().WithMany().HasForeignKey(x => x.EventVersionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CommandVersion>().WithMany().HasForeignKey(x => x.CommandVersionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<BoundedContextVersion>().WithMany().HasForeignKey(x => x.BoundedContextId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => new { x.ServiceId, x.BoundedContextId })
                .HasPrincipalKey(x => new { x.Id, x.BoundedContextId }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
