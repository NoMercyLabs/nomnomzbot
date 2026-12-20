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

using System.Text.Json.Serialization;

namespace NomNomzBot.Application.Obs.Dtos;

/// <summary>Why a layout answer has no layout: the bot cannot reach OBS, the bridge to OBS is down, or OBS is
/// connected but has no scene collection loaded, or OBS did not answer in time.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ObsLayoutUnavailableReason
{
    NotConnected,
    BridgeOffline,
    NoSceneCollection,
    Timeout,
}

/// <summary>Everything a canvas editor needs to draw every OBS scene the way OBS does: the canvas, the live
/// scene, and every scene with its items placed. Read-only; it never changes OBS. <see cref="SceneCollection"/>
/// is the loaded scene collection (<c>GetSceneCollectionList</c>), null when OBS did not say.
/// <see cref="Unavailable"/> says why there is no layout; null when there is one.</summary>
public sealed record ObsSceneLayoutDto(
    ObsCanvasSizeDto Canvas,
    string? CurrentProgramScene,
    IReadOnlyList<ObsLayoutSceneDto> Scenes,
    string? SceneCollection = null,
    ObsLayoutUnavailableReason? Unavailable = null
)
{
    /// <summary>What an unreachable OBS answers: no canvas size, no scenes, and the reason.</summary>
    public static ObsSceneLayoutDto NoLayout(ObsLayoutUnavailableReason reason) =>
        new(new(0, 0), null, [], null, reason);
}

/// <summary>The OBS canvas (obs-websocket v5 <c>GetVideoSettings</c> <c>baseWidth</c> x <c>baseHeight</c>).</summary>
public sealed record ObsCanvasSizeDto(int Width, int Height);

/// <summary>One scene (<c>GetSceneList</c> order) with its items bottom to top (<c>GetSceneItemList</c> order) and
/// the filters on the scene itself (<c>GetSourceFilterList</c> order; empty when OBS could not answer).</summary>
public sealed record ObsLayoutSceneDto(
    string Name,
    IReadOnlyList<ObsLayoutItemDto> Items,
    IReadOnlyList<ObsFilterDto>? Filters = null
);

/// <summary>
/// One placed item. <see cref="InputKind"/> is null for a group or a nested scene. A group carries its
/// <see cref="Children"/> (<c>GetGroupSceneItemList</c>, one level deep); every other item has none (null).
/// <see cref="WidgetId"/> is the bot widget a browser source shows, read from the widget id in its address; the
/// address itself carries the overlay token and never leaves the server. <see cref="Filters"/> are the source's
/// filters in chain order (<c>GetSourceFilterList</c>); empty when the source has none or OBS could not answer.
/// <see cref="Color"/> is the CSS color (<c>#rrggbb</c>, or <c>#rrggbbaa</c> when not opaque) of a color source
/// (<c>color_source_v3</c>, <c>color_source</c>), read from its <c>GetInputSettings</c>; null for every other item
/// and when OBS could not answer. Its size is the transform's <c>SourceWidth</c> x <c>SourceHeight</c>.
/// </summary>
public sealed record ObsLayoutItemDto(
    int SceneItemId,
    string SourceName,
    string? InputKind,
    bool IsGroup,
    bool Enabled,
    bool Locked,
    string BlendMode,
    ObsItemTransformDto Transform,
    IReadOnlyList<ObsLayoutItemDto>? Children,
    Guid? WidgetId = null,
    IReadOnlyList<ObsFilterDto>? Filters = null,
    string? Color = null
);

/// <summary>An item's transform exactly as OBS reports it in <c>sceneItemTransform</c>.</summary>
public sealed record ObsItemTransformDto(
    double PositionX,
    double PositionY,
    double ScaleX,
    double ScaleY,
    double Rotation,
    int Alignment,
    string BoundsType,
    int BoundsAlignment,
    double BoundsWidth,
    double BoundsHeight,
    double CropLeft,
    double CropTop,
    double CropRight,
    double CropBottom,
    double SourceWidth,
    double SourceHeight,
    double Width,
    double Height
);
