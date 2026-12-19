using System.Text.Json;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Storage.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

/// <summary>Specifies canonical draft identity and captured schema metadata before deployment.</summary>
public sealed class UnnumberedDraftCreationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EventCreationDoesNotReserveRequestedSemanticVersion(bool append)
    {
        using var host = CreateHost(); using var scope = host.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventInteractionService>();
        var parent = new EventDefinition { Key = "draft-event", Name = "Draft event" };
        var draft = new EventVersion { VersionNumber = "9.9.9", PayloadSchemaJson = """{"version":"9.9.9","type":"object","properties":{"id":{"type":"string"}}}""" };
        if (append) { await service.Create(parent); await service.AddVersion(parent.Id, draft); }
        else { parent.Versions.Add(draft); await service.Create(parent); }
        var stored = (await service.GetById(parent.Id, includeVersions: true))!.Versions.Single();
        Assert.Empty(stored.VersionNumber);
        using var json = JsonDocument.Parse(stored.PayloadSchemaJson);
        Assert.Equal("Draft", json.RootElement.GetProperty("version").GetString());
        Assert.Equal("string", json.RootElement.GetProperty("properties").GetProperty("id").GetProperty("type").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommandCreationMarksRequestAndReplyAsDraft(bool append)
    {
        using var host = CreateHost(); using var scope = host.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICommandInteractionService>();
        var parent = new CommandDefinition { Key = "draft-command", Name = "Draft command" };
        var draft = new CommandVersion { VersionNumber = "9.9.9", PayloadSchemaJson = """{"version":"9.9.9","type":"object"}""",
            ReplyPayloadSchemaJson = """{"version":"9.9.9","type":"string"}""" };
        if (append) { await service.Create(parent); await service.AddVersion(parent.Id, draft); }
        else { parent.Versions.Add(draft); await service.Create(parent); }
        var stored = (await service.GetById(parent.Id, includeVersions: true))!.Versions.Single();
        Assert.Empty(stored.VersionNumber);
        using var request = JsonDocument.Parse(stored.PayloadSchemaJson);
        using var reply = JsonDocument.Parse(stored.ReplyPayloadSchemaJson!);
        Assert.Equal("Draft", request.RootElement.GetProperty("version").GetString());
        Assert.Equal("Draft", reply.RootElement.GetProperty("version").GetString());
        Assert.Equal("string", reply.RootElement.GetProperty("type").GetString());
    }

    private static ServiceProvider CreateHost()
    {
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddKnOwlControlPlaneApplication();
        return services.BuildServiceProvider();
    }
}
