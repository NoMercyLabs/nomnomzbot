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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves <see cref="OperatorChatSender"/> sends AS THE LOGGED-IN OPERATOR (chat-client.md §3.1/§3.3): the Helix
/// request rides <see cref="TwitchHelixAuth.Operator"/> keyed by the operator's user id, and its body carries the
/// target channel's Twitch id plus the operator's OWN Twitch id as <c>sender_id</c> — never the bot. Missing
/// channel / missing Twitch identity fail cleanly (typed error, no Twitch call), never a false success.
/// </summary>
public sealed class OperatorChatSenderTests
{
    private static readonly Guid Operator = Guid.Parse("0197b2c0-0000-7000-8000-0000000000a1");
    private static readonly Guid Broadcaster = Guid.Parse("0197b2c0-0000-7000-8000-0000000000b2");

    [Fact]
    public async Task SendAsUserAsync_posts_as_the_operator_with_their_own_twitch_id_as_sender()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        TwitchHelixRequest? sent = null;
        transport
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Do<TwitchHelixRequest>(r => sent = r),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Accepted("tw-msg-9")));

        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity
            .GetTwitchChannelIdAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns("channel-777");
        identity
            .GetTwitchUserIdAsync(Operator, Arg.Any<CancellationToken>())
            .Returns("operator-42");

        OperatorChatSender sender = new(
            transport,
            identity,
            GrantedTokens(),
            NullLogger<OperatorChatSender>.Instance
        );

        Result<string> result = await sender.SendAsUserAsync(
            Operator,
            Broadcaster,
            "hey there",
            "reply-9"
        );

        // The answer carries Twitch's own message id, so the dashboard can match its pending line.
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tw-msg-9");

        // The request is the OPERATOR one — the transport resolves the operator's own token from OperatorUserId.
        sent.Should().NotBeNull();
        sent!.Auth.Should().Be(TwitchHelixAuth.Operator);
        sent.OperatorUserId.Should().Be(Operator);
        sent.OperatorScope.Should().Be("user:write:chat");
        sent.Method.Should().Be(HttpMethod.Post);
        sent.Path.Should().Be("chat/messages");

        // The body targets the channel and sends as the operator's OWN Twitch id — never the bot.
        Body(sent, "BroadcasterId").Should().Be("channel-777");
        Body(sent, "SenderId").Should().Be("operator-42");
        Body(sent, "Message").Should().Be("hey there");
        Body(sent, "ReplyParentMessageId").Should().Be("reply-9");
    }

    [Fact]
    public async Task SendAsUserAsync_fails_not_found_and_never_calls_twitch_when_the_channel_is_unknown()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity
            .GetTwitchChannelIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);

        OperatorChatSender sender = new(
            transport,
            identity,
            GrantedTokens(),
            NullLogger<OperatorChatSender>.Instance
        );

        Result result = await sender.SendAsUserAsync(Operator, Broadcaster, "hey there", null);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.NotFound);
        await transport
            .DidNotReceive()
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Any<TwitchHelixRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendAsUserAsync_fails_no_token_when_the_operator_has_no_linked_twitch_identity()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity
            .GetTwitchChannelIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns("channel-777");
        identity
            .GetTwitchUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);

        OperatorChatSender sender = new(
            transport,
            identity,
            GrantedTokens(),
            NullLogger<OperatorChatSender>.Instance
        );

        Result result = await sender.SendAsUserAsync(Operator, Broadcaster, "hey there", null);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.NoToken);
        await transport
            .DidNotReceive()
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Any<TwitchHelixRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendToTwitchChannelAsync_posts_on_the_viewers_own_token_to_an_off_bot_channel()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        TwitchHelixRequest? sent = null;
        transport
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Do<TwitchHelixRequest>(r => sent = r),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Accepted("tw-msg-10")));
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity.GetTwitchUserIdAsync(Operator, Arg.Any<CancellationToken>()).Returns("viewer-42");
        OperatorChatSender sender = new(
            transport,
            identity,
            GrantedTokens(),
            NullLogger<OperatorChatSender>.Instance
        );

        Result<string> result = await sender.SendToTwitchChannelAsync(
            Operator,
            "9001",
            "hello",
            null
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tw-msg-10");
        sent.Should().NotBeNull();
        sent!.Auth.Should().Be(TwitchHelixAuth.Operator);
        sent.OperatorUserId.Should().Be(Operator);
        sent.Path.Should().Be("chat/messages");
        Body(sent, "BroadcasterId").Should().Be("9001");
        Body(sent, "SenderId").Should().Be("viewer-42");
        Body(sent, "Message").Should().Be("hello");
        // An off-bot channel has no tenant, so no tenant lookup happens.
        await identity
            .DidNotReceive()
            .GetTwitchChannelIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendToTwitchChannelAsync_fails_missing_scope_naming_it_and_never_calls_twitch()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity.GetTwitchUserIdAsync(Operator, Arg.Any<CancellationToken>()).Returns("viewer-42");
        ITwitchTokenResolver tokens = Substitute.For<ITwitchTokenResolver>();
        tokens
            .HasUserScopeAsync(Operator, TwitchScopes.UserWriteChat, Arg.Any<CancellationToken>())
            .Returns(false);
        OperatorChatSender sender = new(
            transport,
            identity,
            tokens,
            NullLogger<OperatorChatSender>.Instance
        );

        Result result = await sender.SendToTwitchChannelAsync(Operator, "9001", "hello", null);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        result.ErrorMessage.Should().Contain("user:write:chat");
        await transport
            .DidNotReceive()
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Any<TwitchHelixRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_message_twitch_drops_for_automod_fails_with_the_automod_held_code()
    {
        ITwitchHelixTransport transport = Substitute.For<ITwitchHelixTransport>();
        transport
            .SendWithResultAsync<HelixSentChatMessage>(
                Arg.Any<TwitchHelixRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new HelixSentChatMessage
                    {
                        MessageId = string.Empty,
                        IsSent = false,
                        DropReason = new()
                        {
                            Code = TwitchErrorCodes.AutoModHeld,
                            Message = "AutoMod is holding the message for review.",
                        },
                    }
                )
            );
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        identity.GetTwitchUserIdAsync(Operator, Arg.Any<CancellationToken>()).Returns("viewer-42");
        OperatorChatSender sender = new(
            transport,
            identity,
            GrantedTokens(),
            NullLogger<OperatorChatSender>.Instance
        );

        Result<string> result = await sender.SendToTwitchChannelAsync(
            Operator,
            "9001",
            "hello",
            null
        );

        // Twitch answers 200 here; the send still did not happen, so it must not read as sent.
        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.AutoModHeld);
        result.ErrorMessage.Should().Be("AutoMod is holding the message for review.");
    }

    private static HelixSentChatMessage Accepted(string messageId) =>
        new() { MessageId = messageId, IsSent = true };

    private static ITwitchTokenResolver GrantedTokens()
    {
        ITwitchTokenResolver tokens = Substitute.For<ITwitchTokenResolver>();
        tokens
            .HasUserScopeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        return tokens;
    }

    private static string? Body(TwitchHelixRequest request, string property) =>
        request.Body!.GetType().GetProperty(property)!.GetValue(request.Body)?.ToString();
}
