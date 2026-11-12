using System.Runtime.Versioning;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>Deletes files recoverably.</summary>
public interface ICaptureTrash
{
    void MoveToTrash(string path);
}

/// <summary>
/// The Windows recycle bin; elsewhere (no portable API without native dependencies), a <c>.trash</c> folder next to
/// the file, which the user can empty or restore from by hand.
/// </summary>
public sealed class CaptureTrash : ICaptureTrash
{
    public const string TrashFolderName = ".trash";

    public void MoveToTrash(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            SendToRecycleBin(path);
            return;
        }

        MoveToTrashFolder(path);
    }

    /// <summary>Moves the file to the <c>.trash</c> folder of its directory (unique name); returns the new path.</summary>
    public static string MoveToTrashFolder(string path)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, TrashFolderName);
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var target = Path.Combine(folder, name + extension);
        for (var i = 2; File.Exists(target); i++)
        {
            target = Path.Combine(folder, $"{name}-{i}{extension}");
        }

        File.Move(path, target);
        return target;
    }

    [SupportedOSPlatform("windows")]
    private static void SendToRecycleBin(string path) =>
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
            path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
}
