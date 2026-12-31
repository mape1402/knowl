using System.Reflection;
using KnOwl.Contracts.Authorization;
using KnOwl.WolfAuth;
using Microsoft.Extensions.Logging.Abstractions;
using WolfAuth;
using WolfAuth.AspNetCore;

namespace KnOwl.Tests;

/// <summary>Consumes real WolfAuth governance and evaluation for KnOwl roots without copying administration into KnOwl.</summary>
public sealed class KnOwlOwnershipGovernanceTests
{
    /// <summary>Explicit owner registration, transfer and team membership changes alter KnOwl visibility and retain actor-bound audit.</summary>
    [Theory]
    [InlineData(KnOwlResourceKind.EventDefinition, "knowl.events.read")]
    [InlineData(KnOwlResourceKind.CommandDefinition, "knowl.commands.read")]
    [InlineData(KnOwlResourceKind.SchemaType, "knowl.schema-types.read")]
    [InlineData(KnOwlResourceKind.MetadataField, "knowl.metadata.read")]
    [InlineData(KnOwlResourceKind.DocumentationSpace, "knowl.documentation.read")]
    public async Task ExistingGovernanceControlsKnOwlOwnership(KnOwlResourceKind kind, string permission)
    {
        var owner = Subject("owner"); var recipient = Subject("recipient"); var admin = Subject("admin");
        var subjects = new[] { owner, recipient, admin }.Select(subject => new WolfAuthStoredSubject { Subject = subject }).ToArray();
        var assignments = new List<WolfAuthAssignment>();
        foreach (var subject in new[] { owner, recipient, admin }) assignments.Add(new()
        {
            AssignmentId = "role-" + subject.SubjectId.Value, TargetKind = WolfAuthAssignmentTargetKind.Subject,
            SubjectId = subject.SubjectId, GrantKind = WolfAuthAssignmentGrantKind.Role, RoleKey = new("knowl.contributor")
        });
        foreach (var key in new[] { WolfAuthGovernancePermissionRegistryExtensions.Read,
            WolfAuthGovernancePermissionRegistryExtensions.Manage, WolfAuthGovernancePermissionRegistryExtensions.Transfer })
            assignments.Add(new() { AssignmentId = key, TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = admin.SubjectId,
                GrantKind = WolfAuthAssignmentGrantKind.Permission, PermissionKey = new(key) });
        var memory = new WolfAuthInMemoryPersistenceStore(subjects, assignments);
        var store = DispatchProxy.Create<IWolfAuthGovernanceStore, GovernanceFacts>();
        var facts = (GovernanceFacts)(object)store;
        facts.Memory = memory; facts.Subjects = subjects;
        facts.Members.AddRange([new() { TeamKey = "alpha", SubjectId = owner.SubjectId },
            new() { TeamKey = "beta", SubjectId = recipient.SubjectId }, new() { TeamKey = "alpha", SubjectId = admin.SubjectId },
            new() { TeamKey = "beta", SubjectId = admin.SubjectId }]);
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().AddWolfAuthGovernancePermissions().Build();
        var options = new WolfAuthOptions { PolicyVersion = "v1" };
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(memory, registry), options,
            ownershipStore: store, teamStore: store);
        var governance = new WolfAuthGovernanceService(store, evaluator, registry, options);
        var actors = new Actors(owner);
        var authorizer = new KnOwlWolfAuthAuthorizer(evaluator, actors, registry, options, memory, memory,
            NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
        var root = new KnOwlResourceKeyFactory().Create(kind, Guid.NewGuid());
        async Task<bool> Visible(WolfAuthSubject actor)
        {
            actors.Current = actor;
            return (await authorizer.AuthorizeAsync(new() { PermissionKey = permission, ResourceKey = root, RecordAttempt = false })).IsAllowed;
        }

        Assert.False(await Visible(owner)); // Unowned resources do not acquire implicit creator access.
        Assert.True((await governance.ApplyAsync(admin.SubjectId, new()
        { Operation = WolfAuthGovernanceOperation.CreateOwnership, Ownership = new() { ResourceKey = root, TeamKey = "alpha" } })).Succeeded);
        Assert.True(await Visible(owner)); Assert.False(await Visible(recipient));
        var denied = await governance.ApplyAsync(owner.SubjectId, new()
        { Operation = WolfAuthGovernanceOperation.TransferOwnership, ExpectedTeamKey = "alpha", Ownership = new() { ResourceKey = root, TeamKey = "beta" } });
        Assert.False(denied.Succeeded); Assert.Equal("alpha", facts.Owners[root].TeamKey);
        Assert.True((await governance.ApplyAsync(admin.SubjectId, new()
        { Operation = WolfAuthGovernanceOperation.TransferOwnership, ExpectedTeamKey = "alpha", Ownership = new() { ResourceKey = root, TeamKey = "beta" } })).Succeeded);
        Assert.False(await Visible(owner)); Assert.True(await Visible(recipient));
        Assert.True((await governance.ApplyAsync(admin.SubjectId, new()
        { Operation = WolfAuthGovernanceOperation.AddMember, Member = new() { TeamKey = "beta", SubjectId = owner.SubjectId } })).Succeeded);
        Assert.True(await Visible(owner));
        Assert.True((await governance.ApplyAsync(admin.SubjectId, new()
        { Operation = WolfAuthGovernanceOperation.RemoveMember, Member = new() { TeamKey = "beta", SubjectId = owner.SubjectId } })).Succeeded);
        Assert.False(await Visible(owner)); Assert.True(await Visible(recipient));
        var changes = (await memory.GetRecentAsync()).Where(record => record.Action == WolfAuthAuditAction.GovernanceChanged && record.Succeeded).ToArray();
        Assert.Equal(4, changes.Length);
        Assert.All(changes, record => Assert.Equal(admin.SubjectId, record.ActorSubjectId));
        var snapshot = await governance.GetSnapshotAsync(admin.SubjectId);
        Assert.True(snapshot.Succeeded);
        Assert.Equal("beta", Assert.Single(snapshot.Value!.Ownerships).TeamKey);
    }

