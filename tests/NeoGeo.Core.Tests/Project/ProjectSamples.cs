using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Project;

/// <summary>Synthetic projects (no user data) and test data location.</summary>
internal static class ProjectSamples
{
    public static ushort[] Words(ushort seed)
    {
        var w = new ushort[16];
        for (var i = 0; i < w.Length; i++)
        {
            w[i] = (ushort)((seed + (i * 0x0111)) & 0xFFFF);
        }

        return w;
    }

    /// <summary>The project stored in <c>tests/data/v2/example.ngp</c>.</summary>
    public static NeoProject BuildExample()
    {
        var p = new NeoProject("pulstar");
        p.Palettes.Add(new Palette(Words(0x0000)), "fix");
        p.Palettes.Add(new Palette(Words(0x8421)));
        p.Palettes.Add(new Palette(Words(0x4210)), "ship");
        p.Fix.Source = FixSource.Game;
        for (var slot = 1; slot < FixLayer.PaletteCount; slot++)
        {
            p.Fix.SetPaletteId(slot, 1);
        }

        p.Fix[0, 2] = FixLayer.MakeCell(0x041, 1);
        p.Fix[39, 31] = FixLayer.MakeCell(0xABC, 15);

        var scene = new Scene
        {
            Id = new Guid("c5a1e3f0-0000-4000-8000-000000000001"),
            Name = "back_shmup",
            AutoAnimSpeed = 6,
            Backdrop = new NeoColor(0x8000),
        };
        var ship = new SpriteObject
        {
            Id = new Guid("9f2e0000-0000-4000-8000-000000000002"),
            Name = "ship",
            X = 192,
            Y = 16,
            ShrinkV = 200,
            Source = new SpriteSource(null, 87),
        };
        for (var c = 0; c < 2; c++)
        {
            var column = new SpriteColumn { ShrinkH = (byte)(15 - c) };
            column.Tiles.Add(new SpriteTileRef((uint)(44322 + c), 2, FlipH: c == 1));
            column.Tiles.Add(new SpriteTileRef((uint)(0xF0000 + c), 1, FlipV: true, Anim: c == 0 ? AutoAnim.TwoBit : AutoAnim.ThreeBit));
            ship.Columns.Add(column);
        }

        var unnamed = new SpriteObject
        {
            Id = new Guid("9f2e0000-0000-4000-8000-000000000003"),
            X = 0,
            Y = -8,
            Hidden = true,
            Locked = true,
        };
        unnamed.Columns.Add(new SpriteColumn());
        unnamed.Columns[0].Tiles.Add(new SpriteTileRef(255, 1));
        scene.Objects.Add(ship);
        scene.Objects.Add(unnamed);
        p.Scenes.Add(scene);
        p.Scenes.Add(new Scene { Id = new Guid("c5a1e3f0-0000-4000-8000-000000000004"), Name = "empty", AutoAnimEnabled = false });
        p.Export.Prefix = "demo";
        p.Export.Scb4 = false;
        return p;
    }

    /// <summary><c>tests/data</c> of the repository.</summary>
    public static string DataDir
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "tests", "data");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new DirectoryNotFoundException("tests/data not found above " + AppContext.BaseDirectory);
        }
    }
}
