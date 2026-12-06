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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// <c>send_random_message</c> runs through the real <see cref="PipelineEngine"/>: one line of the list reaches
/// the chat, rendered, never the same line twice in a row; an empty list fails the step.
/// </summary>
public sealed class SendRandomMessageActionTests
{
    private static readonly Guid Channel = Guid.Parse("019f2b00-3333-7000-8000-000000000001");

    private sealed class NameResolver : ITemplateResolver
    {
        public string Resolve(string template, IDictionary<string, string> variables) =>
            template.Replace("{{user.name}}", "Stoney", StringComparison.Ordinal);

        public Task<string> ResolveAsync(
            string template,
            IDictionary<string, string> seedVariables,
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Resolve(template, seedVariables));
    }

    private static (PipelineEngine Engine, IChatProvider Chat) CreateEngine()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        chat.SendMessageAsBroadcasterAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NameResolver resolver = new();
        PipelineEngine engine = new(
            Substitute.For<IApplicationDbContext>(),
            registry,
            [new SendRandomMessageAction(chat, resolver, TestReplyDispatcher.OverProvider(chat))],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        return (engine, chat);
    }

    private static PipelineRequest Request(string json) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "u1",
            TriggeredByDisplayName = "TestUser",
            PipelineJson = json,
            MessageId = "m1",
            RawMessage = "",
        };

    private static List<string> SentLines(IChatProvider chat) =>
        [
            .. chat.ReceivedCalls()
                .Where(call => call.GetMethodInfo().Name == nameof(IChatProvider.SendMessageAsync))
                .Select(call => (string)call.GetArguments()[1]!),
        ];

    [Fact]
    public async Task OneRun_SendsExactlyOneOfTheLines_Rendered()
    {
        (PipelineEngine engine, IChatProvider chat) = CreateEngine();
        const string json = /*lang=json*/
            """{"steps":[{"action":{"type":"send_random_message","messages":["a {{user.name}}","b"]}}]}""";

        PipelineExecutionResult result = await engine.ExecuteAsync(Request(json));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        result.RepliedToChat.Should().BeTrue();
        List<string> sent = SentLines(chat);
        sent.Should().HaveCount(1);
        sent[0].Should().BeOneOf("a Stoney", "b");
    }

    [Fact]
    public async Task TwoRunsInARow_NeverSendTheSameLineTwice()
    {
        (PipelineEngine engine, IChatProvider chat) = CreateEngine();
        const string json = /*lang=json*/
            """{"steps":[{"action":{"type":"send_random_message","messages":["first","second"]}}]}""";

        for (int i = 0; i < 20; i++)
            await engine.ExecuteAsync(Request(json));

        List<string> sent = SentLines(chat);
        sent.Should().HaveCount(20);
        for (int i = 1; i < sent.Count; i++)
            sent[i].Should().NotBe(sent[i - 1], "the picker never repeats the previous line");
    }

    [Fact]
    public async Task EmptyList_FailsTheStep_WithAClearMessage()
    {
        (PipelineEngine engine, IChatProvider chat) = CreateEngine();
        const string json = /*lang=json*/
            """{"steps":[{"action":{"type":"send_random_message","messages":["", "  "]}}]}""";

        PipelineExecutionResult result = await engine.ExecuteAsync(Request(json));

        result.Outcome.Should().NotBe(PipelineOutcome.Completed);
        result
            .StepLogs.Should()
            .ContainSingle()
            .Which.ErrorMessage.Should()
            .Contain("send_random_message requires at least one line in 'messages'");
        SentLines(chat).Should().BeEmpty();
    }

    [Fact]
    public async Task ReplyTargetNone_SendsNothingToChat()
    {
        (PipelineEngine engine, IChatProvider chat) = CreateEngine();
        const string json = /*lang=json*/
            """{"steps":[{"action":{"type":"send_random_message","messages":["a","b"],"reply_target":"none"}}]}""";

        await engine.ExecuteAsync(Request(json));

        SentLines(chat).Should().BeEmpty();
    }

    [Fact]
    public async Task SenderBroadcaster_PostsAsTheStreamer()
    {
        (PipelineEngine engine, IChatProvider chat) = CreateEngine();
        const string json = /*lang=json*/
            """{"steps":[{"action":{"type":"send_random_message","messages":["only"],"sender":"broadcaster"}}]}""";

        await engine.ExecuteAsync(Request(json));

        await chat.Received(1)
            .SendMessageAsBroadcasterAsync(Channel, "only", Arg.Any<CancellationToken>());
        SentLines(chat).Should().BeEmpty();
    }
}