    private WolfAuthSubject Subject(string id) => new() { SubjectId = id, Provider = "test", ExternalUserId = id };
    private sealed class Actors(WolfAuthSubject actor) : IWolfAuthCurrentSubjectAccessor
    {
        public WolfAuthSubject Current { get; set; } = actor;
        public ValueTask<WolfAuthSubject?> GetCurrentSubjectAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult<WolfAuthSubject?>(Current);
    }

    /// <summary>Provides mutable directory facts and delegates identity/audit persistence; all decisions and mutations use real WolfAuth services.</summary>
    public class GovernanceFacts : DispatchProxy
    {
        /// <summary>Gets or sets the real in-memory identity, assignment and audit store.</summary>
        public WolfAuthInMemoryPersistenceStore Memory { get; set; } = null!;
        /// <summary>Gets or sets registered identities for local-state reads.</summary>
        public IReadOnlyList<WolfAuthStoredSubject> Subjects { get; set; } = [];
        /// <summary>Gets mutable membership rows without implementing authorization.</summary>
        public List<WolfAuthTeamMembership> Members { get; } = [];
        /// <summary>Gets explicit resource/team rows without implementing authorization.</summary>
        public Dictionary<string, WolfAuthResourceOwnership> Owners { get; } = new(StringComparer.Ordinal);

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.DeclaringType?.IsInstanceOfType(Memory) == true) return method.Invoke(Memory, args);
            switch (method?.Name)
            {
                case "FindTeamAsync": return ValueTask.FromResult<WolfAuthTeam?>(args![0] is string key && key is "alpha" or "beta"
                    ? new() { TeamKey = key, DisplayName = key } : null);
                case "GetMembershipsAsync": return ValueTask.FromResult<IReadOnlyList<WolfAuthTeamMembership>>(Members.Where(member => member.TeamKey == (string)args![0]!).ToArray());
                case "FindOwnershipAsync": return ValueTask.FromResult(Owners.GetValueOrDefault((string)args![0]!));
                case "CreateOwnershipAsync": Owners.Add(((WolfAuthResourceOwnership)args![0]!).ResourceKey, (WolfAuthResourceOwnership)args[0]!); return ValueTask.CompletedTask;
                case "TransferOwnershipAsync":
                    var resource = (string)args![0]!;
                    if (Owners[resource].TeamKey != (string)args[1]!) throw new InvalidOperationException("Ownership changed.");
                    Owners[resource] = new() { ResourceKey = resource, TeamKey = (string)args[2]! }; return ValueTask.CompletedTask;
                case "AddMembershipAsync": Members.Add((WolfAuthTeamMembership)args![0]!); return ValueTask.CompletedTask;
                case "RemoveMembershipAsync": return ValueTask.FromResult(Members.RemoveAll(member => member.TeamKey == (string)args![0]! && member.SubjectId == (WolfAuthSubjectId)args[1]!) > 0);
                case "CaptureTeamChangeAsync": return ValueTask.CompletedTask;
                case "DiscardPendingChanges": return null;
                case "ReadLocalStateAsync": return SnapshotAsync();
                case "GetContextsAsync": return ValueTask.FromResult<IReadOnlyList<WolfAuthBoundedContext>>([]);
                case "GetServicesAsync": return ValueTask.FromResult<IReadOnlyList<WolfAuthServiceDefinition>>([]);
                default: throw new InvalidOperationException("Unexpected directory operation: " + method?.Name);
            }
        }

        private async ValueTask<WolfAuthLocalStateSnapshot> SnapshotAsync() => new()
        {
            Subjects = Subjects, Teams = [new() { TeamKey = "alpha", DisplayName = "Alpha" }, new() { TeamKey = "beta", DisplayName = "Beta" }],
            TeamMemberships = Members.ToArray(), ResourceOwnerships = Owners.Values.ToArray(), RecentAudit = await Memory.GetRecentAsync()
        };
    }
}
