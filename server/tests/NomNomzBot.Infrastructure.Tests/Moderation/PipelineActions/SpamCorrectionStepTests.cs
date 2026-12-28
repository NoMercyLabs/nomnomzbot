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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>WP-DOC-208: a step takes back exactly the catch or the group it is told, and never another one.</summary>
public sealed class SpamCorrectionStepTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

    private readonly PersonStepChannel _channel = new();
    private readonly ISpamDefenseService _spamDefense = Substitute.For<ISpamDefenseService>();

    public SpamCorrectionStepTests() =>
        _spamDefense
            .OverturnDetectionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

    public void Dispose() => _channel.Dispose();

    [Theory]
    [InlineData("last", null, PersonStepChannel.CallerId)]
    [InlineData("viewer", "@viewer", PersonStepChannel.ViewerId)]
    public async Task UndoSpamCatch_UndoesOnlyTheChosenCatch(
        string choice,
        string? typed,
        string expectedUser
    )
    {
        Dictionary<string, Guid> catches = new()
        {
            [PersonStepChannel.ViewerId] = Catch(PersonStepChannel.ViewerId, Now.AddMinutes(-5)),
            [PersonStepChannel.CallerId] = Catch(PersonStepChannel.CallerId, Now),
        };
        PipelineExecutionContext run = PersonStepChannel.Run();

        ActionResult result = await UndoAsync(run, choice, typed);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _spamDefense.ReceivedCalls().Should().ContainSingle();
        await _spamDefense
            .Received(1)
            .OverturnDetectionAsync(
                PersonStepChannel.Tenant,
                catches[expectedUser],
                PersonStepChannel.Owner,
                Arg.Any<CancellationToken>()
            );
        run.Variables["moderation.user_id"].Should().Be(expectedUser);
    }

    // An empty name must never fall back to the last catch: that frees a spammer nobody named.
    [Theory]
    [InlineData("viewer", "")]
    [InlineData("viewer", "{args.1}")]
    [InlineData("viewer", "@mod")]
    [InlineData(null, "@viewer")]
    public async Task UndoSpamCatch_WithoutAClearChoice_UndoesNothing(string? choice, string typed)
    {
        Catch(PersonStepChannel.ViewerId, Now);

        ActionResult result = await UndoAsync(PersonStepChannel.Run(), choice, typed);

        result.Succeeded.Should().BeFalse();
        _spamDefense.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task RestoreFollowBots_RestoresTheNewestGroupThatIsStillBlocked()
    {
        Guid older = Block(Now.AddHours(-2), restoredAt: null);
        Block(Now, restoredAt: Now);
        _spamDefense
            .RestoreFollowBotBatchAsync(
                PersonStepChannel.Tenant,
                older,
                PersonStepChannel.Owner,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new FollowBotRestoreDto(3, 0, 1, null)));
        PipelineExecutionContext run = PersonStepChannel.Run();

        ActionResult result = await PersonStepChannel.RunAsync(
            new RestoreFollowBotsAction(Spam()),
            run
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        run.Variables["follow_bots.restored"].Should().Be("2", "one of the three is still held");
        run.Variables["follow_bots.held"].Should().Be("1");
    }

    private Task<ActionResult> UndoAsync(
        PipelineExecutionContext run,
        string? choice,
        string? typed
    ) =>
        PersonStepChannel.RunAsync(
            new UndoSpamCatchAction(_channel.People, Spam()),
            run,
            ("catch", choice),
            ("user_id", typed)
        );

    private PipelineSpamService Spam() => new(_channel.Db, _spamDefense, _channel.ActingModerator);

    private Guid Catch(string userId, DateTime at)
    {
        SpamDetection caught = new()
        {
            BroadcasterId = PersonStepChannel.Tenant,
            SubjectPlatformUserId = userId,
            SubjectDisplayName = userId,
            Provider = AuthEnums.Platform.Twitch,
            Outcome = SpamOutcome.DeleteAndEscalate,
            WouldHaveBeen = SpamOutcome.DeleteAndEscalate,
            DetectedAt = at,
        };
        _channel.Db.SpamDetections.Add(caught);
        _channel.Db.SaveChanges();
        return caught.Id;
    }

    private Guid Block(DateTime at, DateTime? restoredAt)
    {
        FollowBotBlock block = new()
        {
            BroadcasterId = PersonStepChannel.Tenant,
            BatchId = Guid.CreateVersion7(),
            SubjectPlatformUserId = "6006",
            SubjectUsername = "bot",
            BlockedAt = at,
            RestoredAt = restoredAt,
        };
        _channel.Db.FollowBotBlocks.Add(block);
        _channel.Db.SaveChanges();
        return block.BatchId;
    }
}
