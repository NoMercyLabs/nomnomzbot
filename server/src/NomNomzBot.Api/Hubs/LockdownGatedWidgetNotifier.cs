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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The one exit to the stream, closed per output while a lockdown is active (spam-defense.md §L5.1).
/// What is held back is dropped, never queued: nothing from the raid plays after the window ends.
/// Retractions, stops, settings and reloads always pass.
/// </summary>
public sealed class LockdownGatedWidgetNotifier(IWidgetNotifier inner, ILockdownService lockdown)
    : IWidgetNotifier
{
    public Task SendWidgetEventAsync(
        string broadcasterId,
        string widgetId,
        WidgetEventDto dto,
        CancellationToken ct = default
    ) =>
        UnlessSilencedAsync(
            broadcasterId,
            LockdownOutputKinds.OfWidgetEvent(dto.EventType),
            () => inner.SendWidgetEventAsync(broadcasterId, widgetId, dto, ct),
            ct
        );

    public Task SendMusicWidgetEventAsync(
        string broadcasterId,
        WidgetEventDto dto,
        CancellationToken ct = default
    ) => inner.SendMusicWidgetEventAsync(broadcasterId, dto, ct);

    public Task ReloadWidgetAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken ct = default
    ) => inner.ReloadWidgetAsync(broadcasterId, widgetId, ct);

    public Task SendSettingsChangedAsync(
        string broadcasterId,
        string widgetId,
        WidgetSettingsDto dto,
        CancellationToken ct = default
    ) => inner.SendSettingsChangedAsync(broadcasterId, widgetId, dto, ct);

    public Task SendCompileFailedAsync(
        string broadcasterId,
        string widgetId,
        WidgetCompileFailedDto dto,
        CancellationToken ct = default
    ) => inner.SendCompileFailedAsync(broadcasterId, widgetId, dto, ct);

    public Task PlaySoundAsync(
        string broadcasterId,
        PlaySoundPayload payload,
        CancellationToken ct = default
    ) =>
        UnlessSilencedAsync(
            broadcasterId,
            LockdownOutput.Alerts,
            () => inner.PlaySoundAsync(broadcasterId, payload, ct),
            ct
        );

    public Task StopSoundAsync(
        string broadcasterId,
        StopSoundPayload payload,
        CancellationToken ct = default
    ) => inner.StopSoundAsync(broadcasterId, payload, ct);

    public Task TtsSpeakAsync(
        string broadcasterId,
        TtsSpeakPayload payload,
        CancellationToken ct = default
    ) =>
        UnlessSilencedAsync(
            broadcasterId,
            LockdownOutput.Tts,
            () => inner.TtsSpeakAsync(broadcasterId, payload, ct),
            ct
        );

    public Task PlayTtsClipAsync(
        string broadcasterId,
        PlaySoundPayload payload,
        CancellationToken ct = default
    ) =>
        UnlessSilencedAsync(
            broadcasterId,
            LockdownOutput.Tts,
            () => inner.PlayTtsClipAsync(broadcasterId, payload, ct),
            ct
        );

    public Task TtsQueueControlAsync(
        string broadcasterId,
        string action,
        Guid? clearId = null,
        CancellationToken ct = default
    ) => inner.TtsQueueControlAsync(broadcasterId, action, clearId, ct);

    public Task BroadcastOverlayEventAsync(
        string broadcasterId,
        OverlayEventDto evt,
        CancellationToken ct = default
    ) =>
        UnlessSilencedAsync(
            broadcasterId,
            LockdownOutputKinds.Of(evt.Type),
            () => inner.BroadcastOverlayEventAsync(broadcasterId, evt, ct),
            ct
        );

    public Task RetractAsync(
        string broadcasterId,
        RetractPayload payload,
        CancellationToken ct = default
    ) => inner.RetractAsync(broadcasterId, payload, ct);

    public Task<bool> IsSilencedAsync(
        Guid broadcasterId,
        string eventType,
        CancellationToken ct = default
    ) => IsSilencedAsync(broadcasterId, LockdownOutputKinds.Of(eventType), ct);

    private async Task<bool> IsSilencedAsync(
        Guid broadcasterId,
        LockdownOutput? output,
        CancellationToken ct
    ) =>
        output is LockdownOutput kind
        && await lockdown.IsOutputSilencedAsync(broadcasterId, kind, ct);

    private async Task UnlessSilencedAsync(
        string broadcasterId,
        LockdownOutput? output,
        Func<Task> send,
        CancellationToken ct
    )
    {
        if (
            Guid.TryParse(broadcasterId, out Guid channel)
            && await IsSilencedAsync(channel, output, ct)
        )
            return;

        await send();
    }
}
