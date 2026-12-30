using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using KnOwl.Contracts.Authorization;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.ContractArtifacts;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.artifacts.read")]
public class IndexModel(IContractArtifactRepository artifacts, IKnOwlAuthorizer? authorizer = null) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? GroupKey { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public IReadOnlyList<ContractArtifactGroup> Groups { get; private set; } = [];
    public int TotalGroups { get; private set; }

    public ContractArtifactGroup? SelectedGroup { get; private set; }

    public IReadOnlyList<ContractArtifactVersionGroup> SelectedVersions { get; private set; } = [];

    public IReadOnlyList<ContractArtifactVersionDetail> SelectedVersionDetails { get; private set; } = [];

    public IReadOnlyList<ContractArtifactCard> SelectedArtifacts { get; private set; } = [];

    public IReadOnlyList<ContractArtifactBundleDetail> SelectedArtifactDetails { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var rows = await new KnOwlResourceVisibility(authorizer).FilterAsync(await artifacts.GetAll(cancellationToken),
            "knowl.artifacts.read", item => new KnOwlResourceKeyFactory().Create(item.ArtifactType, item.DefinitionId), cancellationToken);
        var groups = BuildGroups(rows);
        TotalGroups = groups.Count;
        Search = Normalize(Search);

        SelectedGroup = string.IsNullOrWhiteSpace(GroupKey)
            ? null
            : groups.FirstOrDefault(x => string.Equals(x.Key, GroupKey, StringComparison.OrdinalIgnoreCase));

        if (SelectedGroup is null)
        {
            Groups = string.IsNullOrWhiteSpace(Search)
                ? groups
                : groups.Where(MatchesGroupSearch).ToArray();
            SelectedVersions = [];
            SelectedVersionDetails = [];
            SelectedArtifacts = [];
            SelectedArtifactDetails = [];
            return;
        }

        GroupKey = SelectedGroup.Key;
        Groups = groups;
        SelectedArtifacts = BuildArtifactCards(SelectedGroup.Artifacts);
        SelectedArtifacts = string.IsNullOrWhiteSpace(Search)
            ? SelectedArtifacts
            : SelectedArtifacts.Where(MatchesArtifactSearch).ToArray();
        SelectedVersions = BuildVersionGroups(SelectedGroup.Artifacts);
        SelectedArtifactDetails = SelectedArtifacts
            .Select(artifact => new ContractArtifactBundleDetail(
                artifact.Key,
                artifact.ContractKind,
                artifact.Name,
                artifact.ContractKey,
                artifact.VersionNumber,
                artifact.SourceStatus,
                artifact.CreatedAtUtc,
                artifact.SchemaSummary,
                artifact.Artifacts
                    .SelectMany(BuildArtifactDetails)
                    .ToArray()))
            .ToArray();
        SelectedVersionDetails = SelectedVersions
            .Select(version => new ContractArtifactVersionDetail(
                version.Key,
                version.VersionNumber,
                version.Name,
                version.ContractKey,
                version.CreatedAtUtc,
                version.Artifacts
                    .SelectMany(BuildArtifactDetails)
                    .ToArray()))
            .ToArray();
    }

