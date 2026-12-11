using Microsoft.AspNetCore.HttpOverrides;
using Nite;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddNite(options => options.ClientConfig = _ => new
{
    // Where the other app lives is the gateway's business, so it comes from configuration.
    OtherApp = builder.Configuration.GetSection("OtherApp").Get<OtherApp>(),
});

// The gateway strips /admin from the path and sends it in X-Forwarded-Prefix instead.
// UseForwardedHeaders turns that header into Request.PathBase. Only proxies listed in
// KnownProxies or KnownNetworks are trusted to set it; the default is loopback, which fits
// this sample. List your real proxy's address in production.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedPrefix);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseNite();
app.UseRouting();

app.MapGet("/api/orders", () => Orders.All);

app.MapStaticAssets();
app.MapNiteSpa();

app.Run();

record OtherApp(string Name, string Url);
record Order(int Id, string Customer, decimal Total, string Status);

static class Orders
{
    public static readonly Order[] All =
    [
        new(1001, "Ada", 12.50m, "Shipped"),
        new(1002, "Grace", 23.99m, "Packing"),
        new(1003, "Linus", 4.00m, "Delivered"),
    ];
}
