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
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Application.Raids;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.ViewerData;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>
/// Assembles <see cref="ViewerProfileSummaryDto"/> by folding the tables/services each group already owns
/// (owner punch list 2026-09-08 §3) — never a second copy of another service's logic. Reads only; every
/// mutating action (setting a TTS voice, granting a permit, editing a shoutout line, …) keeps its own
/// existing endpoint on its own controller.
/// </summary>
public sealed class ViewerProfileService(
    IApplicationDbContext db,
    IViewerAnalyticsService analytics,
    IPermitService permits,
    IQuoteService quotes,
    ITtsConfigService tts,
    IFollowStateService follows,
    ISpamDefenseService spam,
    IRaidHistoryReader raidHistory,
    ITwitchUsersApi twitchUsers
) : IViewerProfileService
{
    private const int RecentQuotesPageSize = 10;

    public async Task<Result<ViewerProfileSummaryDto>> GetProfileAsync(
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct = default
    )
    {
        await ReadTwitchProfileIfMissingAsync(userId, ct);

        User? user = await db
            .Users.Include(u => u.Pronoun)
            .Include(u => u.AltPronoun)
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Errors.NotFound<ViewerProfileSummaryDto>("User", userId.ToString());

        ViewerIdentityDto identity = await BuildIdentityAsync(broadcasterId, user, ct);

        UserModerationHistory? modHistory = await db.UserModerationHistories.FirstOrDefaultAsync(
            h => h.BroadcasterId == broadcasterId && h.SubjectUserId == userId,
            ct
        );
        UserModerationHistorySummaryDto? historySummary = (modHistory is null) switch
        {
            true => null,
            false => new(
                modHistory.TimeoutCount,
                modHistory.BanCount,
                modHistory.WarningCount,
                modHistory.MessagesDeletedCount,
                modHistory.FirstSeenAt,
                modHistory.LastActionAt,
                modHistory.LastActionType
            ),
        };

        UserTrustScore? trustScore = await db.UserTrustScores.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId && s.SubjectUserId == userId,
            ct
        );
        UserTrustSummaryDto? trust = (trustScore is null) switch
        {
            true => null,
            false => new(trustScore.TrustScore, trustScore.HeatScore, trustScore.ComputedAt),
        };

        Result<ViewerProfileDto> activityResult = await analytics.GetProfileAsync(
            broadcasterId,
            userId,
            ct
        );
        Result<WatchStreakDto> streakResult = await analytics.GetStreakAsync(
            broadcasterId,
            userId,
            ct
        );

        ViewerEconomyDto economy = await BuildEconomyAsync(broadcasterId, userId, ct);
        ViewerPermitsDto viewerPermits = await BuildPermitsAsync(broadcasterId, userId, ct);
        ViewerOverridesDto overrides = await BuildOverridesAsync(broadcasterId, user, ct);
        ViewerCommandUsageDto commandUsage = await BuildCommandUsageAsync(
            broadcasterId,
            userId,
            ct
        );

        ViewerRaidsDto raids = await BuildRaidsAsync(broadcasterId, user, ct);

        Dictionary<string, string> savedData = await StreamerViewerData.OfViewerAsync(
            db,
            broadcasterId,
            userId,
            keys: null,
            ct
        );
        List<ViewerDatumDto> freeFormData =
        [
            .. savedData.Select(saved => new ViewerDatumDto(saved.Key, saved.Value)),
        ];

        Result<PagedList<QuoteDto>> quotesResult = await quotes.ListByUserAsync(
            broadcasterId,
            userId,
            new PaginationParams(1, RecentQuotesPageSize),
            ct
        );
        IReadOnlyList<QuoteDto> recentQuotes = quotesResult.IsSuccess switch
        {
            true => quotesResult.Value.Items,
            false => [],
        };
        int totalQuoteCount = quotesResult.IsSuccess ? quotesResult.Value.TotalCount : 0;

        return Result.Success(
            new ViewerProfileSummaryDto(
                identity,
                historySummary,
                trust,
                activityResult.IsSuccess switch
                {
                    true => activityResult.Value with
                    {
                        TotalBitsCheered = await SumCheeredBitsAsync(broadcasterId, user, ct),
                    },
                    false => null,
                },
                streakResult.IsSuccess ? streakResult.Value : null,
                economy,
                viewerPermits,
                overrides,
                commandUsage,
                raids,
                freeFormData,
                recentQuotes,
                totalQuoteCount
            )
        );
    }

    // A chatter's row is bare until the background worker reaches it (every 2 minutes). A moderator who opens a
    // brand-new account must see its age at once, so a row with no account date is read from Twitch now. Any
    // failure leaves the row as it was: the profile still answers.
    private async Task ReadTwitchProfileIfMissingAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            User? row = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (row is not { AccountCreatedAt: null, TwitchUserId: { Length: > 0 } twitchUserId })
                return;

            Result<IReadOnlyList<TwitchUser>> lookup = await twitchUsers.GetUsersByIdsAsync(
                [twitchUserId],
                ct
            );
            TwitchUser? found = lookup.IsSuccess ? lookup.Value.FirstOrDefault() : null;
            if (found is null)
                return;

            UserProfileHydrationService.ApplyProfile(row, found);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The stored profile is shown as it is.
        }
    }

    private async Task<ViewerIdentityDto> BuildIdentityAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        List<LinkedIdentityDto> linked = await db
            .UserIdentities.Where(i => i.UserId == user.Id)
            .OrderByDescending(i => i.IsPrimary)
            .Select(i => new LinkedIdentityDto(
                i.Provider,
                i.ProviderUsername,
                i.ProviderDisplayName,
                i.ProviderAvatarUrl,
                i.IsPrimary,
                i.LinkedAt,
                i.LastLoginAt
            ))
            .ToListAsync(ct);

        ChannelCommunityStanding? standing = await db.ChannelCommunityStandings.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId && s.UserId == user.Id,
            ct
        );

        ChannelMembership? membership = await db.ChannelMemberships.FirstOrDefaultAsync(
            m => m.BroadcasterId == broadcasterId && m.UserId == user.Id,
            ct
        );

        return new ViewerIdentityDto(
            user.Id,
            user.TwitchUserId,
            user.Username,
            user.DisplayName,
            user.ProfileImageUrl,
            user.Pronoun?.Name,
            user.AltPronoun?.Name,
            linked,
            standing?.Standing.ToString() ?? "everyone",
            standing?.SubTier,
            membership?.ManagementRole.ToString(),
            membership?.GrantedAt,
            await ResolveFirstSeenAsync(broadcasterId, user, ct),
            user.AccountCreatedAt,
            user.Description,
            user.BroadcasterType,
            user.Type,
            await ResolveChatColorAsync(broadcasterId, user, ct),
            user.NickName,
            user.Timezone,
            await db.ViewerProfiles.AnyAsync(
                profile =>
                    profile.BroadcasterId == broadcasterId
                    && profile.ViewerUserId == user.Id
                    && profile.IsLurking,
                ct
            ),
            user.PronounManualOverride,
            await ResolveFollowedAtUtcAsync(broadcasterId, user, ct),
            await ResolveTrustTierAsync(broadcasterId, user, standing, ct)
        );
    }

    // The bot's own ladder, never Twitch's account type. Any failure means "could not find out" (null).
    private async Task<string?> ResolveTrustTierAsync(
        Guid broadcasterId,
        User user,
        ChannelCommunityStanding? standing,
        CancellationToken ct
    )
    {
        if (user.TwitchUserId is null)
            return null;

        try
        {
            SpamTrustTier tier = await spam.ResolveTrustTierAsync(
                broadcasterId,
                AuthEnums.Platform.Twitch,
                user.TwitchUserId,
                user.DisplayName,
                standing?.Standing == CommunityStanding.Vip,
                SubscriberStanding.IsSubscriber(standing),
                ct
            );
            return tier.ToString();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // Cached Helix lookup; any failure means "could not find out", never a failed profile read.
    private async Task<DateTime?> ResolveFollowedAtUtcAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        if (user.TwitchUserId is null)
            return null;

        try
        {
            FollowLookup lookup = await follows.ResolveAsync(
                broadcasterId,
                AuthEnums.Platform.Twitch,
                user.TwitchUserId,
                ct
            );
            return lookup.State == FollowState.Following ? lookup.FollowedAt?.UtcDateTime : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // The person's own color wins; without one, the color the bot assigned them in THIS channel.
    private async Task<string?> ResolveChatColorAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        if (user.Color is not null || user.TwitchUserId is null)
            return user.Color;

        return await db
            .ChatterAssignedColors.Where(c =>
                c.BroadcasterId == broadcasterId
                && c.Provider == AuthEnums.Platform.Twitch
                && c.UserId == user.TwitchUserId
            )
            .Select(c => c.ColorHex)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<long> SumCheeredBitsAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    ) =>
        (user.TwitchUserId is null) switch
        {
            true => 0,
            false => await db
                .ChatMessages.WrittenByPeople()
                .Where(m =>
                    m.BroadcasterId == broadcasterId
                    && m.Provider == AuthEnums.Platform.Twitch
                    && m.UserId == user.TwitchUserId
                )
                .SumAsync(m => (long)(m.BitsAmount ?? 0), ct),
        };

    // User.CreatedAt is when the bot first stored the person (often an import), a cross-channel date. It
    // is only the answer when this channel holds no fact of its own.
    private async Task<DateTime> ResolveFirstSeenAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        DateTime? analyticsFirst = await db
            .ViewerProfiles.Where(p =>
                p.BroadcasterId == broadcasterId && p.ViewerUserId == user.Id
            )
            .Select(p => p.FirstSeenAt)
            .FirstOrDefaultAsync(ct);

        DateTime? firstChat = null;
        if (user.TwitchUserId is not null)
        {
            firstChat = await db
                .ChatMessages.WrittenByPeople()
                .Where(m =>
                    m.BroadcasterId == broadcasterId
                    && m.Provider == AuthEnums.Platform.Twitch
                    && m.UserId == user.TwitchUserId
                )
                .OrderBy(m => m.CreatedAt)
                .Select(m => (DateTime?)m.CreatedAt)
                .FirstOrDefaultAsync(ct);
        }

        if (analyticsFirst is null)
            return firstChat ?? user.CreatedAt;

        if (firstChat is null)
            return analyticsFirst.Value;

        return analyticsFirst < firstChat ? analyticsFirst.Value : firstChat.Value;
    }

    private async Task<ViewerEconomyDto> BuildEconomyAsync(
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct
    )
    {
        // Read-only lookup — deliberately NOT ICurrencyAccountService.GetOrCreateAccountAsync, which lazily
        // mints a wallet + seed ledger entry on first read. Simply viewing a profile must never conjure a
        // wallet for a viewer who has never earned currency.
        Domain.Economy.Entities.CurrencyAccount? account =
            await db.CurrencyAccounts.FirstOrDefaultAsync(
                a => a.BroadcasterId == broadcasterId && a.ViewerUserId == userId,
                ct
            );
        CurrencyAccountDto? wallet = (account is null) switch
        {
            true => null,
            false => new CurrencyAccountDto(
                account.Id,
                account.ViewerUserId,
                account.ViewerTwitchUserId,
                "", // display name/avatar are already surfaced via Identity — not re-joined here
                null,
                account.Balance,
                account.LifetimeEarned,
                account.LifetimeSpent,
                account.IsFrozen,
                account.LastActivityAt
            ),
        };

        int entryCount = await db.GiveawayEntries.CountAsync(
            e => e.BroadcasterId == broadcasterId && e.ViewerUserId == userId,
            ct
        );
        int winCount = await db.GiveawayWinners.CountAsync(
            w => w.BroadcasterId == broadcasterId && w.ViewerUserId == userId,
            ct
        );
        HiddenPeople hidden = await db.HiddenFromBoardsAsync(broadcasterId, ct);
        bool optedOut = hidden.UserIds.Contains(userId);

        return new ViewerEconomyDto(wallet, entryCount, winCount, optedOut);
    }

    private async Task<ViewerPermitsDto> BuildPermitsAsync(
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<PermitGrantDto>> allGrants = await permits.ListActiveGrantsAsync(
            broadcasterId,
            ct
        );
        List<PermitGrantDto> ownGrants = allGrants.IsSuccess switch
        {
            true => [.. allGrants.Value.Where(g => g.UserId == userId)],
            false => [],
        };

        Domain.Economy.Entities.ViewerAgeConsent? consent = await db
            .ViewerAgeConsents.Where(c =>
                c.BroadcasterId == broadcasterId && c.ViewerUserId == userId
            )
            .OrderByDescending(c => c.ConfirmedAt)
            .FirstOrDefaultAsync(ct);

        return new ViewerPermitsDto(ownGrants, consent?.Granted, consent?.ConfirmedAt);
    }

    private async Task<ViewerOverridesDto> BuildOverridesAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        string? shoutout = null;
        if (user.TwitchUserId is not null)
        {
            Guid mainId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
            shoutout = await db
                .ShoutoutOverrides.IgnoreQueryFilters()
                .Where(o =>
                    o.BroadcasterId == mainId
                    && o.TargetTwitchUserId == user.TwitchUserId
                    && o.DeletedAt == null
                )
                .Select(o => o.MessageTemplate)
                .FirstOrDefaultAsync(ct);
        }

        UserTtsVoiceDto? voice = null;
        if (user.TwitchUserId is not null)
        {
            Result<UserTtsVoiceDto> voiceResult = await tts.GetUserVoiceAsync(
                broadcasterId,
                AuthEnums.Platform.Twitch,
                user.TwitchUserId,
                ct
            );
            voice = voiceResult.IsSuccess ? voiceResult.Value : null;
        }

        return new ViewerOverridesDto(shoutout, voice);
    }

    // Raid history is keyed by the remote side's Twitch id; the channel's own id tells the two directions apart.
    private async Task<ViewerRaidsDto> BuildRaidsAsync(
        Guid broadcasterId,
        User user,
        CancellationToken ct
    )
    {
        string? ownTwitchId = await db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => c.ExternalChannelId)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(ownTwitchId) || user.TwitchUserId is null)
            return new ViewerRaidsDto(0, 0);

        Result<RaidHistory> history = await raidHistory.GetHistoryAsync(
            broadcasterId,
            ownTwitchId,
            ct
        );
        if (!history.IsSuccess)
            return new ViewerRaidsDto(0, 0);

        int raidedUs = history.Value.Incoming.TryGetValue(
            user.TwitchUserId,
            out RaidStats? from
        ) switch
        {
            true => from.Count,
            false => 0,
        };
        int weRaided = history.Value.Outgoing.TryGetValue(
            user.TwitchUserId,
            out RaidStats? to
        ) switch
        {
            true => to.Count,
            false => 0,
        };
        return new ViewerRaidsDto(raidedUs, weRaided);
    }

    private async Task<ViewerCommandUsageDto> BuildCommandUsageAsync(
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct
    )
    {
        // Only a run that did its work is "used": the same rule ViewerProfileProjection applies to the
        // TotalCommandsUsed counter in the header, so the header and this list show one number.
        IQueryable<Domain.Commands.Entities.CommandUsage> usage = db.CommandUsages.Where(u =>
            u.BroadcasterId == broadcasterId && u.ViewerUserId == userId && u.WasSuccessful
        );
        int total = await usage.CountAsync(ct);
        DateTime? lastUsed =
            total == 0 ? null : await usage.MaxAsync(u => (DateTime?)u.CreatedAt, ct);
        return new ViewerCommandUsageDto(total, lastUsed);
    }
}
