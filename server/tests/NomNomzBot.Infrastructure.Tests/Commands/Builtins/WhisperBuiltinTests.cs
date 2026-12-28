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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Platform;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// <c>!whisper &lt;user&gt; &lt;message&gt;</c> (legacy parity, S068c) proves the REAL side effect: the
/// target login is actually resolved to a Twitch id via <see cref="ITwitchUsersApi"/>, and the Twitch
/// <see cref="IPlatformDirectMessageSender"/> is actually invoked with that id and the exact message —
/// not merely "no exception". Also proves the usage/notfound copy is tone-styled (S069h).
/// </summary>
public sealed class WhisperBuiltinTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-000000009903");

    private static BuiltinCommandContext Context(
        string args,
        string personality = PersonalityTone.Informative
    ) =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeringUserId = "mod-1",
            TriggeringUserDisplayName = "SomeMod",
            Args = args,
            Personality = personality,
        };

    private static TwitchUser Viewer1() =>
        new(
            Id: "999",
            Login: "viewer1",
            DisplayName: "Viewer1",
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UtcNow
        );

    [Fact]
    public async Task Resolves_the_target_login_and_sends_the_exact_message_to_the_real_provider_user_id()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(logins => logins.Single() == "viewer1"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer1()]));

        IPlatformDirectMessageSender twitchSender = Substitute.For<IPlatformDirectMessageSender>();
        twitchSender.Provider.Returns(AuthEnums.Platform.Twitch);
        twitchSender
            .SendAsync(Broadcaster, "999", "hey stop that", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        WhisperBuiltin sut = new(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> result = await sut.ExecuteAsync(Context("@viewer1 hey stop that"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain("Viewer1");

        await twitchSender
            .Received(1)
            .SendAsync(Broadcaster, "999", "hey stop that", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_full_daily_recipient_cap_sends_nothing_and_says_so()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer1()]));
        IPlatformDirectMessageSender twitchSender = Substitute.For<IPlatformDirectMessageSender>();
        twitchSender.Provider.Returns(AuthEnums.Platform.Twitch);
        WhisperRecipientCap cap = new(TimeProvider.System);
        for (int i = 0; i < WhisperRecipientCap.DailyNewRecipientLimit; i++)
            cap.TryAdmit($"other-{i}");

        WhisperBuiltin sut = new(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            cap,
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> result = await sut.ExecuteAsync(Context("@viewer1 hey stop that"));

        result
            .Value.Should()
            .Be(
                "The bot reached Twitch's daily limit of 40 new whisper recipients. Try again tomorrow."
            );
        await twitchSender
            .DidNotReceive()
            .SendAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_unknown_login_never_calls_the_dm_sender()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));

        IPlatformDirectMessageSender twitchSender = Substitute.For<IPlatformDirectMessageSender>();
        twitchSender.Provider.Returns(AuthEnums.Platform.Twitch);

        WhisperBuiltin sut = new(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> result = await sut.ExecuteAsync(Context("ghostuser hello"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain("Could not find");

        await twitchSender
            .DidNotReceive()
            .SendAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Missing_message_argument_never_looks_up_a_user()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        WhisperBuiltin sut = new(
            twitchUsers,
            [],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> result = await sut.ExecuteAsync(Context("viewer1"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain("Usage");

        await twitchUsers
            .DidNotReceive()
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sassy_tone_produces_a_different_usage_message_than_the_default_tone()
    {
        WhisperBuiltin sut = new(
            Substitute.For<ITwitchUsersApi>(),
            [],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> sassy = await sut.ExecuteAsync(Context("viewer1", PersonalityTone.Sassy));
        Result<string> informative = await sut.ExecuteAsync(Context("viewer1"));

        informative.Value.Should().Be("Usage: !whisper <user> <message>");
        sassy.Value.Should().NotBe(informative.Value);
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Sassy,
                BuiltinResponseSlots.Whisper.Key,
                BuiltinResponseSlots.Whisper.Usage
            )
            .Should()
            .Contain(sassy.Value);
    }

    [Fact]
    public async Task Sassy_tone_produces_a_different_not_found_message_than_the_default_tone()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));
        WhisperBuiltin sut = new(
            twitchUsers,
            [],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> sassy = await sut.ExecuteAsync(
            Context("ghostuser hello", PersonalityTone.Sassy)
        );
        Result<string> informative = await sut.ExecuteAsync(Context("ghostuser hello"));

        informative.Value.Should().Be("Could not find a Twitch user named \"ghostuser\".");
        sassy.Value.Should().NotBe(informative.Value);
    }

    [Fact]
    public async Task Sassy_tone_produces_a_different_twitch_unavailable_message_than_the_default_tone()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TwitchUser>>("TIMEOUT", "TIMEOUT"));
        WhisperBuiltin sut = new(
            twitchUsers,
            [],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> sassy = await sut.ExecuteAsync(
            Context("ghostuser hello", PersonalityTone.Sassy)
        );
        Result<string> informative = await sut.ExecuteAsync(Context("ghostuser hello"));

        informative.Value.Should().Be("Twitch did not answer just now — try again in a moment.");
        sassy.Value.Should().NotBe(informative.Value);
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Sassy,
                BuiltinResponseSlots.Whisper.Key,
                BuiltinResponseSlots.Whisper.TwitchUnavailable
            )
            .Should()
            .Contain(sassy.Value);
    }

    [Fact]
    public async Task Sassy_tone_produces_a_different_not_available_message_than_the_default_tone()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer1()]));
        // No DM senders bound for any provider -> the "not available" branch.
        WhisperBuiltin sut = new(
            twitchUsers,
            [],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        );

        Result<string> sassy = await sut.ExecuteAsync(
            Context("@viewer1 hey", PersonalityTone.Sassy)
        );
        Result<string> informative = await sut.ExecuteAsync(Context("@viewer1 hey"));

        informative.Value.Should().Be("Whispering isn't available right now.");
        sassy.Value.Should().NotBe(informative.Value);
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Sassy,
                BuiltinResponseSlots.Whisper.Key,
                BuiltinResponseSlots.Whisper.NotAvailable
            )
            .Should()
            .Contain(sassy.Value);
    }

    [Fact]
    public async Task The_success_line_is_the_sent_slot_and_a_channel_override_rewords_only_it()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer1()]));
        IPlatformDirectMessageSender twitchSender = Substitute.For<IPlatformDirectMessageSender>();
        twitchSender.Provider.Returns(AuthEnums.Platform.Twitch);
        twitchSender
            .SendAsync(Broadcaster, "999", "psst", Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        FakeChannelBuiltinReplies replies = new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.Whisper.Key,
            BuiltinResponseSlots.Whisper.Sent,
            "Shhh, {user} got it."
        );

        Result<string> plain = await new WhisperBuiltin(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        ).ExecuteAsync(Context("viewer1 psst"));
        Result<string> reworded = await new WhisperBuiltin(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(replies),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        ).ExecuteAsync(Context("viewer1 psst"));

        plain.Value.Should().Be("Whispered Viewer1.");
        reworded.Value.Should().Be("Shhh, Viewer1 got it.");
    }

    [Fact]
    public async Task A_refused_whisper_replies_from_the_sendfailed_slot_not_the_senders_error_text()
    {
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer1()]));
        IPlatformDirectMessageSender twitchSender = Substitute.For<IPlatformDirectMessageSender>();
        twitchSender.Provider.Returns(AuthEnums.Platform.Twitch);
        twitchSender
            .SendAsync(Broadcaster, "999", "psst", Arg.Any<CancellationToken>())
            .Returns(Result.Failure("raw transport detail", "SEND_FAILED"));

        Result<string> result = await new WhisperBuiltin(
            twitchUsers,
            [twitchSender],
            TestBuiltinComposer.Create(),
            TestMentionTargets.LoginsOnly(),
            new WhisperRecipientCap(TimeProvider.System),
            Substitute.For<IApplicationDbContext>()
        ).ExecuteAsync(Context("viewer1 psst"));

        result.Value.Should().Be("Could not whisper Viewer1.");
    }
}
