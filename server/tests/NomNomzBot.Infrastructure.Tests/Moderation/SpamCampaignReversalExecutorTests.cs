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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// WP-MOD-10: undoing a spam campaign on a channel that never signed up must sign the unban as the acting
/// moderator, not as <c>Channel.OwnerUserId</c>. The owner of a not-signed-up channel is a stub user with
/// no Twitch token, so an unban signed in their name fails every time and the wrongly banned viewers stay
/// banned.
/// </summary>
public class SpamCampaignReversalExecutorTests
{
    private static readonly Guid ChannelId = Guid.Parse("0199c000-0000-7000-8000-0000000001a1");
    private static readonly Guid StubOwner = Guid.Parse("0199c000-0000-7000-8000-0000000001a2");
    private static readonly Guid Moderator = Guid.Parse("0199c000-0000-7000-8000-0000000001a3");
    private static readonly DateTime FirstSeenAt = new(2026, 9, 3, 23, 0, 0, DateTimeKind.Utc);
    private const string BroadcasterTwitchId = "777001";

    private readonly List<Guid> _signedAs = [];

    private IModerationService NewModeration()
    {
        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .UnbanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                Guid signer = call.ArgAt<Guid>(1);
                _signedAs.Add(signer);
                return Task.FromResult(
                    (signer == StubOwner) switch
                    {
                        true => Result.Failure<ModerationActionResult>("no token for this user"),
                        false => Result.Success(new ModerationActionResult(true, null)),
                    }
                );
            });
        return moderation;
    }

    private SpamCampaignReversalExecutor NewExecutor(Result<ActingModerator> acting)
    {
        IActingModeratorResolverService resolver =
            Substitute.For<IActingModeratorResolverService>();
        resolver.ResolveAsync(ChannelId, Arg.Any<CancellationToken>()).Returns(acting);
        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        return new SpamCampaignReversalExecutor(
            db,
            NewModeration(),
            resolver,
            OwnBanUndoBuilder.Over(db),
            NullLogger<SpamCampaignReversalExecutor>.Instance
        );
    }

    [Fact]
    public async Task OnANotSignedUpChannel_TheUnbanIsSignedByTheActingModerator_NotTheStubOwner()
    {
        SpamCampaignReversalExecutor executor = NewExecutor(
            Result.Success(new ActingModerator(Moderator, BroadcasterTwitchId))
        );

        CampaignRestorationOutcome outcome = await executor.RestoreAsync(
            ChannelId,
            ["viewer-1", "viewer-2"],
            FirstSeenAt
        );

        _signedAs.Should().Equal(Moderator, Moderator);
        outcome.Restored.Should().BeEquivalentTo("viewer-1", "viewer-2");
        outcome.Failed.Should().BeEmpty();
        outcome.IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task WithNoActingModerator_NothingIsSigned_AndEveryAccountIsReportedFailed()
    {
        SpamCampaignReversalExecutor executor = NewExecutor(
            Result.Failure<ActingModerator>("nobody reading", "NO_ACTING_IDENTITY")
        );

        CampaignRestorationOutcome outcome = await executor.RestoreAsync(
            ChannelId,
            ["viewer-1", "viewer-2"],
            FirstSeenAt
        );

        _signedAs.Should().BeEmpty("an unban in nobody's name is never attempted");
        outcome.Restored.Should().BeEmpty();
        outcome.Failed.Should().BeEquivalentTo("viewer-1", "viewer-2");
        outcome.IsComplete.Should().BeFalse();
    }
}
