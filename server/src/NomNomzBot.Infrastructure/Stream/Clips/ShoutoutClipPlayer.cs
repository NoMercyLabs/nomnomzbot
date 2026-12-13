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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Stream.Clips;

/// <summary>What the <c>shoutout_clip</c> widget plays: the raw clip data, formatted by the widget at display.</summary>
public sealed record ShoutoutClipPayload(
    string ClipId,
    string Title,
    string CreatorName,
    string BroadcasterName,
    string EmbedUrl,
    double DurationSeconds
);

/// <summary>
/// Sends a random clip of the shoutout target to the channel's <c>shoutout_clip</c> widget. Fail-closed like the
/// raid recap: the widget must be installed, enabled and open in a browser source, or nothing is read or sent.
/// </summary>
public sealed class ShoutoutClipPlayer(
    IWidgetService widgets,
    ITwitchClipsApi clips,
    IWidgetEventNotifier notifier,
    Random random,
    ILogger<ShoutoutClipPlayer> logger
) : IShoutoutClipPlayer
{
    public const string WidgetKey = "shoutout_clip";
    public const string EventType = "shoutout_clip_play";
    public const string OverlayAbsent = "OVERLAY_ABSENT";
    public const string NoClips = "NO_CLIPS";

    private const int ClipPoolSize = 20;

    public async Task<Result<ShoutoutClip>> PlayAsync(
        Guid broadcasterId,
        TwitchUser target,
        CancellationToken ct
    )
    {
        WidgetDetail? widget = await FindOpenWidgetAsync(broadcasterId, ct);
        if (widget is null)
            return Result.Failure<ShoutoutClip>(
                "The clip overlay is not open in a browser source.",
                OverlayAbsent
            );

        Result<TwitchPage<TwitchClip>> page = await clips.GetClipsByTwitchBroadcasterAsync(
            target.Id,
            new(PageSize: ClipPoolSize),
            ct
        );
        if (page.IsFailure)
        {
            logger.LogWarning(
                "Reading clips of {Target} for channel {ChannelId} failed: {Code} {Error}",
                target.Login,
                broadcasterId,
                page.ErrorCode,
                page.ErrorMessage
            );
            return Result.Failure<ShoutoutClip>(
                page.ErrorMessage ?? "Clips could not be read.",
                page.ErrorCode ?? "CLIPS_FAILED"
            );
        }

        if (page.Value.Items.Count == 0)
            return Result.Failure<ShoutoutClip>("The channel has no clips.", NoClips);

        TwitchClip clip = page.Value.Items[random.Next(page.Value.Items.Count)];
        await notifier.SendWidgetEventAsync(
            broadcasterId,
            widget.Id,
            EventType,
            new ShoutoutClipPayload(
                clip.Id,
                clip.Title,
                clip.CreatorName,
                clip.BroadcasterName,
                clip.EmbedUrl,
                clip.Duration
            ),
            ct
        );
        return Result.Success(new ShoutoutClip(clip.Id, clip.Title, clip.CreatorName));
    }

    public async Task<bool> IsAvailableAsync(Guid broadcasterId, CancellationToken ct) =>
        await FindOpenWidgetAsync(broadcasterId, ct) is not null;

    private async Task<WidgetDetail?> FindOpenWidgetAsync(Guid broadcasterId, CancellationToken ct)
    {
        Result<WidgetDetail> widget = await widgets.FindInstalledAsync(
            broadcasterId.ToString(),
            WidgetKey,
            ct
        );
        return widget switch
        {
            { IsSuccess: true, Value: { IsEnabled: true, IsAttached: true } open } => open,
            _ => null,
        };
    }
}
