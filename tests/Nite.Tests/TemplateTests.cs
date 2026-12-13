using System.Text.Json;
using System.Text.RegularExpressions;
using Nite.Cli.Commands;
using Nite.Cli.Templates;

namespace Nite.Tests;

/// <summary>The dotnet new templates, which nite init writes too.</summary>
public partial class TemplateTests
{
    private static readonly string Content = Path.Combine(RepositoryRoot(), "src", "Nite.Templates", "content");

    // NITE_PUBLIC_ is the client env prefix that template docs mention, not a placeholder.
    [GeneratedRegex(@"NITE_(?!PUBLIC_)[A-Z_]+")]
    private static partial Regex Placeholder();

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void The_cli_embeds_every_template_file(string template)
    {
        var onDisk = Directory.EnumerateFiles(Path.Combine(Content, template), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Path.Combine(Content, template), f).Replace('\\', '/'))
            .Where(f => !f.StartsWith(".template.config/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        var embedded = ProjectTemplates.For(template).Keys.Concat(ProjectTemplates.BinaryFor(template).Keys).ToList();

        Assert.Equal(onDisk, embedded.Order(StringComparer.Ordinal));
        Assert.Contains(".gitignore", embedded);
        Assert.Contains("NiteApp.csproj", embedded);
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void The_photo_is_embedded_as_bytes_not_text(string template)
    {
        var photo = ProjectTemplates.BinaryFor(template)["wwwroot/moon.webp"];

        Assert.Equal(File.ReadAllBytes(Path.Combine(Content, template, "wwwroot", "moon.webp")), photo);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(photo, 0, 4));
        Assert.DoesNotContain("wwwroot/moon.webp", ProjectTemplates.For(template).Keys);
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void An_empty_app_leaves_out_the_starter_page_and_nothing_else(string template)
    {
        var full = ProjectTemplates.For(template).Keys.Concat(ProjectTemplates.BinaryFor(template).Keys).ToHashSet();
        var empty = ProjectTemplates.For(template, empty: true).Keys.Concat(ProjectTemplates.BinaryFor(template, empty: true).Keys).ToHashSet();

        Assert.Subset(full, empty);
        Assert.Equal(
            ["Moon.cs", "wwwroot/moon.webp"],
            full.Except(empty).Where(f => !f.StartsWith("Client/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.All(full.Except(empty), f => Assert.Contains("moon", f, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("NiteApp.csproj", empty);
        Assert.Contains("nite.json", empty);
        Assert.Contains("AGENTS.md", empty);
        Assert.Empty(ProjectTemplates.BinaryFor(template, empty: true));
        Assert.DoesNotContain("moon", string.Concat(ProjectTemplates.For(template, empty: true).Values), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_empty_spa_app_renders_nothing_and_has_no_demo_api()
    {
        var files = ProjectTemplates.For(ProjectTemplates.Spa, empty: true);

        Assert.Equal("export function App() {\n  return <></>;\n}\n", files["Client/App.tsx"]);
        Assert.Contains("app.MapNiteSpa();", files["Program.cs"]);
        Assert.DoesNotContain("MapGet(\"/api/moon\"", files["Program.cs"]);
        Assert.Contains("light-dark(", files["Client/styles.css"]);
        Assert.Contains("name=\"color-scheme\"", files["Client/index.html"]);
    }

    [Fact]
    public void An_empty_islands_app_has_a_blank_home_page()
    {
        var files = ProjectTemplates.For(ProjectTemplates.Islands, empty: true);

        Assert.DoesNotContain("<island", files["Pages/Index.cshtml"]);
        Assert.Contains("<h1>NITE_TITLE</h1>", files["Pages/Index.cshtml"]);
        Assert.DoesNotContain("MoonPhase", files["Program.cs"]);
        Assert.Contains("app.MapRazorPages()", files["Program.cs"]);
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void Agents_md_describes_the_starter_page_only_when_there_is_one(string template)
    {
        var full = ProjectTemplates.For(template)["AGENTS.md"];
        var empty = ProjectTemplates.For(template, empty: true)["AGENTS.md"];

        Assert.Contains("## The starter page", full);
        Assert.Contains("nite init --empty-app", full);
        Assert.DoesNotContain("The starter page", empty);
        Assert.DoesNotContain("moon", empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nite:starter", empty);
        Assert.Contains("## Commands", empty);
        Assert.DoesNotContain("\n\n\n", empty);
    }

    [Fact]
    public void Both_templates_share_one_copy_of_the_moon_maths_and_photo()
    {
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(Content, "spa", "Moon.cs")),
            File.ReadAllBytes(Path.Combine(Content, "islands", "Moon.cs")));
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(Content, "spa", "wwwroot", "moon.webp")),
            File.ReadAllBytes(Path.Combine(Content, "islands", "wwwroot", "moon.webp")));
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void The_starter_follows_the_system_color_scheme_without_script(string template)
    {
        var head = template == ProjectTemplates.Spa ? "Client/index.html" : "Pages/Shared/_Layout.cshtml";
        var css = template == ProjectTemplates.Spa ? "Client/styles.css" : "wwwroot/site.css";
        var files = ProjectTemplates.For(template);

        Assert.Contains("<meta name=\"color-scheme\" content=\"light dark\" />", files[head]);
        Assert.Contains("color-scheme: light dark;", files[css]);
        Assert.Contains("light-dark(", files[css]);
        Assert.DoesNotContain("<script", files[head].Replace("<script type=\"module\" src=\"./main.tsx\"></script>", ""));
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void Template_json_replaces_every_placeholder_the_files_use(string template)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Content, template, ".template.config", "template.json")));
        var replaced = json.RootElement.GetProperty("symbols").EnumerateObject()
            .Select(s => s.Value.GetProperty("replaces").GetString()!)
            .ToHashSet();
        Assert.Equal("NiteApp", json.RootElement.GetProperty("sourceName").GetString());
        Assert.Equal($"nite-{template}", json.RootElement.GetProperty("shortName").GetString());

        var used = ProjectTemplates.For(template).Values.SelectMany(text => Placeholder().Matches(text).Select(m => m.Value)).ToHashSet();
        Assert.NotEmpty(used);
        Assert.Subset(used, replaced);
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void Nite_init_fills_every_placeholder(string template)
    {
        var replacements = new Dictionary<string, string>
        {
            [ProjectTemplates.PackageReference] = "<!-- reference -->\n",
            ["NiteApp"] = "My-App",
            ["NITE_TITLE"] = "My-App",
            ["NITE_NAMESPACE"] = "My_App",
            ["NITE_PORT"] = "5123",
            ["NITE_FRAMEWORK"] = "net11.0",
        };

        foreach (var (file, text) in ProjectTemplates.For(template))
        {
            var filled = InitCommand.Fill(text, replacements);
            Assert.DoesNotMatch(Placeholder(), filled);
            Assert.DoesNotContain("NiteApp", InitCommand.Fill(file, replacements) + filled);
        }
        var project = InitCommand.Fill(ProjectTemplates.For(template)["NiteApp.csproj"], replacements);
        Assert.Contains("<!-- reference -->", project);
        Assert.Contains("<RootNamespace>My_App</RootNamespace>", project);
        Assert.Contains("<TargetFramework>net11.0</TargetFramework>", project);
    }

    [Theory]
    [InlineData(ProjectTemplates.Spa)]
    [InlineData(ProjectTemplates.Islands)]
    public void Dotnet_new_offers_the_frameworks_nite_init_does(string template)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Content, template, ".template.config", "template.json")));
        var framework = json.RootElement.GetProperty("symbols").GetProperty("Framework");

        Assert.Equal(ProjectTemplates.Frameworks, framework.GetProperty("choices").EnumerateArray().Select(c => c.GetProperty("choice").GetString()));
        // The default must build on the oldest supported SDK; dotnet new -f net11.0 picks the other.
        Assert.Equal(ProjectTemplates.Frameworks[0], framework.GetProperty("defaultValue").GetString());
        Assert.Equal("NITE_FRAMEWORK", framework.GetProperty("replaces").GetString());
    }

    [Theory]
    [InlineData("10.0.115", null, "net10.0")]
    [InlineData("11.0.100", null, "net11.0")]
    [InlineData("11.0.100-rc.2.26504.105", null, "net11.0")]
    [InlineData("12.0.100", null, "net11.0")]
    [InlineData("9.0.300", null, "net10.0")]
    [InlineData(null, 10, "net10.0")]
    [InlineData(null, 11, "net11.0")]
    [InlineData("not a version", 11, "net11.0")]
    public void Nite_init_targets_the_newest_framework_the_sdk_builds(string? sdk, int? runtime, string expected)
    {
        Assert.Equal(expected, InitCommand.DefaultFramework(sdk, runtime));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Nite.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Run the tests from the repository.");
    }
}
