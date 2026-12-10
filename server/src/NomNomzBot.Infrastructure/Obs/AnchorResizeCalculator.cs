// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>The point of an overlay that must not move when its size changes. Factors run 0 (left/top) to 1 (right/bottom).</summary>
public sealed record ObsAnchor(double FactorX, double FactorY)
{
    public static readonly ObsAnchor TopLeft = new(0, 0);
    public static readonly ObsAnchor TopCenter = new(0.5, 0);
    public static readonly ObsAnchor TopRight = new(1, 0);
    public static readonly ObsAnchor CenterLeft = new(0, 0.5);
    public static readonly ObsAnchor CenterCenter = new(0.5, 0.5);
    public static readonly ObsAnchor CenterRight = new(1, 0.5);
    public static readonly ObsAnchor BottomLeft = new(0, 1);
    public static readonly ObsAnchor BottomCenter = new(0.5, 1);
    public static readonly ObsAnchor BottomRight = new(1, 1);

    public static IReadOnlyList<ObsAnchor> All { get; } =
    [
        TopLeft,
        TopCenter,
        TopRight,
        CenterLeft,
        CenterCenter,
        CenterRight,
        BottomLeft,
        BottomCenter,
        BottomRight,
    ];

    /// <summary>Reads names such as <c>bottom-left</c>, <c>top</c>, <c>center</c>; anything unknown is top-left.</summary>
    public static ObsAnchor Parse(string? value)
    {
        string text = (value ?? "").ToLowerInvariant().Replace('_', '-');
        double x =
            text.Contains("left") ? 0
            : text.Contains("right") ? 1
            : 0.5;
        double y =
            text.Contains("top") ? 0
            : text.Contains("bottom") ? 1
            : 0.5;
        if (text.Length == 0 || (x == 0.5 && y == 0.5 && !text.Contains("center")))
            return TopLeft;

        return new(x, y);
    }
}

/// <summary>The part of an OBS scene item transform the resize needs (obs-websocket v5 <c>sceneItemTransform</c>).</summary>
public sealed record SceneItemTransform
{
    public double PositionX { get; init; }
    public double PositionY { get; init; }
    public double ScaleX { get; init; } = 1;
    public double ScaleY { get; init; } = 1;
    public double Rotation { get; init; }

    /// <summary>OBS alignment bits: left 1, right 2, top 4, bottom 8; none on an axis means centred.</summary>
    public int Alignment { get; init; } = 5;
    public double CropLeft { get; init; }
    public double CropRight { get; init; }
    public double CropTop { get; init; }
    public double CropBottom { get; init; }
    public double SourceWidth { get; init; }
    public double SourceHeight { get; init; }
    public string BoundsType { get; init; } = "OBS_BOUNDS_NONE";
    public double BoundsWidth { get; init; }
    public double BoundsHeight { get; init; }
}

/// <summary>
/// Grows or shrinks an OBS browser source around a fixed anchor point of its on-screen box. Pure: it takes the
/// transform OBS reports and the canvas, and returns the transform to set. Position and scale a streamer set by
/// hand are honoured; the scale and crop never change. The box never grows past a canvas edge, and a box that
/// already crosses an edge is not moved and does not grow further that way.
/// </summary>
public static class AnchorResizeCalculator
{
    private const double MinSize = 1;

    private const string NoBounds = "OBS_BOUNDS_NONE";
    private const double ScaleTolerance = 0.0001;

    /// <summary>
    /// Rotated items and flipped items (OBS "Flip" is a negative scale; a zero or non-finite scale cannot be
    /// divided by) are left alone.
    /// </summary>
    public static bool IsSupported(SceneItemTransform item) =>
        double.IsFinite(item.ScaleX)
        && double.IsFinite(item.ScaleY)
        && item is { ScaleX: > 0, ScaleY: > 0 }
        && Math.Abs(item.Rotation) < 0.001;

    /// <summary>An item OBS draws at another size than its source: a bounding box, or a scale other than 1.</summary>
    public static bool IsStretched(SceneItemTransform item) =>
        !(string.IsNullOrEmpty(item.BoundsType) || item.BoundsType == NoBounds)
        || Math.Abs(item.ScaleX - 1) > ScaleTolerance
        || Math.Abs(item.ScaleY - 1) > ScaleTolerance;

