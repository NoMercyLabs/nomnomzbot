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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.EventStore;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.EventStore;

/// <summary>
/// The journal row of a spoken line stays small. The audio of the line is a large <c>data:</c> URI (about 90 KB
/// per row on the live table), and only the live overlay needs it. The journal keeps the text, the voice and the
/// numbers, and drops the audio.
/// </summary>
public sealed class EventStoreSubscriberPayloadSizeTests
{
    private static TtsUtteranceDispatchedEvent SpokenLine(string audioUrl) =>
        new()
        {
            BroadcasterId = Guid.NewGuid(),
            Text = "hello chat",
            VoiceId = "en-US-AriaNeural",
            Provider = "edge",
            CharacterCount = 10,
            DurationMs = 1200,
            RequestedByTwitchUserId = "1234",
            DispatchMode = "self_host",
            ContentHash = "abc123",
            AudioUrl = audioUrl,
        };

    [Fact]
    public async Task Spoken_line_journal_payload_has_the_text_but_not_the_audio()
    {
        string audio = "data:audio/mpeg;base64," + new string('A', 120_000);
        IEventJournal journal = Substitute.For<IEventJournal>();
        AppendEventRequest? captured = null;
        journal
            .AppendAsync(
                Arg.Do<AppendEventRequest>(r => captured = r),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Failure<EventRecord>("not under test", "test")));
        IEventUpcasterRegistry upcasters = Substitute.For<IEventUpcasterRegistry>();
        upcasters.CurrentVersion(Arg.Any<string>()).Returns(1);
        EventStoreSubscriber subscriber = new(journal, upcasters);
        TtsUtteranceDispatchedEvent line = SpokenLine(audio);

        await subscriber.CaptureAsync(line);

        captured.Should().NotBeNull();
        captured!.PayloadJson.Should().Contain("hello chat");
        captured.PayloadJson.Should().Contain("en-US-AriaNeural");
        captured.PayloadJson.Should().Contain("abc123");
        captured.PayloadJson.Should().NotContain("data:audio");
        captured.PayloadJson.Should().NotContain("AudioUrl");
        captured.PayloadJson.Length.Should().BeLessThan(2_000);
        // The live overlay still gets the audio from the in-process event object.
        line.AudioUrl.Should().Be(audio);
    }
}
