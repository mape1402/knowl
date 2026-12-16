using KnOwl.WolfAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Zoorce.Web.UI.Layout.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Uses shared sign-in presentation while the host retains all authentication handlers and options.</summary>
public sealed class KnOwlLoginPageRenderer : IKnOwlLoginPageRenderer
{
    private readonly IRazorViewEngine _views;
    private readonly ITempDataProvider _tempData;
    private readonly IModelMetadataProvider _metadata;

    /// <summary>Initializes the renderer with explicit MVC rendering dependencies.</summary>
    public KnOwlLoginPageRenderer(IRazorViewEngine views, ITempDataProvider tempData, IModelMetadataProvider metadata)
    {
        _views = views;
        _tempData = tempData;
        _metadata = metadata;
    }

    /// <summary>Returns the shared standalone sign-in view using the configured challenge and local return URL.</summary>
    public IResult Render(HttpContext context, KnOwlWolfAuthOptions options)
    {
        var challenge = context.GetKnOwlChallengeUrl(options);
        if (challenge.StartsWith('/')) challenge = context.Request.PathBase + challenge;
        return new KnOwlLoginViewResult(_views, _tempData, _metadata, new ZoorceSignInOptions
        {
            ApplicationName = options.ApplicationName,
            BrandMark = "K",
            HeroTitle = "Connect your contract workspace.",
            HeroDescription = "Design, document and distribute the contracts your applications share.",
            HeroLabel = "KnOwl",
            Title = options.ApplicationName,
            Description = options.Subtitle,
            SignInText = options.LoginButtonText,
            SignInUrl = challenge,
            Eyebrow = "Sign in"
        });
    }
}
