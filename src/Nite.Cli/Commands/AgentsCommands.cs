using System.ComponentModel;
using System.Text;
using Nite.Cli.Agents;
using Nite.Cli.Infrastructure;
using Nite.Packages;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Nite.Cli.Commands;

internal class AgentsSettings : CommandSettings
{
    [CommandOption("-C|--dir <DIRECTORY>")]
    [Description("Project directory. Defaults to the current directory.")]
    public string? Directory { get; set; }

    [CommandOption("--agents <AGENTS>")]
    [Description("Comma-separated agents to set up: claude, codex, cursor, copilot, gemini. Defaults to claude for init, and to the agents already set up for update and check.")]
    public string? Agents { get; set; }

    [CommandOption("--copy")]
    [Description("Copy the skill into .claude/skills instead of linking it (the fallback on Windows without symlinks).")]
    public bool Copy { get; set; }

    [CommandOption("--dry-run")]
    [Description("Show what would change, and write nothing.")]
    public bool DryRun { get; set; }

    public string ProjectDirectory => Path.GetFullPath(Directory ?? Environment.CurrentDirectory);

    public override ValidationResult Validate()
    {
        foreach (var agent in ParseAgents(Agents) ?? [])
        {
            if (!AgentSetup.Agents.Contains(agent))
            {
                return ValidationResult.Error($"Unknown agent '{agent}'. Choose from {string.Join(", ", AgentSetup.Agents)}.");
            }
        }
        return ValidationResult.Success();
    }

    public static List<string>? ParseAgents(string? text) =>
        text?.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a => a.ToLowerInvariant()).Distinct().ToList();
}

internal static class AgentsOutput
{
    public static void Print(IEnumerable<AgentAction> actions, bool dryRun)
    {
        foreach (var action in actions)
        {
            var path = Markup.Escape(action.Path);
            var detail = action.Detail is null ? "" : $" [grey]({Markup.Escape(action.Detail)})[/]";
            switch (action.Change)
            {
                case AgentChange.Create: AnsiConsole.MarkupLine($"[green]+[/] {path}{detail}"); break;
                case AgentChange.Update: AnsiConsole.MarkupLine($"[yellow]~[/] {path}{detail}"); break;
                case AgentChange.Link: AnsiConsole.MarkupLine($"[green]+[/] {path}{detail} [grey](link)[/]"); break;
                case AgentChange.Same: AnsiConsole.MarkupLine($"[grey]=[/] {path}{detail} [grey](up to date)[/]"); break;
                default: AnsiConsole.MarkupLine($"[grey]·[/] {path}{detail}"); break;
            }
        }
        if (dryRun)
        {
            AnsiConsole.MarkupLine("[grey]Dry run: nothing was written.[/]");
        }
    }

    /// <summary>The agents already set up in the project, for update and check.</summary>
    public static List<string> Detect(string root) =>
        Directory.Exists(Path.Combine(root, ".claude", "skills")) || File.Exists(Path.Combine(root, "CLAUDE.md")) ? ["claude"] : [];
}

/// <summary><c>nite agents init</c>: writes the skill, the AGENTS.md block and each agent's shim.</summary>
internal sealed class AgentsInitCommand : Command<AgentsSettings>
{
    public override int Execute(CommandContext context, AgentsSettings settings, CancellationToken cancellationToken)
    {
        var agents = AgentsSettings.ParseAgents(settings.Agents) ?? ["claude"];
        AnsiConsole.MarkupLine($"Setting up coding agents ({Markup.Escape(string.Join(", ", agents))}) for NiteFx {Markup.Escape(AgentSetup.Version)}");
        AgentsOutput.Print(AgentSetup.Apply(settings.ProjectDirectory, agents, settings.Copy, settings.DryRun), settings.DryRun);
        return 0;
    }
}

/// <summary><c>nite agents update</c>: the same writes, for the installed version, only where a setup exists.</summary>
internal sealed class AgentsUpdateCommand : Command<AgentsSettings>
{
    public override int Execute(CommandContext context, AgentsSettings settings, CancellationToken cancellationToken)
    {
        var root = settings.ProjectDirectory;
        if (!Directory.Exists(Path.Combine(root, AgentSetup.SkillFolder, AgentSetup.SkillName)))
        {
            throw new CliException("No NiteFx skill here yet. Run nite agents init.");
        }
        var agents = AgentsSettings.ParseAgents(settings.Agents) ?? AgentsOutput.Detect(root);
        AgentsOutput.Print(AgentSetup.Apply(root, agents, settings.Copy, settings.DryRun), settings.DryRun);
        return 0;
    }
}

