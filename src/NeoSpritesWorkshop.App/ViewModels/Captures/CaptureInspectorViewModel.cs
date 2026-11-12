using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Captures;

/// <summary>A label/value line of the inspector.</summary>
public sealed record InspectorRow(string Label, string Value);

/// <summary>
/// Inspector of a capture document: the selected object (or the capture itself when nothing is selected), the
/// hardware sprite last clicked, and a collapsible raw VRAM view (SCB1–SCB4 in hexadecimal) for debugging.
/// </summary>
public sealed partial class CaptureInspectorViewModel : ObservableObject
{
    /// <summary>Raw VRAM is listed for at most this many sprites (the text would be unreadable beyond).</summary>
    public const int MaxRawSprites = 32;

    public ObservableCollection<InspectorRow> CaptureRows { get; } = [];

    public ObservableCollection<InspectorRow> ObjectRows { get; } = [];

    public ObservableCollection<InspectorRow> SpriteRows { get; } = [];

    [ObservableProperty]
    public partial string? ObjectHeader { get; private set; }

    [ObservableProperty]
    public partial bool HasObject { get; private set; }

    [ObservableProperty]
    public partial string? SpriteHeader { get; private set; }

    [ObservableProperty]
    public partial bool HasSprite { get; private set; }

    /// <summary>The raw VRAM expander is open (the text is only built then).</summary>
    [ObservableProperty]
    public partial bool ShowRawVram { get; set; }

    [ObservableProperty]
    public partial string RawVram { get; private set; } = string.Empty;

    private FrameCapture? _capture;
    private IReadOnlyList<HardwareObject> _selection = [];
    private int? _sprite;
    private int _objectCount;

    partial void OnShowRawVramChanged(bool value) => UpdateRawVram();

    /// <summary>Shows the state of the document.</summary>
    public void Update(FrameCapture? capture, int objectCount, IReadOnlyList<HardwareObject> selection, int? sprite)
    {
        _capture = capture;
        _objectCount = objectCount;
        _selection = selection;
        _sprite = sprite;
        UpdateCapture();
        UpdateObject();
        UpdateSprite();
        UpdateRawVram();
    }

    /// <summary>Describes a hardware sprite: attributes (SCB2–SCB4) and tile count.</summary>
    internal static IEnumerable<InspectorRow> DescribeSprite(VideoState state, int sprite)
    {
        var a = state.GetAttributes(sprite);
        yield return new(Loc.Get("Capture_Row_Position"), string.Create(CultureInfo.InvariantCulture, $"X {a.X}, Y {a.Y}"));
        yield return new(Loc.Get("Capture_Row_Size"), a.Size.ToString(CultureInfo.InvariantCulture));
        yield return new(Loc.Get("Capture_Row_Zoom"), string.Create(CultureInfo.InvariantCulture, $"H {a.ZoomH}, V {a.ZoomV}"));
        yield return new(Loc.Get("Capture_Row_Sticky"), a.Sticky ? Loc.Get("Capture_Yes") : Loc.Get("Capture_No"));
        if (sprite < VideoState.Scb1SpriteCount && a.Size > 0)
        {
            var first = state.GetTile(sprite, 0);
            yield return new(Loc.Get("Capture_Row_FirstTile"), string.Create(CultureInfo.InvariantCulture, $"${first.Tile:X5} · pal {first.Palette}"));
        }
    }

    /// <summary>SCB1–SCB4 words of a sprite, in hexadecimal.</summary>
    internal static void AppendRawSprite(StringBuilder text, VideoState state, int sprite)
    {
        var vram = state.Vram;
        text.Append(CultureInfo.InvariantCulture, $"#{sprite,-3} SCB2 ${vram[VideoState.Scb2Base + sprite]:X4}  SCB3 ${vram[VideoState.Scb3Base + sprite]:X4}  SCB4 ${vram[VideoState.Scb4Base + sprite]:X4}");
        text.AppendLine();
        if (sprite >= VideoState.Scb1SpriteCount)
        {
            return;
        }

        var size = Math.Min(state.GetAttributes(sprite).Size, VideoState.TilesPerSprite);
        var tiles = Math.Max(size, 1);
        for (var tile = 0; tile < tiles; tile += 4)
        {
            text.Append(CultureInfo.InvariantCulture, $"  SCB1 {tile,2}:");
            for (var t = tile; t < Math.Min(tile + 4, tiles); t++)
            {
                var address = (sprite * VideoState.TilesPerSprite * 2) + (t * 2);
                text.Append(CultureInfo.InvariantCulture, $" {vram[address]:X4}:{vram[address + 1]:X4}");
            }

            text.AppendLine();
        }
    }

    private void UpdateCapture()
    {
        CaptureRows.Clear();
        if (_capture is not { } capture)
        {
            return;
        }

        var meta = capture.Meta;
        var regs = capture.VideoState.Registers;
        CaptureRows.Add(new(Loc.Get("Capture_Row_Game"), meta.Game));
        CaptureRows.Add(new(Loc.Get("Capture_Row_Frame"), meta.Frame.ToString(CultureInfo.InvariantCulture)));
        if (meta.TimestampUtc is { } time)
        {
            CaptureRows.Add(new(Loc.Get("Capture_Row_Date"), time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)));
        }

