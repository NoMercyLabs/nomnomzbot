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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Infrastructure.Community.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Community.PipelineActions;

/// <summary>The step publishes on the streamer's own YouTube channel, so it is private and once by default.</summary>
public sealed class ClipToYouTubeActionTests : IDisposable
{
    private const string ClipId = "BraveClip-abc_123";

    private readonly IYouTubeClipUploadService _youTube =
        Substitute.For<IYouTubeClipUploadService>();
    private readonly MoneyHistoryFixture _database;

    public ClipToYouTubeActionTests() =>
        _database = new(services => services.AddSingleton(_youTube));

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_step_without_a_visibility_uploads_a_private_video()
    {
        YouTubeAnswers(YouTubeClipUploadOutcome.Uploaded);

        ActionResult sent = await RunAsync("message-1");

        sent.Succeeded.Should().BeTrue(sent.ErrorMessage);
        await _youTube
            .Received(1)
            .UploadAsync(
                MoneyHistoryFixture.Channel,
                ClipId,
                Arg.Is<YouTubeClipUploadRequest>(request =>
                    request.Privacy == YouTubeVideoPrivacy.Private
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_same_message_uploads_the_clip_once()
    {
        YouTubeAnswers(YouTubeClipUploadOutcome.Uploaded);

        await RunAsync("message-1");
        ActionResult repeat = await RunAsync("message-1");

        repeat.Succeeded.Should().BeFalse();
        UploadCount().Should().Be(1);
    }

    [Fact]
    public async Task A_refused_upload_fails_the_step_and_can_be_tried_again()
    {
        YouTubeAnswers(YouTubeClipUploadOutcome.ClipUnavailable);
        ActionResult refused = await RunAsync("message-1");
        YouTubeAnswers(YouTubeClipUploadOutcome.Uploaded);
        ActionResult sent = await RunAsync("message-1");

        refused.Succeeded.Should().BeFalse();
        sent.Succeeded.Should().BeTrue(sent.ErrorMessage);
    }

    private int UploadCount() =>
        _youTube
            .ReceivedCalls()
            .Count(call =>
                call.GetMethodInfo().Name == nameof(IYouTubeClipUploadService.UploadAsync)
            );

    private void YouTubeAnswers(string outcome) =>
        _youTube
            .UploadAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<YouTubeClipUploadRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new YouTubeClipUploadDto(
                        outcome,
                        "video-1",
                        "https://www.youtube.com/watch?v=video-1",
                        UploadsLeftToday: 99
                    )
                )
            );

    // Each call is a new run in a new scope, as when the same trigger is delivered again.
    private async Task<ActionResult> RunAsync(string messageId)
    {
        using IServiceScope scope = _database.Services.CreateScope();
        ClipToYouTubeAction action = ActivatorUtilities.CreateInstance<ClipToYouTubeAction>(
            scope.ServiceProvider
        );
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = "9001",
            TriggeredByDisplayName = "viewer9001",
            MessageId = messageId,
            RawMessage = "!clip",
        };

        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = action.ActionType,
                Parameters = new()
                {
                    ["clip"] = JsonSerializer.SerializeToElement(
                        $"https://clips.twitch.tv/{ClipId}"
                    ),
                    ["title"] = JsonSerializer.SerializeToElement("A good moment"),
                },
            }
        );
    }
}
