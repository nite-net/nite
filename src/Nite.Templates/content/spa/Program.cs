using NITE_NAMESPACE;
using Nite;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNite();

var app = builder.Build();

// Development: compiles Client/ on request with hot updates. Production: caches hashed bundles for good.
app.UseNite();

// DateOnly binds from the query string: /api/moon?date=2026-12-13. A bad date is a 400.
app.MapGet("/api/moon", (DateOnly? date) => MoonPhase.On(date ?? DateOnly.FromDateTime(DateTime.Now)));

app.MapStaticAssets();

// Serves Client/index.html for "/" and client-side routes; /api/* never falls back.
app.MapNiteSpa();

app.Run();
