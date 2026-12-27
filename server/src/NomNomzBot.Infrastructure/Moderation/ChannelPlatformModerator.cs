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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Dashboard moderation for a non-Twitch channel. Ban, timeout, unban and delete ride
/// <see cref="IChatProvider"/>, which routes to the channel's own <see cref="IChatPlatform"/> (the same seam the
/// pipeline moderation path uses). The moderator list rides the platform's <see cref="IPlatformModeratorRoster"/>.
/// A platform refusal becomes a PROVIDER_UNAVAILABLE failure; a platform without the feature becomes NOT_SUPPORTED.
/// </summary>
public sealed class ChannelPlatformModerator : IChannelPlatformModerator
{
    private const string RefusedCode = "PROVIDER_UNAVAILABLE";
    private const string NotSupportedCode = "NOT_SUPPORTED";

    private readonly IChatProvider _chat;
    private readonly IReadOnlyDictionary<string, IPlatformModeratorRoster> _rosters;

    private readonly ModerationRefusalNote _refusalNote;

    public ChannelPlatformModerator(
        IChatProvider chat,
        IEnumerable<IPlatformModeratorRoster> rosters,
        ModerationRefusalNote refusalNote
    )
    {
        _refusalNote = refusalNote;
        _chat = chat;
        _rosters = rosters.ToDictionary(r => r.Provider, StringComparer.Ordinal);
    }

    public async Task<Result> TimeoutAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        int durationSeconds,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        bool applied = await _chat.TimeoutUserAsync(
            broadcasterId,
            userId,
            durationSeconds,
            reason,
            cancellationToken
        );
        return applied ? Result.Success() : Refused(provider, "timeout");
    }

    public async Task<Result> BanAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        bool applied = await _chat.BanUserAsync(broadcasterId, userId, reason, cancellationToken);
        return applied ? Result.Success() : Refused(provider, "ban");
    }

    public async Task<Result> UnbanAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        ChatUnbanOutcome outcome = await _chat.UnbanUserAsync(
            broadcasterId,
            userId,
            cancellationToken
        );
        return outcome switch
        {
            ChatUnbanOutcome.Success => Result.Success(),
            ChatUnbanOutcome.NotFound => Result.Failure(
                $"The bot found no ban of its own for this viewer on {DisplayName(provider)}. "
                    + $"Lift a ban made elsewhere in {DisplayName(provider)}'s own tools.",
                "NOT_FOUND"
            ),
            _ => Refused(provider, "unban"),
        };
    }

    public async Task<Result> DeleteMessageAsync(
        Guid broadcasterId,
        string provider,
        string messageId,
        CancellationToken cancellationToken = default
    )
    {
        bool deleted = await _chat.DeleteMessageAsync(broadcasterId, messageId, cancellationToken);
        return deleted ? Result.Success() : Refused(provider, "message delete");
    }

    public async Task<Result<List<ModeratorDto>>> GetModeratorsAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        if (!_rosters.TryGetValue(provider, out IPlatformModeratorRoster? roster))
            return Result.Failure<List<ModeratorDto>>(NoRosterMessage(provider), NotSupportedCode);

        return await roster.GetAsync(broadcasterId, cancellationToken);
    }

    public async Task<Result> AddModeratorAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!_rosters.TryGetValue(provider, out IPlatformModeratorRoster? roster))
            return Result.Failure(NoRosterMessage(provider), NotSupportedCode);

        return await roster.AddAsync(broadcasterId, userId, cancellationToken);
    }

    public async Task<Result> RemoveModeratorAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!_rosters.TryGetValue(provider, out IPlatformModeratorRoster? roster))
            return Result.Failure(NoRosterMessage(provider), NotSupportedCode);

        return await roster.RemoveAsync(broadcasterId, userId, cancellationToken);
    }

    /// <summary>The display name of a platform key, for messages the dashboard shows as they are.</summary>
    public static string DisplayName(string provider) =>
        provider switch
        {
            AuthEnums.Platform.YouTube => "YouTube",
            AuthEnums.Platform.Kick => "Kick",
            AuthEnums.Platform.Twitch => "Twitch",
            _ => provider,
        };

    private Result Refused(string provider, string action) =>
        Result.Failure(
            _refusalNote.Take()
                ?? $"{DisplayName(provider)} did not apply the {action}. "
                    + "The channel may be offline, or its connection needs to be renewed.",
            RefusedCode
        );

    private static string NoRosterMessage(string provider) =>
        $"The bot can't manage moderators on {DisplayName(provider)} yet.";
}
