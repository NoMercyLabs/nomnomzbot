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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelinePersonService"/>
public sealed class PipelinePersonService(
    IApplicationDbContext db,
    IModerationService moderation,
    IModerationListService lists,
    ITwitchModeratorsApi moderators,
    ITwitchUsersApi users,
    IMentionTargetResolver mentionTargets,
    IActingModeratorResolverService actingModerator
) : IPipelinePersonService
{
    public async Task<Result<PipelinePerson>> FindAsync(
        PipelineExecutionContext run,
        string? typed,
        CancellationToken ct = default
    )
    {
        string raw = (typed ?? string.Empty).Trim();
        // A variable nobody filled in stays in the text as written, for example {args.1}.
        if (MentionParser.ParseUserMention(raw).Length == 0 || raw.Contains('{'))
            return Result.Failure<PipelinePerson>(
                "no viewer was named. Type a name after the command, for example @name, or pick a viewer in the step",
                "VALIDATION_FAILED"
            );

        string provider = await PipelineChannelOwner.ProviderAsync(db, run.BroadcasterId, ct);
        // The same number can be somebody else on another platform, so an id never crosses over.
        bool isCaller = raw == run.TriggeredByUserId;
        if (isCaller && run.TriggeredByPlatform is { } origin && origin != provider)
            return Result.Failure<PipelinePerson>(
                $"this viewer is on {ChannelPlatformModerator.DisplayName(origin)}, but this channel is on {ChannelPlatformModerator.DisplayName(provider)}",
                "VALIDATION_FAILED"
            );

        return provider switch
        {
            AuthEnums.Platform.Twitch => await FindOnTwitchAsync(raw, ct),
            _ => await FindKnownAsync(provider, raw, ct),
        };
    }

    public async Task<Result> UnbanAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    )
    {
        // Off Twitch the channel's own connection acts, so the signer is not used there.
        Guid signer = Guid.Empty;
        if (person.Provider == AuthEnums.Platform.Twitch)
        {
            Result<Guid> owner = await PipelineChannelOwner.TwitchSignerAsync(
                actingModerator,
                broadcasterId,
                ct
            );
            if (owner.IsFailure)
                return owner;
            signer = owner.Value;
        }

        string channelId = broadcasterId.ToString();
        Result<ModerationActionResult> lifted = await moderation.UnbanAsync(
            channelId,
            signer,
            person.UserId,
            moderatorId: null,
            cancellationToken: ct,
            platform: person.Provider
        );
        await lists.ForgetBansAsync(channelId, ct);
        return lifted;
    }

    public async Task<Result> SetModeratorAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool on,
        CancellationToken ct = default
    )
    {
        Result allowed = await MayChangeRoleAsync(broadcasterId, person, ct);
        if (allowed.IsFailure)
            return allowed;

        string channelId = broadcasterId.ToString();
        return on switch
        {
            true => await moderation.AddModeratorAsync(channelId, person.UserId, ct),
            false => await moderation.RemoveModeratorAsync(channelId, person.UserId, ct),
        };
    }

    public async Task<Result> SetVipAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool on,
        CancellationToken ct = default
    )
    {
        if (person.Provider != AuthEnums.Platform.Twitch)
            return Result.Failure(
                $"VIP is a Twitch role. {ChannelPlatformModerator.DisplayName(person.Provider)} does not have it",
                "NOT_SUPPORTED"
            );

        Result allowed = await MayChangeRoleAsync(broadcasterId, person, ct);
        if (allowed.IsFailure)
            return allowed;

        return on switch
        {
            true => await moderators.AddVipAsync(broadcasterId, person.UserId, ct),
            false => await moderators.RemoveVipAsync(broadcasterId, person.UserId, ct),
        };
    }

    // A command must never take the bot's moderator role away, and the streamer needs no role.
    private async Task<Result> MayChangeRoleAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct
    )
    {
        Result unprotected = await ProtectedAccounts.EnsureNotProtectedAsync(
            db,
            broadcasterId,
            person.Provider,
            person.UserId,
            "given or stripped of a role by a pipeline step",
            ct
        );
        if (unprotected.IsFailure || person.Provider != AuthEnums.Platform.Twitch)
            return unprotected;

        return await PipelineChannelOwner.TwitchSignerAsync(actingModerator, broadcasterId, ct);
    }

    // Digits are an id, unless typed as @123: then they are a name. Both are checked on Twitch, so a step never
    // acts on an id nobody owns.
    private async Task<Result<PipelinePerson>> FindOnTwitchAsync(string raw, CancellationToken ct)
    {
        Result<IReadOnlyList<TwitchUser>> lookup = raw.All(char.IsAsciiDigit) switch
        {
            true => await users.GetUsersByIdsAsync([raw], ct),
            false => await users.GetUsersByLoginsAsync(
                [await mentionTargets.ResolveLoginAsync(raw, ct)],
                ct
            ),
        };
        if (lookup.IsFailure)
            return Result.Failure<PipelinePerson>(
                $"'{raw}' could not be looked up on Twitch: {lookup.ErrorMessage}",
                lookup.ErrorCode
            );

        TwitchUser? found = lookup.Value.FirstOrDefault();
        return found switch
        {
            null => Unknown(raw, AuthEnums.Platform.Twitch),
            _ => Result.Success(
                new PipelinePerson(found.Id, found.DisplayName, AuthEnums.Platform.Twitch)
                {
                    Login = found.Login,
                }
            ),
        };
    }

    // Kick and YouTube have no lookup by name here, so the viewer must be one the bot has seen.
    private async Task<Result<PipelinePerson>> FindKnownAsync(
        string provider,
        string raw,
        CancellationToken ct
    )
    {
        string name = MentionParser.ParseUserMention(raw);
        string lowered = name.ToLower();
        List<PipelinePerson> found = await db
            .UserIdentities.AsNoTracking()
            .Where(identity =>
                identity.Provider == provider
                && (
                    identity.ProviderUserId == name
                    || identity.ProviderUsername.ToLower() == lowered
                    || (
                        identity.ProviderDisplayName != null
                        && identity.ProviderDisplayName.ToLower() == lowered
                    )
                )
            )
            .Take(2)
            .Select(identity => new PipelinePerson(
                identity.ProviderUserId,
                identity.ProviderDisplayName ?? identity.ProviderUsername,
                identity.Provider
            ))
            .ToListAsync(ct);
        return found.Count switch
        {
            0 => Unknown(raw, provider),
            1 => Result.Success(found[0]),
            _ => Result.Failure<PipelinePerson>(
                $"more than one viewer is called '{raw}'. Use the viewer's id",
                "VALIDATION_FAILED"
            ),
        };
    }

    private static Result<PipelinePerson> Unknown(string raw, string provider) =>
        Result.Failure<PipelinePerson>(
            $"'{raw}' was not found on {ChannelPlatformModerator.DisplayName(provider)}. Check the name",
            "NOT_FOUND"
        );
}
