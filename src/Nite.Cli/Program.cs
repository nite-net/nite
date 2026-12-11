using Nite.Cli.Commands;
using Nite.Cli.Infrastructure;
using Nite.Esbuild;
using Nite.Packages;
using Spectre.Console;
using Spectre.Console.Cli;


// Redirected output (pipes, CI logs) can report a width of -1, which makes Spectre drop every
// line it renders. Fall back to $COLUMNS, then to something wide enough for tables.
if (AnsiConsole.Profile.Width <= 0)
{
    AnsiConsole.Profile.Width = int.TryParse(Environment.GetEnvironmentVariable("COLUMNS"), out var columns) && columns > 0 ? columns : 120;
}
if (AnsiConsole.Profile.Height <= 0)
{
    AnsiConsole.Profile.Height = 24;
}

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("nite");
    config.SetApplicationVersion(Tooling.ShortVersion);
    config.SetExceptionHandler((exception, _) => ReportError(exception));

    config.AddCommand<InitCommand>("init")
        .WithDescription("Create a project (a React SPA, or Razor Pages with islands).")
        .WithExample("init")
        .WithExample("init", "my-app")
        .WithExample("init", "my-site", "--template", "islands");

    config.AddCommand<InstallCommand>("install")
        .WithAlias("add")
        .WithAlias("i")
        .WithDescription("Install nite.json packages, or add new ones.")
        .WithExample("install")
        .WithExample("add", "react-router")
        .WithExample("add", "@types/node", "-D");

    config.AddCommand<RemoveCommand>("remove")
        .WithAlias("rm")
        .WithAlias("delete")
        .WithAlias("uninstall")
        .WithDescription("Remove packages from nite.json and node_modules.")
        .WithExample("rm", "react-router");

    config.AddCommand<ListCommand>("list")
        .WithAlias("ls")
        .WithDescription("Show installed packages.")
        .WithExample("list", "--all");

    config.AddCommand<UpdateCommand>("update")
        .WithAlias("up")
        .WithDescription("Check for newer packages and update within (or, with --latest, beyond) their ranges.")
        .WithExample("update", "--check")
        .WithExample("update")
        .WithExample("update", "react", "--latest");

    config.AddCommand<BuildCommand>("build")
        .WithDescription("Production build into wwwroot/_nite (dotnet publish runs this for you).");

    config.AddCommand<TestCommand>("test")
        .WithDescription("Run the client's tests with Vitest, configured from nite.json (needs Node.js).")
        .WithExample("test")
        .WithExample("test", "Button", "--watch")
        .WithExample("test", "--coverage")
        .WithExample("test", "--", "--reporter", "verbose");

    config.AddCommand<WatchCommand>("watch")
        .WithDescription("Run dotnet watch with Nite handling the browser (hot updates without losing state).")
        .WithExample("watch")
        .WithExample("watch", "--", "--launch-profile", "https");

    config.AddBranch("config", branch =>
    {
        branch.SetDescription("Show or change settings (registries, defaults). Credentials stay in .npmrc.");
        branch.AddCommand<ConfigListCommand>("list").WithAlias("ls").WithDescription("Effective settings for this directory.").WithExample("config", "list", "--show-origin");
        branch.AddCommand<ConfigGetCommand>("get").WithDescription("Print one setting.").WithExample("config", "get", "registry");
        branch.AddCommand<ConfigSetCommand>("set").WithDescription("Set a value in the user config.").WithExample("config", "set", "@mycompany:registry", "https://npm.mycompany.com/");
        branch.AddCommand<ConfigUnsetCommand>("unset").WithAlias("delete").WithDescription("Remove a value from the user config.");
        branch.AddCommand<ConfigPathCommand>("path").WithDescription("Print the user config file path.");
    });

    config.AddBranch("cache", branch =>
    {
        branch.SetDescription("Manage the download cache (tarballs, registry metadata, esbuild).");
        branch.AddCommand<CacheDirCommand>("dir").WithDescription("Print the cache directory.");
        branch.AddCommand<CacheCleanCommand>("clean").WithAlias("clear").WithDescription("Delete the cache.");
        branch.AddCommand<CacheVerifyCommand>("verify").WithDescription("Check cached tarballs and remove corrupt ones.");
    });

    config.AddBranch("agents", branch =>
    {
        branch.SetDescription("Set up coding agents (Claude Code, Codex, Cursor...) with a NiteFx skill that matches this version.");
        branch.AddCommand<AgentsInitCommand>("init").WithDescription("Write .agents/skills/nitefx, an AGENTS.md block and each agent's shim.").WithExample("agents", "init").WithExample("agents", "init", "--agents", "claude,codex", "--dry-run");
        branch.AddCommand<AgentsUpdateCommand>("update").WithDescription("Rewrite the skill and AGENTS.md block for the installed version.");
        branch.AddCommand<AgentsCheckCommand>("check").WithDescription("Exit 1 if they are out of date (for CI).");
    });

    config.AddBranch("prompt", branch =>
    {
        branch.SetDescription("Print a prompt for a coding agent: nite prompt upgrade --from 0.11.0 | claude -p");
        branch.AddCommand<PromptUpgradeCommand>("upgrade").WithDescription("Upgrade instructions from an older version to this one.").WithExample("prompt", "upgrade", "--from", "0.11.0");
    });

    config.AddCommand<VersionCommand>("version")
        .WithDescription("Show the Nite version.");

    config.AddCommand<UpdateSelfCommand>("update-self")
        .WithDescription("Update the nite tool itself (dotnet tool update).");
});

return await app.RunAsync(args);

static int ReportError(Exception exception)
{
    switch (exception)
    {
        case CliException:
            AnsiConsole.MarkupLine($"[red]error[/] {exception.Message}");
            break;
        case NitePackageException or EsbuildException or InvalidOperationException or HttpRequestException or IOException:
            AnsiConsole.MarkupLine($"[red]error[/] {Markup.Escape(exception.Message)}");
            break;
        case CommandAppException:
            AnsiConsole.MarkupLine($"[red]error[/] {Markup.Escape(exception.Message)}");
            AnsiConsole.MarkupLine("[grey]Run [bold]nite --help[/] for usage.[/]");
            break;
        case OperationCanceledException:
            return 130;
        default:
            AnsiConsole.WriteException(exception, ExceptionFormats.ShortenEverything);
            break;
    }
    return 1;
}
