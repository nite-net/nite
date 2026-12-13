using NITE_NAMESPACE;
using Nite;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddNite();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

// Development: compiles Client/ on request with hot updates. Production: caches hashed bundles for good.
app.UseNite();

app.UseRouting();
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

// DateOnly binds from the query string: /api/moon?date=2026-12-13. A bad date is a 400.
app.MapGet("/api/moon", (DateOnly? date) => MoonPhase.On(date ?? DateOnly.FromDateTime(DateTime.Now)));

app.Run();
