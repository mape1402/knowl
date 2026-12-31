using System.Text;
using KnOwl.Documentation.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.Documentation.WebUI.Pages.Documentation;

[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.DocumentationSpace, ParameterName = "spaceId")]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.documentation.download")]
public sealed class SourceModel(IDocumentationInteractionService documentation) : PageModel
{
    public async Task<IActionResult> OnGetAsync(Guid spaceId, Guid topicId, Guid pageId, Guid versionId, CancellationToken cancellationToken)
    {
        var rendered = await documentation.Render(versionId, cancellationToken);
        var hierarchy = await DocumentationRouteValidator.LoadHierarchy(documentation, spaceId, topicId, pageId, cancellationToken);
        if (rendered is null || hierarchy is null || rendered.Version.PageId != pageId)
        {
            return NotFound();
        }

        var fileName = $"{hierarchy.Page.Key}-{rendered.Version.VersionNumber}.md";
        return File(Encoding.UTF8.GetBytes(rendered.Markdown), "text/markdown; charset=utf-8", fileName);
    }
}
