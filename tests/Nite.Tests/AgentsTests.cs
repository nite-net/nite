using Nite.Cli.Agents;
using Nite.Cli.Commands;

namespace Nite.Tests;

public class AgentsTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("nite-agents-");
    private string Root => _directory.FullName;

    public void Dispose() => _directory.Delete(recursive: true);

    private string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    [Fact]
    public void Init_writes_the_skill_a_marked_block_and_the_claude_shim()
    {
        AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: false, "1.2.3");

        var skill = Read(".agents/skills/nitefx/SKILL.md");
        Assert.StartsWith("---\nname: nitefx\n", skill);
        Assert.Contains("NiteFx 1.2.3", skill);
        Assert.DoesNotContain("{{version}}", skill);
        Assert.True(File.Exists(Path.Combine(Root, ".agents/skills/nitefx/references/hosting.md")));
        Assert.Contains(AgentSetup.BlockStart, Read("AGENTS.md"));
        Assert.Equal("@AGENTS.md\n", Read("CLAUDE.md"));

        var link = new DirectoryInfo(Path.Combine(Root, ".claude", "skills"));
        Assert.True(link.LinkTarget is not null || File.Exists(Path.Combine(Root, ".claude/skills/nitefx/SKILL.md")));
        Assert.True(File.Exists(Path.Combine(Root, ".claude/skills/nitefx/SKILL.md")));
    }

    [Fact]
    public void Init_is_idempotent_and_check_agrees()
    {
        AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: false, "1.2.3");

        var again = AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: false, "1.2.3");
        Assert.DoesNotContain(again, a => a.IsStale);
        Assert.DoesNotContain(AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: true, "1.2.3"), a => a.IsStale);
        Assert.Contains(AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: true, "1.2.4"), a => a.IsStale);
    }

    [Fact]
    public void A_dry_run_writes_nothing()
    {
        var actions = AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: true, "1.2.3");

        Assert.NotEmpty(actions);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Root));
    }

    [Fact]
    public void Existing_agents_md_keeps_its_content_and_only_the_block_is_replaced()
    {
        File.WriteAllText(Path.Combine(Root, "AGENTS.md"), "# Mine\n\nKeep this.\n");
        AgentSetup.Apply(Root, [], copy: false, dryRun: false, "1.0.0");
        File.WriteAllText(Path.Combine(Root, "AGENTS.md"), Read("AGENTS.md") + "\nAfter the block.\n");

        AgentSetup.Apply(Root, [], copy: false, dryRun: false, "2.0.0");

        var text = Read("AGENTS.md");
        Assert.StartsWith("# Mine\n\nKeep this.\n", text);
        Assert.EndsWith("After the block.\n", text);
        Assert.Contains("NiteFx 2.0.0", text);
        Assert.DoesNotContain("NiteFx 1.0.0", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "nite:begin"));
    }

    [Fact]
    public void Copy_puts_the_skill_in_claude_skills_and_an_existing_claude_md_is_left_alone()
    {
        File.WriteAllText(Path.Combine(Root, "CLAUDE.md"), "My rules\n");

        var actions = AgentSetup.Apply(Root, ["claude"], copy: true, dryRun: false, "1.0.0");

        Assert.Null(new DirectoryInfo(Path.Combine(Root, ".claude", "skills")).LinkTarget);
        Assert.Equal(Read(".agents/skills/nitefx/SKILL.md"), Read(".claude/skills/nitefx/SKILL.md"));
        Assert.Equal("My rules\n", Read("CLAUDE.md"));
        Assert.Contains(actions, a => a.Path == "CLAUDE.md" && a.Change == AgentChange.Note);
    }

    [Fact]
    public void An_existing_claude_skills_folder_gets_a_copy_instead_of_being_replaced()
    {
        Directory.CreateDirectory(Path.Combine(Root, ".claude", "skills", "mine"));
        File.WriteAllText(Path.Combine(Root, ".claude/skills/mine/SKILL.md"), "mine");

        AgentSetup.Apply(Root, ["claude"], copy: false, dryRun: false, "1.0.0");

        Assert.Equal("mine", Read(".claude/skills/mine/SKILL.md"));
        Assert.True(File.Exists(Path.Combine(Root, ".claude/skills/nitefx/SKILL.md")));
    }

    [Fact]
    public void Upgrade_prompt_lists_only_versions_after_from_up_to_the_installed_one()
    {
        var prompt = PromptUpgradeCommand.Build("0.11.0", "0.12.0");

        Assert.Contains("from 0.11.0 to 0.12.0", prompt);
        Assert.Contains("### 0.12.0", prompt);
        Assert.DoesNotContain("### 0.11.0", prompt);
        Assert.DoesNotContain("### 0.10.0", prompt);

        Assert.Contains("### 0.10.0", PromptUpgradeCommand.Build("0.9.1", "0.12.0"));
        Assert.Contains("Steps 1 to 4 are enough", PromptUpgradeCommand.Build("0.12.0", "0.12.0"));
    }

    [Fact]
    public void Skill_and_notes_avoid_em_dashes_and_cover_the_references_they_link()
    {
        var files = AgentSetup.SkillFiles("1.0.0");
        foreach (var (_, content) in files)
        {
            Assert.DoesNotContain('—', content);
        }
        var skill = files.Single(f => f.Path == "SKILL.md").Content;
        foreach (var reference in files.Where(f => f.Path.StartsWith("references/", StringComparison.Ordinal)))
        {
            Assert.Contains(reference.Path, skill);
        }
        Assert.NotEmpty(AgentSetup.UpgradeNotes());
    }
}
