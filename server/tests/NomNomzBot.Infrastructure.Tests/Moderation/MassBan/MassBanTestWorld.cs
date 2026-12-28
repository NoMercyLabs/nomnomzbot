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

using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// A moderator, the channels they moderate on Twitch, which of those are live, and which use the bot — wired to a
/// real SQLite store and to substitutes for Twitch and chat.
/// </summary>
internal sealed class MassBanTestWorld
{
    public static readonly Guid Operator = Guid.NewGuid();

    private readonly List<TwitchModeratedChannel> _moderated = [];
    private readonly HashSet<string> _live = new(StringComparer.Ordinal);

    public MassBanTestWorld()
    {
        Db = ModerationServiceTestDbContext.New(Reads);
        Access
            .ResolveOwnChannelAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OwnChannelId);
        Moderators
            .GetModeratedChannelsAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
                Result.Success(
                    new TwitchPage<TwitchModeratedChannel>(
                        [.. _moderated],
                        NextCursor: null,
                        Total: _moderated.Count
                    )
                )
            );
        Streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                IReadOnlyList<string> asked = call.Arg<TwitchStreamsFilter>().UserIds ?? [];
                List<TwitchStream> streams = [.. asked.Where(_live.Contains).Select(Stream)];
                return Result.Success(new TwitchPage<TwitchStream>(streams, null, streams.Count));
            });
        Moderation
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchBanResult(
                        call.ArgAt<string>(1),
                        "mod",
                        call.ArgAt<string>(2),
                        DateTimeOffset.UnixEpoch,
                        null
                    )
                )
            );
        Moderation
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchBanResult(
                        call.ArgAt<Guid>(0).ToString(),
                        "owner",
                        call.ArgAt<string>(1),
                        DateTimeOffset.UnixEpoch,
                        null
                    )
                )
            );
        Moderation
            .AddSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(2),
                        call.ArgAt<string>(1),
                        "mod",
                        DateTimeOffset.UnixEpoch,
                        call.ArgAt<string>(3),
                        []
                    )
                )
            );
        Moderation
            .AddSuspiciousStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(1),
                        call.ArgAt<Guid>(0).ToString(),
                        "owner",
                        DateTimeOffset.UnixEpoch,
                        call.ArgAt<string>(2),
                        []
                    )
                )
            );
        Moderation
            .RemoveSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(2),
                        call.ArgAt<string>(1),
                        "mod",
                        DateTimeOffset.UnixEpoch,
                        "NO_TREATMENT",
                        []
                    )
                )
            );
        Moderation
            .UnbanUserAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        Composer
            .ComposeAsync(Arg.Any<BuiltinResponseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => "line:" + call.Arg<BuiltinResponseRequest>().Slot);
        Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        Tokens
            .HasUserScopeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        ScopeNotices
            .RecordMissingScopeAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(true));
    }

    /// <summary>The moderator's Twitch grant lacks moderator:manage:suspicious_users.</summary>
    public void WithoutRestrictGrant() =>
        Tokens
            .HasUserScopeAsync(
                Operator,
                TwitchScopes.ModeratorManageSuspiciousUsers,
                Arg.Any<CancellationToken>()
            )
            .Returns(false);

    public Guid OwnChannelId { get; } = Guid.NewGuid();
    public DatabaseReadCounter Reads { get; } = new();
    public ModerationServiceTestDbContext Db { get; }
    public IChannelAccessService Access { get; } = Substitute.For<IChannelAccessService>();
    public ITwitchModeratorsApi Moderators { get; } = Substitute.For<ITwitchModeratorsApi>();
    public ITwitchStreamsApi Streams { get; } = Substitute.For<ITwitchStreamsApi>();
    public ITwitchModerationApi Moderation { get; } = Substitute.For<ITwitchModerationApi>();
    public IBuiltinResponseComposer Composer { get; } = Substitute.For<IBuiltinResponseComposer>();
    public IChatProvider Chat { get; } = Substitute.For<IChatProvider>();
    public OutboundSanctionAccessor Sanctions { get; } = new();
    public ITwitchTokenResolver Tokens { get; } = Substitute.For<ITwitchTokenResolver>();
    public IScopeNotificationService ScopeNotices { get; } =
        Substitute.For<IScopeNotificationService>();
    public FakeTimeProvider Clock { get; } =
        new(new DateTimeOffset(2026, 10, 5, 22, 0, 0, TimeSpan.Zero));

    /// <summary>The moderator's own channel, served by the bot.</summary>
    public Guid OwnChannel(string twitchId, string login, bool live = false) =>
        AddServed(OwnChannelId, twitchId, login, live, accepts: true);

    /// <summary>A moderated channel that uses the bot.</summary>
    public Guid ServedChannel(
        string twitchId,
        string login,
        bool live = false,
        bool accepts = true
    ) => AddServed(Guid.NewGuid(), twitchId, login, live, accepts);

    /// <summary>A moderated channel that never joined the bot.</summary>
    public void UnservedChannel(string twitchId, string login, bool live = false)
    {
        _moderated.Add(new(twitchId, login, login));
        if (live)
            _live.Add(twitchId);
    }

    /// <summary>
    /// A served channel whose owner opted in, where Twitch does NOT list the operator as a moderator. The operator
    /// is on the bot's roster there when <paramref name="onRoster"/>; its bans ride the broadcaster's token.
    /// </summary>
    public Guid OwnerOptedInChannelWithoutTwitchMod(string twitchId, string login, bool onRoster)
    {
        Guid id = Guid.NewGuid();
        Db.Channels.Add(
            new Channel
            {
                Id = id,
                TwitchChannelId = twitchId,
                Name = login,
                NameNormalized = login,
                IsOnboarded = true,
                AcceptsModeratorMassBans = true,
            }
        );
        if (onRoster)
            Db.ChannelModerators.Add(
                new ChannelModerator
                {
                    ChannelId = id,
                    UserId = Operator,
                    GrantedAt = Clock.GetUtcNow().UtcDateTime,
                }
            );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        return id;
    }

    /// <summary>The operator is a platform principal (admin).</summary>
    public void OperatorIsPlatformPrincipal()
    {
        Db.Users.Add(
            new User
            {
                Id = Operator,
                TwitchUserId = "op-twitch",
                Username = "stoney",
                UsernameNormalized = "stoney",
                DisplayName = "Stoney",
                IsPlatformPrincipal = true,
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    /// <summary>The moderator recorded the streamer's permission for a channel they moderate.</summary>
    public void ModeratorOptIn(string twitchId, string login)
    {
        Db.ModeratorMassBanOptIns.Add(
            new ModeratorMassBanOptIn
            {
                OperatorUserId = Operator,
                BroadcasterTwitchId = twitchId,
                BroadcasterLogin = login,
                Note = "asked in Discord",
                RecordedAt = Clock.GetUtcNow().UtcDateTime,
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    public void GoOffline(string twitchId) => _live.Remove(twitchId);

    /// <summary>One background pass of the notice sender; returns how many notices went out.</summary>
    public Task<int> SendNoticesAsync() => Consent().SendPendingNoticesAsync();

    public MassBanConsentService Consent() =>
        new(
            Planner(),
            Resolver(),
            Db,
            Composer,
            Chat,
            new MassBanLiveChannels(Streams),
            Clock,
            NullLogger<MassBanConsentService>.Instance
        );

    public MassBanExecutor Executor() =>
        new(
            Db,
            Moderation,
            Access,
            new MassBanLiveChannels(Streams),
            Composer,
            Chat,
            Sanctions,
            Tokens,
            ScopeNotices,
            Clock,
            NullLogger<MassBanExecutor>.Instance
        );

    public MassBanTakeBackService TakeBack() =>
        new(
            Db,
            Moderation,
            Access,
            Sanctions,
            Standing(),
            Clock,
            NullLogger<MassBanTakeBackService>.Instance
        );

    /// <summary>The network nuke, with the operator SuperMod everywhere so only opt-in decides the restrict leg.</summary>
    public NetworkNukeService Nuke()
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(ManagementRole.LeadModerator.ToLevel()));
        return new(
            Db,
            roles,
            Moderation,
            new RecordingEventBus(),
            new DistributedCacheService(
                new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
                NullLogger<DistributedCacheService>.Instance
            ),
            Planner(),
            Standing(),
            Clock,
            NukeLog
        );
    }

    /// <summary>What the network nuke wrote in the log.</summary>
    public ListLogger<NetworkNukeService> NukeLog { get; } = new();

    /// <summary>The undo of the bot's own ban, over the same Twitch and the same lists and nukes.</summary>
    public OwnBanUndo OwnBans() => new(Db, Standing());

    private StandingRestriction Standing() => new(Db, Moderation, Planner(), this.Flags());

    private MassBanChannelPlanner Planner() =>
        new(Resolver(), Access, new MassBanLiveChannels(Streams), Db, Tokens, Clock);

    /// <summary>An earlier, finished mass ban that banned these accounts in a channel.</summary>
    public void AddBannedBatch(Guid channelId, string login, IReadOnlyList<string> bannedUserIds)
    {
        DateTime now = Clock.GetUtcNow().UtcDateTime;
        Db.MassBanBatches.Add(
            new MassBanBatch
            {
                OperatorUserId = Operator,
                OperatorDisplayName = "Stoney",
                ChannelTwitchId =
                    Db.Channels.Single(channel => channel.Id == channelId).TwitchChannelId
                    ?? string.Empty,
                ChannelLogin = login,
                ChannelId = channelId,
                RequestedAt = now,
                CompletedAt = now,
                Targets =
                [
                    .. bannedUserIds.Select(id => new MassBanBatchTarget
                    {
                        TwitchUserId = id,
                        Banned = true,
                        ProcessedAt = now,
                    }),
                ],
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    /// <summary>A ban or unban the bot saw in a channel (EventSub), made outside any mass ban.</summary>
    public void AddBanHistory(
        Guid channelId,
        string twitchUserId,
        string actionType,
        int minutesAgo,
        string? platform = AuthEnums.Platform.Twitch
    )
    {
        Db.ModerationHistoryEntries.Add(
            new ModerationHistoryEntry
            {
                BroadcasterId = channelId,
                SubjectUserId = Guid.NewGuid(),
                SubjectTwitchUserId = twitchUserId,
                Provider = platform,
                ActionType = actionType,
                OccurredAt = Clock.GetUtcNow().UtcDateTime.AddMinutes(-minutesAgo),
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    public MassBanUnbanHandler UnbanHandler() => new(Db);

    /// <summary>Makes a user the owner of a served channel, so their own batch list reaches it.</summary>
    public void SetOwner(Guid channelId, Guid ownerUserId)
    {
        Channel row = Db.Channels.Single(c => c.Id == channelId);
        row.OwnerUserId = ownerUserId;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    /// <summary>The server's own signal that a channel is under attack: an open lockdown window on it.</summary>
    public void OpenLockdown(Guid channelId)
    {
        DateTime now = Clock.GetUtcNow().UtcDateTime;
        Db.LockdownWindows.Add(
            new LockdownWindowRecord
            {
                BroadcasterId = channelId,
                Platform = "twitch",
                Trigger = "follow spike",
                StartedAt = now,
                ExpiresAt = now.AddMinutes(30),
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private OperatorModeratedChannelResolver Resolver() => new(Access, Moderators, Db);

    private Guid AddServed(Guid id, string twitchId, string login, bool live, bool accepts)
    {
        _moderated.Add(new(twitchId, login, login));
        if (live)
            _live.Add(twitchId);
        Db.Channels.Add(
            new Channel
            {
                Id = id,
                TwitchChannelId = twitchId,
                Name = login,
                NameNormalized = login,
                IsOnboarded = true,
                AcceptsModeratorMassBans = accepts,
            }
        );
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        return id;
    }

    private static TwitchStream Stream(string userId) =>
        new(
            "s" + userId,
            userId,
            userId,
            userId,
            "",
            "",
            "live",
            "",
            [],
            1,
            DateTimeOffset.UnixEpoch,
            "en",
            "",
            false
        );
}