        if (meta.MameVersion is { } version)
        {
            CaptureRows.Add(new(Loc.Get("Capture_Row_Mame"), version));
        }

        CaptureRows.Add(new(Loc.Get("Capture_Row_Objects"), _objectCount.ToString(CultureInfo.InvariantCulture)));
        CaptureRows.Add(new(Loc.Get("Capture_Row_AutoAnim"), regs.AutoAnimDisabled
            ? Loc.Get("Capture_AutoAnimDisabled")
            : Loc.Format("Capture_AutoAnimValue", regs.AutoAnimSpeed, regs.EffectiveAnimCounter)));
        CaptureRows.Add(new(Loc.Get("Capture_Row_PaletteBank"), capture.VideoState.PaletteBank.ToString(CultureInfo.InvariantCulture)));
        CaptureRows.Add(new(Loc.Get("Capture_Row_FixSource"), regs.FixedLayerSource.ToString()));
    }

    private void UpdateObject()
    {
        ObjectRows.Clear();
        HasObject = _selection.Count > 0;
        if (_selection.Count == 0)
        {
            ObjectHeader = null;
            return;
        }

        if (_selection.Count > 1)
        {
            ObjectHeader = Loc.Format("Capture_ObjectsSelected", _selection.Count);
            ObjectRows.Add(new(Loc.Get("Capture_Row_Sprites"), _selection.Sum(o => o.Sprites.Count).ToString(CultureInfo.InvariantCulture)));
            return;
        }

        var obj = _selection[0];
        ObjectHeader = Loc.Format("Capture_ObjectHeader", obj.FirstSprite);
        ObjectRows.Add(new(Loc.Get("Capture_Row_Position"), string.Create(CultureInfo.InvariantCulture, $"X {obj.X}, Y {obj.Y}")));
        ObjectRows.Add(new(Loc.Get("Capture_Row_Dimensions"), string.Create(CultureInfo.InvariantCulture, $"{obj.Width} × {obj.Height}")));
        ObjectRows.Add(new(Loc.Get("Capture_Row_Columns"), obj.ColumnCount.ToString(CultureInfo.InvariantCulture)));
        ObjectRows.Add(new(Loc.Get("Capture_Row_Sprites"), FormatSprites(obj)));
        ObjectRows.Add(new(Loc.Get("Capture_Row_Size"), string.Create(CultureInfo.InvariantCulture, $"{obj.Size} ({obj.TileCount})")));
        ObjectRows.Add(new(Loc.Get("Capture_Row_ZoomH"), string.Join(" ", obj.ZoomH.Select(z => z.ToString(CultureInfo.InvariantCulture)))));
        ObjectRows.Add(new(Loc.Get("Capture_Row_ZoomV"), obj.ZoomV.ToString(CultureInfo.InvariantCulture)));
        ObjectRows.Add(new(Loc.Get("Capture_Row_Visibility"), obj.Visibility.ToString()));
        if (obj.IsMerged)
        {
            ObjectRows.Add(new(Loc.Get("Capture_Row_Merged"), Loc.Get("Capture_Yes")));
        }

        if (obj.IsEmpty == true)
        {
            ObjectRows.Add(new(Loc.Get("Capture_Row_Empty"), Loc.Get("Capture_Yes")));
        }

        if (obj.UsesTilesBeyondSize)
        {
            ObjectRows.Add(new(Loc.Get("Capture_Row_Warning"), Loc.Get("Capture_TilesBeyondSize")));
        }
    }

    private void UpdateSprite()
    {
        SpriteRows.Clear();
        HasSprite = _sprite is not null && _capture is not null;
        if (_sprite is not { } sprite || _capture is null)
        {
            SpriteHeader = null;
            return;
        }

        SpriteHeader = Loc.Format("Capture_SpriteHeader", sprite);
        foreach (var row in DescribeSprite(_capture.VideoState, sprite))
        {
            SpriteRows.Add(row);
        }
    }

    private void UpdateRawVram()
    {
        if (!ShowRawVram || _capture is null)
        {
            RawVram = string.Empty;
            return;
        }

        var sprites = _selection.Count > 0
            ? _selection.SelectMany(o => o.Sprites).Distinct().Order().ToList()
            : _sprite is { } s ? [s] : [];
        if (sprites.Count == 0)
        {
            RawVram = Loc.Get("Capture_RawVramHint");
            return;
        }

        var text = new StringBuilder();
        foreach (var sprite in sprites.Take(MaxRawSprites))
        {
            AppendRawSprite(text, _capture.VideoState, sprite);
        }

        if (sprites.Count > MaxRawSprites)
        {
            text.AppendLine(Loc.Format("Capture_RawVramMore", sprites.Count - MaxRawSprites));
        }

        RawVram = text.ToString().TrimEnd();
    }

    private static string FormatSprites(HardwareObject obj)
    {
        var sprites = obj.Sprites;
        var contiguous = true;
        for (var i = 1; i < sprites.Count && contiguous; i++)
        {
            contiguous = sprites[i] == sprites[i - 1] + 1;
        }

        return contiguous && sprites.Count > 1
            ? string.Create(CultureInfo.InvariantCulture, $"{sprites[0]}–{sprites[^1]}")
            : string.Join(", ", sprites.Select(s => s.ToString(CultureInfo.InvariantCulture)));
    }
}
