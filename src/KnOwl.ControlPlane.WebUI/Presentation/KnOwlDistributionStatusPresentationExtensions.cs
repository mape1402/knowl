using KnOwl.ControlPlane.Distribution.Core;

namespace KnOwl.ControlPlane.WebUI.Presentation;

/// <summary>Maps existing distribution state to semantic shared badges without changing release behavior.</summary>
public static class KnOwlDistributionStatusPresentationExtensions
{
    /// <summary>Maps the existing release-card projection's serialized status to its shared tone.</summary>
    public static string ToSharedReleaseBadgeTone(this string? status)
        => Enum.TryParse<ContractReleaseStatus>(status, ignoreCase: true, out var parsed) ? parsed.ToSharedBadgeTone() : "neutral";

    /// <summary>Returns the badge tone for the existing release state.</summary>
    public static string ToSharedBadgeTone(this ContractReleaseStatus status) => status switch
    {
        ContractReleaseStatus.Completed => "success",
        ContractReleaseStatus.Failed or ContractReleaseStatus.Canceled => "danger",
        ContractReleaseStatus.InProgress => "info",
        _ => "neutral"
    };

    /// <summary>Returns the badge tone for the existing target distribution state.</summary>
    public static string ToSharedBadgeTone(this ContractReleaseTargetStatus status) => status switch
    {
        ContractReleaseTargetStatus.Activated => "success",
        ContractReleaseTargetStatus.Failed or ContractReleaseTargetStatus.Cancelled => "danger",
        ContractReleaseTargetStatus.AvailableForPull or ContractReleaseTargetStatus.PushScheduled
            or ContractReleaseTargetStatus.InProgress or ContractReleaseTargetStatus.Delivered
            or ContractReleaseTargetStatus.Acknowledged => "info",
        _ => "neutral"
    };
}
