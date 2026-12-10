using System.Reflection;

namespace Nite.Runtime;

/// <summary>The browser runtime shipped inside the Nite assembly.</summary>
internal static class RuntimeSources
{
    public static string IslandLoader { get; } = Read("islands.js");
    public static string ReactRenderer { get; } = Read("react-renderer.js");
    public static string DevClient { get; } = Read("client.js");
    public static string RefreshRuntime { get; } = Read("refresh.js");
    public static string ClientConfig { get; } = Read("config.js");

    /// <summary>The import that gives client code <see cref="NiteOptions.ClientConfig"/>'s values.</summary>
    public const string ClientConfigSpecifier = "nite:config";

    /// <summary>
    /// The module behind <c>import.meta.env.BASE_URL</c> and <c>process.env.PUBLIC_URL</c>. The
    /// path base is found from where the module itself was served, since everything NiteFx serves
    /// is under <c>{PathBase}/_nite/</c>: <paramref name="up"/> is the way from the module's folder
    /// back to the path base (<c>"../"</c> for a built chunk in <c>/_nite/</c>, <c>"../../"</c>
    /// for <c>/_nite/runtime/base.js</c> in development). Nothing else is needed in the page, so it
    /// works the same in SPA pages, Razor pages and islands. Both values are marked pure, so a build
    /// that never reads them leaves the module out.
    /// </summary>
    public static string BaseModule(string up) => $$"""
        // import.meta.env.BASE_URL: the app's path base with a trailing slash ("/" or "/shop/").
        export const {{NiteEnvironment.BaseUrlIdentifier}} = /* @__PURE__ */ (() => new URL({{System.Text.Json.JsonSerializer.Serialize(up)}}, import.meta.url).pathname)();
        // process.env.PUBLIC_URL, as in Create React App: the same without the trailing slash.
        export const {{NiteEnvironment.PublicUrlIdentifier}} = /* @__PURE__ */ (() => {{NiteEnvironment.BaseUrlIdentifier}}.slice(0, -1))();

        """;

    /// <summary>Bare imports the built-in React renderer needs pre-bundled.</summary>
    public static readonly string[] ReactRendererImports = ["react", "react-dom/client"];

    /// <summary>
    /// The renderer module for a production build, which esbuild bundles from <c>.nite/runtime</c>.
    /// A custom renderer is re-exported by absolute path.
    /// </summary>
    public static string RendererForBuild(NiteProject project) =>
        project.CustomRendererPath is { } custom
            ? $"export * from {System.Text.Json.JsonSerializer.Serialize(NitePaths.ToUrlPath(custom))};\n"
            : ReactRenderer;

    /// <summary>The renderer module for the dev server, served at <c>/_nite/runtime/renderer.js</c>.</summary>
    public static string RendererForDev(NiteProject project) =>
        project.CustomRendererPath is { } custom
            ? $"export * from {System.Text.Json.JsonSerializer.Serialize("../src/" + project.RelativeToClientRoot(custom))};\n"
            : ReactRenderer;

    private static string Read(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Nite.Runtime.{name}")
            ?? throw new InvalidOperationException($"Nite runtime resource {name} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
