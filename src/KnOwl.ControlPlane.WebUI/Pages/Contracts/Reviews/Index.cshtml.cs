using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews;

/// <summary>Displays storage-filtered review submissions and retained history across all contract versions.</summary>
public sealed class IndexModel(IContractReviewService reviews) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public ContractArtifactType? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewDecision? Decision { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewApplication? Application { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewOperation? Operation { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? VersionId { get; set; }
    [BindProperty(SupportsGet = true, Name = "pageNumber")] public int PageNumber { get; set; } = 1;
    public ContractReviewPage Results { get; private set; } = new([], 0, 1, 20);

    public async Task OnGetAsync(CancellationToken cancellationToken)
        => Results = await reviews.Query(new(Search, Kind, VersionId, Decision, Application, Operation, PageNumber), cancellationToken);
}
