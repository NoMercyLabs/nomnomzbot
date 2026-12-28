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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Dispatched TTS utterance → the <c>tts_speak</c> overlay widget event (tts.md), carrying
/// <c>{ text, voice, user, durationMs, audioUrl }</c> after the hub's camelCase serialization —
/// <c>audioUrl</c> is the server-rendered audio on the <c>self_host</c>/<c>byok</c> planes. The dedicated TTS
/// overlay widget queues entries by this event and plays them strictly in order — deliberately NOT the
/// generic (unqueued) overlay sound bus, so two utterances close together never overlap. Routed through
/// the shared subscription-matched dispatch so any widget declaring <c>tts_speak</c> can also react
/// visually (a speaking indicator, auto-hide on duration) whether or not it plays the audio itself.
/// </summary>
public sealed class TtsSpeakBroadcastHandler(
    IApplicationDbContext db,
    IWidgetNotifier notifier,
    IOverlayPresenceRegistry presence,
    IChannelAudioMixService mix,
    IMusicDuckScheduler ducks,
    IOverlayAudioLane lane,
    ILogger<TtsSpeakBroadcastHandler> logger,
    ILockdownService? lockdown = null
) : IEventHandler<TtsUtteranceDispatchedEvent>
{
    /// <summary>The widget event a TTS utterance is pushed (and captured) as.</summary>
    public const string WidgetEventType = "tts_speak";

    public async Task HandleAsync(
        TtsUtteranceDispatchedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        // Synthesis takes a moment: a message deleted before its line is ready must not play or caption at all.
        Guid chat = @event.OriginChannelId ?? @event.BroadcasterId;
        if (await SourceWasDeletedAsync(chat, @event.SourceMessageId, cancellationToken))
            return;

        // A line dropped by a lockdown must not turn the music down or take a place in the audio lane either.
        if (await IsSilencedAsync(chat, @event.BroadcasterId, cancellationToken))
            return;

        WarnIfNoAudioPage(@event.BroadcasterId);
        // Captions and indicators only need the words: the audio plays once, on the audio page, from the raw
        // TtsSpeak below. A widget event that carried audio would be played by every page that received it.
        Result<ChannelAudioMixDto> mixResult = await mix.GetAsync(
            @event.BroadcasterId,
            cancellationToken
        );
        // Server audio waits in the overlay's lane behind any sound already playing, so the music stays down
        // until the line has really finished, not just for the line's own length.
        int duckMs = @event.AudioUrl switch
        {
            null => @event.DurationMs,
            _ => lane.Enqueue(@event.BroadcasterId, @event.DurationMs),
        };
        if (mixResult.IsSuccess)
            await ducks.DuckAsync(
                @event.BroadcasterId,
                mixResult.Value.MusicDuckPercent,
                duckMs,
                cancellationToken
            );
        if (@event.AudioUrl is not null)
        {
            TtsSpeakOptions? options = mixResult.IsSuccess switch
            {
                true => new TtsSpeakOptions(null, null, mixResult.Value.TtsPlaybackVolume),
                false => null,
            };
            await notifier.TtsSpeakAsync(
                @event.BroadcasterId.ToString(),
                new(
                    @event.BroadcasterId,
                    @event.Text,
                    @event.VoiceId,
                    @event.Provider,
                    CueId: null,
                    Options: options,
                    AudioUrl: @event.AudioUrl,
                    SourceMessageId: @event.SourceMessageId,
                    AuthorUserId: NullIfEmpty(@event.RequestedByTwitchUserId),
                    AuthorPlatform: @event.RequesterPlatform,
                    LineId: @event.UsageRecordId
                ),
                cancellationToken
            );
        }
        // A caption for a line no audio page plays would show words nobody hears.
        if (presence.GetTtsTarget(@event.BroadcasterId) is null)
            return;

        await WidgetAlertDispatch.RouteAsync(
            db,
            notifier,
            @event.BroadcasterId,
            WidgetEventType,
            new TtsSpeakWidgetPayload(
                @event.Text,
                @event.VoiceId,
                await DisplayNameOfAsync(
                    @event.RequesterPlatform,
                    @event.RequestedByTwitchUserId,
                    cancellationToken
                ),
                @event.DurationMs,
                AudioUrl: null
            ),
            // Non-null only when this utterance was fired by a pipeline action chain triggered by a PAID
            // channel event (e.g. a reward redemption whose actions include play_tts) — PlayTtsAction threads
            // the triggering ChannelEvent id down through TtsSpeakRequest.ChannelEventId. A standalone chat
            // command (!tts) never logs a ChannelEvent at all, so it stays genuinely null here, not a fuzzy
            // time-window join.
            excludeWidgetId: null,
            channelEventId: @event.ChannelEventId,
            cancellationToken
        );
    }

    /// <summary>A lockdown of the chat the line came from or of the channel that speaks it keeps it quiet.</summary>
    private async Task<bool> IsSilencedAsync(Guid chat, Guid speaker, CancellationToken ct) =>
        lockdown is not null
        && (
            await lockdown.IsOutputSilencedAsync(chat, LockdownOutput.Tts, ct)
            || (
                speaker != chat
                && await lockdown.IsOutputSilencedAsync(speaker, LockdownOutput.Tts, ct)
            )
        );

    private async Task<bool> SourceWasDeletedAsync(
        Guid broadcasterId,
        string? messageId,
        CancellationToken ct
    ) =>
        messageId is not null
        && await db
            .ChatMessages.IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(
                m => m.BroadcasterId == broadcasterId && m.Id == messageId && m.DeletedAt != null,
                ct
            );

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    /// <summary>The caption names the viewer, never their platform id; an unknown requester shows no name.</summary>
    private async Task<string> DisplayNameOfAsync(
        string platform,
        string? platformUserId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrEmpty(platformUserId))
            return "";
        string? name = await db.UsersOnPlatform(platform, platformUserId)
            .AsNoTracking()
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(ct);
        return name ?? "";
    }

    /// <summary>
    /// TTS reported success while no TTS Caption page was open and the stream heard nothing. The inbox item
    /// <c>tts-source-missing</c> tells the streamer; the log line is for the operator.
    /// </summary>
    private void WarnIfNoAudioPage(Guid broadcasterId)
    {
        if (presence.GetTtsTarget(broadcasterId) is not null)
            return;

        logger.LogWarning(
            "TTS spoke for channel {BroadcasterId} but no TTS Caption page is open to play it. Add the TTS "
                + "Caption source in OBS.",
            broadcasterId
        );
    }
}
