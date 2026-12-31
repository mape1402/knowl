using KnOwl.Contracts.Authorization;
using KnOwl.TestHosting;
using KnOwl.ControlPlane.Bootstrap;
using KnOwl.ControlPlaneHost.Mongo.Sample.Design;
using KnOwl.ControlPlaneHost.Mongo.Sample.Documentation;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddScoped<IKnOwlAuthorizer>(_ => new KnOwlDevelopmentAuthorizer(builder.Environment.EnvironmentName));
}
else
{
    builder.Services.AddScoped<IKnOwlAuthorizer, KnOwlDenyAuthorizer>();
}
builder.AddKnOwlTestHosting("KnOwlDb", true);
var connectionString = builder.Configuration.GetConnectionString("KnOwlDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:KnOwlDb is required.");
}

var databaseName = builder.Configuration["Mongo:DatabaseName"];
if (string.IsNullOrWhiteSpace(databaseName))
{
    throw new InvalidOperationException("Mongo:DatabaseName is required.");
}

builder.Services.AddKnOwlControlPlane(builder.Configuration, options =>
{
    options.Theme.Title = "KnOwl";
    options.Theme.Mode = KnOwl.ControlPlane.WebUI.KnOwlThemeMode.Dark;
    options.Theme.IconImageUrl = "/_content/KnOwl.ControlPlane.WebUI/img/knowl-icon.png";
    options.ConfigureStorage = db => db.UseMongoDB(connectionString, databaseName);
});

var app = builder.Build();
app.UseKnOwlTestHosting();

await SampleDesignSeeder.Initialize(app);
await SampleDocumentationSeeder.Initialize(app);

app.MapKnOwlControlPlane();

app.Run();

/// <summary>
/// MongoDB Control Plane host program marker used by integration tests.
/// </summary>
public partial class Program;
