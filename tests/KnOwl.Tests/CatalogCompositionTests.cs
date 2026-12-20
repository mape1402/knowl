using Microsoft.AspNetCore.Razor.TagHelpers;
using KnOwl.WebUI.Shell;

namespace KnOwl.Tests;

/// <summary>Verifies that catalog and action composition preserve native forms and encode host-provided labels.</summary>
public sealed class CatalogCompositionTests
{
    [Fact]
    public async Task Catalog_preserves_one_native_post_form_and_its_antiforgery_field()
    {
        var output = Output("<div class=\"knowl-catalog-item\"><form method=\"post\" action=\"/contracts/events?handler=Delete\"><input name=\"__RequestVerificationToken\" value=\"token\" /><button name=\"id\" value=\"42\">Deactivate</button></form></div>");
        await new KnOwlCatalogTagHelper { Id = "events", Label = "events" }.ProcessAsync(Context(), output);
        var html = output.Content.GetContent();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<form"));
        Assert.Contains("name=\"__RequestVerificationToken\" value=\"token\"", html);
        Assert.Contains("action=\"/contracts/events?handler=Delete\"", html);
    }

    [Fact]
    public async Task Catalog_column_labels_cannot_close_the_configuration_script()
    {
        var output = Output("");
        await new KnOwlCatalogTagHelper { Id = "events", Label = "events", Columns = "Name,</script><script>alert(1)</script>" }.ProcessAsync(Context(), output);
        Assert.DoesNotContain("</script><script>alert", output.Content.GetContent());
    }

    [Fact]
    public async Task Action_menu_preserves_native_submitter_name_and_value()
    {
        var output = Output("<form method=\"post\"><button type=\"submit\" name=\"action\" value=\"approve\">Approve</button></form>");
        await new KnOwlMenuTagHelper { Id = "review-actions", Text = "Review actions" }.ProcessAsync(Context(), output);
        var html = output.Content.GetContent();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "name=\"action\""));
        Assert.Contains("value=\"approve\"", html);
        Assert.Contains("aria-controls=\"review-actions-menu\"", html);
    }

    [Fact]
    public async Task Action_menu_encodes_the_accessible_host_label()
    {
        var output = Output("");
        await new KnOwlMenuTagHelper { Text = "\"><img src=x onerror=alert(1)>" }.ProcessAsync(Context(), output);
        Assert.DoesNotContain("<img", output.Content.GetContent());
        Assert.Contains("&lt;img", output.Content.GetContent());
    }

    [Fact]
    public async Task CatalogResolvesPersistedModeBeforeRenderingEitherPresentation()
    {
        var output = Output("<div class=\"knowl-catalog-item\">One</div>");
        await new KnOwlCatalogTagHelper { Id = "events", Label = "events" }.ProcessAsync(Context(), output);
        var html = output.Content.GetContent();
        Assert.Equal("grid", output.Attributes["data-catalog-view-mode"].Value);
        Assert.True(html.IndexOf("localStorage.getItem", StringComparison.Ordinal) < html.IndexOf("data-catalog-cards", StringComparison.Ordinal));
        Assert.Contains("data-catalog-sentinel", html);
        Assert.DoesNotContain("data-catalog-pager", html);
    }

    private TagHelperContext Context() => new("knowl-catalog", new TagHelperAttributeList(), new Dictionary<object, object>(), "catalog-test");
    private TagHelperOutput Output(string content) => new("knowl-catalog", new TagHelperAttributeList(), (_, _) =>
        Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetHtmlContent(content)));
}
