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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The Twitch identity an automated moderation action is signed with, and the raw Twitch broadcaster id
/// every Helix "as operator" call needs alongside it.
/// </summary>
/// <param name="OperatorUserId">
/// The tenant user whose own Twitch token signs the Helix call — the channel owner when the channel is
/// onboarded, otherwise a signed-in moderator who is live on the channel.
/// </param>
/// <param name="BroadcasterTwitchId">The channel's raw Twitch id, never a tenant Guid.</param>
public sealed record ActingModerator(Guid OperatorUserId, string BroadcasterTwitchId);

/// <summary>
/// Picks who an automated moderation action (spam defense, the account-age gate, the heat-threshold
/// auto-timeout, AutoMod, violation escalation) is signed as, so none of them has to resolve a Twitch
/// identity on its own and none of them silently does nothing when the obvious identity is missing.
///
/// <para><b>Standing instruction (Stoney, 2026-11-05):</b> "I want this bot to help me moderate all my
/// channels. If they are not onboarded then everything acts in my name as moderator." A channel that
/// never completed onboarding has no owner token on file, so every automated action that resolved
/// <c>Channel.OwnerUserId</c> and called Helix with it failed every single time — confirmed live against
/// <c>cheesethekenku</c> in the dev DB, where follower-bot spam went un-actioned. The fallback below is
/// the fix: when there is no owner token, act as whichever signed-in moderator is actually live on the
/// channel's chat right now (<see cref="IModeratorChatReaders"/> already tracks exactly that, for the
/// dashboard's own "moderate a channel the bot never joined" feature).</para>
///
/// <para><b>Opt-in (Stoney, 2026-11-18):</b> "EVERYTHING IS OPT-IN". An automatic action with nobody asking
/// signs as a reading moderator only when that moderator turned it on for the channel themself
/// (<c>ChannelMembership.RemovesSpamInOwnName</c>; Stoney, 2026-11-19: "Your own yes is enough") or once for
/// every channel they moderate (<c>User.RemovesSpamInOwnNameEverywhere</c>; Stoney, 2026-11-28), or when the
/// streamer's yes is on record for that moderator (<c>ModeratorMassBanOptIn</c>); otherwise it fails with
/// <c>NOT_OPTED_IN</c>.</para>
/// </summary>
public interface IActingModeratorResolverService
{
    /// <summary>
    /// Resolves the identity to sign an automated action against <paramref name="broadcasterId"/> as.
    /// Never returns <see cref="Guid.Empty"/> on success, and never claims an identity nothing backs —
    /// a channel that is not signed up and has no moderator to sign fails clearly instead.
    /// </summary>
    Task<Result<ActingModerator>> ResolveAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// The channel's own identity only: the owner, when the channel is signed up (onboarded). Never a moderator:
    /// a moderator's "remove spam in my name" covers spam removal and its undo, so an action that is not spam
    /// removal (a pipeline ban, timeout or warn) fails with <c>CHANNEL_NOT_SIGNED_UP</c> on a channel that is not
    /// signed up, whatever the owner's token can do (Arc, 2026-12-20).
    /// </summary>
    Task<Result<ActingModerator>> ResolveOwnerAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// On whose authority an action with nobody asking may run here right now. It says how far that action may
    /// go; <see cref="ResolveAsync"/> says who signs it.
    /// </summary>
    Task<AutomaticRemovalAuthority> AuthorityAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}

/// <summary>Whose yes an automatic moderation action rests on.</summary>
public enum AutomaticRemovalAuthority
{
    /// <summary>Not signed up and no yes on record: nothing is removed.</summary>
    Nobody = 0,

    /// <summary>The channel is signed up: its own settings and rules decide.</summary>
    Channel,

    /// <summary>A moderator's "remove spam in my name": spam the bot is sure of, nothing else.</summary>
    ModeratorSpamYes,

    /// <summary>
    /// The streamer's yes, recorded by a moderator: sure spam, plus the channel's automod rules and heat limit.
    /// </summary>
    StreamerYes,
}

