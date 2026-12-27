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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>A moderator's manual timeout is one ladder offense; the bot's own timeout is not.</summary>
public sealed class ManualTimeoutOffenseHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");

    private readonly IViolationEscalationService _escalation =
        Substitute.For<IViolationEscalationService>();
    private readonly BotModerationMarks _marks = new(new FakeTimeProvider());
    private readonly ManualTimeoutOffenseHandler _sut;

    public ManualTimeoutOffenseHandlerTests()
    {
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(_escalation)
            .BuildServiceProvider();
        _sut = new ManualTimeoutOffenseHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            _marks
        );
    }

    [Fact]
    public async Task ManualTimeout_RecordsOneOffenseForTheTimedOutViewer()
    {
        await _sut.HandleAsync(TimedOut("viewer-1"));

        await _escalation
            .Received(1)
            .RecordManualOffenseAsync(
                Channel,
                "viewer-1",
                "viewer",
                "Viewer",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task BotTimeout_RecordsNothing_EvenAfterTheAlertHandlerUsedTheMark()
    {
        _marks.Mark("viewer-1", BotModerationActions.Timeout);
        _marks.Consume("viewer-1", BotModerationActions.Timeout);

        await _sut.HandleAsync(TimedOut("viewer-1"));

        await _escalation
            .DidNotReceiveWithAnyArgs()
            .RecordManualOffenseAsync(default, default!, default!, default!, default);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick)]
    [InlineData(AuthEnums.Platform.YouTube)]
    public async Task ATimeoutOnAnotherPlatform_RecordsNothing_BecauseTheIdIsNotATwitchId(
        string platform
    )
    {
        await _sut.HandleAsync(TimedOut("viewer-1", platform));

        await _escalation
            .DidNotReceiveWithAnyArgs()
            .RecordManualOffenseAsync(default, default!, default!, default!, default);
    }

    private static UserTimedOutEvent TimedOut(
        string targetUserId,
        string platform = AuthEnums.Platform.Twitch
    ) =>
        new()
        {
            Provider = platform,
            BroadcasterId = Channel,
            TargetUserId = targetUserId,
            TargetDisplayName = "Viewer",
            TargetLogin = "viewer",
            ModeratorUserId = "mod-1",
            DurationSeconds = 600,
        };
}
