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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Obs.Recovery;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Saved settings can change the size an overlay is drawn for (the size percent, the number of rows). Every OBS
/// browser source that shows the widget gets the new width and height at the canvas resolution, so a bigger overlay
/// is never clipped and OBS never stretches the page. In every scene and group that holds the source the anchor
/// point of the on-screen box stays where it is (see <see cref="AnchorResizeCalculator"/>), and a box in a scene is
/// clamped to the canvas. A stretched item (a bounding box or a scale other than 1) is made 1:1 at the size it is
/// drawn at. Rotated and flipped items are not moved. With OBS not connected nothing happens; the next Add to scene
/// sets the size, and only the in-page part (content pinned to the anchor) applies.
/// </summary>
public sealed class ObsWidgetSourceResizer(
    IObsControlService obs,
    ObsWidgetWork work,
    ILogger<ObsWidgetSourceResizer>? logger = null
) : IEventHandler<WidgetSettingsChangedEvent>
{
    public Task HandleAsync(
        WidgetSettingsChangedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        work.RunLatest(@event, ResizeAndLogAsync);
        return Task.CompletedTask;
    }

    private async Task ResizeAndLogAsync(WidgetSettingsChangedEvent @event)
    {
        Outcome outcome = await ResizeAsync(@event);
        switch (outcome)
        {
            case Outcome.PageOnly:
                logger?.LogWarning(
                    "OBS is not connected for {BroadcasterId}: widget {WidgetId} resized in the page only",
                    @event.BroadcasterId,
                    @event.WidgetId
                );
                break;
            case Outcome.ResizedSomeSkipped:
                logger?.LogWarning(
                    "Widget {WidgetId} resized for {BroadcasterId}, but a rotated or flipped scene item was left untouched",
                    @event.WidgetId,
                    @event.BroadcasterId
                );
                break;
            case Outcome.Resized:
                logger?.LogInformation(
                    "Widget {WidgetId} resized in OBS for {BroadcasterId}",
                    @event.WidgetId,
                    @event.BroadcasterId
                );
                break;
        }
    }

    /// <summary>What a resize did, so the dashboard can say whether OBS followed.</summary>
    public enum Outcome
    {
        /// <summary>The settings carry no design size.</summary>
        NoDesignSize,

        /// <summary>OBS is not connected: only the in-page part applies.</summary>
        PageOnly,
        NoSource,
        Resized,

        /// <summary>Resized, but at least one scene item (rotated or flipped) was left untouched.</summary>
        ResizedSomeSkipped,
    }

    public async Task<Outcome> ResizeAsync(
        WidgetSettingsChangedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !TryInt(@event.Settings, FirstPartyWidgetCatalogue.DesignWidthSettingKey, out int width)
            || !TryInt(
                @event.Settings,
                FirstPartyWidgetCatalogue.DesignHeightSettingKey,
                out int height
            )
        )
            return Outcome.NoDesignSize;

        Result<IReadOnlyList<ObsBrowserSourceDto>> sources = await obs.GetBrowserSourcesAsync(
            @event.BroadcasterId,
            cancellationToken
        );
        if (sources.IsFailure)
            return Outcome.PageOnly;

        ObsAnchor anchor = ObsAnchor.Parse(
            @event.Settings.TryGetValue(
                FirstPartyWidgetCatalogue.AnchorSettingKey,
                out object? rawAnchor
            ) switch
            {
                true => rawAnchor.ToString(),
                false => null,
            }
        );
        bool keepWidth =
            @event.Settings.TryGetValue(
                FirstPartyWidgetCatalogue.KeepSourceWidthSettingKey,
                out object? rawKeep
            )
            && bool.TryParse(rawKeep.ToString(), out bool keep)
            && keep;
        bool skipped = false;
        bool found = false;
        foreach (ObsBrowserSourceDto source in sources.Value)
        {
            if (
                !ObsWidgetSourceAddress.TryGetWidgetId(source.Url, out Guid widgetId)
                || widgetId != @event.WidgetId
            )
                continue;

            found = true;
            skipped |= await ResizeSourceAsync(
                @event.BroadcasterId,
                source,
                keepWidth ? null : width,
                height,
                anchor,
                cancellationToken
            );
        }

        return !found ? Outcome.NoSource
            : skipped ? Outcome.ResizedSomeSkipped
            : Outcome.Resized;
    }

    // Returns true when a scene item was skipped. The design size is written for a 1920x1080 canvas, so the source
    // gets it times the canvas height / 1080 and is shown at scale 1: the page draws its own text at that size.
    // The input has one size, so the smallest size every scene allows is used; each scene then moves its item so
    // the anchor point stays. An item OBS stretches (a bounding box, or a scale other than 1) is made 1:1 first:
    // the source takes the size it is drawn at, so the picture keeps its place and size and gets sharp.
    // A null width leaves the width the source has now, and each item is anchored with that width.
    private async Task<bool> ResizeSourceAsync(
        Guid broadcasterId,
        ObsBrowserSourceDto source,
        int? designWidth,
        int designHeight,
        ObsAnchor anchor,
        CancellationToken ct
    )
    {
        string sourceName = source.Name;
        List<PlacedItem> items = [];
        bool skipped = false;
        ObsCanvas? canvas = await ObsCanvas.ReadAsync(obs, broadcasterId, ct);
        (double canvasW, double canvasH) = canvas switch
        {
            null => (0d, 0d),
            _ => (canvas.Width, canvas.Height),
        };
        (int scaledWidth, int height) = (canvas ?? ObsCanvas.Design).SourceSizeFor(
            designWidth ?? 0,
            designHeight
        );
        int? width = designWidth is null ? null : scaledWidth;
        Result<IReadOnlyList<ObsSceneDto>> scenes = await obs.GetScenesAsync(broadcasterId, ct);
        foreach (
            (string group, int itemId, SceneItemTransform transform) in await ReadGroupItemsAsync(
                broadcasterId,
                sourceName,
                ct
            )
        )
        {
            if (!AnchorResizeCalculator.IsSupported(transform))
            {
                skipped = true;
                continue;
            }

            // Positions in a group are measured from the group, which grows with its items: it has no edges.
            items.Add(
                new(group, itemId, transform, double.PositiveInfinity, double.PositiveInfinity)
            );
        }

        if (scenes is { IsSuccess: true })
            foreach (ObsSceneDto scene in scenes.Value)
            {
                Result<IReadOnlyList<ObsSceneItemDto>> list = await obs.GetSceneItemListAsync(
                    broadcasterId,
                    scene.Name,
                    ct
                );
                if (list is not { IsSuccess: true })
                    continue;

                foreach (ObsSceneItemDto item in list.Value.Where(i => i.SourceName == sourceName))
                {
                    SceneItemTransform? transform = await ReadTransformAsync(
                        broadcasterId,
                        scene.Name,
                        item.SceneItemId,
                        ct
                    );
                    if (transform is null)
                        continue;
                    if (!AnchorResizeCalculator.IsSupported(transform))
                    {
                        skipped = true;
                        continue;
                    }

                    if (canvasW > 0)
                        items.Add(new(scene.Name, item.SceneItemId, transform, canvasW, canvasH));
                }
            }

        PlacedItem? stretched = items.FirstOrDefault(i =>
            AnchorResizeCalculator.IsStretched(i.Transform)
        );
        items = items
            .Select(i => i with { Transform = AnchorResizeCalculator.Unstretched(i.Transform) })
            .ToList();
        if (stretched is not null)
        {
            SceneItemTransform drawn = AnchorResizeCalculator.Unstretched(stretched.Transform);
            width = (int)Math.Round(drawn.SourceWidth);
            height = (int)Math.Round(drawn.SourceHeight);
        }

        double finalWidth = width ?? double.PositiveInfinity;
        double finalHeight = height;
        foreach (PlacedItem item in items)
        {
            SceneItemTransform fitted = AnchorResizeCalculator.Resize(
                item.Transform,
                item.CanvasWidth,
                item.CanvasHeight,
                anchor,
                width ?? item.Transform.SourceWidth,
                height
            );
            if (width is not null)
                finalWidth = Math.Min(finalWidth, fitted.SourceWidth);
            finalHeight = Math.Min(finalHeight, fitted.SourceHeight);
        }

        Dictionary<string, object?> size = new() { ["height"] = (int)Math.Round(finalHeight) };
        if (width is not null)
        {
            int newWidth = (int)Math.Round(finalWidth);
            size["width"] = newWidth;
            work.NoteOwnWidth(broadcasterId, sourceName, newWidth);
        }

        // The page sizes its text from the canvas height in its address; the address holds the widget token, so
        // it goes to OBS only and is never logged.
        if (canvas is not null)
            size["url"] = ObsWidgetSourceAddress.WithCanvasHeight(source.Url, canvas.Height);

        await obs.RequestAsync(
            broadcasterId,
            new(
                "SetInputSettings",
                new Dictionary<string, object?>
                {
                    ["inputName"] = sourceName,
                    ["inputSettings"] = size,
                    ["overwrite"] = false,
                }
            ),
            ct
        );

        foreach (PlacedItem item in items)
        {
            SceneItemTransform moved = AnchorResizeCalculator.Resize(
                item.Transform,
                item.CanvasWidth,
                item.CanvasHeight,
                anchor,
                width is null ? item.Transform.SourceWidth : Math.Round(finalWidth),
                Math.Round(finalHeight)
            );
            await obs.RequestAsync(
                broadcasterId,
                new(
                    "SetSceneItemTransform",
                    new Dictionary<string, object?>
                    {
                        ["sceneName"] = item.Container,
                        ["sceneItemId"] = item.ItemId,
                        ["sceneItemTransform"] = new Dictionary<string, object?>
                        {
                            ["positionX"] = moved.PositionX,
                            ["positionY"] = moved.PositionY,
                            ["scaleX"] = 1.0,
                            ["scaleY"] = 1.0,
                            ["boundsType"] = "OBS_BOUNDS_NONE",
                        },
                    }
                ),
                ct
            );
        }

        return skipped;
    }

    // A scene's item list shows a group as one item, not what is inside it, so groups are read on their own.
    private async Task<
        List<(string Group, int ItemId, SceneItemTransform Transform)>
    > ReadGroupItemsAsync(Guid broadcasterId, string sourceName, CancellationToken ct)
    {
        List<(string Group, int ItemId, SceneItemTransform Transform)> found = [];
        foreach (
            JsonElement group in await ReadListAsync(
                broadcasterId,
                new("GetGroupList", null),
                "groups",
                ct
            )
        )
        {
            string groupName = group.GetString() ?? "";
            IReadOnlyList<JsonElement> children = await ReadListAsync(
                broadcasterId,
                new(
                    "GetGroupSceneItemList",
                    new Dictionary<string, object?> { ["sceneName"] = groupName }
                ),
                "sceneItems",
                ct
            );
            foreach (JsonElement child in children)
            {
                if (child.GetProperty("sourceName").GetString() != sourceName)
                    continue;

                int itemId = child.GetProperty("sceneItemId").GetInt32();
                SceneItemTransform? transform = await ReadTransformAsync(
                    broadcasterId,
                    groupName,
                    itemId,
                    ct
                );
                if (transform is not null)
                    found.Add((groupName, itemId, transform));
            }
        }

        return found;
    }

    // A scene or a group that holds the source, and the edges its item may not grow past.
    private sealed record PlacedItem(
        string Container,
        int ItemId,
        SceneItemTransform Transform,
        double CanvasWidth,
        double CanvasHeight
    );

    private async Task<IReadOnlyList<JsonElement>> ReadListAsync(
        Guid broadcasterId,
        ObsRequest request,
        string key,
        CancellationToken ct
    )
    {
        Result<ObsResponse> response = await obs.RequestAsync(broadcasterId, request, ct);
        if (response is not { IsSuccess: true } || !response.Value.Ok)
            return [];

        return response.Value.ResponseData?.GetValueOrDefault(key) switch
        {
            string json => JsonSerializer.Deserialize<List<JsonElement>>(json) ?? [],
            _ => [],
        };
    }

    private async Task<SceneItemTransform?> ReadTransformAsync(
        Guid broadcasterId,
        string sceneName,
        int sceneItemId,
        CancellationToken ct
    )
    {
        Result<ObsResponse> response = await obs.RequestAsync(
            broadcasterId,
            new(
                "GetSceneItemTransform",
                new Dictionary<string, object?>
                {
                    ["sceneName"] = sceneName,
                    ["sceneItemId"] = sceneItemId,
                }
            ),
            ct
        );
        if (response is not { IsSuccess: true } || !response.Value.Ok)
            return null;

        object? raw = response.Value.ResponseData?.GetValueOrDefault("sceneItemTransform");
        if (raw is null)
            return null;

        try
        {
            using JsonDocument doc = raw switch
            {
                string json => JsonDocument.Parse(json),
                _ => JsonDocument.Parse(JsonSerializer.Serialize(raw)),
            };
            JsonElement root = doc.RootElement;
            double Get(string name, double fallback = 0) =>
                root.TryGetProperty(name, out JsonElement el)
                && el.ValueKind == JsonValueKind.Number
                    ? el.GetDouble()
                    : fallback;

            return new()
            {
                PositionX = Get("positionX"),
                PositionY = Get("positionY"),
                ScaleX = Get("scaleX", 1),
                ScaleY = Get("scaleY", 1),
                Rotation = Get("rotation"),
                Alignment = (int)Get("alignment", 5),
                CropLeft = Get("cropLeft"),
                CropRight = Get("cropRight"),
                CropTop = Get("cropTop"),
                CropBottom = Get("cropBottom"),
                SourceWidth = Get("sourceWidth"),
                SourceHeight = Get("sourceHeight"),
                BoundsType = root.TryGetProperty("boundsType", out JsonElement bounds) switch
                {
                    true => bounds.GetString() ?? "OBS_BOUNDS_NONE",
                    false => "OBS_BOUNDS_NONE",
                },
                BoundsWidth = Get("boundsWidth"),
                BoundsHeight = Get("boundsHeight"),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryInt(
        IReadOnlyDictionary<string, object> settings,
        string key,
        out int value
    )
    {
        value = 0;
        return settings.TryGetValue(key, out object? raw)
            && int.TryParse(raw.ToString(), out value)
            && value > 0;
    }
}
