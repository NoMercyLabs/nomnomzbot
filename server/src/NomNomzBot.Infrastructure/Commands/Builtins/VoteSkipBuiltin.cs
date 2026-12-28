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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// !voteskip — every viewer may vote to skip the playing track. Each viewer counts once per song; the
/// vote that reaches <see cref="Threshold"/> skips the track through <see cref="IMusicService.SkipAsync"/>,
/// the same path <see cref="SkipBuiltin"/> uses, and clears the votes.
/// </summary>
public sealed class VoteSkipBuiltin(
    IMusicService music,
    IBuiltinResponseComposer composer,
    VoteSkipTallies tallies
) : IBuiltinCommand
{
    /// <summary>Distinct viewers needed to skip the playing track.</summary>
    public const int Threshold = 3;

    public string BuiltinKey => BuiltinResponseSlots.VoteSkip.Key;
    public string? FeatureArea => BuiltinFeatureAreas.MusicPlayback;
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 0;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string channelId = context.BroadcasterId.ToString();
        NowPlaying? now = await music.GetNowPlayingAsync(channelId, ct);
        if (now is null || string.IsNullOrEmpty(now.TrackName))
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.VoteSkip.NothingPlaying,
                "No song is playing, so there is nothing to vote on.",
                [],
                ct
            );

        VoteSkipTally tally = tallies.For(context.ConfigBroadcasterId);
        string voter =
            $"{context.TriggeringPlatform ?? AuthEnums.Platform.Twitch}:{context.TriggeringUserId}";
        VoteOutcome outcome = tally.Vote(SongKey(now), voter, Threshold);
        return outcome.Result switch
        {
            VoteResult.AlreadyVoted => await ReplyAsync(
                context,
                BuiltinResponseSlots.VoteSkip.AlreadyVoted,
                "@{user} you already voted to skip this song.",
                UserVariables(context),
                ct
            ),
            VoteResult.ThresholdReached => await SkipAsync(context, tally, outcome, ct),
            _ => await ReplyAsync(
                context,
                BuiltinResponseSlots.VoteSkip.Counted,
                "@{user} voted to skip. {votes}/{needed} votes.",
                CountVariables(context, outcome),
                ct
            ),
        };
    }

    private async Task<Result<string>> SkipAsync(
        BuiltinCommandContext context,
        VoteSkipTally tally,
        VoteOutcome outcome,
        CancellationToken ct
    )
    {
        Result skipped = await music.SkipAsync(
            context.BroadcasterId.ToString(),
            context.TriggeringUserId,
            context.TriggeringPlatform,
            ct
        );
        tally.Reset();
        return skipped.IsSuccess switch
        {
            true => await ReplyAsync(
                context,
                BuiltinResponseSlots.VoteSkip.Skipped,
                "{votes} votes reached. Skipping this song.",
                CountVariables(context, outcome),
                ct
            ),
            false => await ReplyAsync(
                context,
                BuiltinResponseSlots.VoteSkip.Failed,
                "The votes are in, but the song could not be skipped.",
                [],
                ct
            ),
        };
    }

    /// <summary>The track's URI when the provider gives one, else name and artist.</summary>
    private static string SongKey(NowPlaying now) =>
        string.IsNullOrEmpty(now.TrackUri) ? $"{now.TrackName}|{now.Artist}" : now.TrackUri;

    private static Dictionary<string, string> UserVariables(BuiltinCommandContext context) =>
        new() { ["user"] = context.TriggeringUserChatName };

    private static Dictionary<string, string> CountVariables(
        BuiltinCommandContext context,
        VoteOutcome outcome
    ) =>
        new()
        {
            ["user"] = context.TriggeringUserChatName,
            ["votes"] = outcome.Votes.ToString(CultureInfo.InvariantCulture),
            ["needed"] = outcome.Needed.ToString(CultureInfo.InvariantCulture),
        };

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string fallback,
        Dictionary<string, string> variables,
        CancellationToken ct
    ) =>
        Result.Success(
            await composer.ComposeAsync(context, BuiltinKey, slot, fallback, variables, ct)
        );
}
