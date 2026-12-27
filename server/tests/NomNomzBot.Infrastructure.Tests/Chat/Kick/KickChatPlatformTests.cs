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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// Moderation on Kick: it uses the streamer's token and channel id, the seam's seconds become Kick's
/// minutes (rounded up, 1–10080), and a non-numeric target makes no call. Who speaks in chat is proven in
/// <see cref="KickChatVoiceTests"/>.
/// </summary>
public sealed class KickChatPlatformTests
{
    private static readonly Guid Tenant = Guid.Parse("0192c000-0000-7000-8000-0000000000a1");
    private const long KickId = 12345;

    private static (KickChatPlatform Platform, IKickApiClient Client) Build(
        IBotModerationMarks? marks = null,
        ICurrentUserService? currentUser = null
    )
    {
        IKickAccessTokenProvider tokens = Substitute.For<IKickAccessTokenProvider>();
        tokens
            .GetAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(new KickAccess("kick-bearer-1", KickId));
        IKickApiClient client = Substitute.For<IKickApiClient>();
        client
            .TimeoutUserAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<long>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        client
            .UnbanUserAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<long>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        KickChatPlatform platform = new(
            tokens,
            client,
            Substitute.For<IApplicationDbContext>(),
            Substitute.For<IBotChatSendRefusalReporter>(),
            new(TimeProvider.System),
            marks ?? new BotModerationMarks(TimeProvider.System),
            currentUser ?? Substitute.For<ICurrentUserService>(),
            NullLogger<KickChatPlatform>.Instance
        );
        return (platform, client);
    }

    /// <summary>Kick signs a bot ban with the streamer's name, so the history must drop that name itself.</summary>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "StreamerGal")]
    public async Task A_kick_ban_reads_automatic_unless_a_signed_in_person_made_it(
        bool signedIn,
        string? recordedName
    )
    {
        BotModerationMarks marks = new(TimeProvider.System);
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.IsAuthenticated.Returns(signedIn);
        (KickChatPlatform platform, IKickApiClient client) = Build(marks, currentUser);
        client
            .BanUserAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<long>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        await platform.BanUserAsync(Tenant, "678", "spam");
        IModerationProjectionService projections = Substitute.For<IModerationProjectionService>();

        await new UserBannedProjectionHandler(projections, marks).HandleAsync(
            new()
            {
                Provider = AuthEnums.Platform.Kick,
                BroadcasterId = Tenant,
                TargetUserId = "678",
                TargetDisplayName = "BadActor",
                ModeratorUserId = "12345",
                ModeratorDisplayName = "StreamerGal",
            }
        );

        await projections
            .Received(1)
            .ApplyActionAsync(
                Tenant,
                "678",
                "ban",
                Arg.Any<DateTime>(),
                "12345",
                recordedName,
                null,
                null,
                AuthEnums.Platform.Kick,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_timeout_converts_the_seams_seconds_to_kick_minutes()
    {
        (KickChatPlatform platform, IKickApiClient client) = Build();

        await platform.TimeoutUserAsync(Tenant, "678", durationSeconds: 90, "spam");

        // 90s rounds UP to 2 minutes — Kick's floor is 1 minute and truncation would under-punish.
        await client
            .Received(1)
            .TimeoutUserAsync(
                "kick-bearer-1",
                KickId,
                678,
                2,
                "spam",
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(1, 1)] // sub-minute rounds up to Kick's floor
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(600, 10)]
    [InlineData(int.MaxValue, 10080)] // clamped to Kick's 7-day max
    public void Seconds_to_kick_minutes_is_ceiling_clamped(int seconds, int expectedMinutes)
    {
        KickChatPlatform.ToKickMinutes(seconds).Should().Be(expectedMinutes);
    }

    [Fact]
    public async Task An_unban_is_direct_by_user_id_no_ledger()
    {
        (KickChatPlatform platform, IKickApiClient client) = Build();

        ChatUnbanOutcome outcome = await platform.UnbanUserAsync(Tenant, "678");

        outcome.Should().Be(ChatUnbanOutcome.Success, "Kick confirmed the lift");
        await client
            .Received(1)
            .UnbanUserAsync("kick-bearer-1", KickId, 678, Arg.Any<CancellationToken>());
    }

    /// <summary>Kick's <c>NOT_FOUND</c> (nothing to lift) reports the DISTINCT
    /// <see cref="ChatUnbanOutcome.NotFound"/> outcome — never conflated with a generic failure.</summary>
    [Fact]
    public async Task An_unban_kick_reports_not_found_ReturnsNotFound()
    {
        (KickChatPlatform platform, IKickApiClient client) = Build();
        client
            .UnbanUserAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<long>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("The Kick resource was not found.", "NOT_FOUND"));

        ChatUnbanOutcome outcome = await platform.UnbanUserAsync(Tenant, "678");

        outcome.Should().Be(ChatUnbanOutcome.NotFound);
    }

    /// <summary>A non-numeric Kick user id is an honest <see cref="ChatUnbanOutcome.Failed"/>, never
    /// success, and never reaches the API.</summary>
    [Fact]
    public async Task An_unban_with_a_non_numeric_target_fails_honestly()
    {
        (KickChatPlatform platform, IKickApiClient client) = Build();

        ChatUnbanOutcome outcome = await platform.UnbanUserAsync(Tenant, "not-a-number");

        outcome.Should().Be(ChatUnbanOutcome.Failed);
        await client
            .DidNotReceiveWithAnyArgs()
            .UnbanUserAsync(default!, default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_non_numeric_target_is_an_honest_no_op()
    {
        // Kick user ids are integers — a foreign-platform id must not turn into a garbage API call.
        (KickChatPlatform platform, IKickApiClient client) = Build();

        await platform.BanUserAsync(Tenant, "not-a-number");

        await client
            .DidNotReceiveWithAnyArgs()
            .BanUserAsync(default!, default, default, default, Arg.Any<CancellationToken>());
    }
}
