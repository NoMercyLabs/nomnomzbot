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
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A chat line AutoMod held ("!telsell Dick") reaches no command while it is held. When a moderator then
/// approves it, the line is handled once, as if it arrived now: the command runs with the raw text and the
/// line lands in the history. A denied line never runs. The approval reaches only the command path and the
/// history: the other chat handlers (moderation, spam, activity) saw the line once and do not see it again.
/// </summary>
public sealed class ChatMessageHandlerHeldApprovalTests
{
    [Fact]
    public async Task Pending_held_line_runs_no_command()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;

        await f.DeliverAsync();

        f.Executed.Should().BeEmpty();
        (await f.HistoryAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Approved_held_line_runs_the_command_once_with_the_raw_text()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();

        f.Hold.Held = false;
        await f.ApproveAsync();

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        f.Executed[0].MessageId.Should().Be("msg-held");
        (await f.HistoryAsync())
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Be(ChatLineBusFixture.LineText);
    }

    [Fact]
    public async Task A_bot_line_that_reads_as_a_command_runs_nothing_and_reaches_only_the_history()
    {
        ChatLineBusFixture f = new();

        await f.Bus.PublishAsync(BotChatLineReceivedEvent.Of(f.Line()), CancellationToken.None);

        f.Executed.Should().BeEmpty();
        f.OtherHandler.Calls.Should().Be(0, "points, moderation and games listen to viewer lines");
        ChatMessage row = (await f.HistoryAsync()).Should().ContainSingle().Subject;
        row.Message.Should().Be(ChatLineBusFixture.LineText);
        row.BotReplyKind.Should().Be(BotReplyKinds.NeedToKnow);
    }

    [Fact]
    public async Task Approval_does_not_hand_the_line_to_the_other_chat_handlers_again()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();

        f.Hold.Held = false;
        await f.ApproveAsync();

        f.Executed.Should().ContainSingle();
        f.OtherHandler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Approval_between_the_hold_check_and_the_drop_still_runs_the_line_once()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        // The approval lands after the chat path read "held" and before it remembers the line.
        f.Hold.AfterNextCheck = () =>
        {
            f.Hold.Held = false;
            return f.ApproveAsync();
        };

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        (await f.HistoryAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Redelivery_during_the_first_deliverys_hold_check_never_runs_the_line_twice()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        // Delivery 1 has read "held". Then the approval lands (nothing remembered yet, so it replays nothing),
        // and a redelivery of the same message reads "not held" and runs the line.
        f.Hold.AfterNextCheck = async () =>
        {
            f.Hold.Held = false;
            await f.ApproveAsync();
            await f.DeliverAsync();
        };

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Redelivery_while_the_approved_line_runs_runs_nothing_more()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();
        f.Hold.Held = false;
        f.DuringFirstRun = f.DeliverAsync;

        await f.ApproveAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Approved_delivery_before_the_replay_runs_the_line_once()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();
        f.Hold.Held = false;

        await f.DeliverAsync();
        await f.ApproveAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Denied_held_line_never_runs()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();

        // A denial publishes no approval event; the row stays held.
        await f.DeliverAsync();

        f.Executed.Should().BeEmpty();
        (await f.HistoryAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Second_delivery_of_the_approved_message_runs_nothing_more()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();
        f.Hold.Held = false;
        await f.ApproveAsync();

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Approval_of_a_line_the_bot_never_dropped_replays_nothing()
    {
        ChatLineBusFixture f = new();

        await f.ApproveAsync();

        f.Executed.Should().BeEmpty();
        f.OtherHandler.Calls.Should().Be(0);
        (await f.HistoryAsync()).Should().BeEmpty();
    }
}
