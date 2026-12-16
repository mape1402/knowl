using KnOwl.Runtime.Bootstrap;
using KnOwl.Runtime.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var migrationsAssembly = typeof(Program).Assembly.GetName().Name!;
var storageSchema = builder.Configuration["RuntimeStorage:Schema"];
var connectionString = FirstConfiguredConnectionString(
        builder.Configuration.GetConnectionString("KnOwlRuntimeDb"),
        builder.Configuration.GetConnectionString("KnOwlDb"))
    ?? throw new InvalidOperationException("ConnectionStrings:KnOwlRuntimeDb or ConnectionStrings:KnOwlDb is required.");

builder.Services.AddKnOwlRuntime(builder.Configuration, options =>
{
    options.MigrationsAssembly = migrationsAssembly;
    options.Theme.Title = "Sample KnOwl";
    options.Theme.Mode = KnOwl.Runtime.WebUI.KnOwlThemeMode.Dark;
    options.Theme.Subtitle = "Contract storage";
    options.Theme.IconImageUrl = "/_content/KnOwl.Runtime.WebUI/img/knowl-icon.png";
    options.Theme.Light.PrimaryColor = "#2563eb";
    options.Theme.Light.PrimaryHoverColor = "#1d4ed8";
    options.Theme.Light.SidebarBackgroundColor = "#0f2f5f";
    options.Theme.Light.SidebarTextColor = "#ffffff";
    options.Theme.Light.SidebarMutedTextColor = "#bfdbfe";
    options.Theme.Dark.PrimaryColor = "#60a5fa";
    options.Theme.Dark.PrimaryHoverColor = "#93c5fd";
    options.Theme.Dark.SidebarBackgroundColor = "#0f172a";
    options.Theme.Dark.SidebarTextColor = "#f8fafc";
    options.Theme.Dark.SidebarMutedTextColor = "#bfdbfe";
    options.ConfigureStorage = db => db.UseSqlServer(
        connectionString,
        sql => sql.MigrationsAssembly(migrationsAssembly)
            .MigrationsHistoryTable("__EFMigrationsHistory", storageSchema));
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KnOwlRuntimeDbContext>();
    if (!string.IsNullOrWhiteSpace(storageSchema))
    {
        // Unqualified Runtime mappings must resolve to the application's isolated
        // default schema before any historical migration can execute.
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT SCHEMA_NAME()";
            var actualSchema = (string?)await command.ExecuteScalarAsync();
            if (!string.Equals(actualSchema, storageSchema, StringComparison.Ordinal))
                throw new InvalidOperationException("RuntimeStorage:Schema must match the SQL user's default schema.");
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
    await db.Database.MigrateAsync();
}

app.MapKnOwlRuntime();

app.Run();

static string? FirstConfiguredConnectionString(params string?[] values)
    => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

/// <summary>
/// Runtime host program marker used by integration tests.
/// </summary>
public partial class Program;
