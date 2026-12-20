namespace KnOwl.Tests;

/// <summary>Verifies documentation presentation, reading actions and shared reader behavior.</summary>
public sealed class DocumentationWebUiMarkupTests
{
    private static readonly string[] CollectionPages =
    [
        "Index.cshtml",
        "Space.cshtml",
        "Topic.cshtml"
    ];

    [Fact]
    public void DocumentationCollectionPagesUseCardGrids()
    {
        var pagesPath = GetDocumentationPagesPath();

        foreach (var page in CollectionPages)
        {
            var markup = File.ReadAllText(Path.Combine(pagesPath, page));

            Assert.Contains("documentation-card-grid", markup);
            Assert.Contains("documentation-card", markup);
            Assert.Contains("data-open-url", markup);
            Assert.DoesNotContain("od-grid od-documentation-grid", markup);
            Assert.DoesNotContain("od-item-card", markup);
            Assert.DoesNotContain("event-list-card", markup);
            Assert.DoesNotContain("compact-contract-list", markup);
            Assert.DoesNotContain("platform-card", markup);
        }
    }

    [Fact]
    public void DocumentationVersionPageUsesVersionCards()
    {
        var markup = File.ReadAllText(Path.Combine(GetDocumentationPagesPath(), "Page.cshtml"));

        Assert.Contains("documentation-card-grid documentation-version-grid", markup);
        Assert.Contains("documentation-card documentation-version-card", markup);
        Assert.Contains("data-open-url", markup);
        Assert.DoesNotContain("od-grid od-versions-grid", markup);
        Assert.DoesNotContain("od-item-card od-version-card", markup);
        Assert.DoesNotContain("event-list-card", markup);
        Assert.DoesNotContain("compact-contract-list", markup);
        Assert.DoesNotContain("platform-card", markup);
    }

    [Fact]
    public void DocumentationCardsDoNotRenderRedundantOpenButtons()
    {
        var pagesPath = GetDocumentationPagesPath();
        var cardPages = CollectionPages.Append("Page.cshtml");

        foreach (var page in cardPages)
        {
            var markup = File.ReadAllText(Path.Combine(pagesPath, page));

            Assert.DoesNotMatch(@"<button[^>]*>\s*(Open|Browse)\s*</button>", markup);
            Assert.DoesNotContain("documentation-card-actions", markup);
        }
    }

    [Fact]
    public void DocumentationPageCardsExposeReadingAndVersionsInContextMenu()
    {
        var markup = File.ReadAllText(Path.Combine(GetDocumentationPagesPath(), "Topic.cshtml"));

        Assert.Contains("<knowl-menu text=\"Page actions\"", markup);
        Assert.Contains("role=\"menuitem\"", markup);
        Assert.Contains("asp-page=\"/Documentation/Page\"", markup);
        Assert.Contains("card.LatestVersionId.HasValue", markup);
        Assert.Contains("href=\"@browseUrl\">Open</a>", markup);
        Assert.Contains(">Versions<", markup);
    }

    [Fact]
    public void DocumentationReaderUsesPanelShell()
    {
        var markup = File.ReadAllText(Path.Combine(GetDocumentationPagesPath(), "View.cshtml"));

        Assert.Contains("od-panel", markup);
        Assert.Contains("documentation-reader", markup);
        Assert.Contains("documentation-toc", markup);
        Assert.Contains("documentation-toc-link", markup);
        Assert.DoesNotContain("data-history-back", markup);
        Assert.Contains("data-documentation-focus-toggle", markup);
        Assert.Contains("documentation-focus-controls", markup);
        Assert.Contains("data-theme-toggle", markup);
        Assert.Contains("data-documentation-focus-exit", markup);
        Assert.Contains("data-documentation-search", markup);
        Assert.Contains("data-documentation-search-input", markup);
        Assert.Contains("data-documentation-search-prev", markup);
        Assert.Contains("data-documentation-search-next", markup);
        Assert.Contains("data-documentation-search-clear", markup);
        Assert.Contains("tabindex=\"-1\"", markup);
        Assert.DoesNotContain("asp-page=\"/Documentation/Page\"", markup);
        Assert.DoesNotContain("platform-card", markup);
    }

    [Fact]
    public void DocumentationReaderUsesIndependentScrollPanesOnDesktop()
    {
        var css = File.ReadAllText(GetControlPlaneCssPath());

        Assert.Contains(".documentation-reader-layout.has-toc", css);
        Assert.Contains("grid-template-columns: minmax(0, 1fr) 240px;", css);
        Assert.Contains(".content-body:has(.documentation-render-panel)", css);
        Assert.Contains("overflow: hidden;", css);
        Assert.Contains("height: 100%;", css);
        Assert.Contains("overflow-y: auto;", css);
        Assert.Contains("scrollbar-width: thin;", css);

        var tocBlock = System.Text.RegularExpressions.Regex.Match(css, @"\.documentation-toc\s*\{[^}]+\}").Value;

        Assert.NotEmpty(tocBlock);
        Assert.DoesNotContain("position: fixed;", tocBlock);
    }

