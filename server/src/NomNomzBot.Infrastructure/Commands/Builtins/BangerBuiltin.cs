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

using System.Globalization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Music;
using ContractPlaylist = NomNomzBot.Application.Contracts.Music.MusicPlaylistDto;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!banger</c> — adds the playing track to the channel's banger playlist (its own choice, or one made on
/// first use when auto-create is on). A track already on the playlist is never added twice.
/// </summary>
public sealed class BangerBuiltin(
    IMusicService music,
    IMusicProviderManageApi playlists,
    IMusicWriteQueue writes,
    IMusicConfigService config,
    IBuiltinResponseComposer composer,
    ILogger<BangerBuiltin> logger,
    TimeProvider? clock = null
) : IBuiltinCommand
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private const string NoPlaylistCode = "NO_PLAYLIST";
    private const string DefaultPlaylistName = "Bangers";

    public string BuiltinKey => "banger";
    public string? FeatureArea => BuiltinFeatureAreas.MusicPlayback;
    public int DefaultCooldownSeconds => 30;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        NowPlaying? nowPlaying = await music.GetNowPlayingAsync(
            context.BroadcasterId.ToString(),
            ct
        );
        if (nowPlaying is null || string.IsNullOrWhiteSpace(nowPlaying.TrackUri))
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Banger.Nothing,
                "Nothing is playing right now.",
                [],
                ct
            );

        Dictionary<string, string> variables = BangerReplyVariables.Build(
            context.TriggeringUserChatName,
            nowPlaying.TrackName ?? nowPlaying.TrackUri,
            nowPlaying.Artist,
            BangerReplyVariables.FallbackPlaylistName
        );

        Result<MusicConfigDto> loaded = await config.GetConfigAsync(
            context.BroadcasterId.ToString(),
            ct
        );
        if (loaded.IsFailure)
            return await FailedAsync(context, "read config", loaded, variables, ct);

        Result<PlaylistTarget> target = await ResolveTargetAsync(
            context,
            nowPlaying,
            loaded.Value,
            ct
        );
        if (target is { IsFailure: true, ErrorCode: NoPlaylistCode })
            return await SaveToLikesAsync(context, nowPlaying, variables, ct);

        if (target.IsFailure)
            return await FailedAsync(context, "resolve playlist", target, variables, ct);

        variables["playlist.name"] =
            target.Value.Name
            ?? await BangerReplyVariables.PlaylistNameAsync(
                playlists,
                context.ConfigBroadcasterId,
                target.Value.Provider,
                target.Value.PlaylistId,
                ct
            );

        Result<bool> present = await playlists.IsTrackInPlaylistAsync(
            context.ConfigBroadcasterId,
            target.Value.Provider,
            target.Value.PlaylistId,
            nowPlaying.TrackUri,
            ct
        );
        if (present.IsFailure)
            return await FailedAsync(context, "read playlist", present, variables, ct);

        if (present.Value)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Banger.AlreadyThere,
                "@{user}, \"{track.name}\" by {track.artist} is already in {playlist.name}.",
                variables,
                ct
            );

        Result<MusicWriteOutcome> added = await writes.SubmitAsync(
            new(
                context.ConfigBroadcasterId,
                target.Value.Provider,
                MusicWriteKind.PlaylistAdd,
                [nowPlaying.TrackUri],
                target.Value.PlaylistId
            ),
            ct
        );
        if (added.IsFailure)
            return await FailedAsync(context, "add track", added, variables, ct);

        return await AddedReplyAsync(context, added.Value, variables, ct);
    }

    private Task<Result<string>> AddedReplyAsync(
        BuiltinCommandContext context,
        MusicWriteOutcome outcome,
        Dictionary<string, string> variables,
        CancellationToken ct
    ) =>
        (outcome == MusicWriteOutcome.Held) switch
        {
            true => ReplyAsync(
                context,
                BuiltinResponseSlots.Banger.Held,
                "@{user}, \"{track.name}\" by {track.artist} will be added to {playlist.name} after the stream.",
                variables,
                ct
            ),
            false => ReplyAsync(
                context,
                BuiltinResponseSlots.Banger.Added,
                "@{user} added \"{track.name}\" by {track.artist} to {playlist.name}.",
                variables,
                ct
            ),
        };

    private async Task<Result<PlaylistTarget>> ResolveTargetAsync(
        BuiltinCommandContext context,
        NowPlaying nowPlaying,
        MusicConfigDto settings,
        CancellationToken ct
    )
    {
        if (settings.BangerTarget is BangerTargets.PerYear or BangerTargets.AllTime)
            return await ResolveRequesterPlaylistAsync(context, nowPlaying, settings, ct);

        string provider = settings.BangerPlaylistProvider ?? nowPlaying.Provider;

        if (!string.IsNullOrEmpty(settings.BangerPlaylistId))
            return Result.Success(new PlaylistTarget(provider, settings.BangerPlaylistId));

        if (!settings.BangerAutoCreate)
            return Result.Failure<PlaylistTarget>("No banger playlist is chosen.", NoPlaylistCode);

        Result<ContractPlaylist> created = await playlists.CreatePlaylistAsync(
            context.ConfigBroadcasterId,
            nowPlaying.Provider,
            new CreateMusicPlaylistDto { Name = DefaultPlaylistName },
            ct
        );
        if (created.IsFailure)
            return Result.Failure<PlaylistTarget>(created.ErrorMessage ?? "Create failed.");

        writes.Charge(nowPlaying.Provider, MusicWriteBudget.YouTubeWriteCostUnits);

        Result<MusicConfigDto> saved = await config.UpdateConfigAsync(
            context.BroadcasterId.ToString(),
            new UpdateMusicConfigDto
            {
                BangerPlaylistId = created.Value.Id,
                BangerPlaylistProvider = nowPlaying.Provider,
            },
            ct
        );
        if (saved.IsFailure)
            return Result.Failure<PlaylistTarget>(saved.ErrorMessage ?? "Save failed.");

        return Result.Success(new PlaylistTarget(nowPlaying.Provider, created.Value.Id));
    }

    private async Task<Result<PlaylistTarget>> ResolveRequesterPlaylistAsync(
        BuiltinCommandContext context,
        NowPlaying nowPlaying,
        MusicConfigDto settings,
        CancellationToken ct
    )
    {
        string year = _clock.GetUtcNow().Year.ToString(CultureInfo.InvariantCulture);
        string name = (settings.BangerTarget == BangerTargets.PerYear) switch
        {
            true => $"{context.TriggeringUserChatName}'s Stream Bangers {year}",
            false => $"{context.TriggeringUserChatName}'s Stream Bangers",
        };

        Result<IReadOnlyList<ContractPlaylist>> listed = await playlists.ListPlaylistsAsync(
            context.ConfigBroadcasterId,
            nowPlaying.Provider,
            ct
        );
        if (listed.IsFailure)
            return Result.Failure<PlaylistTarget>(listed.ErrorMessage ?? "List failed.");

        ContractPlaylist? found = listed.Value.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
        );
        if (found is not null)
            return Result.Success(new PlaylistTarget(nowPlaying.Provider, found.Id, name));

        Result<ContractPlaylist> created = await playlists.CreatePlaylistAsync(
            context.ConfigBroadcasterId,
            nowPlaying.Provider,
            new CreateMusicPlaylistDto { Name = name },
            ct
        );
        if (created.IsFailure)
            return Result.Failure<PlaylistTarget>(created.ErrorMessage ?? "Create failed.");

        writes.Charge(nowPlaying.Provider, MusicWriteBudget.YouTubeWriteCostUnits);

        return Result.Success(new PlaylistTarget(nowPlaying.Provider, created.Value.Id, name));
    }

    private async Task<Result<string>> SaveToLikesAsync(
        BuiltinCommandContext context,
        NowPlaying nowPlaying,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        variables["playlist.name"] =
            nowPlaying.Provider == "spotify" ? "Liked Songs" : "your YouTube likes";

        Result<MusicWriteOutcome> saved = await writes.SubmitAsync(
            new(
                context.ConfigBroadcasterId,
                nowPlaying.Provider,
                MusicWriteKind.Save,
                [nowPlaying.TrackUri!]
            ),
            ct
        );
        if (saved.IsFailure)
            return await FailedAsync(context, "save to likes", saved, variables, ct);

        return await AddedReplyAsync(context, saved.Value, variables, ct);
    }

    private Task<Result<string>> FailedAsync(
        BuiltinCommandContext context,
        string step,
        Result failure,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        logger.LogWarning(
            "!banger could not {Step} for {BroadcasterId}: {Code} {Error}",
            step,
            context.BroadcasterId,
            failure.ErrorCode,
            failure.ErrorMessage
        );
        return ReplyAsync(
            context,
            BuiltinResponseSlots.Banger.Failed,
            "@{user}, {playlist.name} could not be updated with \"{track.name}\" by {track.artist}. Try again in a moment.",
            variables,
            ct
        );
    }

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string fallback,
        Dictionary<string, string> variables,
        CancellationToken ct
    ) =>
        Result.Success(
            await composer.ComposeAsync(
                context,
                BuiltinResponseSlots.Banger.Key,
                slot,
                fallback,
                variables,
                ct
            )
        );

    private sealed record PlaylistTarget(string Provider, string PlaylistId, string? Name = null);
}
