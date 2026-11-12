using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.Controls.Demo;

/// <summary>
/// Internal test page of <see cref="PixelCanvas"/> and <see cref="PixelImage"/> (View menu, Debug builds only):
/// a synthetic 512×512 plane (gradient, 8 px checkerboard, one-pixel details, transparent block) and a
/// moving 16×16 square that exercises partial invalidation; T21b adds coloured rectangles to select, move
/// (with snapping) and drag between the plane and a second 320×224 "scene" canvas.
/// </summary>
public sealed partial class PixelCanvasDemoViewModel : ObservableObject, IDocumentViewModel
{
    public const string Id = "debug:pixel-canvas";
    public const int PlaneSize = 512;
    public const int SquareSize = 16;

    private readonly PixelBuffer _pristine;
    private int _squareX = 336;
    private int _squareY = 40;
    private int _dx = 3;
    private int _dy = 2;

    public PixelCanvasDemoViewModel()
    {
        Image = CreatePlane();
        _pristine = Image.Clone();
        Star = CreateStar();
        DrawSquare();
        Scene = new PixelBuffer(320, 224);
        Scene.Clear(0xFF202838);
        SourceItems =
        [
            new DemoItem("A", new PixelRect(24, 24, 32, 48), 0xC0FF6040),
            new DemoItem("B", new PixelRect(72, 32, 16, 16), 0xC040A0FF),
            new DemoItem("C", new PixelRect(104, 64, 48, 24), 0xC0F0E040),
            new DemoItem("D", new PixelRect(40, 120, 24, 24), 0xC0A060FF),
        ];
    }

    public string DocumentId => Id;

    public string Title => "PixelCanvas demo";

    /// <summary>The 512×512 plane shown by the canvas (mutated by <see cref="Step"/>).</summary>
    public PixelBuffer Image { get; }

    /// <summary>Background of the second canvas (drop target).</summary>
    public PixelBuffer Scene { get; }

    /// <summary>Rectangles of the plane canvas (left).</summary>
    public List<DemoItem> SourceItems { get; }

    /// <summary>Rectangles of the scene canvas (right), empty at first.</summary>
    public List<DemoItem> TargetItems { get; } = [];

    /// <summary>16×16 star for the <see cref="PixelImage"/> thumbnails (the old tool showed it blurred).</summary>
    public PixelBuffer Star { get; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Wheel: zoom · middle drag or Space+drag: pan · Ctrl+=/−/0/9 · G: grid · drag rectangles (Alt: no snapping, Esc: cancel), drag them out to the other canvas";

    /// <summary>Moves the square one step; returns the rectangle to invalidate (old and new positions).</summary>
    public PixelRect Step()
    {
        var oldX = _squareX;
        var oldY = _squareY;
        for (var y = oldY; y < oldY + SquareSize; y++)
        {
            // Plain copy (Blit skips transparent pixels, which would leave trails over the transparent block).
            _pristine.Row(y).Slice(oldX, SquareSize).CopyTo(Image.Row(y).Slice(oldX, SquareSize));
        }

        if (_squareX + _dx < 0 || _squareX + _dx + SquareSize > PlaneSize)
        {
            _dx = -_dx;
        }

        if (_squareY + _dy < 0 || _squareY + _dy + SquareSize > PlaneSize)
        {
            _dy = -_dy;
        }

        _squareX += _dx;
        _squareY += _dy;
        DrawSquare();
        var x0 = Math.Min(oldX, _squareX);
        var y0 = Math.Min(oldY, _squareY);
        return new PixelRect(x0, y0, Math.Max(oldX, _squareX) + SquareSize - x0, Math.Max(oldY, _squareY) + SquareSize - y0);
    }

    /// <summary>Synthetic plane: colour gradient darkened on an 8 px checkerboard, plus details that reveal any blur.</summary>
    internal static PixelBuffer CreatePlane()
    {
        var image = new PixelBuffer(PlaneSize, PlaneSize);
        for (var y = 0; y < PlaneSize; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < PlaneSize; x++)
            {
                var r = (uint)(x / 2);
                var g = (uint)(y / 2);
                var b = (uint)(255 - ((x + y) / 4));
                if (((x >> 3) + (y >> 3)) % 2 == 1)
                {
                    r = r * 5 / 8;
                    g = g * 5 / 8;
                    b = b * 5 / 8;
                }

                row[x] = 0xFF000000u | (r << 16) | (g << 8) | b;
            }
        }

        // One-pixel details: white diagonal, isolated dots every 4 px, black border of the visible screen.
        for (var i = 0; i < PlaneSize; i++)
        {
            image[i, i] = 0xFFFFFFFF;
        }

        for (var y = 232; y < 296; y += 4)
        {
            for (var x = 8; x < 120; x += 4)
            {
                image[x, y] = 0xFFFFFFFF;
            }
        }

        image.Fill(new PixelRect(0, 0, 320, 1), 0xFF000000);
        image.Fill(new PixelRect(0, 223, 320, 1), 0xFF000000);
        image.Fill(new PixelRect(0, 0, 1, 224), 0xFF000000);
        image.Fill(new PixelRect(319, 0, 1, 224), 0xFF000000);

        // Transparent block (shows the canvas background) and a few stars.
        image.Fill(new PixelRect(400, 400, 64, 64), 0);
        var star = CreateStar();
        image.Blit(star, 160, 100);
        image.Blit(star, 408, 408);
        image.BlitScaled(star, 200, 300, 4);
        return image;
    }

    /// <summary>16×16 yellow star with a dark outline, transparent background.</summary>
    internal static PixelBuffer CreateStar()
    {
        string[] rows =
        [
            "       ##       ",
            "       #o#      ",
            "      #oo#      ",
            "      #ooo#     ",
            "######oooo######",
            "#oooooooooooooo#",
            " #oooooooooooo# ",
            "  #oooooooooo#  ",
            "   #oooooooo#   ",
            "   #oooooooo#   ",
            "  #oooo##oooo#  ",
            "  #ooo#  #ooo#  ",
            " #ooo#    #ooo# ",
            " #oo#      #oo# ",
            "#o##        ##o#",
            "##            ##",
        ];
        var star = new PixelBuffer(16, 16);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                star[x, y] = rows[y][x] switch
                {
                    '#' => 0xFF402000,
                    'o' => 0xFFFFD020,
                    _ => 0,
                };
            }
        }

        return star;
    }

    private void DrawSquare()
    {
        Image.Fill(new PixelRect(_squareX, _squareY, SquareSize, SquareSize), 0xFFFF2060);
        Image.Fill(new PixelRect(_squareX + 4, _squareY + 4, SquareSize - 8, SquareSize - 8), 0xFF20FF60);
    }
}
