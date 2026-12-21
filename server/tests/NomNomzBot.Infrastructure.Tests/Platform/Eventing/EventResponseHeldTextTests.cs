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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// WP-MOD-09: the event-response executor is the one place every trigger source sends through, so it is where
/// held viewer text is stopped. A viewer's words that moderation still holds never reach chat, the overlay or
/// speech, whichever caller handed them in; when the held check itself fails, the words are dropped too.
/// </summary>
public sealed class EventResponseHeldTextTests
{
    private static readonly Guid Tenant = Guid.Parse("019f3a00-2222-7000-8000-000000000001");
    private const string EventKey = "channel.cheer";
    private const string ViewerTwitchId = "tw-viewer-9";
    private const string HeldWords = "some held slur";

    private static (
        EventResponseExecutor Executor,
        SupporterTestDbContext Db,
        IChatProvider Chat,
        ITtsDispatchService Tts,
        IEventResponseOverlayNotifier Overlay
    ) Build(IHeldTextService heldText)
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string template = call.ArgAt<string>(0);
                foreach (
                    KeyValuePair<string, string> pair in call.ArgAt<IDictionary<string, string>>(1)
                )
                    template = template.Replace("{" + pair.Key + "}", pair.Value);
                return Task.FromResult(template);
            });
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        IEventResponseOverlayNotifier overlay = Substitute.For<IEventResponseOverlayNotifier>();
        EventResponseExecutor executor = new(
            db,
            Substitute.For<IPipelineEngine>(),
            templates,
            TestReplyDispatcher.OverProvider(chat),
            new OutboundSanctionAccessor(),
            overlay,
            tts,
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance,
            heldText
        );
        return (executor, db, chat, tts, overlay);
    }

    private static async Task SeedAsync(SupporterTestDbContext db, string responseType)
    {
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = EventKey,
                ResponseType = responseType,
                Message = "Thanks {user}! {message}",
                IsEnabled = true,
                SpeakWithTts = true,
            }
        );
        await db.SaveChangesAsync();
    }

    private static Dictionary<string, string> CheerVariables() =>
        new() { ["user"] = "viewer", ["message"] = HeldWords };

    private static IHeldTextService HeldService(bool held)
    {
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsChatLineHeldAsync(
                Tenant,
                ViewerTwitchId,
                HeldWords,
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(held);
        return heldText;
    }

    private static List<string> ChatLines(IChatProvider chat) =>
        [
            .. chat.ReceivedCalls()
                .Where(c => c.GetMethodInfo().Name == nameof(IChatProvider.SendMessageAsync))
                .Select(c => (string)c.GetArguments()[1]!),
        ];

    private static List<string> SpokenTexts(ITtsDispatchService tts) =>
        [
            .. tts.ReceivedCalls()
                .Where(c => c.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync))
                .Select(c => ((TtsSpeakRequest)c.GetArguments()[0]!).Text),
        ];

    [Fact]
    public async Task Held_viewer_words_in_an_event_response_never_reach_chat_or_speech()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            ITtsDispatchService tts,
            _
        ) = Build(HeldService(held: true));
        await SeedAsync(db, "chat_message");

        await executor.ExecuteAsync(Tenant, EventKey, ViewerTwitchId, "viewer", CheerVariables());

        ChatLines(chat).Should().ContainSingle().Which.Should().Be("Thanks viewer! ");
        SpokenTexts(tts).Should().NotContain(text => text.Contains(HeldWords));
    }

    [Fact]
    public async Task Held_viewer_words_never_reach_the_overlay()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            _,
            _,
            IEventResponseOverlayNotifier overlay
        ) = Build(HeldService(held: true));
        await SeedAsync(db, "overlay");

        await executor.ExecuteAsync(Tenant, EventKey, ViewerTwitchId, "viewer", CheerVariables());

        await overlay
            .Received(1)
            .NotifyAsync(
                Tenant,
                EventKey,
                "Thanks viewer! ",
                Arg.Any<Dictionary<string, string>>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_failing_held_check_drops_the_viewer_words_and_keeps_the_announcement()
    {
        IHeldTextService broken = Substitute.For<IHeldTextService>();
        broken
            .IsChatLineHeldAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException("database down"));
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(broken);
        await SeedAsync(db, "chat_message");

        await executor.ExecuteAsync(Tenant, EventKey, ViewerTwitchId, "viewer", CheerVariables());

        ChatLines(chat).Should().ContainSingle().Which.Should().Be("Thanks viewer! ");
    }

    [Fact]
    public async Task Viewer_words_that_are_not_held_are_said_as_written()
    {
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(HeldService(held: false));
        await SeedAsync(db, "chat_message");

        await executor.ExecuteAsync(Tenant, EventKey, ViewerTwitchId, "viewer", CheerVariables());

        ChatLines(chat).Should().ContainSingle().Which.Should().Be($"Thanks viewer! {HeldWords}");
    }

    [Fact]
    public async Task The_callers_variables_are_left_as_they_were()
    {
        (EventResponseExecutor executor, SupporterTestDbContext db, _, _, _) = Build(
            HeldService(held: true)
        );
        await SeedAsync(db, "chat_message");
        Dictionary<string, string> variables = CheerVariables();

        await executor.ExecuteAsync(Tenant, EventKey, ViewerTwitchId, "viewer", variables);

        variables["message"].Should().Be(HeldWords);
    }
}