    /// <summary>
    /// The same on-screen box drawn 1:1: the source gets the drawn size, the scale becomes 1 and the bounding box
    /// goes. The position and the alignment stay, so the box does not move. The page then lays itself out at the
    /// size it is shown at, instead of being stretched up from a smaller one.
    /// </summary>
    public static SceneItemTransform Unstretched(SceneItemTransform item)
    {
        (double width, double height) = (
            string.IsNullOrEmpty(item.BoundsType) || item.BoundsType == NoBounds
        ) switch
        {
            true => (Box(item).Width, Box(item).Height),
            false => (item.BoundsWidth, item.BoundsHeight),
        };

        return item with
        {
            ScaleX = 1,
            ScaleY = 1,
            BoundsType = NoBounds,
            SourceWidth = Math.Max(MinSize, width) + item.CropLeft + item.CropRight,
            SourceHeight = Math.Max(MinSize, height) + item.CropTop + item.CropBottom,
        };
    }

    /// <summary>The on-screen box (left, top, width, height) in canvas pixels.</summary>
    public static (double Left, double Top, double Width, double Height) Box(
        SceneItemTransform item
    )
    {
        double width = Math.Max(0, item.SourceWidth - item.CropLeft - item.CropRight) * item.ScaleX;
        double height =
            Math.Max(0, item.SourceHeight - item.CropTop - item.CropBottom) * item.ScaleY;

        return (
            item.PositionX - AlignX(item.Alignment) * width,
            item.PositionY - AlignY(item.Alignment) * height,
            width,
            height
        );
    }

    public static SceneItemTransform Resize(
        SceneItemTransform item,
        double canvasWidth,
        double canvasHeight,
        ObsAnchor anchor,
        double wantedWidth,
        double wantedHeight
    )
    {
        (double left, double top, double width, double height) = Box(item);
        double anchorX = left + anchor.FactorX * width;
        double anchorY = top + anchor.FactorY * height;

        double wantedVisibleW = Math.Max(MinSize, wantedWidth - item.CropLeft - item.CropRight);
        double wantedVisibleH = Math.Max(MinSize, wantedHeight - item.CropTop - item.CropBottom);
        double newWidth = Fit(
            wantedVisibleW * item.ScaleX,
            anchorX,
            anchor.FactorX,
            NearEdge(canvasWidth, left),
            Math.Max(canvasWidth, left + width)
        );
        double newHeight = Fit(
            wantedVisibleH * item.ScaleY,
            anchorY,
            anchor.FactorY,
            NearEdge(canvasHeight, top),
            Math.Max(canvasHeight, top + height)
        );

        double newLeft = anchorX - anchor.FactorX * newWidth;
        double newTop = anchorY - anchor.FactorY * newHeight;

        return item with
        {
            PositionX = newLeft + AlignX(item.Alignment) * newWidth,
            PositionY = newTop + AlignY(item.Alignment) * newHeight,
            SourceWidth = newWidth / item.ScaleX + item.CropLeft + item.CropRight,
            SourceHeight = newHeight / item.ScaleY + item.CropTop + item.CropBottom,
        };
    }

    // The left or top limit. An endless canvas has no edge on either side.
    private static double NearEdge(double canvasLength, double start) =>
        double.IsPositiveInfinity(canvasLength) ? double.NegativeInfinity : Math.Min(0, start);

    // The on-screen length: the wanted one, cut so neither end passes its limit, and never below one pixel.
    private static double Fit(double wanted, double anchor, double factor, double min, double max)
    {
        double allowed = wanted;
        if (factor > 0)
            allowed = Math.Min(allowed, (anchor - min) / factor);
        if (factor < 1)
            allowed = Math.Min(allowed, (max - anchor) / (1 - factor));

        return Math.Max(MinSize, allowed);
    }

    private static double AlignX(int alignment) =>
        (alignment & 1) != 0 ? 0
        : (alignment & 2) != 0 ? 1
        : 0.5;

    private static double AlignY(int alignment) =>
        (alignment & 4) != 0 ? 0
        : (alignment & 8) != 0 ? 1
        : 0.5;
}
