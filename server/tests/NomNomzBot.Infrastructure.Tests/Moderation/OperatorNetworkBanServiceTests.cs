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

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the operator blocked-term fan-out: it resolves the operator's moderated channels from Twitch and acts in
/// each AS THE OPERATOR, best-effort — a channel that fails is recorded and the sweep continues.
/// </summary>
public sealed class OperatorNetworkBanServiceTests
{
    private static readonly Guid Operator = Guid.NewGuid();

    private static OperatorNetworkBanService Build(
        IChannelAccessService access,
        ITwitchModeratorsApi moderators,
        ITwitchModerationApi moderation,
        IApplicationDbContext? db = null
    )
    {
        IApplicationDbContext context = db ?? ModerationServiceTestDbContext.New();
        ITwitchStreamsApi streams = Substitute.For<ITwitchStreamsApi>();
        streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchStream>([], null, 0)));
        return new(
            new MassBanChannelPlanner(
                new OperatorModeratedChannelResolver(access, moderators, context),
                access,
                new MassBanLiveChannels(streams),
                context,
                Substitute.For<ITwitchTokenResolver>(),
                TimeProvider.System
            ),
            moderation,
            NullLogger<OperatorNetworkBanService>.Instance
        );
    }

    private static readonly Guid OwnChannel = Guid.NewGuid();

    /// <summary>
    /// The operator owns "stoney" (Twitch id own1) and moderates alpha (b1, the streamer opted in), bravo (b2, the
    /// operator recorded the streamer's yes) and charlie (b3, nobody opted in).
    /// </summary>
    private static (
        IChannelAccessService Access,
        ITwitchModeratorsApi Moderators,
        IApplicationDbContext Db
    ) OwnerWhoModeratesTwoChannels()
    {
        IChannelAccessService access = Substitute.For<IChannelAccessService>();
        access
            .ResolveOwnChannelAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OwnChannel);

        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetModeratedChannelsAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchModeratedChannel>(
                        [
                            new("b1", "alpha", "Alpha"),
                            new("b2", "bravo", "Bravo"),
                            new("b3", "charlie", "Charlie"),
                        ],
                        NextCursor: null,
                        Total: 3
                    )
                )
            );

        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = OwnChannel,
                TwitchChannelId = "own1",
                Name = "stoney",
                NameNormalized = "stoney",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                TwitchChannelId = "b1",
                Name = "alpha",
                NameNormalized = "alpha",
                AcceptsModeratorMassBans = true,
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                TwitchChannelId = "b2",
                Name = "bravo",
                NameNormalized = "bravo",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                TwitchChannelId = "b3",
                Name = "charlie",
                NameNormalized = "charlie",
            }
        );
        db.ModeratorMassBanOptIns.Add(
            new()
            {
                OperatorUserId = Operator,
                BroadcasterTwitchId = "b2",
                BroadcasterLogin = "bravo",
                Note = "asked in Discord",
                RecordedAt = DateTime.UtcNow,
            }
        );
        db.SaveChanges();
        return (access, moderators, db);
    }

    private static TwitchBlockedTerm Term(string broadcasterId, string id, string text) =>
        new(
            broadcasterId,
            "mod",
            id,
            text,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            null
        );

    [Fact]
    public async Task Blocks_a_term_in_the_operators_own_channel_and_every_channel_they_moderate()
    {
        (IChannelAccessService access, ITwitchModeratorsApi moderators, IApplicationDbContext db) =
            OwnerWhoModeratesTwoChannels();
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .AddBlockedTermAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Result.Success(Term(call.ArgAt<string>(1), "t", "twitchstar*")));
        moderation
            .AddBlockedTermAsOperatorAsync(
                Arg.Any<Guid>(),
                "b2",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchBlockedTerm>("Missing scope.", "FORBIDDEN"));

        Result<NetworkBanResult> result = await Build(access, moderators, moderation, db)
            .BlockTermAcrossModeratedAsync(Operator, "  twitchstar*  ");

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Attempted.Should()
            .Be(3, "the operator's own channel is one they moderate too");
        result.Value.Succeeded.Should().Be(2);
        result
            .Value.Channels.Select(c => c.BroadcasterLogin)
            .Should()
            .BeEquivalentTo(["stoney", "alpha", "bravo"]);
        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "bravo")
            .Error.Should()
            .Be("Missing scope.");
        await moderation
            .DidNotReceive()
            .AddBlockedTermAsOperatorAsync(
                Arg.Any<Guid>(),
                "b3",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await moderation
            .Received(1)
            .AddBlockedTermAsOperatorAsync(
                Operator,
                "own1",
                "twitchstar*",
                Arg.Any<CancellationToken>()
            );
        await moderation
            .Received(1)
            .AddBlockedTermAsOperatorAsync(
                Operator,
                "b1",
                "twitchstar*",
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("x")]
    [InlineData(" ")]
    public async Task A_term_Twitch_would_reject_is_refused_before_any_channel_is_touched(
        string text
    )
    {
        (IChannelAccessService access, ITwitchModeratorsApi moderators, IApplicationDbContext db) =
            OwnerWhoModeratesTwoChannels();
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();

        Result<NetworkBanResult> result = await Build(access, moderators, moderation, db)
            .BlockTermAcrossModeratedAsync(Operator, text);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await moderation
            .DidNotReceiveWithAnyArgs()
            .AddBlockedTermAsOperatorAsync(default, default!, default!);
    }

    [Fact]
    public async Task Unblocking_a_term_removes_its_own_id_in_each_channel_and_passes_channels_without_it()
    {
        (IChannelAccessService access, ITwitchModeratorsApi moderators, IApplicationDbContext db) =
            OwnerWhoModeratesTwoChannels();
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .GetBlockedTermsAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchBlockedTerm>([], null, 0)));
        // alpha holds the term on its second page, in a different case; the operator's own channel on page one.
        moderation
            .GetBlockedTermsAsOperatorAsync(
                Arg.Any<Guid>(),
                "b1",
                Arg.Is<TwitchPageRequest>(p => p.After == null),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBlockedTerm>([Term("b1", "x1", "other")], "page2", 0)
                )
            );
        moderation
            .GetBlockedTermsAsOperatorAsync(
                Arg.Any<Guid>(),
                "b1",
                Arg.Is<TwitchPageRequest>(p => p.After == "page2"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBlockedTerm>([Term("b1", "a-id", "TwitchStar*")], null, 0)
                )
            );
        moderation
            .GetBlockedTermsAsOperatorAsync(
                Arg.Any<Guid>(),
                "own1",
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBlockedTerm>(
                        [Term("own1", "o-id", "twitchstar*")],
                        null,
                        0
                    )
                )
            );
        moderation
            .RemoveBlockedTermAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        Result<NetworkBanResult> result = await Build(access, moderators, moderation, db)
            .UnblockTermAcrossModeratedAsync(Operator, "twitchstar*");

        result.IsSuccess.Should().BeTrue();
        result.Value.Attempted.Should().Be(3);
        result.Value.Succeeded.Should().Be(3, "a channel that never had the term is already clean");
        await moderation
            .Received(1)
            .RemoveBlockedTermAsOperatorAsync(Operator, "b1", "a-id", Arg.Any<CancellationToken>());
        await moderation
            .Received(1)
            .RemoveBlockedTermAsOperatorAsync(
                Operator,
                "own1",
                "o-id",
                Arg.Any<CancellationToken>()
            );
        await moderation
            .DidNotReceive()
            .RemoveBlockedTermAsOperatorAsync(
                Arg.Any<Guid>(),
                "b2",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await moderation
            .DidNotReceive()
            .GetBlockedTermsAsOperatorAsync(
                Arg.Any<Guid>(),
                "b3",
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            );
    }
}
