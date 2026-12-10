using Nite;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddNite(options => options.ClientConfig = _ => new
{
    // Where the other app lives is the gateway's business, so it comes from configuration.
    OtherApp = builder.Configuration.GetSection("OtherApp").Get<OtherApp>(),
});

var app = builder.Build();

// The gateway forwards /shop/... with the prefix still on, so this app strips it itself.
// UsePathBase moves "/shop" from Request.Path to Request.PathBase, and everything NiteFx writes
// (script tags, chunk and asset URLs, import.meta.env.BASE_URL) follows PathBase.
app.UsePathBase("/shop");
app.UseNite();

// After UsePathBase, so endpoints match the path without /shop. Without this call routing runs
// first, sees /shop/api/products, and finds nothing.
app.UseRouting();

app.MapGet("/api/products", () => Catalog.Products);

app.MapStaticAssets();
app.MapNiteSpa();

app.Run();

record OtherApp(string Name, string Url);
record Product(int Id, string Name, string Image, decimal Price);

static class Catalog
{
    public static readonly Product[] Products =
    [
        new(1, "Notebook", "book", 12.50m),
        new(2, "Luggage tag", "tag", 4.00m),
        new(3, "Hat", "hat", 19.99m),
    ];
}
