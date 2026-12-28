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
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Silent broadcaster-operator music actions (music-automation-controls.md §3.1, D1) — the automation
/// counterpart to the chat-flavored <c>song_*</c> actions in this same folder. None post a chat reply;
/// the caller (a Stream Deck key, any other automation client, or a manually-built pipeline) reads
/// success/failure off the returned <see cref="ActionResult"/> only. <see cref="Category"/> is
/// "Music Control" across every action here so the pipeline builder groups them together.
/// </summary>
internal static class MusicControlResult
{
    /// <summary>The typed result of an account action (save, follow, playlist) on an item with no counterpart
    /// on the Spotify account: the item is a YouTube one (music-playback-determinism.md §3, §7 row 29).</summary>
    public const string NotSupportedForEngine = "NotSupportedForEngine";

    /// <summary>True when a Spotify account action would act on a YouTube item. Callers return
    /// <see cref="NotSupportedForEngine"/> before any manage-API call.</summary>
    public static bool IsYouTubeItemOnSpotify(NowPlaying nowPlaying, string provider) =>
        string.Equals(provider, "spotify", StringComparison.OrdinalIgnoreCase)
        && string.Equals(nowPlaying.Provider, "youtube", StringComparison.OrdinalIgnoreCase);

    /// <summary>The provider a Favorite (like or save) writes to: the playing item's own provider, so a
    /// YouTube video is liked on YouTube even while Spotify is the active provider.</summary>
    public static string FavoriteProvider(NowPlaying nowPlaying, string activeProvider) =>
        string.IsNullOrWhiteSpace(nowPlaying.Provider) switch
        {
            true => activeProvider,
            false => nowPlaying.Provider.ToLowerInvariant(),
        };

    public static ActionResult FromMusicResult(Result result, string successOutput) =>
        result.IsSuccess switch
        {
            true => ActionResult.Success(successOutput),
            false => ActionResult.Failure(
                result.ErrorCode ?? result.ErrorMessage ?? "music action failed"
            ),
        };

    /// <summary>Sends a favorite write through the write queue; a sent write publishes the overlay event, a held
    /// one succeeds with <paramref name="heldOutput"/> and publishes nothing until it goes out.</summary>
    public static async Task<ActionResult> FavoriteWriteAsync(
        IMusicWriteQueue writes,
        IEventBus eventBus,
        MusicWriteRequest request,
        NowPlaying nowPlaying,
        string sentOutput,
        string heldOutput,
        CancellationToken ct
    )
    {
        Result<MusicWriteOutcome> outcome = await writes.SubmitAsync(request, ct);
        if (outcome.IsFailure)
            return ActionResult.Failure(
                outcome.ErrorCode ?? outcome.ErrorMessage ?? "music action failed"
            );
        if (outcome.Value == MusicWriteOutcome.Held)
            return ActionResult.Success(heldOutput);

        await PublishTrackSavedChangedAsync(
            eventBus,
            request.BroadcasterId,
            nowPlaying,
            isSaved: request.Kind == MusicWriteKind.Save,
            ct
        );
        return ActionResult.Success(sentOutput);
    }

    /// <summary>Resolves the active provider key, or a typed failure when no provider is connected —
    /// every manage-API action needs this before it can call <see cref="IMusicProviderManageApi"/>.</summary>
    public static async Task<Result<string>> ResolveProviderAsync(
        IMusicService music,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        string? provider = await music.GetActiveProviderKeyAsync(broadcasterId.ToString(), ct);
        return (provider is null) switch
        {
            true => Result.Failure<string>("no active music provider", "CAPABILITY_UNSUPPORTED"),
            false => Result.Success(provider),
        };
    }

    /// <summary>Resolves the current track's provider URI, or a typed failure when nothing is playing —
    /// every "act on the current track" action (save/playlist/follow) needs this.</summary>
    public static async Task<Result<NowPlaying>> ResolveNowPlayingAsync(
        IMusicService music,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        NowPlaying? nowPlaying = await music.GetNowPlayingAsync(broadcasterId.ToString(), ct);
        return (nowPlaying is null) switch
        {
            true => Result.Failure<NowPlaying>(
                "nothing is currently playing",
                "CAPABILITY_UNSUPPORTED"
            ),
            false => Result.Success(nowPlaying),
        };
    }

