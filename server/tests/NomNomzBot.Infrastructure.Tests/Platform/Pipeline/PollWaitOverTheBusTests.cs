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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Community.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// A pipeline starts a poll, waits for its end and uses the winner. The poll end goes through the real event
/// bus, the real handler, the real engine and the production database context; only Twitch is a stand-in.
/// </summary>
public sealed class PollWaitOverTheBusTests
{
    private const string OwnPoll = "poll-1";

    /// <summary>Stands where a raid or a chat line would stand, and keeps what that step can read.</summary>
    private sealed class ReadResultAction(List<string> sink) : ICommandAction
    {
        public string ActionType => "read_result";
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            sink.Add($"{ctx.Variables["poll.winner"]}|{ctx.Variables["poll.outcome"]}");
            return Task.FromResult(ActionResult.Success());
        }
    }

    private sealed class Harness : IDisposable
    {
        private readonly RealCommandsDb _database = new();
        private readonly ServiceProvider _provider;
        private readonly Guid _pipelineId = Guid.NewGuid();

        public Harness()
        {
            ITwitchPollsApi polls = Substitute.For<ITwitchPollsApi>();
            polls
                .CreatePollAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<CreatePollRequest>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(call => Result.Success(Started(call.Arg<CreatePollRequest>())));
            ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
            resolver
                .ResolveAsync(
                    Arg.Any<string>(),
                    Arg.Any<IDictionary<string, string>>(),
                    Arg.Any<Guid?>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(call => Task.FromResult(call.Arg<string>()));
            IChannelRegistry registry = Substitute.For<IChannelRegistry>();
            registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
            LiveOpsService liveOps = new(
                polls,
                Substitute.For<ITwitchPredictionsApi>(),
                Substitute.For<ITwitchStreamsApi>(),
                new TtsProfanityCensor()
            );

            ServiceCollection services = new();
            services.AddSingleton<IApplicationDbContext>(_database.Db);
            services.AddSingleton(registry);
            services.AddSingleton(resolver);
            services.AddSingleton<IReplyDispatcher>(
                TestReplyDispatcher.OverProvider(Substitute.For<IChatProvider>())
            );
            services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
            services.AddSingleton(Substitute.For<IEventResponseOverlayNotifier>());
            services.AddSingleton(Substitute.For<ITtsDispatchService>());
            services.AddSingleton(Substitute.For<ICommandInvoker>());
            services.AddSingleton(Substitute.For<IChannelOnboardingGate>());
            services.AddSingleton<ICommandAction>(new StartPollAction(liveOps));
            services.AddSingleton<ICommandAction>(new WaitForEventAction(resolver));
            services.AddSingleton<ICommandAction>(new ReadResultAction(Read));
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
            services.AddSingleton<IPipelineEngine, PipelineEngine>();
            services.AddSingleton<IEventResponseExecutor, EventResponseExecutor>();
            services.AddSingleton<EventLogger>();
            services.AddSingleton<DetachedWork>();
            services.AddSingleton<IEventBus, EventBus>();
            services.AddSingleton<IEventHandler<PollEndedEvent>, PollEndedHandler>();
            _provider = services.BuildServiceProvider();
        }

        /// <summary>What the step after the wait read, one line per time it ran.</summary>
        public List<string> Read { get; } = [];

        public async Task StartPollAndWaitAsync()
        {
            _database.Db.Pipelines.Add(
                new()
                {
                    Id = _pipelineId,
                    BroadcasterId = RealCommandsDb.Channel,
                    Name = "Vote and raid",
                }
            );
            _database.Db.PipelineSteps.AddRange(
                Step(
                    0,
                    "start_poll",
                    """{"type":"start_poll","title":"Who next?","choices":["streamer_one","streamer_two"]}"""
                ),
                Step(
                    1,
                    "wait_for_event",
                    """{"type":"wait_for_event","event_name":"channel.poll.end"}"""
                ),
                Step(2, "read_result", """{"type":"read_result"}""")
            );
            await _database.Db.SaveChangesAsync();

            PipelineExecutionResult run = await _provider
                .GetRequiredService<IPipelineEngine>()
                .ExecuteAsync(
                    new()
                    {
                        BroadcasterId = RealCommandsDb.Channel,
                        PipelineId = _pipelineId,
                        TriggeredByUserId = "tw-owner-c5",
                        TriggeredByDisplayName = "Reuse",
                    }
                );
            run.Outcome.Should().Be(PipelineOutcome.Suspended, run.ErrorMessage);
        }

        public Task EndPollAsync(string pollId, string status, int firstVotes, int secondVotes) =>
            _provider
                .GetRequiredService<IEventBus>()
                .PublishAsync(
                    new PollEndedEvent
                    {
                        BroadcasterId = RealCommandsDb.Channel,
                        OccurredAt = DateTimeOffset.UtcNow,
                        PollId = pollId,
                        Title = "Who next?",
                        Status = status,
                        Choices =
                        [
                            new("c1", "streamer_one", firstVotes, 0),
                            new("c2", "streamer_two", secondVotes, 0),
                        ],
                    }
                );

        public Task<string> RunStatusAsync() =>
            _database
                .Db.PipelineRunStates.AsNoTracking()
                .Where(state => state.PipelineId == _pipelineId)
                .Select(state => state.Status)
                .SingleAsync();

        public void Dispose()
        {
            _provider.Dispose();
            _database.Dispose();
        }

        private PipelineStep Step(int order, string actionType, string config) =>
            new()
            {
                Id = Guid.NewGuid(),
                PipelineId = _pipelineId,
                BroadcasterId = RealCommandsDb.Channel,
                Order = order,
                ActionType = actionType,
                ConfigJson = config,
            };

        private static TwitchPoll Started(CreatePollRequest request) =>
            new(
                Id: OwnPoll,
                BroadcasterId: "tw-channel-c5",
                BroadcasterName: "Reuse",
                BroadcasterLogin: "reuse",
                Title: request.Title,
                Choices:
                [
                    .. request.Choices.Select(choice => new TwitchPollChoice(
                        choice.Title,
                        choice.Title,
                        0,
                        0,
                        0
                    )),
                ],
                BitsVotingEnabled: false,
                BitsPerVote: 0,
                ChannelPointsVotingEnabled: false,
                ChannelPointsPerVote: 0,
                Status: "ACTIVE",
                Duration: 120,
                StartedAt: DateTimeOffset.UnixEpoch,
                EndedAt: null
            );
    }

    [Theory]
    [InlineData("completed", 5, 2, "streamer_one|winner")]
    [InlineData("completed", 5, 5, "|tie")]
    [InlineData("completed", 0, 0, "|no_votes")]
    [InlineData("terminated", 5, 2, "streamer_one|winner")]
    public async Task The_waiting_run_goes_on_with_the_result_of_its_poll(
        string status,
        int firstVotes,
        int secondVotes,
        string expected
    )
    {
        using Harness harness = new();
        await harness.StartPollAndWaitAsync();

        await harness.EndPollAsync(OwnPoll, status, firstVotes, secondVotes);

        harness.Read.Should().Equal(expected);
        (await harness.RunStatusAsync()).Should().Be("completed");
    }

    [Fact]
    public async Task The_end_of_another_poll_leaves_the_run_waiting_for_its_own()
    {
        using Harness harness = new();
        await harness.StartPollAndWaitAsync();

        await harness.EndPollAsync("poll-0", "archived", 1, 9);

        harness.Read.Should().BeEmpty();
        (await harness.RunStatusAsync()).Should().Be("suspended");

        await harness.EndPollAsync(OwnPoll, "completed", 5, 2);

        harness.Read.Should().Equal("streamer_one|winner");
    }
}
