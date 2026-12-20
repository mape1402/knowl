using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Tests;

/// <summary>Verifies global review ordering before storage pagination and stable tie handling.</summary>
public sealed class ContractReviewSortingTests
{
    [Theory]
    [InlineData(false, "Alpha")]
    [InlineData(true, "Zulu")]
    public async Task Name_ordering_precedes_paging(bool descending, string expected)
    {
        await using var db = CreateDatabase();
        db.ContractReviews.AddRange(new ContractReview { Name = "Middle" }, new ContractReview { Name = "Zulu" }, new ContractReview { Name = "Alpha" });
        await db.SaveChangesAsync();
        var page = await new ContractReviewRepository(db).Query(new(PageSize: 1) { Sort = ContractReviewSort.Name, Descending = descending });
        Assert.Equal(3, page.Total); Assert.Equal(expected, Assert.Single(page.Items).Name);
    }

    [Fact]
    public async Task Equal_sort_values_have_stable_ids_across_pages()
    {
        await using var db = CreateDatabase();
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).Order().ToArray();
        db.ContractReviews.AddRange(ids.AsEnumerable().Reverse().Select(id => new ContractReview { Id = id, Name = "Same" }));
        await db.SaveChangesAsync();
        var repository = new ContractReviewRepository(db);
        var page = await repository.Query(new(Page: 2, PageSize: 1) { Sort = ContractReviewSort.Name, Descending = false });
        Assert.Equal(ids[1], Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task Search_and_sort_preserve_total_and_clamp_page()
    {
        await using var db = CreateDatabase();
        db.ContractReviews.AddRange(new ContractReview { Name = "Match Z" }, new ContractReview { Name = "Match A" }, new ContractReview { Name = "Other" });
        await db.SaveChangesAsync();
        var page = await new ContractReviewRepository(db).Query(new(Search: "MATCH", Page: 99, PageSize: 1) { Sort = ContractReviewSort.Name, Descending = false });
        Assert.Equal(2, page.Total); Assert.Equal(2, page.Page); Assert.Equal("Match Z", Assert.Single(page.Items).Name);
    }

    private static KnOwlDbContext CreateDatabase() => new(new DbContextOptionsBuilder<KnOwlDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