    /// <summary>Publishes <see cref="TrackSavedChangedEvent"/> right after a successful save/unsave/toggle —
    /// the overlay's heart-like animation reacts to this instead of waiting for the next playback poll.</summary>
    public static Task PublishTrackSavedChangedAsync(
        IEventBus eventBus,
        Guid broadcasterId,
        NowPlaying nowPlaying,
        bool isSaved,
        CancellationToken ct
    ) =>
        eventBus.PublishAsync(
            new TrackSavedChangedEvent
            {
                BroadcasterId = broadcasterId,
                TrackUri = nowPlaying.TrackUri!,
                TrackName = nowPlaying.TrackName,
                Artist = nowPlaying.Artist,
                IsSaved = isSaved,
            },
            ct
        );
}

// ─── Transport ──────────────────────────────────────────────────────────────

public sealed class MusicPlayAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_play";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_play.description");

    public MusicPlayAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result result = await _music.PlayAsync(ctx.BroadcasterId.ToString(), ctx.CancellationToken);
        return MusicControlResult.FromMusicResult(result, "playing");
    }
}

public sealed class MusicPauseAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_pause";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_pause.description");

    public MusicPauseAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result result = await _music.PauseAsync(
            ctx.BroadcasterId.ToString(),
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, "paused");
    }
}

public sealed class MusicPlayPauseAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_play_pause";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_play_pause.description");

    public MusicPlayPauseAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string broadcasterId = ctx.BroadcasterId.ToString();

        // The cached hint (kept warm by the 1s poller — see INowPlayingCache) is all this needs: which
        // command to send next. A full GetNowPlayingAsync call here would be a redundant live provider
        // round trip on every toggle press just to answer a question the cache already answers within a
        // few seconds' staleness. Falls back to the real read only when nothing fresh is cached (e.g. a
        // channel the poller hasn't reached yet).
        bool? isPlaying = await _music.TryGetCachedIsPlayingAsync(
            broadcasterId,
            ctx.CancellationToken
        );
        isPlaying ??= (
            await _music.GetNowPlayingAsync(broadcasterId, ctx.CancellationToken)
        )?.IsPlaying;

        Result result = (isPlaying == true) switch
        {
            true => await _music.PauseAsync(broadcasterId, ctx.CancellationToken),
            false => await _music.PlayAsync(broadcasterId, ctx.CancellationToken),
        };
        return MusicControlResult.FromMusicResult(result, isPlaying == true ? "paused" : "playing");
    }
}

public sealed class MusicNextAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_next";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_next.description");

    public MusicNextAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result result = await _music.SkipAsync(
            ctx.BroadcasterId.ToString(),
            ctx.TriggeredByUserId,
            ctx.TriggeredByPlatform,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, "skipped");
    }
}

public sealed class MusicPreviousAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_previous";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_previous.description");

    public MusicPreviousAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result result = await _music.PreviousAsync(
            ctx.BroadcasterId.ToString(),
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, "went to previous track");
    }
}

