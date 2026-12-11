// A reverse proxy in front of two separate apps, the way a load balancer, nginx, Azure Front Door
// or an IIS site with two virtual applications would put them on one host:
//
//   /shop/...   → the Shop app, path unchanged (it calls UsePathBase("/shop"))
//   /admin/...  → the Admin app, with /admin stripped and sent in X-Forwarded-Prefix instead
//
// The routes are in appsettings.json.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

// Each app lives in its folder, so send /shop and /admin to /shop/ and /admin/. (A route for
// "/shop" would match "/shop/" too: routing ignores a trailing slash.)
app.Use((context, next) =>
{
    if (context.Request.Path.Value is "/shop" or "/admin")
    {
        context.Response.Redirect(context.Request.Path.Value + "/" + context.Request.QueryString);
        return Task.CompletedTask;
    }
    return next(context);
});
app.MapGet("/", () => Results.Redirect("/shop/"));
app.MapReverseProxy();

app.Run();
