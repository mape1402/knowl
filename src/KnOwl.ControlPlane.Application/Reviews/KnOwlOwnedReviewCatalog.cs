using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Application;

/// <summary>Applies ownership before review pagination and counts while keeping payload snapshots out of catalog queries.</summary>
public sealed class KnOwlOwnedReviewCatalog(IContractReviewService reviews, IKnOwlAuthorizer? authorizer = null)
{
    /// <summary>Returns only visible summaries and a total that cannot reveal another team's reviews.</summary>
    public async Task<ContractReviewPage> QueryAsync(ContractReviewQuery query, CancellationToken cancellationToken = default)
    {
        var visible = new List<ContractReviewSummary>();
        var scanPage = 1;
        var visibility = new KnOwlResourceVisibility(authorizer);
        var keys = new KnOwlResourceKeyFactory();
        while (true)
        {
            var batch = await reviews.Query(query with { Page = scanPage, PageSize = 100 }, cancellationToken);
            if (batch.Page != scanPage || batch.PageSize <= 0) throw new InvalidOperationException("Invalid review paging metadata.");
            visible.AddRange(await visibility.FilterAsync(batch.Items, "knowl.reviews.read",
                item => keys.Create(item.Kind, item.DefinitionId), cancellationToken));
            if (batch.Items.Count == 0 || (long)scanPage * batch.PageSize >= batch.Total) break;
            scanPage++;
        }
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        return new(visible.Skip((page - 1) * size).Take(size).ToArray(), visible.Count, page, size);
    }
}
