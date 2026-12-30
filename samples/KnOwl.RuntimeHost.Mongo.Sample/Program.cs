using KnOwl.Contracts.Authorization;
using KnOwl.TestHosting;
using KnOwl.Runtime.Bootstrap;
using KnOwl.Runtime.Storage.EntityFramework.Data;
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
builder.AddKnOwlTestHosting("KnOwlRuntimeDb", true);
var connectionString = FirstConfiguredConnectionString(
        builder.Configuration.GetConnectionString("KnOwlRuntimeDb"),
        builder.Configuration.GetConnectionString("KnOwlDb"))
    ?? throw new InvalidOperationException("ConnectionStrings:KnOwlRuntimeDb or ConnectionStrings:KnOwlDb is required.");
var databaseName = builder.Configuration["Mongo:DatabaseName"];
if (string.IsNullOrWhiteSpace(databaseName))
{
    throw new InvalidOperationException("Mongo:DatabaseName is required.");
}

builder.Services.AddKnOwlRuntime(builder.Configuration, options =>
{
    options.Theme.Title = "Sample KnOwl";
    options.Theme.Mode = KnOwl.Runtime.WebUI.KnOwlThemeMode.Dark;
    options.Theme.Subtitle = "Contract storage";
    options.Theme.IconImageUrl = "/_content/KnOwl.Runtime.WebUI/img/knowl-icon.png";
    options.ConfigureStorage = db => db.UseMongoDB(connectionString, databaseName);
});

var app = builder.Build();
app.UseKnOwlTestHosting();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KnOwlRuntimeDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapKnOwlRuntime();

app.Run();

static string? FirstConfiguredConnectionString(params string?[] values)
    => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

/// <summary>
/// MongoDB Runtime host program marker used by integration tests.
/// </summary>
public partial class Program;
