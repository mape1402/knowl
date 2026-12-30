using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using KnOwl.Contracts.Authorization;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews;

/// <summary>Inspects the submitted snapshot and handles explicit optimistic review actions.</summary>
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.reviews.read")]
public sealed class DetailsModel(IContractReviewService reviews, IContractReviewRepository repository,
    IKnOwlAuthorizer? authorizer = null) : PageModel
{
    public ContractReview Review { get; private set; } = null!;
    public bool SourceAvailable { get; private set; }
    /// <summary>Gets the current assigned identity without changing the immutable submitted snapshot.</summary>
    public string VersionLabel { get; private set; } = "Draft";
    [BindProperty] public string? Reason { get; set; }
    /// <summary>Gets or sets the semantic version assigned by explicit deployment.</summary>
    [BindProperty] public string? DeploymentVersion { get; set; }
    [TempData] public string? StatusMessage { get; set; }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var review = await reviews.Get(id, cancellationToken);
        if (review is null) return NotFound();
        await RequireOwnerAsync(review, cancellationToken);
        Review = review;
        VersionLabel = string.IsNullOrWhiteSpace(review.VersionNumber) ? "Draft" : review.VersionNumber;
        try
        {
            var source = await repository.GetSource(review.Kind, review.VersionId, cancellationToken);
            SourceAvailable = source is not null;
            VersionLabel = review.Application == ContractReviewApplication.Applied && source is not null && !string.IsNullOrWhiteSpace(source.VersionNumber)
                ? source.VersionNumber
                : string.IsNullOrWhiteSpace(review.VersionNumber) ? "Draft" : review.VersionNumber;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { SourceAvailable = false; }
        return Page();
    }
    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.review", ReviewAction = true)]
    public async Task<IActionResult> OnPostActionAsync(Guid id, long revision, string action, string? reason, CancellationToken cancellationToken)
    {
        var review = await reviews.Get(id, cancellationToken);
        if (review is null) return NotFound();
        await RequireOwnerAsync(review, cancellationToken);
        try
        {
            var result = await reviews.Act(id, revision, action, User.Identity?.Name ?? "Unauthenticated local user", reason, cancellationToken, DeploymentVersion);
            StatusMessage = $"Review {action} completed. Decision: {result.Decision}; application: {result.Application}.";
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { StatusMessage = ex.Message; }
        return RedirectToPage(new { id });
    }

    private async ValueTask RequireOwnerAsync(ContractReview review, CancellationToken cancellationToken)
    {
        var resourceKey = new KnOwlResourceKeyFactory().Create(review.Kind, review.DefinitionId);
        var decision = await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
            .CheckAsync([new KnOwlOperationRequirement("knowl.reviews.read").WithResource(_ => resourceKey)], [], cancellationToken);
        if (!decision.IsAllowed) throw new KnOwlAuthorizationException();
    }
}
