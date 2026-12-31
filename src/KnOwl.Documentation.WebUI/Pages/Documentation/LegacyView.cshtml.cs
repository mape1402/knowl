using KnOwl.Documentation.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.Documentation.WebUI.Pages.Documentation;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.documentation.read")]
public sealed class LegacyViewModel(IDocumentationInteractionService documentation,
    KnOwl.Contracts.Authorization.IKnOwlAuthorizer? authorizer = null) : PageModel
{
    public async Task<IActionResult> OnGetAsync(string spaceKey, string topicKey, string pageKey, string? version, CancellationToken cancellationToken)
    {
        var rendered = await documentation.Render(spaceKey, topicKey, pageKey, version, cancellationToken);
        if (rendered is null)
        {
            return NotFound();
        }

        var page = await documentation.GetPage(rendered.Version.PageId, cancellationToken: cancellationToken);
        if (page is null)
        {
            return NotFound();
        }

        var topic = await documentation.GetTopic(page.TopicId, cancellationToken);
        if (topic is not null)
            await new KnOwl.Contracts.Authorization.KnOwlAuthorizationGuard(authorizer ?? new KnOwl.Contracts.Authorization.KnOwlDenyAuthorizer())
                .RequireResourceAsync("knowl.documentation.read", KnOwl.Contracts.Authorization.KnOwlResourceKind.DocumentationSpace, topic.SpaceId, cancellationToken);
        return topic is null
            ? NotFound()
            : RedirectToPage("/Documentation/View", new { spaceId = topic.SpaceId, topicId = topic.Id, pageId = page.Id, versionId = rendered.Version.Id });
    }
}
