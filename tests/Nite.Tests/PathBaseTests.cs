using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nite.Build;
using Nite.Dev;
using Nite.Esbuild;

namespace Nite.Tests;

/// <summary>One build, served at the site root or under a path base such as <c>/shop</c>.</summary>
public partial class PathBaseTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nite-path-base-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public void Base_url_compiles_to_the_runtime_value_and_the_whole_object_keeps_a_default()
    {
        Write("nite.json", "{}");

        var flags = NiteEnvironment.DefineFlags(new NiteProject(_root.FullName), NiteEnvironment.Production, _ => null);

        Assert.Contains($"--define:import.meta.env.BASE_URL={NiteEnvironment.BaseUrlIdentifier}", flags);
        Assert.Contains(flags, f => f.StartsWith("--define:import.meta.env={", StringComparison.Ordinal) && f.Contains("\"BASE_URL\":\"/\""));
    }

    [Fact]
    public void Create_react_app_public_url_follows_the_path_base_too()
    {
        Write("nite.json", "{ \"envPrefix\": [\"REACT_APP_\"] }");

        var flags = NiteEnvironment.DefineFlags(new NiteProject(_root.FullName), NiteEnvironment.Production, _ => null);

        Assert.Contains($"--define:process.env.PUBLIC_URL={NiteEnvironment.PublicUrlIdentifier}", flags);
    }

    [Theory]
    [InlineData("main.ts", "../runtime/base.js")]
    [InlineData("pages/admin/users.tsx", "../../../runtime/base.js")]
    public void Development_modules_import_the_base_url_relative_to_where_they_are_served(string module, string expected)
    {
        var code = $"console.log({NiteEnvironment.BaseUrlIdentifier});\n//# sourceMappingURL=data:application/json;base64,e30=\n";

        var output = NiteDevServer.ImportBaseUrl(code, module);

        Assert.Contains($"from \"{expected}\"", output);
        // The source map comment stays last, and the lines before the import are untouched.
        Assert.StartsWith(code[..code.IndexOf("//#", StringComparison.Ordinal)], output);
        Assert.EndsWith("//# sourceMappingURL=data:application/json;base64,e30=\n", output);
        Assert.Equal("export default 1;", NiteDevServer.ImportBaseUrl("export default 1;", module));
    }

    [Theory]
    [InlineData("main.ts", "main")]
    [InlineData("admin/app.ts", "admin-app")]
    [InlineData("pages/about/index.tsx", "pages-about-index")]
    public void Entry_outputs_are_flattened_to_the_top_of_the_output_folder(string key, string expected) =>
        Assert.Equal(expected, NiteBuilder.OutputName(key));

    [Theory]
    [InlineData("")]
    [InlineData("/shop")]
    [InlineData("/apps/shop")]
    public async Task One_production_build_works_under_any_path_base(string pathBase)
    {
        WriteClient();
        await using var esbuild = new EsbuildService(await EsbuildBinary.EnsureAsync(new HttpClient()));
        var manifest = await new NiteBuilder(esbuild).BuildAsync(new NiteProject(_root.FullName));
        var output = Path.Combine(_root.FullName, "wwwroot", "_nite");

        // Scripts and stylesheets sit at the top of /_nite/, assets one level down, so relative
        // URLs between them are the same from every file.
        var built = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(output, f).Replace('\\', '/'))
            .Where(f => f.EndsWith(".js", StringComparison.Ordinal) || f.EndsWith(".css", StringComparison.Ordinal))
            .ToList();
        Assert.All(built, f => Assert.DoesNotContain("/", f));
        Assert.StartsWith("admin-app-", manifest.Entries["admin/app.ts"].File);

        // Nothing inside the bundles knows where the app is hosted.
        foreach (var file in built)
        {
            Assert.DoesNotContain("/_nite/", File.ReadAllText(Path.Combine(output, file)));
        }

        await using var app = await StartAsync("Production", pathBase);
        using var http = Client(app);

        var html = await http.GetStringAsync(pathBase + "/");
        var entry = Assert.Single(ScriptSource().Matches(html)).Groups[1].Value;
        Assert.StartsWith(pathBase + "/_nite/main-", entry);
        Assert.Contains($"href=\"{pathBase}/favicon.ico\"", html);

        // Every relative URL in every script and stylesheet resolves to a file the app serves.
        var checkedUrls = 0;
        foreach (var file in built)
        {
            var self = new Uri(http.BaseAddress!, $"{pathBase}/_nite/{file}");
            foreach (Match match in RelativeUrl().Matches(File.ReadAllText(Path.Combine(output, file))))
            {
                var url = new Uri(self, match.Groups[1].Value);
                using var response = await http.GetAsync(url);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url} (from {file}): {response.StatusCode}");
                checkedUrls++;
            }
        }
        // The lazy chunk, the CSS background and the logo (from two entries), at least.
        Assert.True(checkedUrls >= 4, $"only {checkedUrls} relative URLs found");

        // An asset imported from JavaScript resolves against the chunk, not the page.
        var main = File.ReadAllText(Path.Combine(output, manifest.Entries["main.ts"].File));
        Assert.Contains("import.meta.url", main);
        await app.StopAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/shop")]
    public async Task Development_serves_everything_under_the_path_base(string pathBase)
    {
        WriteClient();
        await using var app = await StartAsync("Development", pathBase);
        using var http = Client(app);

        var html = await http.GetStringAsync(pathBase + "/");
        Assert.Contains($"src=\"{pathBase}/_nite/src/main.ts\"", html);
        Assert.Contains($"href=\"{pathBase}/favicon.ico\"", html);

        var main = await http.GetStringAsync($"{pathBase}/_nite/src/main.ts");
        Assert.Contains("from \"../runtime/base.js\"", main);
        Assert.DoesNotContain("import.meta.env.BASE_URL", main);

        var baseModule = await http.GetStringAsync($"{pathBase}/_nite/runtime/base.js");
        Assert.Contains("new URL(\"../../\", import.meta.url)", baseModule);

        var logo = await http.GetStringAsync($"{pathBase}/_nite/src/images/logo.svg?import");
        Assert.Equal($"export default \"{pathBase}/_nite/src/images/logo.svg\";\n", logo);

        // url() in a stylesheet points at the file once, under the path base.
        var css = await http.GetStringAsync($"{pathBase}/_nite/src/app.css?import");
        Assert.Contains($"{pathBase}/_nite/src/images/bg.png", css);
        Assert.DoesNotContain("/_nite/_nite/", css);

        await app.StopAsync();
    }

    [Theory]
    [InlineData("<link rel=\"icon\" href=\"/favicon.ico\">", "<link rel=\"icon\" href=\"/shop/favicon.ico\">")]
    [InlineData("<script type=\"module\" src=\"/_nite/main-X.js\"></script>", "<script type=\"module\" src=\"/shop/_nite/main-X.js\"></script>")]
    [InlineData("<a href='/about'>About</a>", "<a href='/shop/about'>About</a>")]
    [InlineData("<a href=/about>About</a>", "<a href=/shop/about>About</a>")]
    [InlineData("<a href=\"/\">Home</a>", "<a href=\"/shop/\">Home</a>")]
    [InlineData("<img src=\"/shop/logo.png\">", "<img src=\"/shop/logo.png\">")]
    [InlineData("<a href=\"/shop\">Home</a>", "<a href=\"/shop\">Home</a>")]
    [InlineData("<a href=\"/shopping\">Cart</a>", "<a href=\"/shop/shopping\">Cart</a>")]
    [InlineData("<script src=\"//cdn.example.com/x.js\"></script>", "<script src=\"//cdn.example.com/x.js\"></script>")]
    [InlineData("<img src=\"logo.png\" data-src=\"/x\">", "<img src=\"logo.png\" data-src=\"/x\">")]
    [InlineData("<script>img.src = \"/x.png\";</script>", "<script>img.src = \"/x.png\";</script>")]
    public void Root_relative_links_in_html_entries_follow_the_path_base(string html, string expected)
    {
        Assert.Equal(expected, Html.HtmlDocument.PrefixRootRelative(html, "/shop"));
        Assert.Equal(html, Html.HtmlDocument.PrefixRootRelative(html, ""));
    }

    private void WriteClient()
    {
        Write("nite.json", "{ \"entries\": [\"admin/app.ts\"] }");
        Write("Client/index.html", "<!doctype html><html><head><link rel=\"icon\" href=\"/favicon.ico\"></head><body><script type=\"module\" src=\"./main.ts\"></script></body></html>");
        Write("Client/main.ts", """
            import logo from "./images/logo.svg";
            import "./app.css";
            (window as any).result = { base: import.meta.env.BASE_URL, logo };
            import("./pages/lazy").then(m => ((window as any).lazy = m.value));
            """);
        Write("Client/app.css", ".hero { background: url(./images/bg.png); }\n");
        Write("Client/pages/lazy.ts", "export const value = \"lazy at \" + import.meta.env.BASE_URL;\n");
        Write("Client/admin/app.ts", "import logo from \"../images/logo.svg\";\ndocument.title = logo;\n");
        Write("Client/images/logo.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1 1\"><rect width=\"1\" height=\"1\"/></svg>");
        File.WriteAllBytes(Path.Combine(_root.FullName, "Client/images/bg.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
    }

    private async Task<WebApplication> StartAsync(string environment, string pathBase)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root.FullName, EnvironmentName = environment });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddNite();
        var app = builder.Build();
        if (pathBase.Length > 0)
        {
            app.UsePathBase(pathBase);
        }
        app.UseNite();
        app.UseStaticFiles();
        app.MapNiteSpa();
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app) =>
        new() { BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };

    private void Write(string relative, string text)
    {
        var path = Path.Combine(_root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [GeneratedRegex("<script type=\"module\" src=\"([^\"]+)\"")]
    private static partial Regex ScriptSource();

    /// <summary>Quoted or url() URLs starting with ./ or ../, as esbuild writes them.</summary>
    [GeneratedRegex("""["'(](\.\.?/[^"')]+?\.(?:js|css|svg|png))["')]""")]
    private static partial Regex RelativeUrl();
}
