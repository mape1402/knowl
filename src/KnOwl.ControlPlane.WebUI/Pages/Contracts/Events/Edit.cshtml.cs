using System.ComponentModel.DataAnnotations;
using KnOwl.ControlPlane.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Events;

[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.EventDefinition, BoundPropertyName = "Id")]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.read")]
public class EditModel(IEventInteractionService events) : PageModel
{
    [BindProperty]
    [Required]
    public Guid Id { get; set; }

    [BindProperty]
    public EventInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await events.GetById(id, cancellationToken: cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        Id = entity.Id;
        Input = new EventInput
        {
            Name = entity.Name,
            Description = entity.Description
        };

        return Page();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.write")]
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var entity = await events.GetById(Id, cancellationToken: cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        await events.UpdateDefinition(
            Id,
            Input.Name.Trim(),
            string.IsNullOrWhiteSpace(Input.Description) ? null : Input.Description.Trim(),
            DateTime.UtcNow,
            cancellationToken);
        return RedirectToPage("/Contracts/Events/View", new { id = entity.Id });
    }

    public class EventInput
    {
        [Required]
        [MaxLength(200)]
        [Display(Name = "Event Name")]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Description")]
        public string? Description { get; set; }
    }
}