    [Fact]
    public void DocumentationReaderSupportsFullPageFocusMode()
    {
        var css = File.ReadAllText(GetControlPlaneCssPath());
        var js = File.ReadAllText(GetControlPlaneJsPath());

        Assert.Contains(".app-shell.documentation-focus-mode .sidebar", css);
        Assert.Contains(".app-shell.documentation-focus-mode .topbar", css);
        Assert.Contains(".app-shell.documentation-focus-mode .content-footer", css);
        Assert.Contains(".documentation-focus-controls", css);
        Assert.Contains(".documentation-focus-exit", css);
        Assert.Contains("grid-template-columns: 260px minmax(0, 1fr);", css);
        Assert.Contains("grid-column: 2;", css);
        Assert.Contains("position: fixed;", css);
        Assert.Contains("width: 100%;", css);
        Assert.Contains("margin: 0;", css);

        Assert.Contains("documentation-focus-mode", js);
        Assert.Contains("data-documentation-focus-toggle", js);
        Assert.Contains("data-documentation-focus-exit", js);
        Assert.Contains("data-theme-toggle", js);
        Assert.Contains("Escape", js);
    }

    [Fact]
    public void DocumentationReaderSupportsMermaidDiagrams()
    {
        var css = File.ReadAllText(GetControlPlaneCssPath());
        var js = File.ReadAllText(GetControlPlaneJsPath());
        var mermaidAsset = new FileInfo(GetControlPlaneMermaidPath());

        Assert.Contains("data-documentation-mermaid", js);
        Assert.Contains("data-documentation-mermaid-toolbar", js);
        Assert.Contains("data-documentation-mermaid-open", js);
        Assert.Contains("documentation-mermaid-dialog-overlay", js);
        Assert.Contains("Zoom in", js);
        Assert.Contains("Zoom out", js);
        Assert.Contains("bindDiagramPan", js);
        Assert.DoesNotContain("controller.scale <= 1", js);
        Assert.Contains("setPointerCapture", js);
        Assert.Contains("mousedown", js);
        Assert.Contains("mousemove", js);
        Assert.Contains("catch", js);
        Assert.Contains("setAttribute('viewBox'", js);
        Assert.Contains("mermaid.min.js", js);
        Assert.Contains("securityLevel: 'strict'", js);
        Assert.Contains("knowl:theme-change", js);
        Assert.Contains(".documentation-mermaid", css);
        Assert.Contains(".documentation-mermaid-toolbar", css);
        Assert.Contains(".documentation-mermaid-button", css);
        Assert.Contains(".documentation-mermaid-inline-canvas", css);
        Assert.Contains(".documentation-mermaid-inline-canvas.is-panning", css);
        Assert.Contains("touch-action: none", css);
        Assert.Contains(".documentation-mermaid-open", css);
        Assert.Contains(".documentation-mermaid-dialog", css);
        Assert.Contains(".documentation-mermaid-dialog-viewport", css);
        Assert.Contains(".documentation-mermaid svg", css);
        Assert.DoesNotContain("will-change: transform", css);
        Assert.Contains(".documentation-mermaid-error", css);
        Assert.True(mermaidAsset.Exists);
        Assert.True(mermaidAsset.Length > 1_000_000);
    }

    [Fact]
    public void DocumentationReaderSupportsRenderedTextSearch()
    {
        var css = File.ReadAllText(GetControlPlaneCssPath());
        var js = File.ReadAllText(GetControlPlaneJsPath());

        Assert.Contains("data-documentation-search", js);
        Assert.Contains("data-documentation-search-input", js);
        Assert.Contains("documentation-search-mark", js);
        Assert.Contains("data-documentation-search-match", js);
        Assert.Contains("scrollIntoView", js);
        Assert.Contains("No matches", js);
        Assert.Contains("parent.closest(skippedSelector)", js);
        Assert.Contains(".documentation-mermaid", js);

        Assert.Contains(".documentation-search", css);
        Assert.Contains(".documentation-search-input-wrap", css);
        Assert.Contains(".documentation-search-count", css);
        Assert.Contains(".documentation-search-button", css);
        Assert.Contains(".documentation-search-mark", css);
        Assert.Contains(".documentation-search-mark.active", css);
    }

    private static string GetDocumentationPagesPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "KnOwl.Documentation.WebUI",
                "Pages",
                "Documentation");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Documentation Razor pages.");
    }

    private static string GetControlPlaneCssPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "KnOwl.ControlPlane.WebUI",
                "wwwroot",
                "css",
                "site.css");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate Control Plane site.css.");
    }

    private static string GetControlPlaneJsPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "KnOwl.ControlPlane.WebUI",
                "wwwroot",
                "js",
                "site.js");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate Control Plane site.js.");
    }

    private static string GetControlPlaneMermaidPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "KnOwl.ControlPlane.WebUI",
                "wwwroot",
                "lib",
                "mermaid",
                "mermaid.min.js");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate vendored Mermaid script.");
    }
}
