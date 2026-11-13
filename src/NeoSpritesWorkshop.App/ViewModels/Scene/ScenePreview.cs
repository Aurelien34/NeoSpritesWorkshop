using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Rendering pipeline of the scene editor: <see cref="VramBuilder"/> (T12) then <see cref="LspcRenderer"/> (T06) on the
/// 512 × 512 plane, so that the preview is what the hardware shows (zooms, sticky chains, sprite limits, fix layer).
/// <para>
/// Incremental: <see cref="Rebuild"/> compiles the scene once (after a change of the document);
/// during a drag, <see cref="ApplyOffset"/> only rewrites the SCB3 (Y) and SCB4 (X) words of the main sprite of each
/// moved object in the built VRAM, then <see cref="Render"/> draws the plane again. No compilation and no allocation per
/// frame (see <c>ScenePerformanceTests</c>).
/// </para>
/// <para>
/// Sprite 0: <see cref="VramBuilder"/> parks the unused sprite 0 at X = 380 (SCB4 = $BE00) so that it stays out of the
/// visible screen, but X = 380 is inside the full plane, where its column (tile 0, whole height) would show. The preview
/// draws every sprite but sprite 0 (<see cref="RenderOptions.SpriteFilter"/>; the filter only affects drawing, so the
/// per-line limit and the chains are unchanged) and the sprites of hidden objects.
/// </para>
/// </summary>
public sealed class ScenePreview
{
    private readonly LspcRenderer _renderer = new();
    private readonly SpriteSet _drawn = new();
    private RenderOptions _options = RenderOptions.Default with { Area = RenderArea.FullPlane };
    private Dictionary<SpriteObject, VramObjectPlacement> _placements = [];

    /// <summary>The rendered plane (pixels updated in place).</summary>
    public FrameBuffer Frame { get; } = FrameBuffer.Create(RenderArea.FullPlane);

    /// <summary>Video state of the last <see cref="Rebuild"/> (patched by <see cref="ApplyOffset"/>), or null.</summary>
    public VramBuildResult? Build { get; private set; }

    /// <summary>Why the last <see cref="Rebuild"/> failed (missing palette…), or null.</summary>
    public string? Error { get; private set; }

    /// <summary>ROM set used for the tiles (null: transparent tiles, the fix is not drawn).</summary>
    public RomSet? Roms { get; set; }

    /// <summary>Displayed layers.</summary>
    public RenderLayers Layers { get; set; } = RenderLayers.All;

    /// <summary>Auto-animation counter override (null: the counter of the state, 0).</summary>
    public int? AutoAnimFrame { get; set; }

    /// <summary>The sprites drawn by the last render (all but sprite 0 and the hidden objects).</summary>
    public SpriteSet DrawnSprites => _drawn;

