using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Zoorce.Web.UI.Layout.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Executes the shared login Razor view from the existing minimal authentication endpoint.</summary>
internal sealed class KnOwlLoginViewResult(IRazorViewEngine views, ITempDataProvider tempData,
    IModelMetadataProvider metadata, ZoorceSignInOptions model) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var action = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var view = views.GetView(null, "/Pages/Shared/_KnOwlSignIn.cshtml", isMainPage: true);
        if (!view.Success) throw new InvalidOperationException("The KnOwl shared sign-in view could not be found.");
        httpContext.Response.ContentType = "text/html; charset=utf-8";
        await using var writer = new StreamWriter(httpContext.Response.Body, new UTF8Encoding(false), leaveOpen: true);
        var context = new ViewContext(action, view.View,
            new ViewDataDictionary<ZoorceSignInOptions>(metadata, new ModelStateDictionary()) { Model = model },
            new TempDataDictionary(httpContext, tempData), writer, new HtmlHelperOptions());
        await view.View.RenderAsync(context);
    }
}
