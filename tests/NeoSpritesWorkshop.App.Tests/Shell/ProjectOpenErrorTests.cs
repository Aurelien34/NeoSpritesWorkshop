using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Project;

namespace NeoSpritesWorkshop.App.Tests.Shell;

public sealed class ProjectOpenErrorTests
{
    [AvaloniaTheory]
    [InlineData("{\"format\":\"neosprites-project\",\"version\":3}", "newer version")]
    [InlineData("{\"something\":\"else\"}", "not a NeoSprites project")]
    public async Task InvalidProjectFileShowsTheFormatErrorInsteadOfCrashing(string content, string expected)
    {
        using var host = new ShellTestHost(configureServices: s =>
            s.AddSingleton<IProjectSession>(sp => new ParsingProjectSession(ActivatorUtilities.CreateInstance<StubProjectSession>(sp))));
        host.ShowWindow();
        var vm = host.ViewModel;
        Directory.CreateDirectory(host.ConfigDirectory);
        var path = Path.Combine(host.ConfigDirectory, "bad.ngp");
        File.WriteAllText(path, content);

        Assert.False(await vm.OpenProjectFileAsync(path, confirmed: true));

        var message = Assert.Single(host.Dialogs.Messages).Message;
        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.False(vm.Session.HasProject);
        Assert.DoesNotContain(path, host.Settings.Current.RecentProjects);
    }

    /// <summary>Stub session whose <see cref="OpenAsync"/> parses the file with the real serializer first.</summary>
    private sealed class ParsingProjectSession(StubProjectSession inner) : IProjectSession
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => inner.PropertyChanged += value;
            remove => inner.PropertyChanged -= value;
        }

        public event EventHandler? ProjectChanged
        {
            add => inner.ProjectChanged += value;
            remove => inner.ProjectChanged -= value;
        }

        public ProjectInfo? Project => inner.Project;

        public bool HasProject => inner.HasProject;

        public string? FilePath => inner.FilePath;

        public Services.Project.ProjectFileFormat FileFormat => inner.FileFormat;

        public bool IsModified => inner.IsModified;

        public IUndoStack UndoStack => inner.UndoStack;

        public void New(string gameCode, string? gameTitle) => inner.New(gameCode, gameTitle);

        public Task OpenAsync(string path, CancellationToken cancellationToken = default)
        {
            _ = new ProjectSerializer().Load(path);
            return inner.OpenAsync(path, cancellationToken);
        }

        public Task SaveAsync(string path, CancellationToken cancellationToken = default) => inner.SaveAsync(path, cancellationToken);

        public Task ExportV1Async(string path, CancellationToken cancellationToken = default) => inner.ExportV1Async(path, cancellationToken);

        public void Close() => inner.Close();
    }
}