/// <summary>
/// Generic "play one track now" primitive (owner ask: a go-live intro song on the starting-soon
/// screen, a raid-start song — the SAME reusable step, not a bespoke action per trigger). Plays
/// <see cref="ActionResult"/>-configured <c>track_uri</c> immediately via
/// <see cref="IMusicService.PlayTrackOnceAsync"/> (pushes onto the provider's own queue then skips to
/// it — never touches the song-request fair queue), first capturing whatever was already playing so
/// <see cref="PlayOnceResumeHandler"/> can put it back exactly where it left off once this track is
/// over.
///
/// Usage example:
///   { "type": "play_track_once", "track_uri": "spotify:track:4uLU6hMCjMI75M1A2tKUQC" }
/// </summary>
public sealed class MusicPlayTrackOnceAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IPlayOnceResumeTracker _resumeTracker;
    private readonly IChannelRegistry? _channels;

    public string ActionType => "play_track_once";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.play_track_once.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "track_uri",
                PipelineActionFieldKind.MusicTrack,
                Required: true,
                Description: new("pipeline.play_track_once.track_uri.help")
            ),
        ];

    public MusicPlayTrackOnceAction(
        IMusicService music,
        IPlayOnceResumeTracker resumeTracker,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _resumeTracker = resumeTracker;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string trackUri = MusicTransferDeviceAction.ResolveStringParam(
            action,
            "track_uri",
            ctx.Variables
        );
        if (string.IsNullOrWhiteSpace(trackUri))
            return ActionResult.Failure(
                "play_track_once requires a non-empty 'track_uri'",
                "VALIDATION_FAILED"
            );

        string broadcasterId = ctx.BroadcasterId.ToString();

        // Capture the ambient context BEFORE interrupting it — the ONLY point this is ever knowable,
        // since PlayTrackOnceAsync below is about to replace it.
        NowPlaying? prior = await _music.GetNowPlayingAsync(broadcasterId, ctx.CancellationToken);
        Guid main = PipelineConfigChannel.Of(_channels, ctx);
        _resumeTracker.Remember(
            main,
            new PlayOnceResumeState(
                trackUri,
                prior?.TrackUri,
                prior?.ProgressMs ?? 0,
                prior?.IsPlaying ?? false
            )
        );

        Result result = await _music.PlayTrackOnceAsync(
            broadcasterId,
            trackUri,
            ctx.CancellationToken
        );
        if (result.IsFailure)
        {
            // Nothing actually started — don't leave a resume armed for an interruption that never
            // happened; the next real state change must not be misread as "this track finished".
            _resumeTracker.TryTake(main, out _);
            return ActionResult.Failure(
                result.ErrorCode ?? result.ErrorMessage ?? "failed to play the track"
            );
        }

        return ActionResult.Success($"playing: {trackUri}");
    }
}

public sealed class MusicSetVolumeAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_set_volume";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_set_volume.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "volume",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.music_set_volume.volume.help")
            ),
        ];

    public MusicSetVolumeAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int volume = ResolveIntParam(action, "volume", ctx.Variables);
        Result result = await _music.SetVolumeAsync(
            ctx.BroadcasterId.ToString(),
            volume,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"volume set to {volume}");
    }

    internal static int ResolveIntParam(
        ActionDefinition action,
        string key,
        Dictionary<string, string> vars
    )
    {
        string? raw = action.GetString(key);
        if (!string.IsNullOrEmpty(raw) && raw.StartsWith('{') && raw.EndsWith('}'))
            vars.TryGetValue(raw[1..^1], out raw);
        return int.TryParse(raw, out int value) ? value : action.GetInt(key);
    }
}

/// <summary>
/// Shared step-volume helper for Up/Down/Mute. A YouTube song has no device, so its level is read from now
/// playing; that also wins while a video plays over a paused Spotify, whose device level is not what is heard.
/// Otherwise the active device's own level counts, and now playing answers when no device is listed.
/// </summary>
internal static class MusicVolumeStep
{
    public static async Task<Result<int>> CurrentVolumeAsync(
        IMusicService music,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        NowPlaying? heard = await music.GetNowPlayingAsync(broadcasterId.ToString(), ct);
        if (heard is { Provider: "youtube" })
            return Result.Success(heard.Volume);

        IReadOnlyList<MusicDeviceDto> devices = await music.GetDevicesAsync(
            broadcasterId.ToString(),
            ct
        );
        MusicDeviceDto? active =
            devices.FirstOrDefault(d => d.IsActive) ?? devices.FirstOrDefault();
        if (active is not null)
            return Result.Success(active.VolumePercent);

        return heard switch
        {
            null => Result.Failure<int>("no active playback device", "CAPABILITY_UNSUPPORTED"),
            _ => Result.Success(heard.Volume),
        };
    }
}