    /// <summary>
    /// Compiles <paramref name="scene"/> and builds its VRAM image. On failure (<see cref="ExportException"/>) the
    /// previous build is dropped and <see cref="Error"/> explains why; the next <see cref="Render"/> draws an empty plane.
    /// </summary>
    public void Rebuild(NeoProject project, SceneModel scene)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scene);
        try
        {
            var build = VramBuilder.BuildDetailed(SceneCompiler.Compile(project, scene));
            Build = build;
            Error = null;
            _placements = new Dictionary<SpriteObject, VramObjectPlacement>(build.Placements.Count, ReferenceEqualityComparer.Instance);
            foreach (var placement in build.Placements)
            {
                _placements[placement.Object] = placement;
            }
        }
        catch (ExportException ex)
        {
            Build = null;
            Error = ex.Location is null ? ex.Message : $"{ex.Location}: {ex.Message}";
            _placements = [];
        }

        UpdateDrawnSprites();
    }

    /// <summary>Recomputes the drawn sprites after a change of <see cref="SpriteObject.Hidden"/> (done by <see cref="Rebuild"/>).</summary>
    public void UpdateDrawnSprites()
    {
        _drawn.Clear();
        if (Build is null)
        {
            return;
        }

        _drawn.AddRange(1, SpriteSet.Capacity - 1);
        foreach (var placement in Build.Placements)
        {
            if (placement.Object.Hidden)
            {
                for (var i = 0; i < placement.SpriteCount; i++)
                {
                    _drawn.Remove(placement.FirstSprite + i);
                }
            }
        }
    }

    /// <summary>Where <paramref name="obj"/> was placed in VRAM by the last build, or null (not built, beyond sprite 447).</summary>
    public VramObjectPlacement? GetPlacement(SpriteObject obj) =>
        _placements.TryGetValue(obj, out var placement) && placement.SpriteCount > 0 ? placement : null;

    /// <summary>
    /// Moves <paramref name="objects"/> by (<paramref name="dx"/>, <paramref name="dy"/>) from their position in the
    /// model, in the built VRAM only (drag preview): SCB3 of the main sprite (Y, size kept) and SCB4 (X). Offsets are
    /// absolute (relative to the model), so <c>ApplyOffset(objects, 0, 0)</c> restores the built state.
    /// </summary>
    public void ApplyOffset(IReadOnlyList<SpriteObject> objects, int dx, int dy)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (Build is not { } build)
        {
            return;
        }

        var vram = build.State.Vram;
        for (var i = 0; i < objects.Count; i++)
        {
            var obj = objects[i];
            if (!_placements.TryGetValue(obj, out var placement) || placement.SpriteCount == 0)
            {
                continue;
            }

            var sprite = placement.FirstSprite;
            var scb3 = vram[VideoState.Scb3Base + sprite];
            vram[VideoState.Scb3Base + sprite] = (ushort)((SceneCompiler.Scb3Main(obj.Y + dy, 0) & 0xFF80) | (scb3 & 0x7F));
            vram[VideoState.Scb4Base + sprite] = SceneCompiler.Scb4(obj.X + dx);
        }
    }

    /// <summary>Renders the plane from the built state (an empty plane without build). No allocation in steady state.</summary>
    public void Render()
    {
        if (Build is not { } build)
        {
            Frame.Clear();
            return;
        }

        if (_options.Layers != Layers || _options.AutoAnimFrameOverride != AutoAnimFrame || !ReferenceEquals(_options.SpriteFilter, _drawn))
        {
            // Allocates only when an option changes, never during a drag.
            _options = _options with { Layers = Layers, AutoAnimFrameOverride = AutoAnimFrame, SpriteFilter = _drawn };
        }

        if (Roms is { } roms)
        {
            _renderer.Render(build.State, roms, _options, Frame);
        }
        else
        {
            _renderer.Render(build.State, SpriteTileSet.Empty, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default, _options, Frame);
        }

        if (HighlightAnimatedTiles)
        {
            TintAnimatedTiles(build.State);
        }
    }

    /// <summary>Tint of the auto-animated tiles (ARGB, alpha = strength), see <see cref="HighlightAnimatedTiles"/>.</summary>
    public const uint AnimatedTileTint = 0x90FF30C0;

    /// <summary>T24: tint the sprite pixels whose SCB1 tile has an auto-animation flag (drawn after the render).</summary>
    public bool HighlightAnimatedTiles { get; set; }

    private void TintAnimatedTiles(VideoState state)
    {
        var pixels = Frame.Image.Pixels;
        var owners = Frame.OwnerSprite;
        var tiles = Frame.OwnerTile;
        int lastKey = -1;
        var lastAnimated = false;
        for (var i = 0; i < pixels.Length; i++)
        {
            var sprite = owners[i];
            if (sprite == FrameBuffer.NoSprite || Frame.FixMask[i])
            {
                continue;
            }

            var key = (sprite << 5) | (tiles[i] & 31);
            if (key != lastKey)
            {
                lastKey = key;
                lastAnimated = sprite < VideoState.Scb1SpriteCount && state.GetTile(sprite, tiles[i] & 31).Anim != AutoAnim.None;
            }

            if (lastAnimated)
            {
                pixels[i] = Tint(pixels[i], AnimatedTileTint);
            }
        }
    }

    private static uint Tint(uint argb, uint tint)
    {
        var strength = tint >> 24;
        var keep = 255 - strength;
        var r = ((((argb >> 16) & 0xFF) * keep) + (((tint >> 16) & 0xFF) * strength) + 127) / 255;
        var g = ((((argb >> 8) & 0xFF) * keep) + (((tint >> 8) & 0xFF) * strength) + 127) / 255;
        var b = (((argb & 0xFF) * keep) + ((tint & 0xFF) * strength) + 127) / 255;
        return (argb & 0xFF000000) | (r << 16) | (g << 8) | b;
    }

    /// <summary>
    /// T24: zoom preview without compiling. Writes SCB2 of the sprites of <paramref name="obj"/> in the built VRAM with
    /// <paramref name="shrinkV"/> and the zoom H of each column (<paramref name="shrinkH"/>, null = the model's). The
    /// hardware tiles are already all in SCB1 (D11), so this is exactly the render of the edited object.
    /// <c>ApplyZoom(obj, obj.ShrinkV, null)</c> restores the built state.
    /// </summary>
    public void ApplyZoom(SpriteObject obj, byte shrinkV, IReadOnlyList<byte>? shrinkH = null)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (Build is not { } build || !_placements.TryGetValue(obj, out var placement))
        {
            return;
        }

        var vram = build.State.Vram;
        var count = Math.Min(placement.SpriteCount, obj.Columns.Count);
        for (var c = 0; c < count; c++)
        {
            var h = shrinkH is not null && c < shrinkH.Count ? shrinkH[c] : obj.Columns[c].ShrinkH;
            vram[VideoState.Scb2Base + placement.FirstSprite + c] = SceneCompiler.Scb2(shrinkV, h);
        }
    }

    /// <summary>The object whose pixel is drawn at (<paramref name="x"/>, <paramref name="y"/>) of the plane, or null.</summary>
    public SpriteObject? GetObjectAt(int x, int y)
    {
        if (Build is not { } build || (uint)x >= (uint)Frame.Width || (uint)y >= (uint)Frame.Height)
        {
            return null;
        }

        var owner = Frame.OwnerSprite[(y * Frame.Width) + x];
        return owner == FrameBuffer.NoSprite ? null : build.FindObject(owner);
    }

    /// <summary>True when the pixel is covered by an opaque pixel of the fix layer in the last render.</summary>
    public bool IsFixPixel(int x, int y) =>
        Build is not null && (uint)x < (uint)Frame.Width && (uint)y < (uint)Frame.Height && Frame.FixMask[(y * Frame.Width) + x];

    /// <summary>
    /// Fix layer cell shown at a pixel of the plane (<see cref="RenderArea.FullPlane"/>: rows 2–31 at y = 0–239, rows 0–1
    /// at y = 496–511, columns 0–39 at x = 0–319), or null.
    /// </summary>
    public static (int Column, int Row)? GetFixCell(int x, int y)
    {
        if ((uint)x >= FixLayer.Columns * 8 || (uint)y >= LspcRenderer.PlaneSize)
        {
            return null;
        }

        var row = ((y + 16) & (LspcRenderer.PlaneSize - 1)) / 8;
        return row < FixLayer.Rows ? (x / 8, row) : null;
    }

    /// <summary>
    /// Bounds of an object on the plane, from the model: X (SCB4, 0–511), Y normalized like the hardware (−15–496),
    /// width = sum of the zoomed column widths, height = the display window (size × 16, 512 from 32 tiles).
    /// </summary>
    public static PixelRect GetBounds(SpriteObject obj, int dx = 0, int dy = 0)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var width = 0;
        foreach (var column in obj.Columns)
        {
            width += (column.ShrinkH & 0xF) + 1;
        }

        var size = obj.EffectiveSize;
        var height = size <= 0 ? 0 : size >= 32 ? LspcRenderer.PlaneSize : size * 16;
        var x = (obj.X + dx) & (LspcRenderer.PlaneSize - 1);
        if (x + width > LspcRenderer.PlaneSize)
        {
            // The columns past the right edge wrap to x = 0 (X = 511 is −1): show the object from its negative X.
            x -= LspcRenderer.PlaneSize;
        }

        var y = SceneCompiler.YOrigin - ((SceneCompiler.YOrigin + LspcRenderer.PlaneSize - (obj.Y + dy)) & (LspcRenderer.PlaneSize - 1));
        return new PixelRect(x, y, Math.Min(width, LspcRenderer.PlaneSize), height);
    }
}
