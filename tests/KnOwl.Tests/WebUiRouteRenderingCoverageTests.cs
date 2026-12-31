using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using KnOwl.Contracts.ArtifactDelivery;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Distribution;
using KnOwl.Contracts.Security;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Application.Distribution.ArtifactDelivery;
using KnOwl.ControlPlane.Application.Distribution.ReleaseBundles;
using KnOwl.ControlPlane.Application.Distribution.Security;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using KnOwl.ControlPlane.WebUI;
using KnOwl.Documentation;
using KnOwl.Documentation.Application;
using KnOwl.Documentation.WebUI;
using KnOwl.Runtime.Application.Catalog;
using KnOwl.Runtime.Application.Security;
using KnOwl.Runtime.Core;
using KnOwl.Runtime.Storage;
using KnOwl.Runtime.WebUI;
using KnOwl.WolfAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ControlPlaneHomeModel = KnOwl.ControlPlane.WebUI.Pages.IndexModel;
using DocumentationIndexModel = KnOwl.Documentation.WebUI.Pages.Documentation.IndexModel;
using RuntimeHomeModel = KnOwl.Runtime.WebUI.Pages.IndexModel;
using RuntimeDesignNode = KnOwl.Runtime.Distribution.RuntimeDesignNode;
using RuntimeDesignNodeStatus = KnOwl.Runtime.Distribution.RuntimeDesignNodeStatus;

namespace KnOwl.Tests;

