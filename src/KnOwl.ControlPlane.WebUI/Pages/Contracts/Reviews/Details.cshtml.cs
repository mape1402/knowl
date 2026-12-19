using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews;

/// <summary>Inspects the submitted snapshot and handles explicit optimistic review actions.</summary>
public sealed class DetailsModel(IContractReviewService reviews, IContractReviewRepository repository) : PageModel
{
    public ContractReview Review { get; private set; } = null!;
    public bool SourceAvailable { get; private set; }
    [BindProperty] public string? Reason { get; set; }
    /// <summary>Gets or sets the semantic version assigned by explicit deployment.</summary>
    [BindProperty] public string? DeploymentVersion { get; set; }
    [TempData] public string? StatusMessage { get; set; }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var review = await reviews.Get(id, cancellationToken);
        if (review is null) return NotFound();
        Review = review;
        try { SourceAvailable = await repository.GetSource(review.Kind, review.VersionId, cancellationToken) is not null; }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { SourceAvailable = false; }
        return Page();
    }
    public async Task<IActionResult> OnPostActionAsync(Guid id, long revision, string action, string? reason, CancellationToken cancellationToken)
    {
        try
        {
            var result = await reviews.Act(id, revision, action, User.Identity?.Name ?? "Unauthenticated local user", reason, cancellationToken, DeploymentVersion);
            StatusMessage = $"Review {action} completed. Decision: {result.Decision}; application: {result.Application}.";
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { StatusMessage = ex.Message; }
        return RedirectToPage(new { id });
    }
}
