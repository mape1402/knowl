using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.WebUI.Presentation;

/// <summary>Maps existing contract lifecycle states to shared presentation tones without changing transitions.</summary>
public static class KnOwlVersionStatusPresentationExtensions
{
    /// <summary>Returns the semantic badge tone for the existing contract state.</summary>
    public static string ToSharedBadgeTone(this ContractVersionStatus status) => status switch
    {
        ContractVersionStatus.Approved or ContractVersionStatus.Deployed => "success",
        ContractVersionStatus.InReview => "info",
        ContractVersionStatus.Deprecated => "warning",
        ContractVersionStatus.Abandoned => "danger",
        _ => "neutral"
    };
}