public sealed class MusicVolumeUpAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_volume_up";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_volume_up.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "step",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.music_volume_up.step.help")
            ),
        ];

    public MusicVolumeUpAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int step = MusicSetVolumeAction.ResolveIntParam(action, "step", ctx.Variables) switch
        {
            int s and not 0 => s,
            _ => 10,
        };
        Result<int> current = await MusicVolumeStep.CurrentVolumeAsync(
            _music,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (current.IsFailure)
            return ActionResult.Failure(current.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        int target = Math.Min(100, current.Value + step);
        Result result = await _music.SetVolumeAsync(
            ctx.BroadcasterId.ToString(),
            target,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"volume up to {target}");
    }
}

public sealed class MusicVolumeDownAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_volume_down";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_volume_down.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "step",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.music_volume_down.step.help")
            ),
        ];

    public MusicVolumeDownAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int step = MusicSetVolumeAction.ResolveIntParam(action, "step", ctx.Variables) switch
        {
            int s and not 0 => s,
            _ => 10,
        };
        Result<int> current = await MusicVolumeStep.CurrentVolumeAsync(
            _music,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (current.IsFailure)
            return ActionResult.Failure(current.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        int target = Math.Max(0, current.Value - step);
        Result result = await _music.SetVolumeAsync(
            ctx.BroadcasterId.ToString(),
            target,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"volume down to {target}");
    }
}

/// <summary>
/// Toggles between 0 and the level it was at right before muting, remembered via
/// <see cref="IMuteVolumeMemory"/> (cache-backed, survives across calls but not indefinitely). Falls
/// back to a fixed level (default 50, overridable via the `unmuteVolume` param) only when nothing is
/// remembered — e.g. the very first unmute after a process restart. Revises an earlier decision to
/// always reset to a fixed level "since neither Spotify nor this seam remembers the prior volume" —
/// that constraint no longer holds now that this seam does.
/// </summary>
public sealed class MusicVolumeMuteAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMuteVolumeMemory _muteMemory;
    private readonly IChannelRegistry? _channels;

    public string ActionType => "music_volume_mute";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_volume_mute.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "unmuteVolume",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.music_volume_mute.unmuteVolume.help")
            ),
        ];

    public MusicVolumeMuteAction(
        IMusicService music,
        IMuteVolumeMemory muteMemory,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _muteMemory = muteMemory;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int fallbackVolume = MusicSetVolumeAction.ResolveIntParam(
            action,
            "unmuteVolume",
            ctx.Variables
        ) switch
        {
            int v and not 0 => v,
            _ => 50,
        };
        Result<int> current = await MusicVolumeStep.CurrentVolumeAsync(
            _music,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (current.IsFailure)
            return ActionResult.Failure(current.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        Guid main = PipelineConfigChannel.Of(_channels, ctx);
        int target;
        if (current.Value > 0)
        {
            // Muting now — remember the real level so the next unmute can restore it exactly.
            await _muteMemory.RememberAsync(main, current.Value, ctx.CancellationToken);
            target = 0;
        }
        else
        {
            int? remembered = await _muteMemory.GetAsync(main, ctx.CancellationToken);
            target = remembered ?? fallbackVolume;
        }

        Result result = await _music.SetVolumeAsync(
            ctx.BroadcasterId.ToString(),
            target,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(
            result,
            target == 0 ? "muted" : $"unmuted to {target}"
        );
    }
}

public sealed class MusicSeekAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_seek";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_seek.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "positionSeconds",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.music_seek.positionSeconds.help")
            ),
        ];

    public MusicSeekAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int positionSeconds = MusicSetVolumeAction.ResolveIntParam(
            action,
            "positionSeconds",
            ctx.Variables
        );
        Result result = await _music.SeekAsync(
            ctx.BroadcasterId.ToString(),
            positionSeconds * 1000,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"seeked to {positionSeconds}s");
    }
}

// ─── Shuffle / repeat ───────────────────────────────────────────────────────

