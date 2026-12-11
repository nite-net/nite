# Hosting a NiteFx app

## Single-page app wiring

```csharp
builder.Services.AddNite();

var app = builder.Build();
app.UseNite();                 // dev server under /_nite; in production, caches hashed bundles

app.MapGet("/api/todos", () => ...);   // your API, same origin as the client
app.MapStaticAssets();
app.MapNiteSpa();              // index.html for "/" and client-side routes like /todos/3
```

- `MapNiteSpa` is a fallback route, so real endpoints always win.
- It never answers under `/api`, so a mistyped API call gets a 404 and not HTML. Pass
  `apiPrefix` to change the prefix. Put API routes under it.
- Several apps in one site: `app.MapNiteSpa("login/index.html", path: "/login")` answers
  `/login` and everything below it, next to the catch-all `app.MapNiteSpa()`. List the extra
  HTML pages in `entries` in `nite.json`.

## Islands in Razor pages

Add `@addTagHelper *, Nite` to `_ViewImports.cshtml`, put `<nite-head />` in the layout's
`<head>`, and put components in `Client/islands/`. Use them with
`<island name="Counter" props="new { start = 5 }" client="visible" />`. Islands render on the
client only; the content inside the tag is the server-rendered fallback.

## Path base (one build, any URL prefix)

Do not add a setting for it. NiteFx reads the request's `PathBase`:

```csharp
app.UsePathBase("/shop");   // or let IIS, or UseForwardedHeaders with X-Forwarded-Prefix, set it
app.UseNite();
app.UseRouting();           // after UsePathBase, so endpoints match /api/... and not /shop/api/...
app.MapStaticAssets();
app.MapNiteSpa();
```

Client code uses `import.meta.env.BASE_URL` (`/` or `/shop/`, with the trailing slash). In HTML
entries, root-relative `src` and `href` links are rewritten to carry the path base.

## Production

- `dotnet publish -c Release` runs `nite build` and writes `wwwroot/_nite` (hashed, minified,
  split bundles served precompressed by `MapStaticAssets`). The `nite` tool must be installed
  on the build machine. Set the MSBuild property `NiteCommand` for a local tool
  (`dotnet tool run nite`), or `NiteBuildEnabled=false` to skip the step.
- To test Production locally, publish and run the published output. `dotnet run` outside
  Development does not load static web assets, so compressed requests can get an empty `200`
  and module scripts fail with an empty MIME type.
- Production health: `builder.Services.AddHealthChecks().AddNite()` reports Unhealthy when
  `wwwroot/_nite` is missing, which usually means the publish did not run `nite build`.
- Generated output (`wwwroot/_nite`) is build output. Do not commit it.
