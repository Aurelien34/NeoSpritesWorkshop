using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Captures;

/// <summary>An object of the capture (sticky chain, or merged neighbours) in the side list of the capture document.</summary>
public sealed partial class CaptureObjectViewModel : ObservableObject
{
    private readonly Action<CaptureObjectViewModel>? _selectionChanged;

    public CaptureObjectViewModel(HardwareObject obj, Action<CaptureObjectViewModel>? selectionChanged = null)
    {
        ArgumentNullException.ThrowIfNull(obj);
        Object = obj;
        _selectionChanged = selectionChanged;
    }

    public HardwareObject Object { get; }

    public int FirstSprite => Object.FirstSprite;

    /// <summary>"#12": index of the first hardware sprite (stable for a capture, like the default object name <c>obj_12</c>).</summary>
    public string Name => "#" + Object.FirstSprite.ToString(CultureInfo.InvariantCulture);

    public string SizeText => string.Create(CultureInfo.InvariantCulture, $"{Object.Width}×{Object.Height}");

    public string ColumnsText => Loc.Format("Capture_Columns", Object.ColumnCount);

    /// <summary>"H15 V255", or "H var V255" when the columns have different horizontal zooms.</summary>
    public string ZoomText
    {
        get
        {
            var zoomH = Object.ZoomH.Count == 0 ? 15 : Object.ZoomH[0];
            var uniform = Object.ZoomH.All(z => z == zoomH);
            return string.Create(CultureInfo.InvariantCulture, $"H{(uniform ? zoomH.ToString(CultureInfo.InvariantCulture) : "*")} V{Object.ZoomV}");
        }
    }

    public string PositionText => string.Create(CultureInfo.InvariantCulture, $"{Object.Bounds.X}, {Object.Bounds.Y}");

    /// <summary>One line summary: size, columns, zoom.</summary>
    public string Summary => $"{SizeText} · {ColumnsText} · {ZoomText}";

    public bool IsOffscreen => Object.Visibility == ObjectVisibility.Offscreen;

    public bool IsEmpty => Object.IsEmpty == true;

    public bool IsMerged => Object.IsMerged;

    /// <summary>Selected in the document (two-way with the list).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Small crisp image of the object (rendered in the background), null until ready.</summary>
    [ObservableProperty]
    public partial PixelBuffer? Thumbnail { get; set; }

    /// <summary>Sets <see cref="IsSelected"/> without notifying the document (selection made by the document itself).</summary>
    internal void SetSelectedSilently(bool value)
    {
        _silent = true;
        try
        {
            IsSelected = value;
        }
        finally
        {
            _silent = false;
        }
    }

    private bool _silent;

    partial void OnIsSelectedChanged(bool value)
    {
        if (!_silent)
        {
            _selectionChanged?.Invoke(this);
        }
    }
}