public sealed class MusicSetShuffleAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_set_shuffle";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_set_shuffle.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "enabled",
                PipelineActionFieldKind.Boolean,
                Required: true,
                Description: new("pipeline.music_set_shuffle.enabled.help")
            ),
        ];

    public MusicSetShuffleAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        bool enabled = string.Equals(
            MusicTransferDeviceAction.ResolveStringParam(action, "enabled", ctx.Variables),
            "true",
            StringComparison.OrdinalIgnoreCase
        );
        Result result = await _music.SetShuffleAsync(
            ctx.BroadcasterId.ToString(),
            enabled,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"shuffle {(enabled ? "on" : "off")}");
    }
}

public sealed class MusicToggleShuffleAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_toggle_shuffle";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_toggle_shuffle.description");

    public MusicToggleShuffleAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<NowPlaying> nowPlaying = await MusicControlResult.ResolveNowPlayingAsync(
            _music,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (nowPlaying.IsFailure)
            return ActionResult.Failure(nowPlaying.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        bool newState = !nowPlaying.Value.ShuffleEnabled;
        Result result = await _music.SetShuffleAsync(
            ctx.BroadcasterId.ToString(),
            newState,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"shuffle {(newState ? "on" : "off")}");
    }
}

public sealed class MusicSetRepeatAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_set_repeat";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_set_repeat.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "mode",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ["off", "track", "context"],
                Description: new("pipeline.music_set_repeat.mode.help")
            ),
        ];

    public MusicSetRepeatAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string mode = MusicTransferDeviceAction.ResolveStringParam(action, "mode", ctx.Variables);
        if (string.IsNullOrEmpty(mode))
            mode = "off";
        Result result = await _music.SetRepeatAsync(
            ctx.BroadcasterId.ToString(),
            mode,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"repeat mode set to {mode}");
    }
}

public sealed class MusicCycleRepeatAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_cycle_repeat";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_cycle_repeat.description");

    public MusicCycleRepeatAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<NowPlaying> nowPlaying = await MusicControlResult.ResolveNowPlayingAsync(
            _music,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (nowPlaying.IsFailure)
            return ActionResult.Failure(nowPlaying.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        MusicRepeatMode next = nowPlaying.Value.RepeatMode switch
        {
            MusicRepeatMode.Off => MusicRepeatMode.Track,
            MusicRepeatMode.Track => MusicRepeatMode.Context,
            _ => MusicRepeatMode.Off,
        };
        string mode = next.ToString().ToLowerInvariant();
        Result result = await _music.SetRepeatAsync(
            ctx.BroadcasterId.ToString(),
            mode,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"repeat mode set to {mode}");
    }
}

// ─── Device ─────────────────────────────────────────────────────────────────

public sealed class MusicTransferDeviceAction : ICommandAction
{
    private readonly IMusicService _music;

    public string ActionType => "music_transfer_device";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_transfer_device.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "deviceId",
                PipelineActionFieldKind.MusicDevice,
                Required: false,
                Description: new("pipeline.music_transfer_device.deviceId.help")
            ),
        ];

    public MusicTransferDeviceAction(IMusicService music) => _music = music;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string deviceId = ResolveStringParam(action, "deviceId", ctx.Variables);
        if (string.IsNullOrWhiteSpace(deviceId))
            deviceId = await OpenAppDeviceIdAsync(ctx) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(deviceId))
            return ActionResult.Failure(
                "No Spotify app is open. Open Spotify on your computer or phone, then try again.",
                "NO_ACTIVE_DEVICE"
            );

        Result result = await _music.TransferPlaybackAsync(
            ctx.BroadcasterId.ToString(),
            deviceId,
            true,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"transferred to device {deviceId}");
    }

    // No device chosen (a Stream Deck key left on its default): the open desktop app, else any open app.
    private async Task<string?> OpenAppDeviceIdAsync(PipelineExecutionContext ctx)
    {
        IReadOnlyList<MusicDeviceDto> devices = await _music.GetDevicesAsync(
            ctx.BroadcasterId.ToString(),
            ctx.CancellationToken
        );
        MusicDeviceDto? pick =
            devices.FirstOrDefault(d =>
                string.Equals(d.Type, "Computer", StringComparison.OrdinalIgnoreCase)
            ) ?? devices.FirstOrDefault();
        return pick?.Id;
    }

    internal static string ResolveStringParam(
        ActionDefinition action,
        string key,
        Dictionary<string, string> vars
    )
    {
        string value = action.GetString(key) ?? string.Empty;
        if (value.StartsWith('{') && value.EndsWith('}'))
            return vars.GetValueOrDefault(value[1..^1], string.Empty);
        return value;
    }
}