    private static IReadOnlyList<ContractArtifactGroup> BuildGroups(IReadOnlyList<ContractArtifact> source)
    {
        return source
            .GroupBy(x => new
            {
                Kind = GetContractKind(x.ArtifactType),
                x.DefinitionId,
                x.ContractKey
            })
            .Select(group =>
            {
                var ordered = group.OrderByDescending(x => x.CreatedAtUtc).ToArray();
                var primary = SelectDisplayArtifact(ordered);
                var versionCount = ordered.Select(x => x.VersionId).Distinct().Count();
                var latest = ordered.FirstOrDefault();

                return new ContractArtifactGroup(
                    $"{group.Key.Kind}:{group.Key.DefinitionId:N}",
                    group.Key.Kind,
                    group.Key.DefinitionId,
                    NormalizeDisplayName(primary.Name, group.Key.Kind),
                    group.Key.ContractKey,
                    primary.Description,
                    versionCount,
                    CountLogicalArtifacts(ordered),
                    latest?.VersionNumber ?? string.Empty,
                    latest?.CreatedAtUtc ?? DateTime.MinValue,
                    ordered.Any(x => x.ArtifactType is ContractArtifactType.Command or ContractArtifactType.CommandRequest),
                    HasReply(ordered),
                    ordered);
            })
            .OrderBy(x => x.ContractKind, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<ContractArtifactVersionGroup> BuildVersionGroups(IReadOnlyList<ContractArtifact> source)
    {
        return source
            .GroupBy(x => new { x.VersionId, x.VersionNumber })
            .Select(group =>
            {
                var ordered = group
                    .OrderBy(x => ArtifactTypeOrder(x.ArtifactType))
                    .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var primary = ordered.First();

                return new ContractArtifactVersionGroup(
                    group.Key.VersionId.ToString("N"),
                    NormalizeDisplayName(primary.Name, GetContractKind(primary.ArtifactType)),
                    primary.ContractKey,
                    group.Key.VersionNumber,
                    ordered.Max(x => x.CreatedAtUtc),
                    ordered.Any(x => x.ArtifactType == ContractArtifactType.Event),
                    ordered.Any(x => x.ArtifactType is ContractArtifactType.Command or ContractArtifactType.CommandRequest),
                    HasReply(ordered),
                    ordered);
            })
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToArray();
    }

    private static IReadOnlyList<ContractArtifactCard> BuildArtifactCards(IReadOnlyList<ContractArtifact> source)
    {
        return source
            .GroupBy(x => new
            {
                Kind = GetContractKind(x.ArtifactType),
                x.DefinitionId,
                x.VersionId,
                x.ContractKey,
                x.VersionNumber
            })
            .Select(group =>
            {
                var ordered = group
                    .OrderBy(x => ArtifactTypeOrder(x.ArtifactType))
                    .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var primary = SelectDisplayArtifact(ordered);
                var hasReply = HasReply(ordered);
                var schemaSummary = group.Key.Kind == "Event"
                    ? "Event schema"
                    : hasReply ? "Request and reply schemas" : "Request schema";

                return new ContractArtifactCard(
                    $"{group.Key.Kind}:{group.Key.VersionId:N}",
                    group.Key.Kind,
                    NormalizeDisplayName(primary.Name, group.Key.Kind),
                    group.Key.ContractKey,
                    group.Key.VersionNumber,
                    primary.SourceStatus,
                    ordered.Max(x => x.CreatedAtUtc),
                    schemaSummary,
                    ordered);
            })
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenBy(x => x.ContractKind, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string GetContractKind(ContractArtifactType artifactType)
        => artifactType == ContractArtifactType.Event ? "Event" : "Command";

    private static string GetArtifactPartLabel(ContractArtifactType artifactType)
        => artifactType switch
        {
            ContractArtifactType.Command => "Command",
            ContractArtifactType.CommandRequest => "Request",
            ContractArtifactType.CommandReply => "Reply",
            _ => "Payload"
        };

    private static IReadOnlyList<ContractArtifactDetail> BuildArtifactDetails(ContractArtifact artifact)
    {
        if (artifact.ArtifactType == ContractArtifactType.Command)
        {
            var payload = CommandArtifactPayloadDocument.Read(artifact.PayloadSchemaJson);
            List<ContractArtifactDetail> details =
            [
                CreateArtifactDetail(artifact, "Request", ContractArtifactType.CommandRequest)
            ];

            if (!string.IsNullOrWhiteSpace(payload.ReplyPayloadSchemaJson))
            {
                details.Add(CreateArtifactDetail(artifact, "Reply", ContractArtifactType.CommandReply));
            }

            return details;
        }

        return [CreateArtifactDetail(artifact, GetArtifactPartLabel(artifact.ArtifactType), artifact.ArtifactType)];
    }

    private static ContractArtifactDetail CreateArtifactDetail(
        ContractArtifact artifact,
        string label,
        ContractArtifactType artifactType)
        => new(
            artifact.Id,
            label,
            artifactType.ToString(),
            artifact.Name,
            artifact.ContractKey,
            artifact.VersionNumber,
            artifact.ContentHash,
            artifact.SourceStatus,
            artifact.CreatedAtUtc,
            $"/buttermorph/payload-schema/viewer?context={KnOwlButterMorphContext.ViewArtifact(artifact.Id, label.ToLowerInvariant())}&popup=true");

    private static bool HasReply(IReadOnlyList<ContractArtifact> artifacts)
        => artifacts.Any(x => x.ArtifactType == ContractArtifactType.CommandReply)
            || artifacts
                .Where(x => x.ArtifactType == ContractArtifactType.Command)
                .Select(x => CommandArtifactPayloadDocument.Read(x.PayloadSchemaJson).ReplyPayloadSchemaJson)
                .Any(x => !string.IsNullOrWhiteSpace(x));

    private static int CountLogicalArtifacts(IReadOnlyList<ContractArtifact> artifacts)
        => artifacts
            .GroupBy(x => new
            {
                Kind = GetContractKind(x.ArtifactType),
                x.VersionId
            })
            .Count();

    private static ContractArtifact SelectDisplayArtifact(IEnumerable<ContractArtifact> artifacts)
        => artifacts
            .OrderBy(x => ArtifactTypeOrder(x.ArtifactType))
            .ThenByDescending(x => x.CreatedAtUtc)
            .First();

    private static int ArtifactTypeOrder(ContractArtifactType artifactType)
        => artifactType switch
        {
            ContractArtifactType.Event => 0,
            ContractArtifactType.Command => 1,
            ContractArtifactType.CommandRequest => 2,
            ContractArtifactType.CommandReply => 3,
            _ => 4
        };

    private static string NormalizeDisplayName(string name, string contractKind)
    {
        if (!string.Equals(contractKind, "Command", StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        foreach (var suffix in new[] { " Request", " Reply" })
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^suffix.Length].TrimEnd();
            }
        }

        return name;
    }

    private bool MatchesGroupSearch(ContractArtifactGroup group)
        => Contains(group.ContractKind)
            || Contains(group.Name)
            || Contains(group.ContractKey)
            || Contains(group.Description)
            || Contains(group.LatestVersion)
            || group.Artifacts.Any(MatchesSourceArtifactSearch);

    private bool MatchesArtifactSearch(ContractArtifactCard artifact)
        => Contains(artifact.ContractKind)
            || Contains(artifact.Name)
            || Contains(artifact.ContractKey)
            || Contains(artifact.VersionNumber)
            || Contains(artifact.SourceStatus)
            || Contains(artifact.SchemaSummary)
            || artifact.Artifacts.Any(MatchesSourceArtifactSearch);

    private bool MatchesSourceArtifactSearch(ContractArtifact artifact)
        => Contains(artifact.ArtifactType.ToString())
            || Contains(artifact.Name)
            || Contains(artifact.ContractKey)
            || Contains(artifact.VersionNumber)
            || Contains(artifact.Description)
            || Contains(artifact.SourceStatus)
            || Contains(artifact.ContentHash);

    private bool Contains(string? value)
        => !string.IsNullOrWhiteSpace(Search)
            && !string.IsNullOrWhiteSpace(value)
            && value.Contains(Search, StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ContractArtifactGroup(
    string Key,
    string ContractKind,
    Guid DefinitionId,
    string Name,
    string ContractKey,
    string? Description,
    int VersionCount,
    int ArtifactCount,
    string LatestVersion,
    DateTime LatestCreatedAtUtc,
    bool HasRequest,
    bool HasReply,
    IReadOnlyList<ContractArtifact> Artifacts);

public sealed record ContractArtifactVersionGroup(
    string Key,
    string Name,
    string ContractKey,
    string VersionNumber,
    DateTime CreatedAtUtc,
    bool HasEvent,
    bool HasRequest,
    bool HasReply,
    IReadOnlyList<ContractArtifact> Artifacts);

public sealed record ContractArtifactVersionDetail(
    string Key,
    string VersionNumber,
    string Name,
    string ContractKey,
    DateTime CreatedAtUtc,
    IReadOnlyList<ContractArtifactDetail> Artifacts);

public sealed record ContractArtifactCard(
    string Key,
    string ContractKind,
    string Name,
    string ContractKey,
    string VersionNumber,
    string SourceStatus,
    DateTime CreatedAtUtc,
    string SchemaSummary,
    IReadOnlyList<ContractArtifact> Artifacts);

public sealed record ContractArtifactBundleDetail(
    string Key,
    string ContractKind,
    string Name,
    string ContractKey,
    string VersionNumber,
    string SourceStatus,
    DateTime CreatedAtUtc,
    string SchemaSummary,
    IReadOnlyList<ContractArtifactDetail> Artifacts);

public sealed record ContractArtifactDetail(
    Guid Id,
    string Label,
    string ArtifactType,
    string Name,
    string ContractKey,
    string VersionNumber,
    string ContentHash,
    string SourceStatus,
    DateTime CreatedAtUtc,
    string ViewerUrl);
