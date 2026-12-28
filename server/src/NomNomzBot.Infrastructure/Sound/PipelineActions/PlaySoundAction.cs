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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Sound.PipelineActions;

/// <summary>
/// Pipeline action <c>play_sound</c> (spec §4). Resolves a clip by id or name, pushes a <c>PlaySound</c>
/// payload to the overlay audio bus via <see cref="ISoundClipOverlayNotifier"/>. When
/// <c>WaitForFinish</c> is true the action awaits the clip's <c>DurationMs</c> (capped at 60 s) before
/// the next action runs. Unknown or disabled clips return a typed failure; no throw.
/// </summary>
public sealed class PlaySoundAction : ICommandAction
{
    private const int MaxWaitMs = 60_000;

    private readonly ISoundClipService _clips;
    private readonly ISoundClipOverlayNotifier _overlay;
    private readonly IOverlayAudioLane _lane;
    private readonly IChannelRegistry _channels;

    public const string ActionName = "play_sound";

    public string ActionType => ActionName;

    public LocalizedText Category => new("pipeline.category.sound");

    public LocalizedText Description => new("pipeline.play_sound.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "clip",
                PipelineActionFieldKind.SoundClip,
                Required: true,
                Description: new("pipeline.play_sound.clip.help")
            ),
            new(
                "volume",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.play_sound.volume.help")
            ),
            new(
                "wait_for_finish",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.play_sound.wait_for_finish.help")
            ),
            new(
                "synced",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.play_sound.synced.help")
            ),
            new(
                "handle",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.play_sound.handle.help")
            ),
        ];

    public PlaySoundAction(
        ISoundClipService clips,
        ISoundClipOverlayNotifier overlay,
        IOverlayAudioLane lane,
        IChannelRegistry channels
    )
    {
        _clips = clips;
        _overlay = overlay;
        _lane = lane;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? clipRef = action.GetString("clip");
        if (string.IsNullOrWhiteSpace(clipRef))
            return ActionResult.Failure("play_sound requires a 'clip' parameter (id or name).");

        int? volumeOverride = action.GetInt("volume", -1) is int v and >= 0 ? v : null;
        bool waitForFinish =
            string.Equals(
                action.GetString("wait_for_finish"),
                "true",
                StringComparison.OrdinalIgnoreCase
            )
            || action.GetInt("wait_for_finish") == 1;
        string? handle = action.GetString("handle");
        bool synced =
            string.Equals(action.GetString("synced"), "true", StringComparison.OrdinalIgnoreCase)
            || action.GetInt("synced") == 1;

        Result<SoundPlaybackDto> resolveResult = await _clips.ResolveForPlaybackAsync(
            ctx.BroadcasterId,
            clipRef,
            volumeOverride,
            ctx.CancellationToken
        );

        if (!resolveResult.IsSuccess)
            return ActionResult.Failure(resolveResult.ErrorMessage ?? "Sound clip not found.");

        SoundPlaybackDto playback = resolveResult.Value with { Handle = handle, Synced = synced };
        await _overlay.PlaySoundAsync(ctx.BroadcasterId, playback, ctx.CancellationToken);

        // A lane clip starts only after what is queued before it, so wait for the lane, not just the clip.
        int endsInMs = (playback.Handle is null && !playback.Synced) switch
        {
            true => Math.Max(
                playback.DurationMs,
                _lane.ClipRemainingMs(PipelineConfigChannel.Of(_channels, ctx))
            ),
            false => playback.DurationMs,
        };
        int waitMs = Math.Min(endsInMs, MaxWaitMs);
        if (waitForFinish && waitMs > 0)
            await Task.Delay(waitMs, ctx.CancellationToken);

        return ActionResult.Success($"play_sound:{playback.ClipId} volume={playback.Volume}");
    }
}
