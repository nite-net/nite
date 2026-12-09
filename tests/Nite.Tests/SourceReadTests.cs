using Nite.Dev;

namespace Nite.Tests;

/// <summary>
/// The dev server reads a changed file for a hot update. Editors save by truncating the file and
/// then writing it, and a writer paused in between leaves an empty file on disk: compiled, that is
/// a module with no exports, its importers fail to link, and the page reloads.
/// </summary>
public class SourceReadTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("nite-read-");

    public void Dispose() => _directory.Delete(recursive: true);

    private string File(string text)
    {
        var path = Path.Combine(_directory.FullName, "Subject.tsx");
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    private static (long, long) StampOf(string path)
    {
        var info = new FileInfo(path);
        return (info.LastWriteTimeUtc.Ticks, info.Length);
    }

    [Fact]
    public async Task A_changed_file_read_while_empty_waits_for_the_write_that_follows()
    {
        var path = File("");
        const string Text = "export default function Subject() { return null; }\n";
        var write = Task.Run(async () =>
        {
            await Task.Delay(40);
            System.IO.File.WriteAllText(path, Text);
        });

        var (source, stamp) = await NiteDevServer.ReadSourceAsync(path, StampOf(path), waitIfEmpty: true);
        await write;

        Assert.Equal(Text, source);
        Assert.Equal(StampOf(path), stamp);
    }

    [Fact]
    public async Task A_file_that_stays_empty_is_read_as_empty()
    {
        var path = File("");

        var (source, stamp) = await NiteDevServer.ReadSourceAsync(path, StampOf(path), waitIfEmpty: true, pollMilliseconds: 5, pollCount: 4);

        Assert.Equal("", source);
        Assert.Equal(StampOf(path), stamp);
    }

    [Fact]
    public async Task Only_a_change_waits_on_an_empty_file()
    {
        var path = File("");
        var write = Task.Run(async () =>
        {
            await Task.Delay(200);
            System.IO.File.WriteAllText(path, "export {};\n");
        });

        var (source, _) = await NiteDevServer.ReadSourceAsync(path, StampOf(path), waitIfEmpty: false);
        await write;

        Assert.Equal("", source);
    }

    [Fact]
    public async Task The_stamp_returned_is_the_one_of_the_text_read()
    {
        // The stamp taken before reading is out of date when the file changed in between; caching
        // the new text under it would be harmless, but the old text under a new stamp would stick.
        var path = File("export const a = 1;\n");

        var (source, stamp) = await NiteDevServer.ReadSourceAsync(path, (0, 0), waitIfEmpty: true);

        Assert.Equal("export const a = 1;\n", source);
        Assert.Equal(StampOf(path), stamp);
    }
}
