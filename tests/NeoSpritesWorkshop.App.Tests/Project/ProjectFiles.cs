using System.Text;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;

namespace NeoSpritesWorkshop.App.Tests.Project;

/// <summary>Synthetic project files for the session tests (the real examples are outside Git).</summary>
internal static class ProjectFiles
{
    /// <summary>Writes a legacy v1 <c>.ngp</c> (zlib, ScreenGeneo variant) for game <c>mslug</c> with 2 objects.</summary>
    public static void WriteV1(string path)
    {
        var project = NeoProject.CreateNew("mslug");
        var colors = new ushort[16];
        for (var i = 1; i < colors.Length; i++)
        {
            colors[i] = (ushort)(0x1000 + (i * 0x0111));
        }

        var paletteId = project.Palettes.Add(new Palette(colors));
        var scene = project.Scenes[0];
        for (var o = 0; o < 2; o++)
        {
            var obj = new SpriteObject { Name = $"obj{o}", X = 16 + (o * 32), Y = 40 };
            for (var c = 0; c < 2; c++)
            {
                var column = new SpriteColumn();
                column.Tiles.Add(new SpriteTileRef((uint)(0x100 + (o * 4) + c), paletteId));
                column.Tiles.Add(new SpriteTileRef((uint)(0x110 + (o * 4) + c), paletteId));
                obj.Columns.Add(column);
            }

            scene.Objects.Add(obj);
        }

        DefaultProjectSerializer.Create().Save(project, path, ProjectFileFormat.V1);
    }

    /// <summary>Raw v1 JSON (vram_dump.lua variant) whose import reports warnings (null sprite, empty fix).</summary>
    public static void WriteV1WithImportWarnings(string path) =>
        File.WriteAllText(path, """{"GameCode":"mslug","Sprites":[null],"FixLayerItems":[]}""", new UTF8Encoding(false));

    /// <summary>Reads back the format of a file written by the application.</summary>
    public static ProjectFileFormat FormatOf(string path) => DefaultProjectSerializer.Create().Load(path).Project.FileFormat;
}
