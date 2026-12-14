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

using System.Text.Json;
using System.Text.Json.Serialization;

namespace NomNomzBot.Application.Obs.Dtos;

/// <summary>The kinds of change the visual editor may make to a streamer's OBS. Nothing else is accepted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ObsLayoutEditType
{
    /// <summary>Move, scale, rotate, crop or bound one scene item (<c>SetSceneItemTransform</c>).</summary>
    SetTransform,

    /// <summary>Show or hide one scene item (<c>SetSceneItemEnabled</c>).</summary>
    SetEnabled,

    /// <summary>Lock or unlock one scene item (<c>SetSceneItemLocked</c>).</summary>
    SetLocked,

    /// <summary>Move one scene item up or down the order (<c>SetSceneItemIndex</c>).</summary>
    SetIndex,

    /// <summary>Take one scene item out of its scene (<c>RemoveSceneItem</c>). The source itself stays.</summary>
    RemoveItem,

    /// <summary>Add one of the channel's own widgets to a scene as a browser source.</summary>
    AddWidget,

    /// <summary>Turn one filter of a source on or off (<c>SetSourceFilterEnabled</c>).</summary>
    SetFilterEnabled,

    /// <summary>Change allowed settings of a text or color input (<c>SetInputSettings</c>).</summary>
    SetInputSettings,
}

/// <summary>
/// A partial item transform: only the fields that are set are sent to OBS, every other field keeps its value.
/// Field names follow obs-websocket v5 <c>sceneItemTransform</c>.
/// </summary>
public sealed record ObsTransformEdit(
    double? PositionX = null,
    double? PositionY = null,
    double? ScaleX = null,
    double? ScaleY = null,
    double? Rotation = null,
    int? Alignment = null,
    string? BoundsType = null,
    int? BoundsAlignment = null,
    double? BoundsWidth = null,
    double? BoundsHeight = null,
    double? CropLeft = null,
    double? CropTop = null,
    double? CropRight = null,
    double? CropBottom = null
);

/// <summary>
/// One typed edit. Which fields count depends on <see cref="Type"/>:
/// item edits (<c>SetTransform</c>, <c>SetEnabled</c>, <c>SetLocked</c>, <c>SetIndex</c>, <c>RemoveItem</c>) name
/// <see cref="SceneName"/> (a scene or a group) and <see cref="SceneItemId"/>; <c>AddWidget</c> names
/// <see cref="SceneName"/>, <see cref="WidgetId"/> and an optional <see cref="SourceName"/>;
/// <c>SetFilterEnabled</c> names <see cref="SourceName"/>, <see cref="FilterName"/> and <see cref="Enabled"/>;
/// <c>SetInputSettings</c> names <see cref="InputName"/> and <see cref="InputSettings"/>.
/// </summary>
public sealed record ObsLayoutEdit(
    ObsLayoutEditType Type,
    string? SceneName = null,
    int? SceneItemId = null,
    ObsTransformEdit? Transform = null,
    bool? Enabled = null,
    bool? Locked = null,
    int? Index = null,
    Guid? WidgetId = null,
    string? SourceName = null,
    string? FilterName = null,
    string? InputName = null,
    IReadOnlyDictionary<string, JsonElement>? InputSettings = null
);

/// <summary>
/// REST body for <c>POST obs/scene-layout/edits</c>: at most <see cref="MaxEdits"/> edits, run in order. With
/// <see cref="DryRun"/> every edit is checked and its reach answered, and nothing is written to OBS.
/// </summary>
public sealed record ObsLayoutEditsRequest(IReadOnlyList<ObsLayoutEdit> Edits, bool DryRun = false)
{
    public const int MaxEdits = 100;
}

/// <summary>What happened to one edit.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ObsLayoutEditStatus
{
    /// <summary>OBS made the change.</summary>
    Applied,

    /// <summary>OBS refused the change; <see cref="ObsLayoutEditOutcome.Error"/> says why.</summary>
    Failed,

    /// <summary>Not tried, because an earlier edit failed.</summary>
    Skipped,

    /// <summary>Dry run: the edit passed every check and was not written.</summary>
    Valid,
}

/// <summary>
/// The result of one edit, by its <see cref="Index"/> in the request. <see cref="ReachedScenes"/> are the scene the
/// edit changes and every scene that shows it through nested scenes and groups. <see cref="ReachesProgram"/> is
/// true when one of them is on stream now; <see cref="ReachesPreview"/> when Studio Mode is on and one of them is
/// in the preview.
/// </summary>
public sealed record ObsLayoutEditOutcome(
    int Index,
    ObsLayoutEditType Type,
    ObsLayoutEditStatus Status,
    string? Error,
    IReadOnlyList<string> ReachedScenes,
    bool ReachesProgram,
    bool ReachesPreview
);

/// <summary>
/// One outcome per edit, plus the layout read back after the writes. <see cref="Layout"/> is null for a dry run,
/// or when OBS could not be read back.
/// </summary>
public sealed record ObsLayoutEditsResult(
    IReadOnlyList<ObsLayoutEditOutcome> Results,
    ObsSceneLayoutDto? Layout
);
