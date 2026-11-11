using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Snapping rules of a <see cref="PixelCanvas"/> item drag (P4: optional magnetism on the 8 or 16 px grid).
/// Immutable; <see cref="None"/> disables snapping.
/// </summary>
/// <param name="GridSize">Grid step in pixels (8 or 16; 0 = no grid snapping). The top-left corner of the moved bounds lands on the grid.</param>
/// <param name="SnapToEdges">Snap the edges of the moved bounds to the edges of the targets supplied by the view.</param>
/// <param name="Threshold">Maximum distance (pixels, inclusive) at which an edge attracts.</param>
public sealed record CanvasSnapSettings(int GridSize = 0, bool SnapToEdges = true, int Threshold = 4)
{
    /// <summary>No snapping at all.</summary>
    public static readonly CanvasSnapSettings None = new(0, false, 0);

    /// <summary>True when at least one rule can move the delta.</summary>
    public bool IsEnabled => GridSize > 0 || (SnapToEdges && Threshold >= 0);
}

/// <summary>Result of <see cref="CanvasSnapper.Snap"/>: snapped delta and the edges that attracted it (for <see cref="SnapGuideOverlay"/>).</summary>
/// <param name="Dx">Snapped horizontal delta (pixels).</param>
/// <param name="Dy">Snapped vertical delta (pixels).</param>
/// <param name="GuideX">Image X of the vertical edge the bounds snapped to, if an edge attracted them.</param>
/// <param name="GuideY">Image Y of the horizontal edge the bounds snapped to, if an edge attracted them.</param>
public readonly record struct CanvasSnapResult(int Dx, int Dy, int? GuideX, int? GuideY);

/// <summary>Snapping computation (pure, allocation-free).</summary>
public static class CanvasSnapper
{
    /// <summary>
    /// Snaps the move of <paramref name="moving"/> by (<paramref name="dx"/>, <paramref name="dy"/>), each axis
    /// independently. An edge of a target within <see cref="CanvasSnapSettings.Threshold"/> of the left/right
    /// (top/bottom) edge of the moved bounds wins (the nearest one; on a tie, the first target); otherwise the
    /// top-left corner is rounded to the nearest grid line (halfway goes up). Without any rule the delta is unchanged.
    /// </summary>
    public static CanvasSnapResult Snap(CorePixelRect moving, int dx, int dy, CanvasSnapSettings settings, IReadOnlyList<CorePixelRect>? targets)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var useEdges = settings.SnapToEdges && settings.Threshold >= 0 && targets is { Count: > 0 };
        var snappedX = SnapAxis(moving.X + dx, moving.Width, settings, useEdges ? targets : null, horizontal: true, out var guideX);
        var snappedY = SnapAxis(moving.Y + dy, moving.Height, settings, useEdges ? targets : null, horizontal: false, out var guideY);
        return new CanvasSnapResult(snappedX - moving.X, snappedY - moving.Y, guideX, guideY);
    }

    /// <summary>Nearest multiple of <paramref name="grid"/> (halfway rounds up, negatives included).</summary>
    public static int RoundToGrid(int value, int grid) =>
        grid <= 0 ? value : (int)Math.Floor((value + (grid / 2.0)) / grid) * grid;

    private static int SnapAxis(int position, int size, CanvasSnapSettings settings, IReadOnlyList<CorePixelRect>? targets, bool horizontal, out int? guide)
    {
        guide = null;
        if (targets is not null)
        {
            var best = int.MaxValue;
            var bestGuide = 0;
            for (var i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                var start = horizontal ? t.X : t.Y;
                var end = horizontal ? t.Right : t.Bottom;
                Consider(start - position, start, ref best, ref bestGuide);
                Consider(end - position, end, ref best, ref bestGuide);
                Consider(start - (position + size), start, ref best, ref bestGuide);
                Consider(end - (position + size), end, ref best, ref bestGuide);
            }

            if (best != int.MaxValue && Math.Abs(best) <= settings.Threshold)
            {
                guide = bestGuide;
                return position + best;
            }
        }

        return settings.GridSize > 0 ? RoundToGrid(position, settings.GridSize) : position;
    }

    private static void Consider(int distance, int edge, ref int best, ref int bestGuide)
    {
        if (Math.Abs(distance) < Math.Abs((long)best))
        {
            best = distance;
            bestGuide = edge;
        }
    }
}
