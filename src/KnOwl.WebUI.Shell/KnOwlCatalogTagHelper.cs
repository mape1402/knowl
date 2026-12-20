using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace KnOwl.WebUI.Shell;

/// <summary>Composes a progressively enhanced Krackend-style grid and card catalog around native Razor content.</summary>
[HtmlTargetElement("knowl-catalog", Attributes = "id,label")]
public sealed class KnOwlCatalogTagHelper : TagHelper
{
    /// <summary>Gets or sets the stable catalog identifier used for view preferences.</summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>Gets or sets the accessible catalog label.</summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>Gets or sets the comma-separated field names displayed as grid columns.</summary>
    public string Columns { get; set; } = "Name,Key,Status,Created";
    /// <summary>Gets or sets the Bootstrap icon name used by the compact cards.</summary>
    public string Icon { get; set; } = "box-seam";

    /// <summary>Gets or sets the accessible domain-specific empty catalog message.</summary>
    public string EmptyMessage { get; set; } = "No matching records.";
    /// <summary>Gets or sets whether storage owns filtering, sorting and pagination.</summary>
    public bool ServerPaged { get; set; }
    /// <summary>Gets or sets the total filtered record count.</summary>
    public int TotalCount { get; set; }
    /// <summary>Gets or sets the one-based storage page number.</summary>
    public int PageNumber { get; set; } = 1;
    /// <summary>Gets or sets the storage page size.</summary>
    public int PageSize { get; set; } = 25;
    /// <summary>Gets or sets the selected storage sort field.</summary>
    public string SortField { get; set; } = string.Empty;
    /// <summary>Gets or sets whether storage sorts descending.</summary>
    public bool Descending { get; set; }

    /// <summary>Renders the shared toolbar, grid host and server-rendered card fallback without duplicating native forms.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var body = await output.GetChildContentAsync();
        var columns = Columns.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var versionCatalog = columns.FirstOrDefault()?.Equals("Version", StringComparison.OrdinalIgnoreCase) == true;
        var sortField = string.IsNullOrWhiteSpace(SortField) ? columns.FirstOrDefault() ?? "Name" : SortField;
        var chronological = sortField is "Created" or "Updated" or "Requested" or "Deployed";
        var cardClass = output.Attributes["class"]?.Value?.ToString() ?? "od-grid";
        output.TagName = "section";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("id", Id);
        output.Attributes.SetAttribute("class", "knowl-catalog");
        output.Attributes.SetAttribute("data-knowl-catalog", "");
        output.Attributes.SetAttribute("data-catalog-label", Label);
        output.Attributes.SetAttribute("data-catalog-icon", Icon);
        output.Attributes.SetAttribute("data-catalog-view-mode", "grid");
        output.Attributes.SetAttribute("data-catalog-state", "loading");
        output.Attributes.SetAttribute("data-catalog-sort", sortField);
        output.Attributes.SetAttribute("data-catalog-descending", (versionCatalog || chronological || Descending).ToString().ToLowerInvariant());
        output.Attributes.SetAttribute("data-catalog-version-order", versionCatalog.ToString().ToLowerInvariant());
        if (ServerPaged)
        {
            output.Attributes.SetAttribute("data-catalog-server-paged", "true");
            output.Attributes.SetAttribute("data-catalog-total", TotalCount);
            output.Attributes.SetAttribute("data-catalog-page-number", PageNumber);
            output.Attributes.SetAttribute("data-catalog-page-size", PageSize);
        }
        var configuration = new TagBuilder("script");
        configuration.Attributes["type"] = "application/json";
        configuration.Attributes["data-knowl-catalog-columns"] = "";
        configuration.InnerHtml.AppendHtml(JsonSerializer.Serialize(columns));
        var toolbar = new TagBuilder("div");
        toolbar.AddCssClass("knowl-catalog-toolbar");
        toolbar.Attributes["data-catalog-toolbar"] = "";
        var label = new TagBuilder("label");
        label.AddCssClass("z-search-field");
        label.InnerHtml.AppendHtml("<span aria-hidden=\"true\">⌕</span>");
        var search = new TagBuilder("input");
        search.Attributes["type"] = "search";
        search.Attributes["data-catalog-search"] = "";
        search.Attributes["aria-label"] = $"Filter displayed {Label}";
        search.Attributes["placeholder"] = $"Search {Label}";
        label.InnerHtml.AppendHtml(search);
        toolbar.InnerHtml.AppendHtml(label);
        toolbar.InnerHtml.AppendHtml("<span class=\"knowl-catalog-summary\" data-catalog-summary role=\"status\" aria-live=\"polite\"></span>");
        var controls = new TagBuilder("div");
        controls.AddCssClass("knowl-catalog-controls");
        controls.Attributes["role"] = "group";
        controls.Attributes["aria-label"] = $"{Label} view mode";
        foreach (var (mode, glyph) in new[] { ("grid", "list-ul"), ("cards", "grid-3x2-gap") })
        {
            var button = new TagBuilder("button");
            button.Attributes["type"] = "button";
            button.Attributes["data-catalog-view"] = mode;
            button.Attributes["aria-label"] = mode == "grid" ? "Grid view" : "Card view";
            button.Attributes["title"] = mode == "grid" ? "Grid view" : "Card view";
            button.Attributes["aria-pressed"] = (mode == "grid").ToString().ToLowerInvariant();
            button.AddCssClass("z-button z-button-ghost");
            button.InnerHtml.AppendHtml($"<i class=\"bi bi-{glyph}\" aria-hidden=\"true\"></i>");
            controls.InnerHtml.AppendHtml(button);
        }
        toolbar.InnerHtml.AppendHtml(controls);
        var cards = new TagBuilder("div");
        cards.AddCssClass(cardClass);
        cards.Attributes["data-catalog-cards"] = "";
        cards.InnerHtml.AppendHtml(body);
        output.Content.AppendHtml("<script>(()=>{const root=document.currentScript.parentElement;try{root.dataset.catalogViewMode=localStorage.getItem('knowl-'+root.id+'-view')==='cards'?'cards':'grid';}catch{}})();</script>");
        output.Content.AppendHtml(configuration).AppendHtml(toolbar);
        output.Content.AppendHtml("<p class=\"knowl-catalog-loading\" role=\"status\" data-catalog-loading>Loading…</p>");
        output.Content.AppendHtml("<div class=\"knowl-catalog-grid\" data-catalog-grid></div>");
        output.Content.AppendHtml(cards);
        var empty = new TagBuilder("p");
        empty.AddCssClass("od-empty");
        empty.Attributes["data-catalog-empty"] = "";
        if (!body.IsEmptyOrWhiteSpace) empty.Attributes["hidden"] = "hidden";
        empty.InnerHtml.Append(EmptyMessage);
        output.Content.AppendHtml(empty);
        output.Content.AppendHtml("<div data-catalog-sentinel aria-hidden=\"true\"></div><button type=\"button\" class=\"z-button z-button-ghost\" data-catalog-more hidden>Load more</button>");
        output.Content.AppendHtml("<noscript><style>.knowl-catalog [data-catalog-grid],.knowl-catalog [data-catalog-toolbar],.knowl-catalog [data-catalog-loading]{display:none!important}.knowl-catalog [data-catalog-cards]{display:grid!important}</style></noscript>");
    }
}
