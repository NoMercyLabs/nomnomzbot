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

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A command that waits (the owner's !raid pipeline waits 88 seconds) must not hold its own chat line back:
/// the line is stored and handed to every other chat handler (the dashboard feed among them) while the command
/// still runs. A held line still reaches no handler early.
/// </summary>
public sealed class ChatMessageHandlerLongCommandTests
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_line_whose_command_waits_is_stored_and_handed_on_before_the_command_ends()
    {
        TaskCompletionSource gate = NewGate();
        ChatLineBusFixture f = new() { CommandGate = gate };

        Task delivery = f.DeliverAsync();
        await f.CommandStarted.Task.WaitAsync(StartTimeout);
        try
        {
            delivery.IsCompleted.Should().BeFalse("the command is still waiting");
            (await f.HistoryAsync())
                .Should()
                .ContainSingle()
                .Which.Message.Should()
                .Be(ChatLineBusFixture.LineText);
            f.OtherHandler.Calls.Should().Be(1);
        }
        finally
        {
            gate.SetResult();
            await delivery;
        }

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
    }

    [Fact]
    public async Task An_approved_held_line_whose_command_waits_is_stored_before_the_command_ends()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        await f.DeliverAsync();
        f.Hold.Held = false;
        TaskCompletionSource gate = NewGate();
        f.CommandGate = gate;

        Task approval = f.ApproveAsync();
        await f.CommandStarted.Task.WaitAsync(StartTimeout);
        try
        {
            approval.IsCompleted.Should().BeFalse("the command is still waiting");
            (await f.HistoryAsync()).Should().ContainSingle();
        }
        finally
        {
            gate.SetResult();
            await approval;
        }

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task An_approval_after_the_feed_skipped_the_held_line_replays_it_to_the_history_and_the_command()
    {
        ChatLineBusFixture f = new();
        f.Hold.Held = true;
        // The history has skipped the held line; the approval lands before the command handler looks at it.
        f.OtherHandler.OnNextLine = () =>
        {
            f.Hold.Held = false;
            return f.ApproveAsync();
        };

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        (await f.HistoryAsync()).Should().ContainSingle();
    }

    private static TaskCompletionSource NewGate() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