// ─── Library / saved tracks ─────────────────────────────────────────────────

public sealed class MusicSaveTrackAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicWriteQueue _writes;
    private readonly IEventBus _eventBus;

    public string ActionType => "music_save_track";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_save_track.description");

    private readonly IChannelRegistry? _channels;

    public MusicSaveTrackAction(
        IMusicService music,
        IMusicWriteQueue writes,
        IEventBus eventBus,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _writes = writes;
        _eventBus = eventBus;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        (Result<string> provider, Result<NowPlaying> nowPlaying) = await ResolveAsync(_music, ctx);
        if (provider.IsFailure)
            return ActionResult.Failure(provider.ErrorCode ?? "CAPABILITY_UNSUPPORTED");
        if (nowPlaying.IsFailure || nowPlaying.Value.TrackUri is null)
            return ActionResult.Failure("CAPABILITY_UNSUPPORTED");

        return await MusicControlResult.FavoriteWriteAsync(
            _writes,
            _eventBus,
            new(
                PipelineConfigChannel.Of(_channels, ctx),
                MusicControlResult.FavoriteProvider(nowPlaying.Value, provider.Value),
                MusicWriteKind.Save,
                [nowPlaying.Value.TrackUri]
            ),
            nowPlaying.Value,
            "track saved",
            "track saved after the stream",
            ctx.CancellationToken
        );
    }

    internal static async Task<(Result<string>, Result<NowPlaying>)> ResolveAsync(
        IMusicService music,
        PipelineExecutionContext ctx
    ) =>
        (
            await MusicControlResult.ResolveProviderAsync(
                music,
                ctx.BroadcasterId,
                ctx.CancellationToken
            ),
            await MusicControlResult.ResolveNowPlayingAsync(
                music,
                ctx.BroadcasterId,
                ctx.CancellationToken
            )
        );
}

public sealed class MusicUnsaveTrackAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicWriteQueue _writes;
    private readonly IEventBus _eventBus;

    public string ActionType => "music_unsave_track";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_unsave_track.description");

    private readonly IChannelRegistry? _channels;

    public MusicUnsaveTrackAction(
        IMusicService music,
        IMusicWriteQueue writes,
        IEventBus eventBus,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _writes = writes;
        _eventBus = eventBus;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        (Result<string> provider, Result<NowPlaying> nowPlaying) =
            await MusicSaveTrackAction.ResolveAsync(_music, ctx);
        if (provider.IsFailure)
            return ActionResult.Failure(provider.ErrorCode ?? "CAPABILITY_UNSUPPORTED");
        if (nowPlaying.IsFailure || nowPlaying.Value.TrackUri is null)
            return ActionResult.Failure("CAPABILITY_UNSUPPORTED");

        return await MusicControlResult.FavoriteWriteAsync(
            _writes,
            _eventBus,
            new(
                PipelineConfigChannel.Of(_channels, ctx),
                MusicControlResult.FavoriteProvider(nowPlaying.Value, provider.Value),
                MusicWriteKind.Unsave,
                [nowPlaying.Value.TrackUri]
            ),
            nowPlaying.Value,
            "track removed from saved",
            "track removed from saved after the stream",
            ctx.CancellationToken
        );
    }
}

