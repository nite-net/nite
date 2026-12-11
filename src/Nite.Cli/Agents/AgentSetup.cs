using System.Reflection;
using System.Text;

namespace Nite.Cli.Agents;

/// <summary>What <c>nite agents</c> did (or would do) to one path.</summary>
internal enum AgentChange { Create, Update, Same, Link, Note }

internal sealed record AgentAction(string Path, AgentChange Change, string? Detail = null)
{
    /// <summary>True when the path is out of date, so <c>nite agents check</c> fails.</summary>
    public bool IsStale => Change is AgentChange.Create or AgentChange.Update or AgentChange.Link;
}

/// <summary>
/// Writes the NiteFx skill for coding agents: one canonical copy in <c>.agents/skills/nitefx</c>, a
/// marked block in <c>AGENTS.md</c>, and a small shim for each agent that needs one. The text is
/// embedded in the tool, so it always describes the version that wrote it.
/// </summary>
internal static class AgentSetup
{
    public const string SkillFolder = ".agents/skills";
    public const string SkillName = "nitefx";
    public const string BlockStart = "<!-- nite:begin (managed by `nite agents update`; edit outside these markers) -->";
    public const string BlockEnd = "<!-- nite:end -->";

    /// <summary>Agents that read <c>AGENTS.md</c> and <c>.agents/skills</c> themselves, so need no shim.</summary>
    public static readonly string[] NativeAgents = ["codex", "cursor", "copilot", "gemini"];

    public static readonly string[] Agents = ["claude", .. NativeAgents];

    public static string Version => Infrastructure.Tooling.ShortVersion;

    /// <summary>The skill's files, relative to <c>.agents/skills/nitefx</c>, filled in for this version.</summary>
    public static IReadOnlyList<(string Path, string Content)> SkillFiles(string version)
    {
        const string prefix = "agents/skill/";
        var assembly = typeof(AgentSetup).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(n => (n[prefix.Length..].Replace('\\', '/'), ReadResource(assembly, n).Replace("{{version}}", version, StringComparison.Ordinal)))
            .ToList();
    }

    /// <summary>The upgrade notes, one entry per version that needs the app to change.</summary>
    public static IReadOnlyList<(string Version, string Notes)> UpgradeNotes()
    {
        var assembly = typeof(AgentSetup).Assembly;
        var text = ReadResource(assembly, "agents/upgrades.md");
        var sections = new List<(string, string)>();
        foreach (var part in text.Split("\n## ", StringSplitOptions.RemoveEmptyEntries))
        {
            var chunk = part.StartsWith("## ", StringComparison.Ordinal) ? part[3..] : part;
            var newline = chunk.IndexOf('\n');
            sections.Add((chunk[..newline].Trim(), chunk[(newline + 1)..].Trim()));
        }
        return sections;
    }

    public static string Block(string version) => $"""
        {BlockStart}
        ## NiteFx

        This app uses NiteFx {version}: TypeScript and React inside ASP.NET Core, with no Node.js,
        npm or Vite. Before changing client code, packages, hosting or tests, read
        `{SkillFolder}/{SkillName}/SKILL.md`.

        - Run it with `nite watch`. Add packages with `nite add <package>`, never with npm.
        - Publish with `dotnet publish -c Release`, which runs `nite build`.
        - `nite agents update` refreshes this block and the skill after upgrading NiteFx.
        {BlockEnd}
        """.Replace("\r\n", "\n");

    /// <summary>
    /// Plans (and, unless <paramref name="dryRun"/>, performs) the setup. Files outside the managed
    /// block and the skill folder are never changed.
    /// </summary>
    public static List<AgentAction> Apply(string root, IReadOnlyCollection<string> agents, bool copy, bool dryRun, string? version = null)
    {
        version ??= Version;
        var actions = new List<AgentAction>();

        foreach (var (path, content) in SkillFiles(version))
        {
            var relative = $"{SkillFolder}/{SkillName}/{path}";
            actions.Add(WriteFile(root, relative, content, dryRun));
        }

        actions.Add(UpsertBlock(root, "AGENTS.md", Block(version), dryRun));

        if (agents.Contains("claude"))
        {
            actions.AddRange(ClaudeShim(root, version, copy, dryRun));
        }
        foreach (var agent in agents.Where(a => NativeAgents.Contains(a)))
        {
            actions.Add(new AgentAction($"({agent})", AgentChange.Note, "reads AGENTS.md, which points at the skill; nothing else to write"));
        }
        return actions;
    }

