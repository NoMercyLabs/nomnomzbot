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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The spam check for text that does not come through chat: a verdict must stop the caller and act on the
/// sender, a pass must change nothing, and the streamer and the moderators are never judged. The real
/// enforcement executor runs over an in-memory database; only the platform edges and the verdict are fakes.
/// </summary>
public class ViewerTextSpamGateTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000e2");
    private static readonly Guid ModeratorUser = Guid.Parse("0199c000-0000-7000-8000-0000000000e3");
    private const string BroadcasterTwitchId = "700300";

    private readonly SqliteConnection _connection;
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly ISpamDefenseService _spamDefense = Substitute.For<ISpamDefenseService>();
    private readonly IModeratorChatReaders _readers = Substitute.For<IModeratorChatReaders>();

    private SpamDecision? _decision;
    private SpamEvaluationRequest? _evaluated;

    public ViewerTextSpamGateTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        using (AppDbContext db = NewDbContext())
        {
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
            db.Channels.Add(
                new Channel
                {
                    Id = Channel,
                    OwnerUserId = Owner,
                    Provider = AuthEnums.Platform.Twitch,
                    ExternalChannelId = "chan-ext",
                    TwitchChannelId = BroadcasterTwitchId,
                    IsOnboarded = true,
                    Name = "chan",
                    NameNormalized = "chan",
                }
            );
            db.Users.Add(
                new User
                {
                    Id = ModeratorUser,
                    TwitchUserId = "mod-1",
                    Username = "modone",
                    UsernameNormalized = "modone",
                    DisplayName = "ModOne",
                }
            );
            db.ChannelModerators.Add(
                new ChannelModerator { ChannelId = Channel, UserId = ModeratorUser }
            );
            db.SaveChanges();
        }

        _readers.Snapshot().Returns(_ => []);
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Success(new ModerationActionResult(true, null))));

        _spamDefense
            .EvaluateAsync(Arg.Any<SpamEvaluationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _evaluated = call.Arg<SpamEvaluationRequest>();
                return Task.FromResult(
                    (_decision is null) switch
                    {
                        true => null,
                        false => new SpamEvaluationResult(
                            _decision,
                            SpamConfidence.High,
                            SpamTrustTier.Untrusted,
                            [],
                            null,
                            "skeleton",
                            new SpamDefenseSettings()
                        ),
                    }
                );
            });
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private async Task<bool> BlocksAsync(
        string userId,
        string text = "best viewers on bigfollows . com"
    )
    {
        using AppDbContext db = NewDbContext();
        SpamEnforcementExecutor executor = new(
            new ActingModeratorResolverService(db, _readers),
            _moderation,
            _twitch,
            Substitute.For<IInboundOriginModerator>(),
            ViolationEscalationDoubles.NotHandled(),
            NullLogger<SpamEnforcementExecutor>.Instance
        );
        ViewerTextSpamGate gate = new(
            db,
            _spamDefense,
            executor,
            NullLogger<ViewerTextSpamGate>.Instance
        );

        return await gate.BlocksAsync(
            new ViewerTextEntry(
                Channel,
                AuthEnums.Platform.Twitch,
                "redemption-1",
                userId,
                "viewer",
                "Viewer",
                text
            ),
            CancellationToken.None
        );
    }

    private Task AssertBannedAsync(int times) =>
        _moderation
            .Received(times)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "viewer-1",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );

    [Fact]
    public async Task ACertainAdvert_StopsTheCaller_AndBansTheSender_WithoutDeletingAChatMessage()
    {
        _decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false,
            certain: true
        );

        bool blocked = await BlocksAsync("viewer-1");

        blocked.Should().BeTrue();
        await AssertBannedAsync(1);
        await _twitch
            .DidNotReceive()
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AnAnonymousSender_IsStopped_ButThereIsNoAccountToBan()
    {
        _decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false,
            certain: true
        );

        bool blocked = await BlocksAsync(string.Empty);

        blocked.Should().BeTrue();
        await _moderation.DidNotReceiveWithAnyArgs().BanAsync(default!, default, default!);
    }

    [Fact]
    public async Task ACleanText_PassesAndTouchesNobody()
    {
        _decision = SpamEnforcement.Decide(
            SpamConfidence.Zero,
            SpamTrustTier.Untrusted,
            dryRun: false
        );

        bool blocked = await BlocksAsync("viewer-1", "Drink some water");

        blocked.Should().BeFalse();
        await AssertBannedAsync(0);
    }

    [Fact]
    public async Task ADryRunChannel_NeverStopsTheCaller_AndNeverActsOnTheSender()
    {
        _decision = new SpamDecision(
            SpamOutcome.None,
            SpamOutcome.DeleteAndEscalate,
            true,
            "observing"
        );

        bool blocked = await BlocksAsync("viewer-1");

        blocked.Should().BeFalse();
        await AssertBannedAsync(0);
    }

    [Fact]
    public async Task ADeleteOnlyVerdict_StopsTheCaller_ButLeavesTheAccountAlone()
    {
        _decision = new SpamDecision(
            SpamOutcome.DeleteAndQueue,
            SpamOutcome.DeleteAndQueue,
            false,
            "medium confidence"
        );

        bool blocked = await BlocksAsync("viewer-1");

        blocked.Should().BeTrue("the text must not be spoken or shown");
        await AssertBannedAsync(0);
    }

    [Fact]
    public async Task WhenSpamDefenseIsOff_TheTextPasses()
    {
        _decision = null;

        bool blocked = await BlocksAsync("viewer-1");

        blocked.Should().BeFalse();
        await AssertBannedAsync(0);
    }

    [Fact]
    public async Task TheStreamerAndAModerator_AreSentToTheEngineWithTheirRole()
    {
        _decision = null;

        await BlocksAsync(BroadcasterTwitchId);
        _evaluated!.IsBroadcaster.Should().BeTrue();
        _evaluated.IsModerator.Should().BeFalse();

        await BlocksAsync("mod-1");
        _evaluated.IsModerator.Should().BeTrue();
        _evaluated.IsBroadcaster.Should().BeFalse();

        await BlocksAsync("viewer-1");
        _evaluated.IsModerator.Should().BeFalse();
        _evaluated.IsBroadcaster.Should().BeFalse();
        _evaluated.Message.Should().Be("best viewers on bigfollows . com");
    }
}
