using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Project;

namespace NeoGeo.Core.Tests.Export;

/// <summary>
/// Synthetic project (no user data) whose expected assembly output, <c>tests/data/asm/synthetic.s</c>,
/// was written by hand from <c>asm-output.md</c>.
/// </summary>
internal static class ExportSamples
{
    public static readonly ushort[] FixWords = Seq(0x0000, 0x0111);

    public static readonly ushort[] PaletteA =
        [0x8000, 0x7FFF, 0x0F00, 0x00F0, 0x000F, 0x4210, 0x1234, 0xABCD, 0x0001, 0x0002, 0x0003, 0x0004, 0x0005, 0x0006, 0x0007, 0x0008];

    public static readonly ushort[] PaletteB = [0x0000, .. Enumerable.Repeat((ushort)0x1111, 15)];

    public static readonly ushort[] PaletteC = [.. Enumerable.Repeat((ushort)0x2222, 16)];

    public const int FixId = 0;
    public const int AId = 5;
    public const int BId = 7;
    public const int CId = 3;
    public const int ADuplicateId = 9;

    public static string ExpectedAsmPath => Path.Combine(ProjectSamples.DataDir, "asm", "synthetic.s");

    /// <summary>
    /// Palette table order: fix (id 0), A (id 5), B (id 7), C (id 3, used only by a sticky column), A's value duplicate (id 9).
    /// Expected sprite palette order (table order, used palettes, unique by value): A, B, C; the fix palette is unused.
    /// </summary>
    public static NeoProject Build()
    {
        var p = new NeoProject("synth");
        p.Palettes.Insert(0, FixId, new Palette(FixWords), "fix");
        p.Palettes.Insert(1, AId, new Palette(PaletteA), "a");
        p.Palettes.Insert(2, BId, new Palette(PaletteB), "b");
        p.Palettes.Insert(3, CId, new Palette(PaletteC), "c");
        p.Palettes.Insert(4, ADuplicateId, new Palette(PaletteA), "a-copy");
        p.Fix.SetPaletteId(1, AId);

        p.Fix.Fill(0x0020);
        p.Fix[0, 0] = 0x0041;   // hardware row 0: never exported
        p.Fix[0, 2] = 0x1020;   // filler tile $020 (palette ignored): row 2 stays empty
        p.Fix[3, 5] = 0x2041;
        p.Fix[39, 31] = 0xF0FF;

        var scene = new Scene { Name = "main", AutoAnimSpeed = 5, AutoAnimEnabled = false, Backdrop = new NeoColor(0x8421) };
        var ship = new SpriteObject { Name = "ship", X = 192, Y = 16, ShrinkV = 200, Source = new SpriteSource(null, 40) };
        var c0 = new SpriteColumn { ShrinkH = 15 };
        c0.Tiles.Add(new SpriteTileRef(0x12345, AId, FlipH: true));
        c0.Tiles.Add(new SpriteTileRef(0x00010, BId, FlipV: true, Anim: AutoAnim.TwoBit));
        var c1 = new SpriteColumn { ShrinkH = 14 };
        c1.Tiles.Add(new SpriteTileRef(0xABCDE, CId, Anim: AutoAnim.ThreeBit));
        c1.Tiles.Add(new SpriteTileRef(0x00011, ADuplicateId));
        ship.Columns.Add(c0);
        ship.Columns.Add(c1);

        var unnamed = new SpriteObject { X = -3, Y = -8 };
        var u0 = new SpriteColumn();
        u0.Tiles.Add(new SpriteTileRef(0x000FF, BId));
        unnamed.Columns.Add(u0);

        scene.Objects.Add(ship);
        scene.Objects.Add(unnamed);
        p.Scenes.Add(scene);
        p.Export.Prefix = "synth";
        return p;
    }

    private static ushort[] Seq(ushort start, ushort step)
    {
        var w = new ushort[16];
        for (int i = 0; i < w.Length; i++)
        {
            w[i] = (ushort)(start + (i * step));
        }

        return w;
    }
}
