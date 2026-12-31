using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews;

/// <summary>Displays storage-filtered review submissions and retained history across all contract versions.</summary>
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.reviews.read")]
public sealed class IndexModel(IContractReviewService reviews,
    KnOwl.Contracts.Authorization.IKnOwlAuthorizer? authorizer = null) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public ContractArtifactType? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewDecision? Decision { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewApplication? Application { get; set; }
    [BindProperty(SupportsGet = true)] public ContractReviewOperation? Operation { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? VersionId { get; set; }
    [BindProperty(SupportsGet = true, Name = "pageNumber")] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public ContractReviewSort Sort { get; set; } = ContractReviewSort.Requested;
    [BindProperty(SupportsGet = true)] public bool Descending { get; set; } = true;
    public ContractReviewPage Results { get; private set; } = new([], 0, 1, 20);

    public async Task OnGetAsync(CancellationToken cancellationToken)
        => Results = await new KnOwlOwnedReviewCatalog(reviews, authorizer).QueryAsync(new(Search, Kind, VersionId, Decision, Application, Operation, PageNumber, 25) { Sort = Sort, Descending = Descending }, cancellationToken);
    /// <summary>Returns one metadata-only block for the shared infinite grid and cards.</summary>
    public async Task<PartialViewResult> OnGetItemsAsync(CancellationToken cancellationToken)
    {
        await OnGetAsync(cancellationToken);
        Response.Headers["X-KnOwl-Catalog-Total"] = Results.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new PartialViewResult
        {
            ViewName = "_ReviewCatalogItems",
            ViewData = new Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary<IReadOnlyList<ContractReviewSummary>>(ViewData, Results.Items)
        };
    }
}
