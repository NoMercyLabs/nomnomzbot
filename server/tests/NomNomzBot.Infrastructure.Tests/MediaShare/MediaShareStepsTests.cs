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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.MediaShare.PipelineActions;
using NomNomzBot.Infrastructure.MediaShare.Playback;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

/// <summary>The steps that manage media share, on the real media share service and database.</summary>
public sealed class MediaShareStepsTests : IDisposable
{
    private readonly MoneyHistoryFixture _fixture = new(services =>
    {
        services.AddSingleton(Substitute.For<IMediaSourceResolver>());
        services.AddSingleton(Substitute.For<IChannelRegistry>());
        services.AddScoped<IMediaShareService, MediaShareService>();
        services.AddSingleton<IMediaPlayerStateStore, MediaPlayerStateStore>();
        services.AddScoped<IMediaSharePlaybackService, MediaSharePlaybackService>();
    });

    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");

    public MediaShareStepsTests()
    {
        _fixture.AddChannel();
        _fixture.Db.Channels.Single().OwnerUserId = Owner;
        _fixture.Db.SaveChanges();
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Switching_on_keeps_the_other_settings()
    {
        _fixture.Db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                IsEnabled = false,
                MaxDurationSeconds = 90,
                MaxQueueLength = 7,
                EligibilityJson = """{"minRole":"subscriber"}""",
            }
        );
        await _fixture.Db.SaveChangesAsync();

        ActionResult result = await RunAsync<SwitchMediaShareAction>("message-1", ("state", "on"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        MediaShareConfig saved = _fixture.Db.MediaShareConfigs.AsNoTracking().Single();
        saved.IsEnabled.Should().BeTrue();
        saved.MaxDurationSeconds.Should().Be(90);
        saved.MaxQueueLength.Should().Be(7);
        saved.EligibilityJson.Should().Be("""{"minRole":"subscriber"}""");
    }

    [Fact]
    public async Task Approving_twice_for_one_message_approves_only_the_oldest_waiting_item()
    {
        Guid older = await AddItemAsync("Older", MediaShareStatus.Pending, minute: 1);
        Guid newer = await AddItemAsync("Newer", MediaShareStatus.Pending, minute: 2);

        ActionResult first = await RunAsync<MediaReviewAction>(
            "message-1",
            ("decision", "approve")
        );
        ActionResult repeat = await RunAsync<MediaReviewAction>(
            "message-1",
            ("decision", "approve")
        );

        first.Succeeded.Should().BeTrue(first.ErrorMessage);
        repeat.ErrorCode.Should().Be("ALREADY_RECORDED");
        Item(older).Status.Should().Be(MediaShareStatus.Approved);
        Item(newer).Status.Should().Be(MediaShareStatus.Pending);
    }

    [Fact]
    public async Task A_move_puts_the_item_at_the_new_place_and_renumbers_the_list()
    {
        Guid first = await AddItemAsync("First", MediaShareStatus.Approved, 1, position: 1);
        Guid second = await AddItemAsync("Second", MediaShareStatus.Approved, 2, position: 2);
        Guid third = await AddItemAsync("Third", MediaShareStatus.Approved, 3, position: 3);

        ActionResult moved = await RunAsync<MediaMoveAction>(
            "message-1",
            ("media_item", "3"),
            ("position", "1")
        );

        moved.Succeeded.Should().BeTrue(moved.ErrorMessage);
        Item(third).QueuePosition.Should().Be(1);
        Item(first).QueuePosition.Should().Be(2);
        Item(second).QueuePosition.Should().Be(3);
    }

    [Fact]
    public async Task A_remove_by_place_skips_that_approved_item_and_leaves_the_others()
    {
        Guid first = await AddItemAsync("First", MediaShareStatus.Approved, 1, position: 1);
        Guid second = await AddItemAsync("Second", MediaShareStatus.Approved, 2, position: 2);

        ActionResult removed = await RunAsync<MediaRemoveAction>("message-1", ("media_item", "2"));

        removed.Succeeded.Should().BeTrue(removed.ErrorMessage);
        MediaShareRequest item = Item(second);
        item.Status.Should().Be(MediaShareStatus.Skipped);
        item.QueuePosition.Should().BeNull();
        Item(first).Status.Should().Be(MediaShareStatus.Approved);
    }

    private MediaShareRequest Item(Guid id) =>
        _fixture.Db.MediaShareRequests.AsNoTracking().Single(item => item.Id == id);

    private async Task<Guid> AddItemAsync(
        string title,
        string status,
        int minute,
        int? position = null
    )
    {
        MediaShareRequest item = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = MoneyHistoryFixture.Channel,
            RequesterUserId = Guid.CreateVersion7(),
            RequesterTwitchUserId = "1001",
            SourceType = MediaShareSourceType.YouTube,
            SourceUrl = "https://youtube.example.com/watch?v=sample",
            MediaRef = "sample",
            Title = title,
            Status = status,
            QueuePosition = position,
            RequestedAt = MoneyHistoryFixture.Now.AddMinutes(minute),
        };
        _fixture.Db.MediaShareRequests.Add(item);
        await _fixture.Db.SaveChangesAsync();
        return item.Id;
    }

    // Each call is a new run in a new scope, as when the same trigger is delivered again.
    private async Task<ActionResult> RunAsync<TAction>(
        string messageId,
        params (string Key, string Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _fixture.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = "",
            TriggeredByDisplayName = "Mod",
            MessageId = messageId,
            RawMessage = "!step",
        };

        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = action.ActionType,
                Parameters = parameters.ToDictionary(
                    parameter => parameter.Key,
                    parameter => JsonSerializer.SerializeToElement(parameter.Value)
                ),
            }
        );
    }
}
