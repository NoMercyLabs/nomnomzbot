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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IViewerTextSpamGate" />
public sealed class ViewerTextSpamGate : IViewerTextSpamGate
{
    private readonly IApplicationDbContext _db;
    private readonly ISpamDefenseService _spamDefense;
    private readonly SpamEnforcementExecutor _executor;
    private readonly IOutboundSanctionAccessor? _sanctions;
    private readonly ILogger<ViewerTextSpamGate> _logger;
    private readonly IRaidSilenceGate? _raidSilence;

    public ViewerTextSpamGate(
        IApplicationDbContext db,
        ISpamDefenseService spamDefense,
        SpamEnforcementExecutor executor,
        ILogger<ViewerTextSpamGate> logger,
        IOutboundSanctionAccessor? sanctions = null,
        IRaidSilenceGate? raidSilence = null
    )
    {
        _raidSilence = raidSilence;
        _db = db;
        _spamDefense = spamDefense;
        _executor = executor;
        _logger = logger;
        _sanctions = sanctions;
    }

    public async Task<bool> BlocksAsync(ViewerTextEntry entry, CancellationToken ct = default)
    {
        if (entry.BroadcasterId == Guid.Empty || string.IsNullOrWhiteSpace(entry.Text))
            return false;

        // A stranger the raid defence silenced stays silent on every output until a person releases them.
        if (
            _raidSilence is not null
            && !string.IsNullOrWhiteSpace(entry.PlatformUserId)
            && await _raidSilence.IsSilencedAsync(entry.BroadcasterId, entry.PlatformUserId, ct)
        )
            return true;

        // A failure here must never take down the redemption, cheer or request that carries the text: this
        // runs on the hot path of every entry point, and chat's own spam handler fails open the same way.
        try
        {
            // The channel's spam defense is what authorises the ban, timeout and removal below.
            using IDisposable? sanction = _sanctions?.Begin(
                OutboundSanction.ChannelConfiguration("spam_defense")
            );

            SpeakerRoles roles = await RolesAsync(entry, ct);
            SpamEvaluationResult? result = await _spamDefense.EvaluateAsync(
                new SpamEvaluationRequest(
                    entry.BroadcasterId,
                    entry.Provider,
                    entry.SourceId,
                    entry.PlatformUserId,
                    entry.DisplayName,
                    entry.Text,
                    roles.IsBroadcaster,
                    roles.IsModerator,
                    roles.IsVip,
                    roles.IsSubscriber
                ),
                ct
            );

            if (result is null || result.Decision.IsDryRun)
                return false;
            if (result.Decision.Outcome < SpamOutcome.DeleteAndQueue)
                return false;

            // No chat message exists to remove, so the message id stays empty and only the account is acted on.
            // An anonymous sender (the public song request page) has no account: the text is stopped, no one is banned.
            if (!string.IsNullOrWhiteSpace(entry.PlatformUserId))
                await _executor.ExecuteAsync(
                    entry.BroadcasterId,
                    entry.Provider,
                    string.Empty,
                    entry.PlatformUserId,
                    result.Decision,
                    ct,
                    entry.UserLogin,
                    entry.DisplayName
                );

            _logger.LogInformation(
                "Spam defence stopped viewer text in {Channel}: {Outcome} for {User} — {Reason}",
                entry.BroadcasterId,
                result.Decision.Outcome,
                entry.UserLogin,
                result.Decision.Reason
            );

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Spam defence check of viewer text failed for {Channel}",
                entry.BroadcasterId
            );

            return false;
        }
    }

    private sealed record SpeakerRoles(
        bool IsBroadcaster,
        bool IsModerator,
        bool IsVip,
        bool IsSubscriber
    );

    // The channel's own streamer and moderators are never judged, on any platform they are known on.
    // Text outside chat carries no badges, so VIP and subscriber come from the stored standing.
    private async Task<SpeakerRoles> RolesAsync(ViewerTextEntry entry, CancellationToken ct)
    {
        string provider = entry.Provider.ToLowerInvariant();
        IQueryable<User> speaker = _db.UsersOnPlatform(provider, entry.PlatformUserId);

        bool isModerator = await _db
            .ChannelModerators.AsNoTracking()
            .AnyAsync(
                moderator =>
                    moderator.ChannelId == entry.BroadcasterId
                    && speaker.Any(user => user.Id == moderator.UserId),
                ct
            );

        var standing = await _db
            .ChannelCommunityStandings.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row =>
                row.BroadcasterId == entry.BroadcasterId
                && speaker.Any(user => user.Id == row.UserId)
            )
            .Select(row => new { row.Standing, row.SubTier })
            .FirstOrDefaultAsync(ct);

        return new SpeakerRoles(
            await IsBroadcasterAsync(entry, provider, speaker, ct),
            isModerator,
            IsVip: standing?.Standing == CommunityStanding.Vip,
            IsSubscriber: standing?.Standing == CommunityStanding.Subscriber
                || !string.IsNullOrEmpty(standing?.SubTier)
        );
    }

    private async Task<bool> IsBroadcasterAsync(
        ViewerTextEntry entry,
        string provider,
        IQueryable<User> speaker,
        CancellationToken ct
    )
    {
        if (provider == AuthEnums.Platform.Twitch)
            return await _db
                .Channels.AsNoTracking()
                .AnyAsync(
                    channel =>
                        channel.Id == entry.BroadcasterId
                        && channel.TwitchChannelId == entry.PlatformUserId,
                    ct
                );

        bool isConnectedChannel = await _db
            .PlatformConnections.AsNoTracking()
            .AnyAsync(
                connection =>
                    connection.ChannelId == entry.BroadcasterId
                    && connection.Provider == provider
                    && connection.ExternalChannelId == entry.PlatformUserId,
                ct
            );
        if (isConnectedChannel)
            return true;

        return await _db
            .Channels.AsNoTracking()
            .AnyAsync(
                channel =>
                    channel.Id == entry.BroadcasterId
                    && speaker.Any(user => user.Id == channel.OwnerUserId),
                ct
            );
    }
}
