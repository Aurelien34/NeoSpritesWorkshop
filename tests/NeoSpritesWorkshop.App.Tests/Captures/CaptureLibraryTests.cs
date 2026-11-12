using NeoGeo.Core.Capture;
using NeoSpritesWorkshop.App.Services.Capture;

namespace NeoSpritesWorkshop.App.Tests.Captures;

public sealed class CaptureLibraryTests : IDisposable
{
    private readonly string _root = CaptureTestKit.NewTempDirectory();
    private readonly CapturePaths _paths;
    private readonly FolderTrash _trash = new();
    private readonly CaptureLibrary _library;

    public CaptureLibraryTests()
    {
        _paths = new CapturePaths(_root);
        _library = new CaptureLibrary(_paths, _trash);
    }

    private string CapturesDirectory => _paths.GetCapturesDirectory(CaptureTestKit.Game);

    [Fact]
    public void PathsFollowTheExchangeLayout()
    {
        Assert.Equal(Path.Combine(_root, "exchange", "testgame"), _paths.GetExchangeDirectory("TestGame"));
        Assert.Equal(Path.Combine(_root, "exchange", "testgame", "captures"), _paths.GetCapturesDirectory("testgame"));
        Assert.Throws<ArgumentException>(() => _paths.GetExchangeDirectory(".."));
    }

    [Fact]
    public void ListsTheCapturesOfTheGameMostRecentFirst()
    {
        var older = CaptureTestKit.WriteCapture(CapturesDirectory, frame: 10, time: new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero));
        var newer = CaptureTestKit.WriteCapture(CapturesDirectory, frame: 20, time: new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero));
        File.WriteAllText(Path.Combine(CapturesDirectory, "notes.txt"), "ignored");
        File.WriteAllText(Path.Combine(CapturesDirectory, "partial.nscap.tmp"), "ignored");

        _library.SetGame("TESTGAME");

        Assert.Equal("testgame", _library.Game);
        Assert.Equal([newer, older], _library.Entries.Select(e => e.Path));
        Assert.Equal(20, _library.Entries[0].Frame);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero), _library.Entries[0].Timestamp);
    }

    [Fact]
    public void ParsesThePluginFileNames()
    {
        Assert.True(CaptureLibrary.TryParseFileName("pbobblen_20261111-221254_9", out var time, out var frame));
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 22, 12, 54, TimeSpan.Zero), time);
        Assert.Equal(9, frame);
        Assert.True(CaptureLibrary.TryParseFileName("kof_98_20261111-221254_9-2", out _, out frame));
        Assert.Equal(9, frame);
        Assert.False(CaptureLibrary.TryParseFileName("my capture", out _, out _));
    }

    [Fact]
    public void RenameKeepsTheExtensionAndRejectsDuplicates()
    {
        CaptureTestKit.WriteCapture(CapturesDirectory, frame: 1);
        CaptureTestKit.WriteCapture(CapturesDirectory, frame: 2);
        _library.SetGame(CaptureTestKit.Game);
        var entry = _library.Entries[0];

        var renamed = _library.Rename(entry, "  boss intro.nscap ");

        Assert.Equal(Path.Combine(CapturesDirectory, "boss intro.nscap"), renamed);
        Assert.True(File.Exists(renamed));
        Assert.Contains(_library.Entries, e => e.Path == renamed);
        Assert.Throws<IOException>(() => _library.Rename(_library.Entries.First(e => e.Path != renamed), "boss intro"));
        Assert.Throws<ArgumentException>(() => _library.Rename(_library.Entries[0], "a/b"));
        Assert.Throws<ArgumentException>(() => _library.Rename(_library.Entries[0], "   "));
    }

    [Fact]
    public void DeleteMovesTheFileToTheTrash()
    {
        var path = CaptureTestKit.WriteCapture(CapturesDirectory);
        _library.SetGame(CaptureTestKit.Game);

        _library.Delete(_library.Entries[0]);

        Assert.Equal([path], _trash.Trashed);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(Path.Combine(CapturesDirectory, CaptureTrash.TrashFolderName, Path.GetFileName(path))));
        Assert.Empty(_library.Entries);
    }

    [Fact]
    public void ImportCopiesAValidCaptureIntoTheLibraryOfItsGame()
    {
        var outside = CaptureTestKit.NewTempDirectory();
        var source = CaptureTestKit.WriteCapture(outside, game: "othergame");
        _library.SetGame(CaptureTestKit.Game);

        var first = _library.Import(source, out var game);
        var second = _library.Import(source, out _);

        Assert.Equal("othergame", game);
        Assert.Equal(Path.Combine(_paths.GetCapturesDirectory("othergame"), Path.GetFileName(source)), first);
        Assert.EndsWith("-2.nscap", second, StringComparison.Ordinal);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(first));
        Assert.Empty(_library.Entries); // another game: not listed
    }

    [Fact]
    public void ImportRejectsAnInvalidFile()
    {
        var bad = Path.Combine(CaptureTestKit.NewTempDirectory(), "bad.nscap");
        File.WriteAllBytes(bad, [1, 2, 3]);

        Assert.Throws<CaptureFormatException>(() => _library.Import(bad, out _));
    }

    [Fact]
    public async Task NewFilesWrittenInTheFolderAreListedAutomatically()
    {
        _library.SetGame(CaptureTestKit.Game);
        var changed = new TaskCompletionSource();
        _library.EntriesChanged += (_, _) =>
        {
            if (_library.Entries.Count == 1)
            {
                changed.TrySetResult();
            }
        };

        // Written like the plugin: temporary name, then rename.
        var path = CaptureTestKit.WriteCapture(CaptureTestKit.NewTempDirectory());
        File.Copy(path, Path.Combine(CapturesDirectory, "x.nscap.tmp"));
        File.Move(Path.Combine(CapturesDirectory, "x.nscap.tmp"), Path.Combine(CapturesDirectory, Path.GetFileName(path)));

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetFileName(path), _library.Entries[0].FileName);
    }

    [Fact]
    public void TrashFolderGivesUniqueNames()
    {
        var dir = CaptureTestKit.NewTempDirectory();
        var a = Path.Combine(dir, "a.nscap");
        File.WriteAllText(a, "1");
        var first = CaptureTrash.MoveToTrashFolder(a);
        File.WriteAllText(a, "2");
        var second = CaptureTrash.MoveToTrashFolder(a);

        Assert.NotEqual(first, second);
        Assert.Equal("2", File.ReadAllText(second));
    }

    public void Dispose()
    {
        _library.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