/// <summary><c>nite agents check</c>: exit 1 when the skill or AGENTS.md block is missing or from another version.</summary>
internal sealed class AgentsCheckCommand : Command<AgentsSettings>
{
    public override int Execute(CommandContext context, AgentsSettings settings, CancellationToken cancellationToken)
    {
        var root = settings.ProjectDirectory;
        var agents = AgentsSettings.ParseAgents(settings.Agents) ?? AgentsOutput.Detect(root);
        var actions = AgentSetup.Apply(root, agents, settings.Copy, dryRun: true);
        var stale = actions.Where(a => a.IsStale).ToList();
        if (stale.Count == 0)
        {
            Output.Success($"Agent files match NiteFx {Markup.Escape(AgentSetup.Version)}");
            return 0;
        }
        AgentsOutput.Print(stale, dryRun: false);
        AnsiConsole.MarkupLine($"[red]stale[/] {stale.Count} file(s) differ from NiteFx {Markup.Escape(AgentSetup.Version)}. Run [bold]nite agents update[/] (or [bold]init[/] if none exist).");
        return 1;
    }
}

internal sealed class PromptUpgradeSettings : CommandSettings
{
    [CommandOption("--from <VERSION>")]
    [Description("The NiteFx version the project is on now.")]
    public string? From { get; set; }

    public override ValidationResult Validate() =>
        From is null ? ValidationResult.Error("Say which version the project is on: nite prompt upgrade --from 0.11.0.")
        : !SemVersion.TryParse(From, out _) ? ValidationResult.Error($"'{From}' is not a version such as 0.11.0.")
        : ValidationResult.Success();
}

/// <summary><c>nite prompt upgrade</c>: writes upgrade instructions to stdout, to pipe into an agent.</summary>
internal sealed class PromptUpgradeCommand : Command<PromptUpgradeSettings>
{
    public override int Execute(CommandContext context, PromptUpgradeSettings settings, CancellationToken cancellationToken)
    {
        Console.Out.Write(Build(settings.From!, Tooling.ShortVersion));
        return 0;
    }

    internal static string Build(string from, string to)
    {
        var fromVersion = SemVersion.Parse(from);
        var toVersion = SemVersion.TryParse(to, out var parsed) ? parsed : null;
        var notes = AgentSetup.UpgradeNotes()
            .Where(n => SemVersion.Parse(n.Version).CompareTo(fromVersion) > 0 && (toVersion is null || SemVersion.Parse(n.Version).CompareTo(toVersion) <= 0))
            .OrderBy(n => SemVersion.Parse(n.Version))
            .ToList();

        var text = new StringBuilder();
        text.AppendLine($"Upgrade this NiteFx app from {from} to {to}.");
        text.AppendLine();
        text.AppendLine("Do these steps in order and stop to ask if something is ambiguous:");
        text.AppendLine();
        text.AppendLine($"1. Check `nite version` reports {to}. If not, run `nite update-self`.");
        text.AppendLine($"2. In the project file, set the `Nite` package reference to version {to}.");
        text.AppendLine("3. Run `nite install`, then `dotnet build`, and fix any warnings or errors the upgrade causes.");
        text.AppendLine("4. Run `nite agents update` to refresh the NiteFx skill and the block in AGENTS.md.");
        text.AppendLine("5. Apply the changes below that affect this project. Skip any that do not apply.");
        text.AppendLine("6. Run `nite test` if the project has client tests, then check that `nite watch` starts.");
        text.AppendLine();
        if (notes.Count == 0)
        {
            text.AppendLine($"No release between {from} and {to} needs changes to an app. Steps 1 to 4 are enough.");
            return text.ToString();
        }
        text.AppendLine("## Changes by version");
        foreach (var (version, body) in notes)
        {
            text.AppendLine();
            text.AppendLine($"### {version}");
            text.AppendLine();
            text.AppendLine(body);
        }
        text.AppendLine();
        text.AppendLine("Full release notes: https://github.com/nite-net/nite/releases");
        return text.ToString();
    }
}
