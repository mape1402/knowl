using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.Contracts.Distribution;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.ReviewProviderChecks;

/// <summary>Retains clearly labelled presentation fixtures without executing delivery or changing existing records.</summary>
public sealed class VisualQualificationFixtures(IServiceScopeFactory scopes)
{
    /// <summary>Creates an idempotent release with one disabled pull target in the selected shared test database.</summary>
    public async Task Create(string provider)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        const string name = "EC102 Athena visual qualification";
        var existing = await db.ContractReleases.AsNoTracking().FirstOrDefaultAsync(x => x.Name == name);
        if (existing is not null) { Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { Provider = provider, ReleaseId = existing.Id, Reused = true })); return; }
        var artifact = await db.ContractArtifacts.AsNoTracking().FirstAsync(x => x.ContractKey.StartsWith("ec61-"));
        var node = new RuntimeNode { Name = "EC102 visual fixture (disabled)", Code = "ec102-visual-only", IsEnabled = false,
            DistributionMode = DistributionMode.Pull, Description = "Presentation qualification only. No delivery is executed; this node must remain disabled." };
        var release = new ContractRelease { Name = name, Description = "Presentation fixture only; no distribution or activation is executed." };
        var item = new ContractReleaseItem { ReleaseId = release.Id, ArtifactId = artifact.Id };
        var target = new ContractReleaseTarget { ReleaseId = release.Id, ReleaseItemId = item.Id, ArtifactId = artifact.Id, RuntimeNodeId = node.Id };
        db.RuntimeNodes.Add(node); db.ContractReleases.Add(release); db.ContractReleaseItems.Add(item); db.ContractReleaseTargets.Add(target);
        await db.SaveChangesAsync();
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { Provider = provider, ReleaseId = release.Id, RuntimeNodeId = node.Id, ArtifactId = artifact.Id }));
    }
}