/// <inheritdoc cref="IActingModeratorResolverService" />
public sealed class ActingModeratorResolverService(
    IApplicationDbContext db,
    IModeratorChatReaders moderatorChatReaders,
    ICurrentUserService? currentUser = null
) : IActingModeratorResolverService
{
    public async Task<Result<ActingModerator>> ResolveOwnerAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        ChannelActingIdentity? channel = await ChannelAsync(broadcasterId, ct);
        if (channel is not { TwitchChannelId: { Length: > 0 } twitchChannelId })
            return NoTwitchIdentity();

        return OwnerSigns(channel) switch
        {
            true => Result.Success(new ActingModerator(channel.OwnerUserId, twitchChannelId)),
            false => Result.Failure<ActingModerator>(
                "This channel is not signed up, so the bot takes no action in the channel's name there.",
                "CHANNEL_NOT_SIGNED_UP"
            ),
        };
    }

    public async Task<Result<ActingModerator>> ResolveAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        ChannelActingIdentity? channel = await ChannelAsync(broadcasterId, ct);
        if (channel is not { TwitchChannelId: { Length: > 0 } twitchChannelId })
            return NoTwitchIdentity();

        // Signed up: the owner's own token signs. This is the channel's own automation, not a moderator's
        // personal action, so no dashboard user needs to be in the loop.
        if (OwnerSigns(channel))
            return Result.Success(new ActingModerator(channel.OwnerUserId, twitchChannelId));

        // Not signed up: the owner never signs. The signed-in moderator who is asking acts as themself, on their
        // own Twitch access — the floor for every channel they moderate.
        if (await SignedInModeratorAsync(broadcasterId, ct) is { } asking)
            return Result.Success(new ActingModerator(asking, twitchChannelId));

        // Otherwise act as a moderator who is reading this channel's chat right now, on their own token, but
        // only when a yes is on record for that moderator (Stoney, 2026-11-18: "EVERYTHING IS OPT-IN"): their
        // own, or the streamer's. With no yes, nobody's name signs an automatic action.
        RecordedYes yes = await RecordedYesAsync(broadcasterId, twitchChannelId, ct);
        if (!yes.SomeoneReads)
            return Result.Failure<ActingModerator>(
                "This channel is not onboarded and no signed-in moderator is currently reading its "
                    + "chat, so there is no identity to moderate as.",
                "NO_ACTING_IDENTITY"
            );

        return yes.ModeratorUserId switch
        {
            { } moderatorUserId => Result.Success(
                new ActingModerator(moderatorUserId, twitchChannelId)
            ),
            _ => Result.Failure<ActingModerator>(
                "This channel is not onboarded and none of its signed-in moderators has turned on spam "
                    + "removal in their own name, so the bot takes no automatic action there.",
                "NOT_OPTED_IN"
            ),
        };
    }

    public async Task<AutomaticRemovalAuthority> AuthorityAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        ChannelActingIdentity? channel = await ChannelAsync(broadcasterId, ct);
        if (channel is { IsOnboarded: true })
            return AutomaticRemovalAuthority.Channel;
        if (channel is not { TwitchChannelId: { Length: > 0 } twitchChannelId })
            return AutomaticRemovalAuthority.Nobody;

        RecordedYes yes = await RecordedYesAsync(broadcasterId, twitchChannelId, ct);
        return yes switch
        {
            { ModeratorUserId: null } => AutomaticRemovalAuthority.Nobody,
            { FromStreamer: true } => AutomaticRemovalAuthority.StreamerYes,
            _ => AutomaticRemovalAuthority.ModeratorSpamYes,
        };
    }

    private async Task<RecordedYes> RecordedYesAsync(
        Guid broadcasterId,
        string twitchChannelId,
        CancellationToken ct
    )
    {
        List<Guid> reading =
        [
            .. moderatorChatReaders
                .Snapshot()
                .Where(status =>
                    status is { State: ModeratorChatReaderState.Reading, ModeratorUserId: not null }
                    && string.Equals(
                        status.TwitchBroadcasterId,
                        twitchChannelId,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Select(status => status.ModeratorUserId!.Value),
        ];
        if (reading.Count == 0)
            return new RecordedYes(SomeoneReads: false, ModeratorUserId: null, FromStreamer: false);

        // One reader holds a channel, so the yes may be another moderator's: whoever Twitch lists there counts.
        List<Guid> moderators =
        [
            .. reading.Union(moderatorChatReaders.ModeratorsOf(twitchChannelId)),
        ];

        Guid? own =
            await OwnYesAsync(broadcasterId, moderators, ct)
            ?? await AccountWideYesAsync(moderators, ct);
        if (own is not null)
            return new RecordedYes(SomeoneReads: true, own, FromStreamer: false);

        Guid? streamers = await StreamerYesAsync(twitchChannelId, moderators, ct);
        return new RecordedYes(SomeoneReads: true, streamers, FromStreamer: streamers is not null);
    }

    private Task<ChannelActingIdentity?> ChannelAsync(Guid broadcasterId, CancellationToken ct) =>
        db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => new ChannelActingIdentity(c.OwnerUserId, c.IsOnboarded, c.TwitchChannelId))
            .FirstOrDefaultAsync(ct);

    private static Result<ActingModerator> NoTwitchIdentity() =>
        Result.Failure<ActingModerator>(
            "This channel has no Twitch broadcaster id on file, so there is no identity to moderate as.",
            "NO_ACTING_IDENTITY"
        );

    // Only a signed-up channel signs as its owner. A streamer who never turned the bot on is never signed for,
    // whatever their token can do (Arc, 2026-12-20).
    private static bool OwnerSigns(ChannelActingIdentity channel) =>
        channel is { IsOnboarded: true } && channel.OwnerUserId != Guid.Empty;

    // A moderator who turned on "remove spam in my name" for this channel (Stoney, 2026-11-19).
    // IgnoreQueryFilters: the membership belongs to the channel being moderated, not the request's tenant.
    private Task<Guid?> OwnYesAsync(
        Guid broadcasterId,
        List<Guid> moderators,
        CancellationToken ct
    ) =>
        db
            .ChannelMemberships.IgnoreQueryFilters()
            .Where(m =>
                m.BroadcasterId == broadcasterId
                && m.DeletedAt == null
                && m.RemovesSpamInOwnName
                && moderators.Contains(m.UserId)
            )
            .Select(m => (Guid?)m.UserId)
            .FirstOrDefaultAsync(ct);

    // A moderator who said yes for every channel they moderate (Stoney, 2026-11-28). Reading the chat, or being
    // on their Twitch list, is the proof of their role here, so a channel they were only just given is covered.
    private Task<Guid?> AccountWideYesAsync(List<Guid> moderators, CancellationToken ct) =>
        db
            .Users.Where(u => u.RemovesSpamInOwnNameEverywhere && moderators.Contains(u.Id))
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

    // A moderator who recorded the streamer's yes for their mass bans; that yes covers spam too.
    private Task<Guid?> StreamerYesAsync(
        string twitchChannelId,
        List<Guid> moderators,
        CancellationToken ct
    ) =>
        db
            .ModeratorMassBanOptIns.Where(o =>
                o.BroadcasterTwitchId == twitchChannelId && moderators.Contains(o.OperatorUserId)
            )
            .Select(o => (Guid?)o.OperatorUserId)
            .FirstOrDefaultAsync(ct);

    // The request's own user, when they hold a management role on the channel (every ManagementRole is at least
    // Moderator, and the column is a string in the database, so there is no rank comparison to make here). An impersonated request never
    // signs as its subject: a support session may not act on Twitch in someone else's name.
    private async Task<Guid?> SignedInModeratorAsync(Guid broadcasterId, CancellationToken ct)
    {
        if (
            currentUser is not { IsAuthenticated: true, Impersonation: null }
            || !Guid.TryParse(currentUser.UserId, out Guid userId)
        )
            return null;

        // IgnoreQueryFilters: the membership belongs to the channel being moderated, not the request's tenant.
        bool holdsRole = await db
            .ChannelMemberships.IgnoreQueryFilters()
            .AnyAsync(
                m => m.BroadcasterId == broadcasterId && m.UserId == userId && m.DeletedAt == null,
                ct
            );
        return holdsRole ? userId : null;
    }

    private sealed record RecordedYes(bool SomeoneReads, Guid? ModeratorUserId, bool FromStreamer);

    private sealed record ChannelActingIdentity(
        Guid OwnerUserId,
        bool IsOnboarded,
        string? TwitchChannelId
    );
}