public sealed class MusicToggleSavedAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicProviderManageApi _manageApi;
    private readonly IMusicWriteQueue _writes;
    private readonly IEventBus _eventBus;

    public string ActionType => "music_toggle_saved";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_toggle_saved.description");

    public MusicToggleSavedAction(
        IMusicService music,
        IMusicProviderManageApi manageApi,
        IMusicWriteQueue writes,
        IEventBus eventBus,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _manageApi = manageApi;
        _writes = writes;
        _eventBus = eventBus;
        _channels = channels;
    }

    private readonly IChannelRegistry? _channels;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        (Result<string> provider, Result<NowPlaying> nowPlaying) =
            await MusicSaveTrackAction.ResolveAsync(_music, ctx);
        if (provider.IsFailure)
            return ActionResult.Failure(provider.ErrorCode ?? "CAPABILITY_UNSUPPORTED");
        if (nowPlaying.IsFailure || nowPlaying.Value.TrackUri is null)
            return ActionResult.Failure("CAPABILITY_UNSUPPORTED");

        string trackUri = nowPlaying.Value.TrackUri;
        string favoriteProvider = MusicControlResult.FavoriteProvider(
            nowPlaying.Value,
            provider.Value
        );
        Guid main = PipelineConfigChannel.Of(_channels, ctx);
        Result<IReadOnlyList<bool>> savedCheck = await _manageApi.AreTracksSavedAsync(
            main,
            favoriteProvider,
            [trackUri],
            ctx.CancellationToken
        );
        if (savedCheck.IsFailure)
            return ActionResult.Failure(savedCheck.ErrorCode ?? "CAPABILITY_UNSUPPORTED");

        bool wasSaved = savedCheck.Value.Count > 0 && savedCheck.Value[0];
        return await MusicControlResult.FavoriteWriteAsync(
            _writes,
            _eventBus,
            new(
                main,
                favoriteProvider,
                wasSaved ? MusicWriteKind.Unsave : MusicWriteKind.Save,
                [trackUri]
            ),
            nowPlaying.Value,
            wasSaved ? "track removed from saved" : "track saved",
            wasSaved ? "track removed from saved after the stream" : "track saved after the stream",
            ctx.CancellationToken
        );
    }
}

// ─── Playlists ──────────────────────────────────────────────────────────────

public sealed class MusicAddToPlaylistAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicWriteQueue _writes;

    public string ActionType => "music_add_to_playlist";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_add_to_playlist.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "playlistId",
                PipelineActionFieldKind.MusicPlaylist,
                Required: true,
                Description: new("pipeline.music_add_to_playlist.playlistId.help")
            ),
            PlaylistProviderChoice.Field(),
        ];

    private readonly IChannelRegistry? _channels;

    public MusicAddToPlaylistAction(
        IMusicService music,
        IMusicWriteQueue writes,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _writes = writes;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string playlistId = MusicTransferDeviceAction.ResolveStringParam(
            action,
            "playlistId",
            ctx.Variables
        );
        if (string.IsNullOrWhiteSpace(playlistId))
            return ActionResult.Failure("music_add_to_playlist requires a non-empty 'playlistId'");

        Result<PlaylistTarget> target = await PlaylistProviderChoice.ResolveCurrentTrackAsync(
            _music,
            ctx.BroadcasterId,
            action.GetString("provider"),
            ctx.CancellationToken
        );
        if (target.IsFailure)
            return ActionResult.Failure(target.ErrorMessage!);

        Result<MusicWriteOutcome> result = await _writes.SubmitAsync(
            new(
                PipelineConfigChannel.Of(_channels, ctx),
                target.Value.Provider,
                MusicWriteKind.PlaylistAdd,
                [target.Value.TrackUri],
                playlistId
            ),
            ctx.CancellationToken
        );
        if (result.IsFailure)
            return ActionResult.Failure(
                result.ErrorCode ?? result.ErrorMessage ?? "music action failed"
            );
        return ActionResult.Success(
            (result.Value == MusicWriteOutcome.Held) switch
            {
                true => $"added to playlist {playlistId} after the stream",
                false => $"added to playlist {playlistId}",
            }
        );
    }
}

public sealed class MusicRemoveFromPlaylistAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicProviderManageApi _manageApi;

    public string ActionType => "music_remove_from_playlist";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_remove_from_playlist.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "playlistId",
                PipelineActionFieldKind.MusicPlaylist,
                Required: true,
                Description: new("pipeline.music_remove_from_playlist.playlistId.help")
            ),
            PlaylistProviderChoice.Field(),
        ];

    private readonly IChannelRegistry? _channels;

    public MusicRemoveFromPlaylistAction(
        IMusicService music,
        IMusicProviderManageApi manageApi,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _manageApi = manageApi;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string playlistId = MusicTransferDeviceAction.ResolveStringParam(
            action,
            "playlistId",
            ctx.Variables
        );
        if (string.IsNullOrWhiteSpace(playlistId))
            return ActionResult.Failure(
                "music_remove_from_playlist requires a non-empty 'playlistId'"
            );

        Result<PlaylistTarget> target = await PlaylistProviderChoice.ResolveCurrentTrackAsync(
            _music,
            ctx.BroadcasterId,
            action.GetString("provider"),
            ctx.CancellationToken
        );
        if (target.IsFailure)
            return ActionResult.Failure(target.ErrorMessage!);

        Result result = await _manageApi.RemovePlaylistTracksAsync(
            PipelineConfigChannel.Of(_channels, ctx),
            target.Value.Provider,
            playlistId,
            [target.Value.TrackUri],
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, $"removed from playlist {playlistId}");
    }
}

// ─── Follow ─────────────────────────────────────────────────────────────────

public sealed class MusicFollowArtistAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicProviderManageApi _manageApi;

    public string ActionType => "music_follow_artist";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_follow_artist.description");

    private readonly IChannelRegistry? _channels;

    public MusicFollowArtistAction(
        IMusicService music,
        IMusicProviderManageApi manageApi,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _manageApi = manageApi;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        (Result<string> provider, Result<NowPlaying> nowPlaying) =
            await MusicSaveTrackAction.ResolveAsync(_music, ctx);
        if (provider.IsFailure)
            return ActionResult.Failure(provider.ErrorCode ?? "CAPABILITY_UNSUPPORTED");
        if (nowPlaying.IsFailure || nowPlaying.Value.ArtistId is null)
            return ActionResult.Failure("CAPABILITY_UNSUPPORTED");
        if (MusicControlResult.IsYouTubeItemOnSpotify(nowPlaying.Value, provider.Value))
            return ActionResult.Failure(MusicControlResult.NotSupportedForEngine);

        Result result = await _manageApi.FollowAsync(
            PipelineConfigChannel.Of(_channels, ctx),
            provider.Value,
            MusicFollowTarget.Artist,
            nowPlaying.Value.ArtistId,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, "artist followed");
    }
}

public sealed class MusicUnfollowArtistAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IMusicProviderManageApi _manageApi;

    public string ActionType => "music_unfollow_artist";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_unfollow_artist.description");

    private readonly IChannelRegistry? _channels;

    public MusicUnfollowArtistAction(
        IMusicService music,
        IMusicProviderManageApi manageApi,
        IChannelRegistry? channels = null
    )
    {
        _music = music;
        _manageApi = manageApi;
        _channels = channels;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        (Result<string> provider, Result<NowPlaying> nowPlaying) =
            await MusicSaveTrackAction.ResolveAsync(_music, ctx);
        if (provider.IsFailure)
            return ActionResult.Failure(provider.ErrorCode ?? "CAPABILITY_UNSUPPORTED");
        if (nowPlaying.IsFailure || nowPlaying.Value.ArtistId is null)
            return ActionResult.Failure("CAPABILITY_UNSUPPORTED");
        if (MusicControlResult.IsYouTubeItemOnSpotify(nowPlaying.Value, provider.Value))
            return ActionResult.Failure(MusicControlResult.NotSupportedForEngine);

        Result result = await _manageApi.UnfollowAsync(
            PipelineConfigChannel.Of(_channels, ctx),
            provider.Value,
            MusicFollowTarget.Artist,
            nowPlaying.Value.ArtistId,
            ctx.CancellationToken
        );
        return MusicControlResult.FromMusicResult(result, "artist unfollowed");
    }
}
