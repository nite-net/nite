using System.Reflection;

namespace Nite.Cli.Templates;

/// <summary>
/// The files <c>nite init</c> writes: the <c>dotnet new</c> templates in src/Nite.Templates/content,
/// embedded in the CLI so both write the same files.
/// The one difference is the default target framework: <c>dotnet new</c> cannot see which SDK is
/// installed, so it defaults to net10.0, while <c>nite init</c> picks the newest the SDK can build. Placeholders, which template.json maps for
/// <c>dotnet new</c>: NiteApp (the project file name), NITE_TITLE (project name), NITE_NAMESPACE
/// (a valid C# namespace), NITE_PORT, NITE_FRAMEWORK (net10.0 or net11.0) and
/// <see cref="PackageReference"/> (how the project gets Nite).
/// </summary>
internal static partial class ProjectTemplates
{
    public const string Spa = "spa";
    public const string Islands = "islands";
    public static readonly string[] Names = [Spa, Islands];

    /// <summary>The target frameworks a new project can use, oldest first; template.json lists the same.</summary>
    public static readonly string[] Frameworks = ["net10.0", "net11.0"];

    /// <summary>The Nite reference in the templates' project files, exactly as written there.</summary>
    public const string PackageReference =
        "  <ItemGroup>\n" +
        "    <PackageReference Include=\"Nite\" Version=\"NITE_VERSION\" />\n" +
        "  </ItemGroup>\n" +
        "\n";

    private const string ResourcePrefix = "templates/";

    /// <summary>Files that are copied as bytes, not text.</summary>
    private static readonly string[] BinaryExtensions = [".webp"];

    /// <summary>
    /// What <c>nite init --empty-app</c> changes: the files of the starter page that are left out, and
    /// the ones written in their blank form instead. Everything else, styles and AGENTS.md included,
    /// is the same as in the full template.
    /// </summary>
    private static readonly Dictionary<string, (string[] Omit, Dictionary<string, string> Replace)> Empty = new()
    {
        [Spa] = (
            ["Moon.cs", "Client/Moon.tsx", "wwwroot/moon.webp"],
            new()
            {
                ["Program.cs"] =
                    "using Nite;\n" +
                    "\n" +
                    "var builder = WebApplication.CreateBuilder(args);\n" +
                    "builder.Services.AddNite();\n" +
                    "\n" +
                    "var app = builder.Build();\n" +
                    "\n" +
                    "// Development: compiles Client/ on request with hot updates. Production: caches hashed bundles for good.\n" +
                    "app.UseNite();\n" +
                    "\n" +
                    "// Your API goes under /api, for example: app.MapGet(\"/api/hello\", () => new { message = \"Hello\" });\n" +
                    "\n" +
                    "app.MapStaticAssets();\n" +
                    "\n" +
                    "// Serves Client/index.html for \"/\" and client-side routes; /api/* never falls back.\n" +
                    "app.MapNiteSpa();\n" +
                    "\n" +
                    "app.Run();\n",
                ["Client/App.tsx"] =
                    "export function App() {\n" +
                    "  return <></>;\n" +
                    "}\n",
            }),
        [Islands] = (
            ["Moon.cs", "Client/islands/Moon.tsx", "Client/MoonDisc.tsx", "wwwroot/moon.webp"],
            new()
            {
                ["Program.cs"] =
                    "using Nite;\n" +
                    "\n" +
                    "var builder = WebApplication.CreateBuilder(args);\n" +
                    "builder.Services.AddRazorPages();\n" +
                    "builder.Services.AddNite();\n" +
                    "\n" +
                    "var app = builder.Build();\n" +
                    "\n" +
                    "if (!app.Environment.IsDevelopment())\n" +
                    "{\n" +
                    "    app.UseExceptionHandler(\"/Error\");\n" +
                    "}\n" +
                    "\n" +
                    "// Development: compiles Client/ on request with hot updates. Production: caches hashed bundles for good.\n" +
                    "app.UseNite();\n" +
                    "\n" +
                    "app.UseRouting();\n" +
                    "app.MapStaticAssets();\n" +
                    "app.MapRazorPages().WithStaticAssets();\n" +
                    "\n" +
                    "app.Run();\n",
                ["Pages/Index.cshtml"] =
                    "@page\n" +
                    "@{\n" +
                    "    ViewData[\"Title\"] = \"Home\";\n" +
                    "}\n" +
                    "\n" +
                    "<h1>NITE_TITLE</h1>\n",
            }),
    };

    /// <summary>The text files a template writes. With <paramref name="empty"/>, the blank app: no starter page.</summary>
    public static IReadOnlyDictionary<string, string> For(string template, bool empty = false)
    {
        var files = Read(template, empty).Where(f => f.Value is string).ToDictionary(f => f.Key, f => (string)f.Value, StringComparer.Ordinal);
        if (empty)
        {
            foreach (var (file, content) in Empty[template].Replace)
            {
                files[file] = content;
            }
            foreach (var file in files.Keys.Where(f => f is "AGENTS.md" or "Client/styles.css" or "wwwroot/site.css").ToList())
            {
                files[file] = StripStarterPage(files[file]);
            }
        }
        return files;
    }

    /// <summary>The binary files a template writes (the starter page's photo), by path.</summary>
    public static IReadOnlyDictionary<string, byte[]> BinaryFor(string template, bool empty = false) =>
        Read(template, empty).Where(f => f.Value is byte[]).ToDictionary(f => f.Key, f => (byte[])f.Value, StringComparer.Ordinal);

    /// <summary>The template's embedded files: text as string, binary as byte[]. Starter-page files are left out when empty.</summary>
    private static Dictionary<string, object> Read(string template, bool empty)
    {
        if (!Names.Contains(template))
        {
            throw new ArgumentOutOfRangeException(nameof(template));
        }

        var assembly = typeof(ProjectTemplates).Assembly;
        var prefix = ResourcePrefix + template + "/";
        var omit = empty ? Empty[template].Omit : [];
        var files = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            // MSBuild's RecursiveDir uses the build machine's separator.
            var path = resource.Replace('\\', '/');
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            var relative = path[prefix.Length..];
            if (!omit.Contains(relative))
            {
                files[relative] = BinaryExtensions.Contains(Path.GetExtension(relative), StringComparer.OrdinalIgnoreCase)
                    ? ReadBytes(assembly, resource)
                    : ReadText(assembly, resource);
            }
        }
        return files;
    }

    /// <summary>
    /// Removes what the starter page owns from a shared file: the part of AGENTS.md between
    /// <c>&lt;!-- nite:starter --&gt;</c> and <c>&lt;!-- /nite:starter --&gt;</c>, and the same in a stylesheet
    /// between <c>/* nite:starter */</c> and <c>/* /nite:starter */</c>.
    /// </summary>
    internal static string StripStarterPage(string text) =>
        StarterBlock().Replace(text, "");

    [System.Text.RegularExpressions.GeneratedRegex(@"[ \t]*(<!-- |/\* )nite:starter( -->| \*/)\n.*?[ \t]*(<!-- |/\* )/nite:starter( -->| \*/)\n\n?", System.Text.RegularExpressions.RegexOptions.Singleline)]
    private static partial System.Text.RegularExpressions.Regex StarterBlock();

    private static string ReadText(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        // Checked out on Windows, the files may have CRLF endings; projects get LF either way.
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    private static byte[] ReadBytes(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
