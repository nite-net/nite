# Two apps under one host

Two separate NiteFx apps, each with its own React client, API and build, served from one host
under different paths by a reverse proxy:

| URL | Goes to | How the app learns its path base |
|---|---|---|
| `http://localhost:5310/shop/` | `Shop` on port 5311, path unchanged | `app.UsePathBase("/shop")` |
| `http://localhost:5310/admin/` | `Admin` on port 5312, `/admin` stripped | `X-Forwarded-Prefix: /admin`, read by `UseForwardedHeaders` |

`Gateway` is the reverse proxy, built with [YARP](https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/yarp-overview).
In production its place is often taken by nginx, a cloud load balancer or an IIS site with two
virtual applications; the apps do not change.

Neither app's `nite.json` mentions a path, and neither build does: the same output runs behind
the gateway and on its own at the site root. Inside each app:

- `import.meta.env.BASE_URL` is `"/shop/"` (or `"/admin/"`) and goes to React Router's `basename`.
- API calls are made relative to it: `` fetch(`${import.meta.env.BASE_URL}api/products`) ``.
- `index.html` links its icon as `/favicon.png`; NiteFx serves it as `/shop/favicon.png`.
- Lazy routes, images imported from code and `url()`s in CSS load from `/shop/_nite/...`.
- The link to the other app comes from configuration (`OtherApp` in `appsettings.json`), through
  `nite:config`, since where the other app lives is the gateway's business.

## Run it

Start the three projects, each in its own terminal:

```bash
cd samples/Nite.PathBase/Shop && nite watch
cd samples/Nite.PathBase/Admin && nite watch
dotnet run --project samples/Nite.PathBase/Gateway
```

Then open <http://localhost:5310/>. Hot reload works through the gateway, WebSocket included.

To try the production build, publish each app and run the output:

```bash
dotnet publish samples/Nite.PathBase/Shop -c Release -o out/shop
dotnet publish samples/Nite.PathBase/Admin -c Release -o out/admin
ASPNETCORE_URLS=http://localhost:5311 dotnet out/shop/Nite.PathBase.Shop.dll
ASPNETCORE_URLS=http://localhost:5312 dotnet out/admin/Nite.PathBase.Admin.dll
dotnet run --project samples/Nite.PathBase/Gateway
```

## Things that are easy to get wrong

- **`UseRouting()` after `UsePathBase()`.** A `WebApplication` runs routing first unless you
  call `UseRouting()` yourself, and that routing sees `/shop/api/products`, which matches no
  endpoint. Calling `UseRouting()` after `UsePathBase()` makes endpoints match
  `/api/products`.
- **YARP's own `X-Forwarded-Prefix`.** YARP sends the gateway's own path base in that header,
  which is empty, so it removes any value you set. The `admin` route turns that part off
  (`"Prefix": "Off"`) before setting the header itself.
- **Trusting the header.** `UseForwardedHeaders` only accepts forwarded headers from known
  proxies, loopback by default. In production, add your proxy to `KnownProxies` or
  `KnownNetworks`, or anyone could choose your app's path base.