/// <summary>Verifies routed UI behavior, host customization and optional authenticated presentation.</summary>
public sealed class WebUiRouteRenderingCoverageTests
{
    /// <summary>A reader can open the registry without receiving its registration controls.</summary>
    [Fact]
    public async Task RegistryReaderDoesNotSeeWriteForms()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start(authorizer: new RegistryReader());
        using var response = await fixture.Client.GetAsync("/registry");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Backend Registry", html);
        Assert.DoesNotContain("data-registry-form", html);
    }

    private sealed class RegistryReader : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = request.PermissionKey == "knowl.registry.read", Reason = "registry-reader" });
    }

    [Fact]
    public async Task BackendMapRendersContractLinksAndFilterControls()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        using var response = await fixture.Client.GetAsync("/registry/map");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("data-map-filter", html);
        Assert.Contains("data-map-export", html);
        Assert.Contains("/Contracts/Events/Version/11111111-1111-1111-1111-111111111111/versions/22222222-2222-2222-2222-222222222222", html);
        Assert.Contains("/Contracts/Commands/Version/11111111-1111-1111-1111-111111111111/versions/22222222-2222-2222-2222-222222222222", html);
    }

    [Fact]
    public async Task BackendRegistryPageExposesVersionedOwnerLookupsAndNavigation()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        using var response = await fixture.Client.GetAsync("/registry");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Backend Registry", html);
        Assert.Contains("data-registry-base=\"/api/v1/control-plane/registry\"", html);
        Assert.Contains("data-registry-form=\"context\"", html);
        Assert.Contains("data-registry-form=\"service\"", html);
        Assert.Contains("data-registry-form=\"owner\"", html);
        Assert.Contains("data-registry-form=\"capability\"", html);
        Assert.Contains("registry-lookup.js", html);
        Assert.Contains("href=\"/registry\"", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Documentation_create_preserves_native_binding_and_invalid_attempted_values(bool valid)
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var (token, cookie) = await DocumentationAntiforgery(fixture.Client, "/documentation/spaces");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/documentation/spaces?handler=CreateSpace");
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewSpace.Key"] = "ec44-space", ["NewSpace.Name"] = valid ? "EC44 Space" : "",
            ["NewSpace.Description"] = "Attempted documentation", ["__RequestVerificationToken"] = token
        });
        using var response = await fixture.Client.SendAsync(request);
        if (valid)
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var saved = Assert.Single(fixture.State.SavedSpaces);
            Assert.Equal("ec44-space", saved.Key);
            Assert.Equal("EC44 Space", saved.Name);
            Assert.Equal("Attempted documentation", saved.Description);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("name=\"NewSpace.Name\" value=\"\"", html);
            Assert.Contains("value=\"ec44-space\"", html);
            Assert.Contains("Attempted documentation", html);
            Assert.Contains("aria-invalid=\"true\"", html);
            Assert.Empty(fixture.State.SavedSpaces);
        }
    }

    [Fact]
    public async Task Documentation_upload_preserves_multipart_file_and_route_identity()
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var state = fixture.State;
        var url = $"/documentation/spaces/{state.Space.Id}/topics/{state.Topic.Id}/pages/{state.Page.Id}/versions";
        var (token, cookie) = await DocumentationAntiforgery(fixture.Client, url);
        using var request = new HttpRequestMessage(HttpMethod.Post, url + "?handler=UploadVersion");
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent("1.0.1"), "NewVersion.VersionNumber");
        multipart.Add(new StringContent("index.md"), "NewVersion.EntryPath");
        multipart.Add(new StringContent(token), "__RequestVerificationToken");
        multipart.Add(new StringContent("# EC44\n\nVerification.", System.Text.Encoding.UTF8, "text/markdown"), "NewVersion.File", "ec44.md");
        request.Content = multipart;
        using var response = await fixture.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var imported = Assert.Single(state.ImportedVersions);
        Assert.Equal(state.Page.Id, imported.PageId);
        Assert.Equal("1.0.1", imported.Version);
        Assert.Equal("ec44.md", imported.File);
        Assert.Equal("index.md", imported.EntryPath);
        Assert.Equal("# EC44\n\nVerification.", imported.Content);
    }

    [Fact]
    public async Task Documentation_downloads_preserve_content_and_attachment_names()
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var state = fixture.State;
        var prefix = $"/documentation/spaces/{state.Space.Id}/topics/{state.Topic.Id}/pages/{state.Page.Id}/versions/{state.Version.Id}";
        using var source = await fixture.Client.GetAsync(prefix + "/source");
        using var package = await fixture.Client.GetAsync(prefix + "/zip");
        Assert.Equal(HttpStatusCode.OK, source.StatusCode);
        Assert.Contains("overview-1.0.0.md", source.Content.Headers.ContentDisposition!.ToString());
        Assert.Equal("# Overview\n\n## Details\n\nBody", await source.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, package.StatusCode);
        Assert.Contains("docs.zip", package.Content.Headers.ContentDisposition!.ToString());
        Assert.Equal("zip", await package.Content.ReadAsStringAsync());
    }

    private static async Task<(string Token, string Cookie)> DocumentationAntiforgery(HttpClient client, string url)
    {
        using var page = await client.GetAsync(url);
        var html = await page.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "<input(?=[^>]*name=\"__RequestVerificationToken\")[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        var cookie = page.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)).Split(';')[0];
        return (WebUtility.HtmlDecode(token), cookie);
    }

    [Fact]
    public async Task Documentation_browsing_keeps_search_route_context_and_shared_dialog_fields()
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var state = fixture.State;
        var urls = new[]
        {
            "/documentation/spaces",
            $"/documentation/spaces/{state.Space.Id}/topics",
            $"/documentation/spaces/{state.Space.Id}/topics/{state.Topic.Id}/pages",
            $"/documentation/spaces/{state.Space.Id}/topics/{state.Topic.Id}/pages/{state.Page.Id}/versions"
        };
        foreach (var url in urls)
        {
            var html = await fixture.Client.GetStringAsync(url + "?search=ec44-no-match");
            Assert.Contains("name=\"search\" value=\"ec44-no-match\"", html);
            Assert.Contains("data-z-message", html);
            Assert.Contains("data-z-component-dialog", html);
            Assert.Contains("name=\"__RequestVerificationToken\"", html);
            Assert.Contains($"href=\"{url}\"", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("bootstrap.Modal", html);
            Assert.DoesNotContain("<knowl-field", html);
        }
    }

    [Fact]
    public async Task Documentation_reader_composes_shared_search_and_preserves_download_targets()
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var state = fixture.State;
        var prefix = $"/documentation/spaces/{state.Space.Id}/topics/{state.Topic.Id}/pages/{state.Page.Id}/versions/{state.Version.Id}";
        var html = await fixture.Client.GetStringAsync(prefix + "/view");
        Assert.Contains("z-component-card", html);
        Assert.Contains("id=\"documentation-render-search\"", html);
        Assert.Contains("type=\"search\"", html);
        Assert.Contains("data-documentation-search-input", html);
        Assert.Contains(prefix + "/source", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(prefix + "/zip", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("documentation-reader", html);
    }

    [Theory]
    [InlineData("Types/New", "/buttermorph/schema-types/designer?context=")]
    [InlineData("MetadataFields/New", "/buttermorph/metadata-fields/designer?context=")]
    [InlineData("Events", "/buttermorph/payload-schema/designer?context=")]
    public async Task Designer_launch_uses_the_native_popup_without_host_dialog_overrides(string page, string prefix)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync("/Contracts/" + page);
        Assert.Contains($"data-buttermorph-url=\"{prefix}", html);
        Assert.Contains("/buttermorph/buttermorph-host.js", html);
        Assert.True(html.IndexOf("/js/buttermorph-knowl-host", StringComparison.Ordinal) < html.IndexOf("/buttermorph/buttermorph-host.js", StringComparison.Ordinal), "Validate native completion before ButterMorph disposes its popup.");
        Assert.DoesNotContain("id=\"knowl-designer-dialog\"", html);
        Assert.DoesNotContain("knowl-frame-styles-source", html);
        Assert.DoesNotContain("Switch designer color mode", html);
        Assert.DoesNotContain("<knowl-dialog", html);
    }

    [Theory]
    [InlineData("RuntimeEnvironments", "environmentModal")]
    [InlineData("RuntimeNodes", "runtimeWizardModal")]
    [InlineData("ContractArtifacts", "artifactDetailModal")]
    [InlineData("ContractReleases", "releaseModal")]
    public async Task Distribution_dialogs_render_shared_accessible_surfaces_and_native_forms(string page, string dialog)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/{page}");
        Assert.Contains($"id=\"{dialog}\"", html);
        Assert.Contains("data-z-component-dialog", html);
        Assert.Contains($"aria-labelledby=\"{dialog}-title\"", html);
        Assert.Contains("data-z-dialog-close", html);
        if (page != "ContractArtifacts") Assert.Contains("name=\"__RequestVerificationToken\"", html);
        Assert.DoesNotContain("bootstrap.Modal", html);
        Assert.DoesNotContain("<knowl-dialog", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Environment_dialog_keeps_nested_binding_and_invalid_attempted_values(bool valid)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        const string url = "/Contracts/RuntimeEnvironments";
        using var page = await fixture.Client.GetAsync(url);
        var html = await page.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "<input(?=[^>]*name=\"__RequestVerificationToken\")[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        var cookie = page.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)).Split(';')[0];
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Name"] = valid ? "EC36 Test" : "", ["Input.Code"] = "ec36-test",
            ["Input.IsEnabled"] = "false", ["Input.Description"] = "Attempted environment",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token)
        });
        using var response = await fixture.Client.SendAsync(request);
        if (valid)
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var saved = Assert.Single(fixture.State.Environments, x => x.Code == "ec36-test");
            Assert.Equal("EC36 Test", saved.Name);
            Assert.False(saved.IsEnabled);
            Assert.Equal("Attempted environment", saved.Description);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            html = await response.Content.ReadAsStringAsync();
            Assert.Contains("name=\"Input.Name\" value=\"\"", html);
            Assert.Contains("value=\"ec36-test\"", html);
            Assert.Contains("Attempted environment", html);
            Assert.Contains("aria-invalid=\"true\"", html);
            Assert.Contains("if (true) modal.open();", html);
            Assert.DoesNotContain(fixture.State.Environments, x => x.Code == "ec36-test");
        }
    }

    [Fact]
    public async Task Node_wizard_retains_script_targets_inside_shared_status_badges()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync("/Contracts/RuntimeNodes");
        foreach (var id in new[] { "runtimeCredentialStatus", "runtimeInboundCredentialStatus" })
        {
            Assert.Matches($"id=\"{id}\"><span class=\"z-badge", html);
        }
    }

    [Theory]
    [InlineData("RuntimeEnvironments", "No environments match the current search.")]
    [InlineData("RuntimeNodes", "No runtime nodes match the current search.")]
    [InlineData("ContractArtifacts", "No artifact groups match the current search.")]
    [InlineData("ContractReleases", "No matching releases")]
    public async Task Distribution_search_preserves_no_match_feedback_and_clear_action(string catalog, string message)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/{catalog}?search=ec34-unmatched-query");
        Assert.Contains("name=\"search\" value=\"ec34-unmatched-query\"", html);
        Assert.Contains(message, html);
        Assert.Contains(">Clear</span>", html);
        Assert.Contains("data-z-message", html);
    }

    [Fact]
    public async Task Artifact_detail_card_retains_shared_keyboard_activation_and_group_context()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var group = "Event:" + fixture.State.Events.Single().Id.ToString("N");
        var html = await fixture.Client.GetStringAsync("/Contracts/ContractArtifacts?groupKey=" + Uri.EscapeDataString(group));
        Assert.Contains("data-z-card", html);
        Assert.Contains("role=\"button\"", html);
        Assert.Contains("zoorce:card:activate", html);
        Assert.Contains("name=\"groupKey\"", html);
        Assert.DoesNotContain("<knowl-card", html);
    }

    [Fact]
    public async Task Shared_boolean_field_uses_one_accessible_caption()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/Types/Edit/{fixture.State.SchemaTypes.Single().Id}");
        Assert.Single(Regex.Matches(html, "<label[^>]*for=\"Input_IsActive\""));
        Assert.Contains("name=\"Input.IsActive\"", html);
    }

    [Theory]
    [InlineData("Types")]
    [InlineData("Events")]
    [InlineData("Commands")]
    public async Task Shared_edit_form_posts_existing_nested_binding_and_redirects(string catalog)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var id = catalog switch
        {
            "Types" => fixture.State.SchemaTypes.Single().Id,
            "Events" => fixture.State.Events.Single().Id,
            _ => fixture.State.Commands.Single().Id
        };
        using var response = await PostEdit(fixture, catalog, id, "UpdatedContract");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains($"/Contracts/{catalog}/View", response.Headers.Location!.OriginalString);
        var saved = Assert.Single(fixture.State.SavedDefinitions);
        Assert.Equal(id, saved.Id);
        Assert.Equal("UpdatedContract", saved.Name);
        Assert.Equal("Attempted description", saved.Description);
        if (catalog == "Types") Assert.False(saved.Active);
    }

    [Theory]
    [InlineData("Types")]
    [InlineData("Events")]
    [InlineData("Commands")]
    public async Task Invalid_shared_edit_form_keeps_attempted_fields_and_does_not_save(string catalog)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var id = catalog switch
        {
            "Types" => fixture.State.SchemaTypes.Single().Id,
            "Events" => fixture.State.Events.Single().Id,
            _ => fixture.State.Commands.Single().Id
        };
        using var response = await PostEdit(fixture, catalog, id, "");
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Input.Name\" value=\"\"", html);
        Assert.Contains("Attempted description", html);
        Assert.Contains("required", html, StringComparison.OrdinalIgnoreCase);
        Assert.True(html.Contains("aria-invalid=\"true\"", StringComparison.OrdinalIgnoreCase),
            Regex.Match(html, "<input(?=[^>]*name=\"Input.Name\")[^>]*>").Value);
        Assert.DoesNotContain("<knowl-field", html);
        Assert.DoesNotContain("<knowl-card", html);
        Assert.Empty(fixture.State.SavedDefinitions);
    }

    [Fact]
    public async Task Authoring_post_without_anti_forgery_token_remains_rejected()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        using var response = await fixture.Client.PostAsync($"/Contracts/Events/Edit/{fixture.State.Events.Single().Id}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Input.Name"] = "UpdatedContract" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(fixture.State.SavedDefinitions);
    }

    private static async Task<HttpResponseMessage> PostEdit(ControlPlaneWebUiFixture fixture, string catalog, Guid id, string name)
    {
        var url = $"/Contracts/{catalog}/Edit/{id}";
        using var page = await fixture.Client.GetAsync(url);
        var html = await page.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "<input(?=[^>]*name=\"__RequestVerificationToken\")[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        var cookie = page.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)).Split(';')[0];
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Id"] = id.ToString(), ["Input.Name"] = name, ["Input.Description"] = "Attempted description",
            ["Input.IsActive"] = "false", ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token)
        });
        return await fixture.Client.SendAsync(request);
    }

    [Theory]
    [InlineData("MetadataFields", "metadata-fields-search", "No custom fields match the current search.")]
    [InlineData("Types", "types-search", "No data types match the current search.")]
    [InlineData("TypeBundles", "type-bundles-search", "No type bundles match the current search.")]
    [InlineData("TypeMappings", "type-mappings-search", "No type mappings match the current search.")]
    [InlineData("Events", "events-search", "No matching events")]
    [InlineData("Commands", "commands-search", "No matching commands")]
    public async Task Catalog_search_preserves_get_binding_and_no_match_feedback(string catalog, string id, string emptyMessage)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/{catalog}?search=unmatched-catalog-query");
        Assert.Contains("method=\"get\"", html);
        Assert.Contains($"id=\"{id}\"", html);
        Assert.Contains("name=\"search\"", html);
        Assert.Contains("value=\"unmatched-catalog-query\"", html);
        Assert.Contains(emptyMessage, html);
        Assert.Contains("0 of ", html);
        Assert.Contains(">Clear</span>", html);
        Assert.DoesNotContain("od-item-card", html);
    }

    [Theory]
    [InlineData("MetadataFields", "Classification", "PII Classification")]
    [InlineData("Types", "customer", "Customer Reference")]
    [InlineData("Events", "customer", "Customer Created")]
    [InlineData("Commands", "register", "Register Customer")]
    [InlineData("TypeMappings", "csharp", "CSharp mapping")]
    [InlineData("TypeBundles", "shared", "Shared types")]
    public async Task Catalog_search_keeps_matching_items_and_existing_counts(string catalog, string search, string title)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/{catalog}?search={search}");
        Assert.Contains(title, html);
        Assert.Contains("1 of 1", html);
    }

    [Theory]
    [InlineData("MetadataFields", "Deactivate")]
    [InlineData("Types", "Deactivate")]
    [InlineData("TypeBundles", "Deactivate")]
    [InlineData("TypeMappings", "Deactivate")]
    [InlineData("Events", "Delete")]
    [InlineData("Commands", "Delete")]
    public async Task Shared_catalog_menus_retain_native_post_handlers_and_anti_forgery(string catalog, string handler)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var html = await fixture.Client.GetStringAsync($"/Contracts/{catalog}");
        Assert.Contains("data-knowl-menu-trigger", html);
        Assert.Contains("data-knowl-menu-popover", html);
        Assert.Contains("role=\"menu\"", html);
        Assert.Contains("role=\"menuitem\"", html);
        Assert.Contains("method=\"post\"", html);
        Assert.Contains("handler=" + handler, html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);
        Assert.DoesNotContain("data-bs-toggle=\"dropdown\"", html);
    }

    [Fact]
    public async Task System_type_menu_does_not_offer_mutating_actions()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        fixture.State.SchemaTypes.Single().IsSystem = true;
        var html = await fixture.Client.GetStringAsync("/Contracts/Types");
        Assert.Contains("System", html);
        Assert.DoesNotContain("handler=Deactivate", html);
        Assert.DoesNotContain(">Edit</a>", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Version_catalog_review_actions_target_the_version_handler(bool eventKind)
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var definitionId = eventKind ? fixture.State.Events.Single().Id : fixture.State.Commands.Single().Id;
        var versionId = eventKind ? fixture.State.Events.Single().Versions.First().Id : fixture.State.Commands.Single().Versions.First().Id;
        var catalog = eventKind ? "Events" : "Commands";
        var html = await fixture.Client.GetStringAsync($"/Contracts/{catalog}/View?id={definitionId}");
        var form = Regex.Match(html, "<form[^>]*action=\"([^\"]*handler=RequestReview[^\"]*)\"");
        Assert.True(form.Success, "The item menu must retain the native review request form.");
        Assert.Contains($"/{catalog}/Version/{definitionId}/versions/{versionId}", WebUtility.HtmlDecode(form.Groups[1].Value), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("knowl-menu-divider", html);
    }

    [Fact]
    public async Task ControlPlaneWebUiRoutesRenderWithRepresentativeData()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start();
        var state = fixture.State;
        var type = state.SchemaTypes.Single(x => x.Key == "customer-reference");
        var typeVersion = type.Versions.First();
        var field = state.MetadataFields.Single();
        var fieldVersion = field.Versions.First();
        var eventDefinition = state.Events.Single();
        var eventVersion = eventDefinition.Versions.First();
        var command = state.Commands.Single();
        var commandVersion = command.Versions.First();
        var release = state.Releases.Single();
        var artifactGroupKey = $"Event:{eventDefinition.Id:N}";

        var urls = new[]
        {
            "/",
            "/Privacy",
            "/Apis",
            "/Apis/Rest",
            "/Apis/Grpc",
            "/Contracts/Schemas",
            "/Contracts/Types",
            $"/Contracts/Types/View/{type.Id}",
            $"/Contracts/Types/Version/{type.Id}/versions/{typeVersion.Id}",
            "/Contracts/Types/New",
            $"/Contracts/Types/Edit/{type.Id}",
            $"/Contracts/Types/NewVersion/{type.Id}",
            "/Contracts/MetadataFields",
            $"/Contracts/MetadataFields/View/{field.Id}",
            $"/Contracts/MetadataFields/Version/{field.Id}/versions/{fieldVersion.Id}",
            "/Contracts/MetadataFields/New",
            $"/Contracts/MetadataFields/Edit/{field.Id}",
            "/Contracts/TypeMappings",
            "/Contracts/TypeBundles",
            "/Contracts/Events",
            $"/Contracts/Events/View?id={eventDefinition.Id}",
            $"/Contracts/Events/Version/{eventDefinition.Id}/versions/{eventVersion.Id}",
            "/Contracts/Events/New",
            $"/Contracts/Events/Edit/{eventDefinition.Id}",
            $"/Contracts/Events/NewVersion/{eventDefinition.Id}",
            "/Contracts/Commands",
            $"/Contracts/Commands/View?id={command.Id}",
            $"/Contracts/Commands/Version/{command.Id}/versions/{commandVersion.Id}",
            "/Contracts/Commands/New",
            $"/Contracts/Commands/Edit/{command.Id}",
            $"/Contracts/Commands/NewVersion/{command.Id}",
            "/Contracts/RuntimeEnvironments",
            "/Contracts/RuntimeNodes",
            "/Contracts/ContractArtifacts",
            $"/Contracts/ContractArtifacts?groupKey={artifactGroupKey}",
            "/Contracts/ContractReleases",
            $"/Contracts/ContractReleases/View?id={release.Id}",
            "/Nuget/Packages",
            "/Nuget/Config"
        };

        foreach (var url in urls)
        {
            using var response = await fixture.Client.GetAsync(url);
            var html = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Found, $"{url} returned {response.StatusCode}. {html}");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Assert.Contains("<", html);
            }
        }
    }

    [Fact]
    public async Task RuntimeWebUiRoutesRenderWithRepresentativeData()
    {
        await using var fixture = await RuntimeWebUiFixture.Start();
        var artifactId = fixture.State.Artifacts.First().Id;

        foreach (var url in new[] { "/", "/Artifacts", $"/Artifacts/View/{artifactId}", "/ControlPlanes" })
        {
            using var response = await fixture.Client.GetAsync(url);
            var html = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Found, $"{url} returned {response.StatusCode}. {html}");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Assert.Contains("<", html);
                Assert.DoesNotContain("asp-append-version", html);
            }
        }
    }

    [Fact]
    public async Task ControlPlaneLayoutShowsGuestWithoutLogoutWhenWolfAuthIsNotRegistered()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start(authenticated: true);

        var html = await fixture.Client.GetStringAsync("/");

        Assert.Contains("data-z-user-menu", html);
        Assert.Contains("Not signed in", html);
        Assert.DoesNotContain("Sign out", html);
    }

    [Fact]
    public async Task ControlPlaneLayoutShowsUserMenuWhenWolfAuthIsRegistered()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start(authenticated: true, registerWolfAuth: true);

        var html = await fixture.Client.GetStringAsync("/");

        Assert.Contains("data-z-user-menu", html);
        Assert.Contains("Test User", html);
        Assert.Contains("Sign out", html);
    }

    [Fact]
    public async Task ControlPlaneHomeUsesConfiguredContentAndNavigationPath()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start(configureHome: home =>
        {
            home.Path = "/company/home";
            home.RedirectRootToPath = false;
            home.Title = "Company Contract Hub";
            home.Subtitle = "Custom host landing copy.";
            home.QuickAccessCards.Clear();
            home.QuickAccessCards.Add(new KnOwlHomeCardOptions("Company Docs", "Host-owned documentation.", "/company/docs", "book", "#2563eb"));
        });

        var html = await fixture.Client.GetStringAsync("/");

        Assert.Contains("href=\"/company/home\"", html);
        Assert.Contains("Company Contract Hub", html);
        Assert.Contains("Custom host landing copy.", html);
        Assert.Contains("Company Docs", html);
        Assert.Contains("/company/docs", html);
    }

    [Fact]
    public async Task ControlPlaneHomeCanRedirectToHostOwnedPage()
    {
        await using var fixture = await ControlPlaneWebUiFixture.Start(configureHome: home => home.Path = "/company/home");

        using var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/company/home", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task RuntimeLayoutShowsGuestWithoutLogoutWhenWolfAuthIsNotRegistered()
    {
        await using var fixture = await RuntimeWebUiFixture.Start(authenticated: true);

        var html = await fixture.Client.GetStringAsync("/");

        Assert.Contains("data-z-user-menu", html);
        Assert.Contains("Not signed in", html);
        Assert.DoesNotContain("Sign out", html);
    }

    [Fact]
    public async Task RuntimeHomeUsesConfiguredContentAndNavigationPath()
    {
        await using var fixture = await RuntimeWebUiFixture.Start(configureHome: home =>
        {
            home.Path = "/runtime/landing";
            home.RedirectRootToPath = false;
            home.Title = "Runtime Console";
            home.Subtitle = "Custom runtime landing copy.";
            home.EndpointRoutes.Clear();
            home.EndpointRoutes.Add("GET /custom/runtime/catalog");
        });

        var html = await fixture.Client.GetStringAsync("/");

        Assert.Contains("href=\"/runtime/landing\"", html);
        Assert.Contains("Runtime Console", html);
        Assert.Contains("Custom runtime landing copy.", html);
        Assert.Contains("GET /custom/runtime/catalog", html);
    }

    [Fact]
    public async Task DocumentationWebUiRoutesRenderWithRepresentativeData()
    {
        await using var fixture = await DocumentationWebUiFixture.Start();
        var state = fixture.State;
        var space = state.Space;
        var topic = state.Topic;
        var page = state.Page;
        var version = state.Version;

        var urls = new[]
        {
            "/documentation",
            "/documentation/spaces",
            $"/documentation/{space.Id}",
            $"/documentation/spaces/{space.Id}/topics",
            $"/documentation/topics/{topic.Id}",
            $"/documentation/spaces/{space.Id}/topics/{topic.Id}/pages",
            $"/documentation/pages/{page.Id}",
            $"/documentation/spaces/{space.Id}/topics/{topic.Id}/pages/{page.Id}/versions",
            $"/documentation/view/{space.Key}/{topic.Key}/{page.Key}",
            $"/documentation/view/{space.Key}/{topic.Key}/{page.Key}/1.0.0",
            $"/documentation/spaces/{space.Id}/topics/{topic.Id}/pages/{page.Id}/versions/{version.Id}/view",
            $"/documentation/spaces/{space.Id}/topics/{topic.Id}/pages/{page.Id}/versions/{version.Id}/source",
            $"/documentation/spaces/{space.Id}/topics/{topic.Id}/pages/{page.Id}/versions/{version.Id}/zip"
        };

        foreach (var url in urls)
        {
            using var response = await fixture.Client.GetAsync(url);
            var html = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Found, $"{url} returned {response.StatusCode}. {html}");
            if (response.StatusCode == HttpStatusCode.OK
                && !url.EndsWith("/source", StringComparison.Ordinal)
                && !url.EndsWith("/zip", StringComparison.Ordinal))
            {
                Assert.Contains("<", html);
            }
        }
    }

    private sealed class ControlPlaneWebUiFixture : IAsyncDisposable
    {
        private readonly WebApplication app;

        private ControlPlaneWebUiFixture(WebApplication app, HttpClient client, ControlPlaneWebUiState state)
        {
            this.app = app;
            Client = client;
            State = state;
        }

        public HttpClient Client { get; }
        public ControlPlaneWebUiState State { get; }

        public static async Task<ControlPlaneWebUiFixture> Start(
            bool authenticated = false,
            bool registerWolfAuth = false,
            Action<KnOwlControlPlaneHomeOptions>? configureHome = null,
            IKnOwlAuthorizer? authorizer = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddKnOwlFixtureAuthorization();
            if (authorizer is not null) builder.Services.AddSingleton(authorizer);
            builder.WebHost.UseTestServer();
            builder.Services.AddRazorPages().AddApplicationPart(typeof(ControlPlaneHomeModel).Assembly);
            builder.Services.AddKnOwlControlPlaneWebUI(configureHome: configureHome);
            if (registerWolfAuth)
            {
                builder.Services.AddSingleton<IKnOwlWolfAuthRegistration, TestWolfAuthRegistration>();
            }

            var state = new ControlPlaneWebUiState();
            builder.Services.AddSingleton(state);
            builder.Services.AddSingleton<ISchemaTypeInteractionService>(state);
            builder.Services.AddSingleton<IContractFieldMetadataInteractionService>(state);
            builder.Services.AddSingleton<IEventInteractionService>(state);
            builder.Services.AddSingleton<ICommandInteractionService>(state);
            builder.Services.AddSingleton<IContractVersionPromotionService>(state);
            builder.Services.AddSingleton<IContractArtifactRepository>(state);
            builder.Services.AddSingleton<IContractArtifactBuilder>(state);
            builder.Services.AddSingleton<ILanguageTypeMappingInteractionService>(state);
            builder.Services.AddSingleton<ILanguageTypeBundleInteractionService>(state);
            builder.Services.AddSingleton<IRuntimeEnvironmentRepository>(state);
            builder.Services.AddSingleton<IRuntimeNodeRepository>(state);
            builder.Services.AddSingleton<IRuntimeNodeConnectionInteractionService>(state);
            builder.Services.AddSingleton<IContractReleaseRepository>(state);
            builder.Services.AddSingleton<IContractReleaseExecutionService>(state);
            builder.Services.AddSingleton<IArtifactDeliveryInteractionService>(state);

            var app = builder.Build();
            if (authenticated)
            {
                app.Use(TestUser);
            }

            app.MapRazorPages();
            await app.StartAsync();
            return new ControlPlaneWebUiFixture(app, app.GetTestClient(), state);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class RuntimeWebUiFixture : IAsyncDisposable
    {
        private readonly WebApplication app;

        private RuntimeWebUiFixture(WebApplication app, HttpClient client, RuntimeWebUiState state)
        {
            this.app = app;
            Client = client;
            State = state;
        }

        public HttpClient Client { get; }
        public RuntimeWebUiState State { get; }

        public static async Task<RuntimeWebUiFixture> Start(
            bool authenticated = false,
            bool registerWolfAuth = false,
            Action<KnOwlRuntimeHomeOptions>? configureHome = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddKnOwlFixtureAuthorization();
            builder.WebHost.UseTestServer();
            builder.Services.AddRazorPages().AddApplicationPart(typeof(RuntimeHomeModel).Assembly);
            builder.Services.AddKnOwlRuntimeWebUI(configureHome: configureHome);
            if (registerWolfAuth)
            {
                builder.Services.AddSingleton<IKnOwlWolfAuthRegistration, TestWolfAuthRegistration>();
            }

            var state = new RuntimeWebUiState();
            builder.Services.AddSingleton(state);
            builder.Services.AddSingleton<IRuntimeContractCatalogService>(state);
            builder.Services.AddSingleton<IRuntimeDesignNodeRepository>(state);
            builder.Services.AddSingleton<IRuntimeDesignNodeConnectionService>(state);

            var app = builder.Build();
            if (authenticated)
            {
                app.Use(TestUser);
            }

            app.MapRazorPages();
            await app.StartAsync();
            return new RuntimeWebUiFixture(app, app.GetTestClient(), state);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class TestWolfAuthRegistration : IKnOwlWolfAuthRegistration;

    private static async Task TestUser(HttpContext context, RequestDelegate next)
    {
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "Test User"),
                new Claim(ClaimTypes.Email, "test.user@example.test")
            ],
            "test"));
        await next(context);
    }

    private sealed class DocumentationWebUiFixture : IAsyncDisposable
    {
        private readonly WebApplication app;

        private DocumentationWebUiFixture(WebApplication app, HttpClient client, DocumentationWebUiState state)
        {
            this.app = app;
            Client = client;
            State = state;
        }

        public HttpClient Client { get; }
        public DocumentationWebUiState State { get; }

        public static async Task<DocumentationWebUiFixture> Start()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddKnOwlFixtureAuthorization();
            builder.WebHost.UseTestServer();
            builder.Services.AddRazorPages().AddApplicationPart(typeof(DocumentationIndexModel).Assembly);
            builder.Services.AddKnOwlDocumentationWebUI();
            var state = new DocumentationWebUiState();
            builder.Services.AddSingleton<IDocumentationInteractionService>(state);

            var app = builder.Build();
            app.MapRazorPages();
            await app.StartAsync();
            return new DocumentationWebUiFixture(app, app.GetTestClient(), state);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class ControlPlaneWebUiState :
        ISchemaTypeInteractionService,
        IContractFieldMetadataInteractionService,
        IEventInteractionService,
        ICommandInteractionService,
        IContractVersionPromotionService,
        IContractArtifactRepository,
        IContractArtifactBuilder,
        ILanguageTypeMappingInteractionService,
        ILanguageTypeBundleInteractionService,
        IRuntimeEnvironmentRepository,
        IRuntimeNodeRepository,
        IRuntimeNodeConnectionInteractionService,
        IContractReleaseRepository,
        IContractReleaseExecutionService,
        IArtifactDeliveryInteractionService
    {
        public ControlPlaneWebUiState()
        {
            LanguageTypeMappings.Add(new LanguageTypeMappingDefinition { Key = "csharp", Name = "CSharp mapping", LanguageKey = "csharp" });
            LanguageTypeBundles.Add(new LanguageTypeBundleDefinition { AssemblyId = "shared", AssemblyKey = "Shared types", AssemblyVersion = "1.0.0", LanguageKey = "csharp" });
            var now = DateTime.UtcNow;
            var type = new SchemaTypeDefinition { Name = "Customer Reference", Key = "customer-reference", Description = "Reusable customer key.", CreatedAtUtc = now, UpdatedAtUtc = now };
            type.Versions.Add(new SchemaTypeVersion { SchemaTypeDefinitionId = type.Id, VersionNumber = "1.0.0", DefinitionJson = """{"type":"string"}""", Comment = "Initial", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now });
            SchemaTypes.Add(type);

            var metadata = new ContractFieldMetadataDefinition { Name = "PII Classification", Key = "pii-classification", Description = "Data sensitivity.", CreatedAtUtc = now, UpdatedAtUtc = now };
            metadata.Versions.Add(new ContractFieldMetadataVersion { ContractFieldMetadataDefinitionId = metadata.Id, VersionNumber = "1.0.0", DefinitionJson = """{"scope":["events","commands"],"dataType":"string","required":true,"allowedValues":["public","confidential"]}""", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now });
            MetadataFields.Add(metadata);

            var eventDefinition = new EventDefinition { Name = "Customer Created", Key = "customer.created", Description = "Customer lifecycle event.", CreatedAtUtc = now, UpdatedAtUtc = now };
            var eventVersion = new EventVersion { EventDefinition = eventDefinition, EventDefinitionId = eventDefinition.Id, VersionNumber = "1.0.0", PayloadSchemaJson = """{"type":"object","properties":{"customerId":{"type":"string"}}}""", Comment = "Initial", Status = ContractVersionStatus.Deployed, CreatedAtUtc = now, UpdatedAtUtc = now, DeployedAtUtc = now };
            eventDefinition.Versions.Add(eventVersion);
            Events.Add(eventDefinition);

            var command = new CommandDefinition { Name = "Register Customer", Key = "customer.register", Description = "Registers a customer.", CreatedAtUtc = now, UpdatedAtUtc = now };
            var commandVersion = new CommandVersion { CommandDefinition = command, CommandDefinitionId = command.Id, VersionNumber = "1.0.0", PayloadSchemaJson = """{"type":"object"}""", ReplyPayloadSchemaJson = """{"type":"object","properties":{"accepted":{"type":"boolean"}}}""", Comment = "Initial", Status = ContractVersionStatus.Approved, CreatedAtUtc = now, UpdatedAtUtc = now, ApprovedAtUtc = now };
            command.Versions.Add(commandVersion);
            Commands.Add(command);

            var environment = new RuntimeEnvironment { Name = "Development", Code = "dev", Description = "Development environment.", IsEnabled = true, CreatedAtUtc = now, UpdatedAtUtc = now };
            Environments.Add(environment);

            var runtime = new RuntimeNode
            {
                Name = "Local Runtime",
                Code = "local-runtime",
                EnvironmentId = environment.Id,
                Environment = environment,
                EnvironmentName = environment.Name,
                DistributionMode = DistributionMode.Hybrid,
                EndpointBaseUri = "https://runtime.example.test",
                EndpointApiPath = "/api/v1/runtime",
                Status = RuntimeNodeStatus.Active,
                IsEnabled = true,
                Description = "Local validation runtime.",
                InboundCredentialStatus = ConnectionCredentialStatus.Active,
                InboundClientId = "runtime-inbound",
                InboundKeyId = "runtime-kid",
                InboundAllowedScopes = "knowl.control-plane.pull",
                OutboundCredentialStatus = ConnectionCredentialStatus.Active,
                OutboundClientId = "runtime-outbound",
                OutboundKeyId = "runtime-outbound-kid",
                OutboundRequestedScopes = "knowl.runtime.push",
                RegisteredAtUtc = now,
                LastUpdatedAtUtc = now
            };
            environment.RuntimeNodes.Add(runtime);
            RuntimeNodes.Add(runtime);

            var eventArtifact = CreateArtifact(ContractArtifactType.Event, eventDefinition.Id, eventVersion.Id, eventDefinition.Name, eventDefinition.Key, eventVersion.VersionNumber, eventDefinition.Description, eventVersion.PayloadSchemaJson);
            var commandArtifact = CreateArtifact(ContractArtifactType.Command, command.Id, commandVersion.Id, command.Name, command.Key, commandVersion.VersionNumber, command.Description, CommandArtifactPayloadDocument.Compose(commandVersion.PayloadSchemaJson, commandVersion.ReplyPayloadSchemaJson));
            Artifacts.Add(eventArtifact);
            Artifacts.Add(commandArtifact);

            var release = new ContractRelease { Name = "Customer Release", Description = "Customer release bundle.", Status = ContractReleaseStatus.InProgress, CreatedAtUtc = now };
            var eventItem = new ContractReleaseItem { Release = release, ReleaseId = release.Id, Artifact = eventArtifact, ArtifactId = eventArtifact.Id, CreatedAtUtc = now };
            var commandItem = new ContractReleaseItem { Release = release, ReleaseId = release.Id, Artifact = commandArtifact, ArtifactId = commandArtifact.Id, CreatedAtUtc = now };
            release.Items.Add(eventItem);
            release.Items.Add(commandItem);
            release.Targets.Add(new ContractReleaseTarget
            {
                Release = release,
                ReleaseId = release.Id,
                ReleaseItem = eventItem,
                ReleaseItemId = eventItem.Id,
                Artifact = eventArtifact,
                ArtifactId = eventArtifact.Id,
                RuntimeNode = runtime,
                RuntimeNodeId = runtime.Id,
                RolloutGroup = "Manual",
                Status = ContractReleaseTargetStatus.AvailableForPull,
                AssignedAtUtc = now,
                AvailableAtUtc = now,
                Attempts =
                {
                    new ContractReleaseAttempt
                    {
                        Action = "Pull",
                        InitiatedBy = "test",
                        StartedAtUtc = now,
                        FinishedAtUtc = now,
                        Succeeded = true,
                        ExternalReference = "runtime-artifact"
                    }
                }
            });
            release.Targets.Add(new ContractReleaseTarget
            {
                Release = release,
                ReleaseId = release.Id,
                ReleaseItem = commandItem,
                ReleaseItemId = commandItem.Id,
                Artifact = commandArtifact,
                ArtifactId = commandArtifact.Id,
                RuntimeNode = runtime,
                RuntimeNodeId = runtime.Id,
                RolloutGroup = "Manual",
                Status = ContractReleaseTargetStatus.Activated,
                ActivationStatus = ContractReleaseActivationStatus.Activated,
                AssignedAtUtc = now,
                ActivatedAtUtc = now
            });
            Releases.Add(release);
        }

        public List<SchemaTypeDefinition> SchemaTypes { get; } = [];
        public List<(Guid Id, string Name, string? Description, bool? Active)> SavedDefinitions { get; } = [];
        public List<ContractFieldMetadataDefinition> MetadataFields { get; } = [];
        public List<EventDefinition> Events { get; } = [];
        public List<CommandDefinition> Commands { get; } = [];
        public List<ContractArtifact> Artifacts { get; } = [];
        public List<LanguageTypeMappingDefinition> LanguageTypeMappings { get; } = [];
        public List<LanguageTypeBundleDefinition> LanguageTypeBundles { get; } = [];
        public List<RuntimeEnvironment> Environments { get; } = [];
        public List<RuntimeNode> RuntimeNodes { get; } = [];
        public List<ContractRelease> Releases { get; } = [];

        Task<IReadOnlyList<SchemaTypeDefinition>> ISchemaTypeInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SchemaTypeDefinition>>(SchemaTypes);
        Task<IReadOnlyList<SchemaTypeVersion>> ISchemaTypeInteractionService.GetActiveVersions(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SchemaTypeVersion>>(SchemaTypes.SelectMany(x => x.Versions).Where(x => x.IsActive).ToArray());
        Task<SchemaTypeDefinition?> ISchemaTypeInteractionService.GetById(Guid id, bool includeVersions, CancellationToken cancellationToken) => Task.FromResult(SchemaTypes.FirstOrDefault(x => x.Id == id));
        Task<SchemaTypeVersion?> ISchemaTypeInteractionService.GetVersionById(Guid versionId, CancellationToken cancellationToken) => Task.FromResult(SchemaTypes.SelectMany(x => x.Versions).FirstOrDefault(x => x.Id == versionId));
        Task<bool> ISchemaTypeInteractionService.KeyExists(string key, Guid? excludingId, CancellationToken cancellationToken) => Task.FromResult(false);
        Task<bool> ISchemaTypeInteractionService.VersionExists(Guid typeId, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(false);
        Task ISchemaTypeInteractionService.Create(SchemaTypeDefinition schemaType, CancellationToken cancellationToken) => Task.CompletedTask;
        Task ISchemaTypeInteractionService.UpdateDefinition(Guid id, string key, string name, string? description, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken)
        {
            SavedDefinitions.Add((id, name, description, isActive));
            return Task.CompletedTask;
        }
        Task ISchemaTypeInteractionService.AddVersion(Guid typeId, SchemaTypeVersion version, CancellationToken cancellationToken) => Task.CompletedTask;
        Task ISchemaTypeInteractionService.SetVersionActive(Guid typeId, Guid versionId, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<ContractFieldMetadataDefinition>> IContractFieldMetadataInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractFieldMetadataDefinition>>(MetadataFields);
        Task<IReadOnlyList<ContractFieldMetadataDefinition>> IContractFieldMetadataInteractionService.GetActive(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractFieldMetadataDefinition>>(MetadataFields.Where(x => x.IsActive).ToArray());
        Task<ContractFieldMetadataDefinition?> IContractFieldMetadataInteractionService.GetById(Guid id, bool includeVersions, CancellationToken cancellationToken) => Task.FromResult(MetadataFields.FirstOrDefault(x => x.Id == id));
        Task<bool> IContractFieldMetadataInteractionService.KeyExists(string key, Guid? excludingId, CancellationToken cancellationToken) => Task.FromResult(false);
        Task<bool> IContractFieldMetadataInteractionService.VersionExists(Guid metadataFieldId, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(false);
        Task IContractFieldMetadataInteractionService.Create(ContractFieldMetadataDefinition metadataField, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IContractFieldMetadataInteractionService.UpdateDefinition(Guid id, string key, string name, string? description, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IContractFieldMetadataInteractionService.UpsertVersion(Guid metadataFieldId, ContractFieldMetadataVersion version, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IContractFieldMetadataInteractionService.SetVersionActive(Guid metadataFieldId, Guid versionId, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<EventDefinition>> IEventInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<EventDefinition>>(Events);
        Task<EventDefinition?> IEventInteractionService.GetById(Guid id, bool includeVersions, CancellationToken cancellationToken) => Task.FromResult(Events.FirstOrDefault(x => x.Id == id));
        Task<EventVersion?> IEventInteractionService.GetVersionById(Guid versionId, CancellationToken cancellationToken) => Task.FromResult(Events.SelectMany(x => x.Versions).FirstOrDefault(x => x.Id == versionId));
        Task<bool> IEventInteractionService.VersionExists(Guid eventId, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(false);
        Task IEventInteractionService.Create(EventDefinition eventDefinition, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IEventInteractionService.UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken)
        {
            SavedDefinitions.Add((id, name, description, null));
            return Task.CompletedTask;
        }
        Task IEventInteractionService.AddVersion(Guid eventId, EventVersion version, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IEventInteractionService.Delete(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<CommandDefinition>> ICommandInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CommandDefinition>>(Commands);
        Task<CommandDefinition?> ICommandInteractionService.GetById(Guid id, bool includeVersions, CancellationToken cancellationToken) => Task.FromResult(Commands.FirstOrDefault(x => x.Id == id));
        Task<CommandVersion?> ICommandInteractionService.GetVersionById(Guid versionId, CancellationToken cancellationToken) => Task.FromResult(Commands.SelectMany(x => x.Versions).FirstOrDefault(x => x.Id == versionId));
        Task<bool> ICommandInteractionService.VersionExists(Guid commandId, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(false);
        Task ICommandInteractionService.Create(CommandDefinition commandDefinition, CancellationToken cancellationToken) => Task.CompletedTask;
        Task ICommandInteractionService.UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken)
        {
            SavedDefinitions.Add((id, name, description, null));
            return Task.CompletedTask;
        }
        Task ICommandInteractionService.AddVersion(Guid commandId, CommandVersion version, CancellationToken cancellationToken) => Task.CompletedTask;
        Task ICommandInteractionService.Delete(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        Task IContractVersionPromotionService.TransitionEventVersion(Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IContractVersionPromotionService.TransitionCommandVersion(Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken) => Task.CompletedTask;
        IReadOnlyCollection<ContractVersionStatus> IContractVersionPromotionService.GetAllowedTargets(ContractVersionStatus currentStatus) => [ContractVersionStatus.InReview, ContractVersionStatus.Approved, ContractVersionStatus.Abandoned];

        Task<IReadOnlyList<ContractArtifact>> IContractArtifactRepository.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractArtifact>>(Artifacts);
        Task<IReadOnlyList<ContractArtifact>> IContractArtifactRepository.GetDeployed(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractArtifact>>(Artifacts);
        Task<ContractArtifact?> IContractArtifactRepository.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.Id == id));
        Task<IReadOnlyList<ContractArtifact>> IContractArtifactRepository.GetByIds(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractArtifact>>(Artifacts.Where(x => ids.Contains(x.Id)).ToArray());
        Task<ContractArtifact?> IContractArtifactRepository.GetBySourceVersion(ContractArtifactType artifactType, Guid versionId, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.VersionId == versionId));
        Task<ContractArtifact?> IContractArtifactRepository.GetByIdentity(ContractArtifactType artifactType, string topic, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic && x.VersionNumber == versionNumber));
        Task<ContractArtifact?> IContractArtifactRepository.GetDeployedByIdentity(ContractArtifactType artifactType, string topic, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic && x.VersionNumber == versionNumber));
        Task<ContractArtifact?> IContractArtifactRepository.GetLatestDeployed(ContractArtifactType artifactType, string topic, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic));
        Task IContractArtifactRepository.Create(ContractArtifact artifact, CancellationToken cancellationToken) => Task.CompletedTask;
        Task<ContractArtifact> IContractArtifactBuilder.BuildEventArtifact(Guid versionId, CancellationToken cancellationToken) => Task.FromResult(Artifacts.First(x => x.ArtifactType == ContractArtifactType.Event));
        Task<IReadOnlyList<ContractArtifact>> IContractArtifactBuilder.BuildCommandArtifacts(Guid versionId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractArtifact>>([Artifacts.First(x => x.ArtifactType == ContractArtifactType.Command)]);
        Task<ContractArtifact> IContractArtifactBuilder.BuildCommandArtifact(Guid versionId, CancellationToken cancellationToken) => Task.FromResult(Artifacts.First(x => x.ArtifactType == ContractArtifactType.Command));

        Task<IReadOnlyList<LanguageTypeMappingDefinition>> ILanguageTypeMappingInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LanguageTypeMappingDefinition>>(LanguageTypeMappings);
        Task<IReadOnlyList<LanguageTypeMappingDefinition>> ILanguageTypeMappingInteractionService.GetActive(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LanguageTypeMappingDefinition>>(LanguageTypeMappings.Where(x => x.IsActive).ToArray());
        Task<LanguageTypeMappingDefinition?> ILanguageTypeMappingInteractionService.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(LanguageTypeMappings.FirstOrDefault(x => x.Id == id));
        Task<LanguageTypeMappingDefinition?> ILanguageTypeMappingInteractionService.GetByKey(string key, CancellationToken cancellationToken) => Task.FromResult(LanguageTypeMappings.FirstOrDefault(x => x.Key == key));
        Task ILanguageTypeMappingInteractionService.Upsert(LanguageTypeMappingDefinition mapping, CancellationToken cancellationToken)
        {
            LanguageTypeMappings.RemoveAll(x => x.Key == mapping.Key);
            LanguageTypeMappings.Add(mapping);
            return Task.CompletedTask;
        }
        Task ILanguageTypeMappingInteractionService.SetActive(Guid id, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken)
        {
            var mapping = LanguageTypeMappings.FirstOrDefault(x => x.Id == id);
            if (mapping is not null)
            {
                mapping.IsActive = isActive;
                mapping.UpdatedAtUtc = updatedAtUtc;
            }

            return Task.CompletedTask;
        }

        Task<IReadOnlyList<LanguageTypeBundleDefinition>> ILanguageTypeBundleInteractionService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LanguageTypeBundleDefinition>>(LanguageTypeBundles);
        Task<IReadOnlyList<LanguageTypeBundleDefinition>> ILanguageTypeBundleInteractionService.GetActive(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LanguageTypeBundleDefinition>>(LanguageTypeBundles.Where(x => x.IsActive).ToArray());
        Task<LanguageTypeBundleDefinition?> ILanguageTypeBundleInteractionService.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(LanguageTypeBundles.FirstOrDefault(x => x.Id == id));
        Task<LanguageTypeBundleDefinition?> ILanguageTypeBundleInteractionService.GetByAssemblyId(string assemblyId, CancellationToken cancellationToken) => Task.FromResult(LanguageTypeBundles.FirstOrDefault(x => x.AssemblyId == assemblyId));
        Task ILanguageTypeBundleInteractionService.Upsert(LanguageTypeBundleDefinition bundle, CancellationToken cancellationToken)
        {
            LanguageTypeBundles.RemoveAll(x => x.AssemblyId == bundle.AssemblyId);
            LanguageTypeBundles.Add(bundle);
            return Task.CompletedTask;
        }
        Task ILanguageTypeBundleInteractionService.SetActive(Guid id, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken)
        {
            var bundle = LanguageTypeBundles.FirstOrDefault(x => x.Id == id);
            if (bundle is not null)
            {
                bundle.IsActive = isActive;
                bundle.UpdatedAtUtc = updatedAtUtc;
            }

            return Task.CompletedTask;
        }

        Task<IReadOnlyList<RuntimeEnvironment>> IRuntimeEnvironmentRepository.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeEnvironment>>(Environments);
        Task<IReadOnlyList<RuntimeEnvironment>> IRuntimeEnvironmentRepository.GetEnabled(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeEnvironment>>(Environments.Where(x => x.IsEnabled).ToArray());
        Task<RuntimeEnvironment?> IRuntimeEnvironmentRepository.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(Environments.FirstOrDefault(x => x.Id == id));
        Task IRuntimeEnvironmentRepository.Create(RuntimeEnvironment environment, CancellationToken cancellationToken)
        {
            Environments.Add(environment);
            return Task.CompletedTask;
        }
        Task IRuntimeEnvironmentRepository.Update(RuntimeEnvironment environment, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<RuntimeNode>> IRuntimeNodeRepository.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeNode>>(RuntimeNodes);
        Task<IReadOnlyList<RuntimeNode>> IRuntimeNodeRepository.GetActiveEnabled(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeNode>>(RuntimeNodes.Where(x => x.IsEnabled && !x.IsDeleted).ToArray());
        Task<RuntimeNode?> IRuntimeNodeRepository.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(RuntimeNodes.FirstOrDefault(x => x.Id == id));
        Task<RuntimeNode?> IRuntimeNodeRepository.GetByCode(string code, CancellationToken cancellationToken) => Task.FromResult(RuntimeNodes.FirstOrDefault(x => x.Code == code));
        Task<RuntimeNode?> IRuntimeNodeRepository.GetByInboundClientId(string clientId, CancellationToken cancellationToken) => Task.FromResult(RuntimeNodes.FirstOrDefault(x => x.InboundClientId == clientId));
        Task IRuntimeNodeRepository.Create(RuntimeNode runtimeNode, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IRuntimeNodeRepository.Update(RuntimeNode runtimeNode, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IRuntimeNodeRepository.SetIsEnabled(Guid id, bool isEnabled, DateTime updatedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IRuntimeNodeRepository.Delete(Guid id, DateTime deletedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<RuntimeNodeCredentialPackageModel> IRuntimeNodeConnectionInteractionService.GenerateCredentialPackage(Guid runtimeNodeId, string issuerBaseUrl, CancellationToken cancellationToken) => Task.FromResult(new RuntimeNodeCredentialPackageModel { Json = "{}", Base64 = "e30=" });
        Task IRuntimeNodeConnectionInteractionService.ImportCredentialPackage(ImportRuntimeNodeCredentialPackageInput input, CancellationToken cancellationToken) => Task.CompletedTask;
        Task<RuntimeNodeConnectionValidationModel> IRuntimeNodeConnectionInteractionService.ValidateConnection(Guid runtimeNodeId, CancellationToken cancellationToken) => Task.FromResult(new RuntimeNodeConnectionValidationModel { Succeeded = true, Message = "OK" });

        Task<IReadOnlyList<ContractRelease>> IContractReleaseRepository.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContractRelease>>(Releases);
        Task<ContractRelease?> IContractReleaseRepository.GetById(Guid id, bool includeItems, bool includeTargets, CancellationToken cancellationToken) => Task.FromResult(Releases.FirstOrDefault(x => x.Id == id));
        Task IContractReleaseRepository.Create(ContractRelease release, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IContractReleaseRepository.UpdateStatus(Guid id, ContractReleaseStatus status, DateTime changedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<ContractReleaseExecutionResult> IContractReleaseExecutionService.CreateAndExecute(string name, string? description, IReadOnlyCollection<Guid> artifactIds, IReadOnlyCollection<Guid> runtimeNodeIds, string rolloutGroup, string initiatedBy, CancellationToken cancellationToken) => Task.FromResult(new ContractReleaseExecutionResult { ReleaseId = Releases.Single().Id, TotalTargets = 1, Succeeded = 1 });
        Task<ContractReleaseExecutionResult> IContractReleaseExecutionService.Execute(Guid releaseId, string initiatedBy, CancellationToken cancellationToken) => Task.FromResult(new ContractReleaseExecutionResult { ReleaseId = releaseId, TotalTargets = 1, Succeeded = 1 });

        Task<RuntimeArtifactDeliveryResult> IArtifactDeliveryInteractionService.Push(Guid releaseTargetId, string initiatedBy, CancellationToken cancellationToken) => Task.FromResult(new RuntimeArtifactDeliveryResult { Succeeded = true, Status = "Delivered", Message = "Delivered" });
        Task<IReadOnlyCollection<RuntimeArtifactDeliveryPackage>> IArtifactDeliveryInteractionService.GetPendingForPull(Guid runtimeNodeId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<RuntimeArtifactDeliveryPackage>>([]);
        Task<RuntimeArtifactDeliveryPackage> IArtifactDeliveryInteractionService.GetForPull(Guid runtimeNodeId, Guid releaseTargetId, CancellationToken cancellationToken) => Task.FromResult(new RuntimeArtifactDeliveryPackage());
        Task<RuntimeArtifactDeliveryResult> IArtifactDeliveryInteractionService.AcknowledgePull(Guid runtimeNodeId, Guid releaseTargetId, string runtimeArtifactId, string runtimeArtifactStatus, CancellationToken cancellationToken) => Task.FromResult(new RuntimeArtifactDeliveryResult { Succeeded = true, Status = runtimeArtifactStatus, Message = "Acknowledged" });

        private static ContractArtifact CreateArtifact(ContractArtifactType type, Guid definitionId, Guid versionId, string name, string topic, string version, string? description, string schema)
            => new()
            {
                ArtifactType = type,
                DefinitionId = definitionId,
                VersionId = versionId,
                Name = name,
                ContractKey = topic,
                VersionNumber = version,
                Description = description,
                PayloadSchemaJson = schema,
                ContentHash = Guid.NewGuid().ToString("N"),
                SourceStatus = "Deployed",
                CreatedAtUtc = DateTime.UtcNow
            };
    }

    private sealed class RuntimeWebUiState :
        IRuntimeContractCatalogService,
        IRuntimeDesignNodeRepository,
        IRuntimeDesignNodeConnectionService
    {
        public RuntimeWebUiState()
        {
            var now = DateTime.UtcNow;
            Artifacts.Add(CreateArtifact(ContractArtifactType.Event, "customer.created", "Customer Created"));
            Artifacts.Add(CreateArtifact(ContractArtifactType.Command, "customer.register", "Register Customer"));
            Nodes.Add(new RuntimeDesignNode
            {
                Key = "control-plane",
                Name = "Control Plane",
                EndpointBaseUri = "https://control.example.test",
                RemoteRuntimeNodeId = "runtime-1",
                DistributionMode = DistributionMode.Hybrid,
                InboundCredentialStatus = ConnectionCredentialStatus.Active,
                OutboundCredentialStatus = ConnectionCredentialStatus.Active,
                InboundClientId = "runtime-in",
                OutboundClientId = "runtime-out",
                IsEnabled = true,
                Status = RuntimeDesignNodeStatus.Enabled,
                Description = "Control Plane connection.",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
        }

        public List<RuntimeContractArtifact> Artifacts { get; } = [];
        public List<RuntimeDesignNode> Nodes { get; } = [];

        Task<IReadOnlyList<RuntimeContractArtifact>> IRuntimeContractCatalogService.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeContractArtifact>>(Artifacts);
        Task<RuntimeContractArtifact?> IRuntimeContractCatalogService.GetExact(ContractArtifactType artifactType, string topic, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic && x.VersionNumber == versionNumber));
        Task<RuntimeContractArtifact?> IRuntimeContractCatalogService.GetLatest(ContractArtifactType artifactType, string topic, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic));
        Task<RuntimeContractArtifact?> IRuntimeContractCatalogService.GetEvent(string eventKey, string versionNumber, CancellationToken cancellationToken) => Task.FromResult(Artifacts.FirstOrDefault(x => x.ArtifactType == ContractArtifactType.Event && x.ContractKey == eventKey && x.VersionNumber == versionNumber));
        Task<CommandContractArtifacts<RuntimeContractArtifact>?> IRuntimeContractCatalogService.GetCommand(string commandKey, string versionNumber, CancellationToken cancellationToken)
        {
            var command = Artifacts.FirstOrDefault(x => x.ArtifactType == ContractArtifactType.Command && x.ContractKey == commandKey && x.VersionNumber == versionNumber);
            return Task.FromResult(command is null ? null : new CommandContractArtifacts<RuntimeContractArtifact>(commandKey, versionNumber, command, null));
        }

        Task<IReadOnlyList<RuntimeDesignNode>> IRuntimeDesignNodeRepository.GetAll(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RuntimeDesignNode>>(Nodes);
        Task<RuntimeDesignNode?> IRuntimeDesignNodeRepository.GetById(Guid id, CancellationToken cancellationToken) => Task.FromResult(Nodes.FirstOrDefault(x => x.Id == id));
        Task<RuntimeDesignNode?> IRuntimeDesignNodeRepository.GetByKey(string key, CancellationToken cancellationToken) => Task.FromResult(Nodes.FirstOrDefault(x => x.Key == key));
        Task<RuntimeDesignNode?> IRuntimeDesignNodeRepository.GetByInboundClientId(string clientId, CancellationToken cancellationToken) => Task.FromResult(Nodes.FirstOrDefault(x => x.InboundClientId == clientId));
        Task IRuntimeDesignNodeRepository.Upsert(RuntimeDesignNode designNode, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<RuntimeDesignNode> IRuntimeDesignNodeConnectionService.UpsertDesignNode(Guid? id, string key, string name, DistributionMode distributionMode, string endpointBaseUri, string remoteRuntimeNodeId, bool isEnabled, CancellationToken cancellationToken) => Task.FromResult(Nodes.First());
        Task<RuntimeDesignNodeCredentialPackageModel> IRuntimeDesignNodeConnectionService.GenerateCredentialPackage(Guid designNodeId, string issuerBaseUrl, CancellationToken cancellationToken) => Task.FromResult(new RuntimeDesignNodeCredentialPackageModel { Json = "{}", Base64 = "e30=" });
        Task IRuntimeDesignNodeConnectionService.ImportCredentialPackage(ImportRuntimeDesignNodeCredentialPackageInput input, CancellationToken cancellationToken) => Task.CompletedTask;
        Task<RuntimeDesignNodeConnectionValidationModel> IRuntimeDesignNodeConnectionService.ValidateConnection(Guid designNodeId, CancellationToken cancellationToken) => Task.FromResult(new RuntimeDesignNodeConnectionValidationModel { Succeeded = true, Message = "OK" });

        private static RuntimeContractArtifact CreateArtifact(ContractArtifactType type, string topic, string name)
            => new()
            {
                SourceArtifactId = Guid.NewGuid(),
                SourceReleaseId = Guid.NewGuid(),
                ArtifactType = type,
                DefinitionId = Guid.NewGuid(),
                VersionId = Guid.NewGuid(),
                Name = name,
                ContractKey = topic,
                VersionNumber = "1.0.0",
                Description = $"{name} artifact.",
                PayloadSchemaJson = """{"type":"object","properties":{"id":{"type":"string"}}}""",
                ContentHash = Guid.NewGuid().ToString("N"),
                DeployedAtUtc = DateTime.UtcNow
            };
    }

    private sealed class DocumentationWebUiState : IDocumentationInteractionService
    {
        public DocumentationWebUiState()
        {
            Topic.SpaceId = Space.Id;
            Page.TopicId = Topic.Id;
            Version.PageId = Page.Id;
            Source.PageVersionId = Version.Id;
            Space.Topics.Add(Topic);
            Topic.Space = Space;
            Topic.Pages.Add(Page);
            Page.Topic = Topic;
            Page.Versions.Add(Version);
            Version.Page = Page;
            Version.Assets.Add(Source);
            Source.PageVersion = Version;
        }

        public DocumentationSpace Space { get; } = new() { Key = "knowl", Name = "KnOwl", Description = "KnOwl docs." };
        public DocumentationTopic Topic { get; } = new() { Key = "contracts", Name = "Contracts", Description = "Contract documentation." };
        public DocumentationPage Page { get; } = new() { Key = "overview", Title = "Overview", Description = "Contract overview." };
        public DocumentationPageVersion Version { get; } = new() { VersionNumber = "1.0.0", EntryPath = "index.md", ContentHash = "hash", Status = DocPageVersionStatus.Published, PublishedAtUtc = DateTime.UtcNow };
        public DocumentationAsset Source { get; } = new() { LogicalPath = "index.md", FileName = "index.md", ContentType = "text/markdown", ContentHash = "hash", Kind = DocAssetKind.SourceMarkdown, StorageKey = "source" };
        public List<(string Key, string Name, string? Description)> SavedSpaces { get; } = [];
        public List<(Guid PageId, string Version, string File, string? EntryPath, string Content)> ImportedVersions { get; } = [];

        Task<IReadOnlyList<DocumentationSpace>> IDocumentationInteractionService.GetSpaces(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocumentationSpace>>([Space]);
        Task<DocumentationSpace?> IDocumentationInteractionService.GetSpace(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == Space.Id ? Space : null);
        Task<DocumentationSpace> IDocumentationInteractionService.UpsertSpace(string key, string name, string? description, bool isActive, CancellationToken cancellationToken)
        {
            SavedSpaces.Add((key, name, description));
            return Task.FromResult(Space);
        }
        Task<IReadOnlyList<DocumentationTopic>> IDocumentationInteractionService.GetTopics(string spaceKey, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocumentationTopic>>(spaceKey == Space.Key ? [Topic] : []);
        Task<DocumentationTopic?> IDocumentationInteractionService.GetTopic(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == Topic.Id ? Topic : null);
        Task<DocumentationTopic> IDocumentationInteractionService.UpsertTopic(string spaceKey, string key, string name, string? description, bool isActive, CancellationToken cancellationToken) => Task.FromResult(Topic);
        Task<IReadOnlyList<DocumentationPage>> IDocumentationInteractionService.GetPages(string spaceKey, string topicKey, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocumentationPage>>(spaceKey == Space.Key && topicKey == Topic.Key ? [Page] : []);
        Task<DocumentationPage?> IDocumentationInteractionService.GetPage(Guid id, bool includeVersions, CancellationToken cancellationToken) => Task.FromResult(id == Page.Id ? Page : null);
        Task<DocumentationPage> IDocumentationInteractionService.UpsertPage(string spaceKey, string topicKey, string key, string title, string? description, bool isActive, CancellationToken cancellationToken) => Task.FromResult(Page);
        async Task<DocumentationPageVersion> IDocumentationInteractionService.ImportVersion(DocumentationVersionInput input, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(input.Content, leaveOpen: true);
            ImportedVersions.Add((input.PageId, input.VersionNumber, input.FileName, input.EntryPath, await reader.ReadToEndAsync(cancellationToken)));
            return Version;
        }
        Task IDocumentationInteractionService.PublishVersion(Guid versionId, CancellationToken cancellationToken) => Task.CompletedTask;
        Task IDocumentationInteractionService.ArchiveVersion(Guid versionId, CancellationToken cancellationToken) => Task.CompletedTask;
        Task<RenderedDocumentation?> IDocumentationInteractionService.Render(string spaceKey, string topicKey, string pageKey, string? versionNumber, CancellationToken cancellationToken)
        {
            if (spaceKey != Space.Key || topicKey != Topic.Key || pageKey != Page.Key)
            {
                return Task.FromResult<RenderedDocumentation?>(null);
            }

            var rendered = new RenderedDocumentation(
                Version,
                Source,
                "# Overview\n\n## Details\n\nBody",
                "<h1 id=\"overview\">Overview</h1><h2 id=\"details\">Details</h2><p>Body</p>",
                [new("overview", "Overview", 1), new("details", "Details", 2)]);
            return Task.FromResult<RenderedDocumentation?>(rendered);
        }

        Task<RenderedDocumentation?> IDocumentationInteractionService.Render(Guid versionId, CancellationToken cancellationToken)
        {
            if (versionId != Version.Id)
            {
                return Task.FromResult<RenderedDocumentation?>(null);
            }

            return ((IDocumentationInteractionService)this).Render(Space.Key, Topic.Key, Page.Key, Version.VersionNumber, cancellationToken);
        }

        Task<DocumentationAsset?> IDocumentationInteractionService.GetAsset(Guid assetId, CancellationToken cancellationToken) => Task.FromResult(assetId == Source.Id ? Source : null);
        Task<Stream> IDocumentationInteractionService.OpenAsset(DocumentationAsset asset, CancellationToken cancellationToken) => Task.FromResult<Stream>(new MemoryStream("# Overview"u8.ToArray()));
        Task<(string FileName, Stream Content)> IDocumentationInteractionService.BuildSourcePackage(Guid versionId, CancellationToken cancellationToken) => Task.FromResult<(string, Stream)>(("docs.zip", new MemoryStream("zip"u8.ToArray())));
        Task<(string FileName, Stream Content)> IDocumentationInteractionService.BuildPdf(Guid versionId, CancellationToken cancellationToken) => Task.FromResult<(string, Stream)>(("docs.pdf", new MemoryStream("pdf"u8.ToArray())));
    }
}
