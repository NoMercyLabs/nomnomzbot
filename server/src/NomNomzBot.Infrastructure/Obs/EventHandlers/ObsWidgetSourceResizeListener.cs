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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Obs.Recovery;

namespace NomNomzBot.Infrastructure.Obs.EventHandlers;

/// <summary>
/// The other direction of <see cref="ObsWidgetSourceResizer"/>: when the streamer resizes an overlay's browser
/// source in OBS (the <c>InputSettingsChanged</c> event carries the new width), the widget's own width setting
/// follows. Only overlays whose width is a setting take part (<see cref="FirstPartyWidgetObsSizing.SettingsForSourceWidth"/>).
/// A source that already has the width the saved settings compute changes nothing, so the resize the bot makes
/// after a save never loops back.
/// </summary>
public sealed class ObsWidgetSourceResizeListener(
    IObsControlService obs,
    IWidgetService widgets,
    ObsWidgetWork work,
    ILogger<ObsWidgetSourceResizeListener>? logger = null
) : IEventHandler<ObsEventReceivedEvent>
{
    private const string InputSettingsChanged = "InputSettingsChanged";

    public async Task HandleAsync(
        ObsEventReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (
            @event.BroadcasterId == Guid.Empty
            || @event.ObsEventType != InputSettingsChanged
            || !TryReadWidth(@event.DataJson, out string inputName, out int width)
            || work.IsOwnWidth(@event.BroadcasterId, inputName, width)
        )
            return;

        Result<IReadOnlyList<ObsBrowserSourceDto>> sources = await obs.GetBrowserSourcesAsync(
            @event.BroadcasterId,
            cancellationToken
        );
        if (sources.IsFailure)
            return;

        foreach (ObsBrowserSourceDto source in sources.Value.Where(s => s.Name == inputName))
        {
            if (!ObsWidgetSourceAddress.TryGetWidgetId(source.Url, out Guid widgetId))
                continue;

            await FollowAsync(@event.BroadcasterId, widgetId, width, cancellationToken);
        }
    }

    private async Task FollowAsync(
        Guid broadcasterId,
        Guid widgetId,
        int width,
        CancellationToken cancellationToken
    )
    {
        string channel = broadcasterId.ToString();
        string id = widgetId.ToString();
        Result<WidgetSettingsSchema> schema = await widgets.GetSettingsSchemaAsync(
            channel,
            id,
            cancellationToken
        );
        if (
            schema.IsFailure
            || FirstPartyWidgetCatalogue.Find(schema.Value.WidgetKey) is not { } definition
        )
            return;

        Result<WidgetDetail> widget = await widgets.GetAsync(channel, id, cancellationToken);
        if (widget.IsFailure)
            return;

        Dictionary<string, object> saved = widget
            .Value.Settings.Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value!);
        IReadOnlyDictionary<string, object>? change =
            FirstPartyWidgetObsSizing.SettingsForSourceWidth(definition, saved, width);
        if (change is null)
            return;

        Dictionary<string, object?> merged = new(widget.Value.Settings);
        foreach ((string key, object value) in change)
            merged[key] = value;

        Result<WidgetDetail> updated = await widgets.UpdateAsync(
            channel,
            id,
            new UpdateWidgetRequest { Settings = merged },
            cancellationToken
        );
        if (updated.IsFailure)
            logger?.LogWarning(
                "Widget {WidgetId} could not follow its OBS source width for {BroadcasterId}",
                widgetId,
                broadcasterId
            );
        else
            logger?.LogInformation(
                "Widget {WidgetId} settings followed the OBS source width {Width} for {BroadcasterId}",
                widgetId,
                width,
                broadcasterId
            );
    }

    // inputSettings holds only the settings that changed, so an event without a width is not a resize.
    private static bool TryReadWidth(string dataJson, out string inputName, out int width)
    {
        inputName = string.Empty;
        width = 0;
        if (string.IsNullOrWhiteSpace(dataJson))
            return false;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(dataJson);
            JsonElement root = doc.RootElement;
            if (
                root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("inputName", out JsonElement name)
                || name.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("inputSettings", out JsonElement settings)
                || settings.ValueKind != JsonValueKind.Object
                || !settings.TryGetProperty("width", out JsonElement w)
                || !w.TryGetInt32(out width)
            )
                return false;

            inputName = name.GetString() ?? string.Empty;

            return inputName.Length > 0 && width > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
