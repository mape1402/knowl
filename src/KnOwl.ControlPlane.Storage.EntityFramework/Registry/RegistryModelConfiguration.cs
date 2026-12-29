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

        modelBuilder.Entity<BackendMapOrchestrationVersion>(entity =>
        {
            entity.ToTable("BackendMapOrchestrationVersions");
            entity.HasIndex(x => new { x.Key, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.OwnerTeam).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<BackendMapOrchestrationCall>(entity =>
        {
            entity.ToTable("BackendMapOrchestrationCalls");
            entity.HasIndex(x => new { x.ParentId, x.ChildId }).IsUnique();
            entity.HasOne<BackendMapOrchestrationVersion>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<BackendMapOrchestrationVersion>().WithMany().HasForeignKey(x => x.ChildId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CapabilityVersion>(entity =>
        {
            entity.ToTable("CapabilityVersions");
            entity.HasIndex(x => new { x.Key, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.OwnerTeam).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Maturity).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<CapabilityProvider>(entity =>
        {
            entity.ToTable("CapabilityProviders");
            entity.HasIndex(x => new { x.CapabilityId, x.ServiceId }).IsUnique();
            entity.HasOne<CapabilityVersion>().WithMany().HasForeignKey(x => x.CapabilityId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ContractFlowParticipant>(entity =>
        {
            entity.ToTable("ContractFlowParticipants", table =>
            {
                table.HasCheckConstraint("CK_ContractFlowParticipants_Contract", "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR ([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)");
                table.HasCheckConstraint("CK_ContractFlowParticipants_Participant", "([Role] IN ('Producer', 'ServiceConsumer') AND [ServiceId] IS NOT NULL AND [OrchestrationKey] IS NULL AND [OrchestrationVersion] IS NULL) OR ([Role] = 'OrchestrationConsumer' AND [ServiceId] IS NULL AND [OrchestrationKey] IS NOT NULL AND [OrchestrationVersion] IS NOT NULL)");
            });
            entity.Property(x => x.ContractType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(32).IsRequired();
            entity.Property(x => x.OrchestrationKey).HasMaxLength(100);
            entity.Property(x => x.OrchestrationVersion).HasMaxLength(64);
            entity.HasIndex(x => new { x.ContractType, x.ContractVersionId }).IsUnique().HasFilter("[Role] = 'Producer'");
            entity.HasIndex(x => new { x.ContractType, x.ContractVersionId, x.ServiceId }).IsUnique().HasFilter("[Role] = 'ServiceConsumer'");
            entity.HasIndex(x => new { x.ContractType, x.ContractVersionId, x.OrchestrationKey, x.OrchestrationVersion }).IsUnique().HasFilter("[Role] = 'OrchestrationConsumer'");
            entity.HasOne<EventVersion>().WithMany().HasForeignKey(x => x.EventVersionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CommandVersion>().WithMany().HasForeignKey(x => x.CommandVersionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApiOperationVersion>(entity =>
        {
            entity.ToTable("ApiOperationVersions", table => table.HasCheckConstraint(
                "CK_ApiOperationVersions_Transport",
                "([Transport] = 'http' AND [HttpMethod] IS NOT NULL AND [HttpPath] IS NOT NULL AND [Rpc] IS NULL) OR ([Transport] = 'grpc' AND [HttpMethod] IS NULL AND [HttpPath] IS NULL AND [Rpc] IS NOT NULL)"));
            entity.HasIndex(x => new { x.ServiceId, x.Key, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Transport).HasMaxLength(16).IsRequired();
            entity.Property(x => x.HttpMethod).HasMaxLength(16);
            entity.Property(x => x.HttpPath).HasMaxLength(1000);
            entity.Property(x => x.Rpc).HasMaxLength(300);
            entity.Property(x => x.AuthenticationRequirementsJson).IsRequired();
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MessagingEndpointVersion>(entity =>
        {
            entity.ToTable("MessagingEndpointVersions", table =>
            {
                table.HasCheckConstraint("CK_MessagingEndpointVersions_Contract", "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR ([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)");
                table.HasCheckConstraint("CK_MessagingEndpointVersions_Role", "[Role] IN ('producer', 'consumer')");
                table.HasCheckConstraint("CK_MessagingEndpointVersions_ChannelKind", "[ChannelKind] IN ('topic', 'queue')");
            });
            entity.HasIndex(x => new { x.ServiceId, x.Key, x.VersionNumber }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(100).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(16).IsRequired();
            entity.Property(x => x.ChannelKind).HasMaxLength(16).IsRequired();
            entity.Property(x => x.ChannelName).HasMaxLength(300).IsRequired();
            entity.Property(x => x.ContractType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.ContractKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ContractVersion).HasMaxLength(13).IsRequired();
            entity.Property(x => x.DeliverySemantics).HasMaxLength(100).IsRequired();
            entity.HasOne<ServiceVersion>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventVersion>().WithMany().HasForeignKey(x => x.EventVersionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CommandVersion>().WithMany().HasForeignKey(x => x.CommandVersionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BackendMapDocumentationLink>(entity =>
        {
            entity.ToTable("BackendMapDocumentationLinks");
            entity.HasIndex(x => new { x.NodeKind, x.NodeId }).IsUnique();
            entity.Property(x => x.NodeKind).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.SpaceKey).HasMaxLength(120).IsRequired();
            entity.Property(x => x.TopicKey).HasMaxLength(120).IsRequired();
            entity.Property(x => x.PageKey).HasMaxLength(120).IsRequired();
            entity.Property(x => x.VersionNumber).HasMaxLength(50).IsRequired();
        });

        modelBuilder.Entity<InventoryDeprecation>(entity =>
        {
            entity.ToTable("InventoryDeprecations");
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => new { x.Kind, x.VersionId }).IsUnique();
        });
        modelBuilder.Entity<InventoryDependency>(entity =>
        {
            entity.ToTable("InventoryDependencies");
            entity.Property(x => x.DependentKind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.TargetKind).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => new { x.DependentKind, x.DependentId, x.TargetKind, x.TargetId }).IsUnique();
        });
    }
}
