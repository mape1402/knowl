using KnOwl.Documentation.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.Documentation.WebUI.Pages.Documentation;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.documentation.read")]
public sealed class LegacyPageModel(IDocumentationInteractionService documentation,
    KnOwl.Contracts.Authorization.IKnOwlAuthorizer? authorizer = null) : PageModel
{
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var page = await documentation.GetPage(id, cancellationToken: cancellationToken);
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
            : RedirectToPage("/Documentation/Page", new { spaceId = topic.SpaceId, topicId = topic.Id, pageId = page.Id });
    }
}