    private static IEnumerable<AgentAction> ClaudeShim(string root, string version, bool copy, bool dryRun)
    {
        var skills = Path.Combine(root, ".claude", "skills");
        var target = $"../{SkillFolder}";
        var info = new DirectoryInfo(skills);

        if (info.LinkTarget is not null)
        {
            // Already a link: it sees whatever .agents/skills holds.
            yield return new AgentAction(".claude/skills", AgentChange.Same, $"-> {info.LinkTarget}");
        }
        else if (!copy && !Directory.Exists(skills) && !File.Exists(skills))
        {
            var made = false;
            if (!dryRun)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(skills)!);
                try
                {
                    Directory.CreateSymbolicLink(skills, target);
                    made = true;
                }
                catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
                {
                    // Windows without developer mode, or a file system without links: copy instead.
                }
            }
            if (dryRun || made)
            {
                yield return new AgentAction(".claude/skills", AgentChange.Link, $"-> {target}");
            }
            else
            {
                foreach (var action in ClaudeCopies(root, version, dryRun))
                {
                    yield return action;
                }
            }
        }
        else
        {
            foreach (var action in ClaudeCopies(root, version, dryRun))
            {
                yield return action;
            }
        }

        var claudeMd = Path.Combine(root, "CLAUDE.md");
        if (!File.Exists(claudeMd))
        {
            yield return WriteFile(root, "CLAUDE.md", "@AGENTS.md\n", dryRun);
        }
        else if (!File.ReadAllText(claudeMd).Contains("@AGENTS.md", StringComparison.Ordinal))
        {
            yield return new AgentAction("CLAUDE.md", AgentChange.Note, "exists without @AGENTS.md; add that line so Claude Code reads AGENTS.md");
        }
        else
        {
            yield return new AgentAction("CLAUDE.md", AgentChange.Same);
        }
    }

    /// <summary>With --copy, on Windows without symlinks, or when .claude/skills is already a real folder.</summary>
    private static IEnumerable<AgentAction> ClaudeCopies(string root, string version, bool dryRun)
    {
        foreach (var (path, content) in SkillFiles(version))
        {
            yield return WriteFile(root, $".claude/skills/{SkillName}/{path}", content, dryRun);
        }
    }

    internal static AgentAction WriteFile(string root, string relative, string content, bool dryRun)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        content = content.Replace("\r\n", "\n");
        AgentChange change;
        if (!File.Exists(path))
        {
            change = AgentChange.Create;
        }
        else if (File.ReadAllText(path).Replace("\r\n", "\n") == content)
        {
            return new AgentAction(relative, AgentChange.Same);
        }
        else
        {
            change = AgentChange.Update;
        }
        if (!dryRun)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }
        return new AgentAction(relative, change);
    }

    /// <summary>Puts <paramref name="block"/> between the markers in a file, keeping everything else.</summary>
    internal static AgentAction UpsertBlock(string root, string relative, string block, bool dryRun)
    {
        var path = Path.Combine(root, relative);
        if (!File.Exists(path))
        {
            return WriteFile(root, relative, $"# AGENTS.md\n\n{block}\n", dryRun);
        }

        var text = File.ReadAllText(path);
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var normalized = text.Replace("\r\n", "\n");
        var start = normalized.IndexOf("<!-- nite:begin", StringComparison.Ordinal);
        var end = normalized.IndexOf(BlockEnd, StringComparison.Ordinal);
        string updated;
        if (start >= 0 && end > start)
        {
            updated = normalized[..start] + block + normalized[(end + BlockEnd.Length)..];
        }
        else
        {
            updated = normalized.TrimEnd('\n') + "\n\n" + block + "\n";
        }

        if (updated == normalized)
        {
            return new AgentAction(relative, AgentChange.Same);
        }
        if (!dryRun)
        {
            File.WriteAllText(path, updated.Replace("\n", newline), new UTF8Encoding(false));
        }
        return new AgentAction(relative, AgentChange.Update, start >= 0 ? "managed block" : "managed block appended");
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing embedded resource {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
