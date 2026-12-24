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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the two behaviours of the ban/timeout fix in <see cref="ModerationService"/>. (1) The broadcaster is
/// structurally un-moderatable: banning or timing out the channel owner's own Twitch id is rejected before any
/// Helix call and writes no local record — Twitch 400s such a request, so a local record would be a fake the
/// dashboard's banned-viewers list then displays. (2) Twitch enforcement happens FIRST: a local
/// <c>moderation_action</c> record is written only after Helix actually applied the ban, so a ban Twitch rejected
/// never shows up as if it had happened. Every assertion is on the resulting persisted state and on whether the
/// Twitch API was actually called — not merely that a call returned.
/// </summary>
public sealed class ModerationServiceBanTests
{
    private const string ActionRecordType = "moderation_action";
    private const string BroadcasterTwitchId = "1001";
    private const string ViewerTwitchId = "5005";

    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8a");

    // The logged-in operator whose OWN Twitch token now signs every dashboard moderation call (moderator_id = them).
    private static readonly Guid Operator = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000999");
    private static string BroadcasterId => Tenant.ToString();

    private static ModerationService NewService(
        ModerationServiceTestDbContext db,
        ITwitchModerationApi moderation
    ) =>
        new(
            db,
            moderation,
            Substitute.For<ITwitchModeratorsApi>(),
            Substitute.For<IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<IEventBus>(),
            Substitute.For<IChannelPlatformModerator>(),
            Substitute.For<ILowTrustStatusService>()
        );

    /// <summary>A tenant channel whose broadcaster Twitch id is <see cref="BroadcasterTwitchId"/>.</summary>
    private static async Task SeedChannelAsync(ModerationServiceTestDbContext db)
    {
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = BroadcasterTwitchId,
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        await db.SaveChangesAsync();
    }

    private static Result<TwitchBanResult> TwitchSuccess(string targetTwitchUserId) =>
        Result.Success(
            new TwitchBanResult(
                BroadcasterTwitchId,
                BroadcasterTwitchId,
                targetTwitchUserId,
                DateTimeOffset.UtcNow,
                EndTime: null
            )
        );

    // ─── (1) Broadcaster guard: no Helix call, no record ──────────────────────

    [Fact]
    public async Task BanAsync_TargetingTheBroadcaster_IsRejectedAndNeitherCallsTwitchNorRecords()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();

        // Target id == the channel's own broadcaster Twitch id.
        Result<ModerationActionResult> result = await NewService(db, moderation)
            .BanAsync(BroadcasterId, Operator, BroadcasterTwitchId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("CANNOT_MODERATE_BROADCASTER");

        // No fake record was written…
        (await db.Records.CountAsync())
            .Should()
            .Be(0);
        // …and Twitch was never asked to ban the owner (guard short-circuits before the operator Helix call).
        await moderation
            .Received(0)
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TimeoutAsync_TargetingTheBroadcaster_IsRejectedAndNeitherCallsTwitchNorRecords()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .TimeoutAsync(BroadcasterId, Operator, BroadcasterTwitchId, durationSeconds: 600);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("CANNOT_MODERATE_BROADCASTER");

        (await db.Records.CountAsync()).Should().Be(0);
        await moderation
            .Received(0)
            .TimeoutAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // ─── (2) Twitch-first success: record written only after Helix applied it ──

    [Fact]
    public async Task BanAsync_WhenTwitchApplies_RecordsExactlyOneActionForTheModLog()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);

        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(TwitchSuccess(ViewerTwitchId));

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .BanAsync(BroadcasterId, Operator, ViewerTwitchId, reason: "spam");

        result.IsSuccess.Should().BeTrue();

        // Twitch was actually asked to ban this viewer AS THE OPERATOR — signed with the operator's own id
        // (moderator_id) against the channel's RAW broadcaster Twitch id, not the tenant Guid.
        await moderation
            .Received(1)
            .BanAsOperatorAsync(
                Operator,
                BroadcasterTwitchId,
                ViewerTwitchId,
                "spam",
                Arg.Any<CancellationToken>()
            );

        // Exactly one action record, of the right type, naming the ban and the target id — this feeds the mod
        // action log. (The dashboard's *banned-users* list is read live from Twitch, not from these rows; that
        // is covered by ModerationServiceTwitchReadsTests.)
        List<Record> records = await db
            .Records.Where(r => r.RecordType == ActionRecordType)
            .ToListAsync();
        records.Should().ContainSingle();
        Record record = records.Single();
        record.BroadcasterId.Should().Be(Tenant);
        record.Data.Should().Contain("ban");
        record.Data.Should().Contain(ViewerTwitchId);
    }

    // ─── (2) No fake record when Twitch rejects the ban ───────────────────────

    [Fact]
    public async Task BanAsync_WhenTwitchRejects_SurfacesTheErrorAndWritesNoRecord()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);

        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchBanResult>("Twitch request failed (400).", "twitch_error")
            );

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .BanAsync(BroadcasterId, Operator, ViewerTwitchId, reason: "spam");

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Twitch request failed (400).");
        result.ErrorCode.Should().Be("twitch_error");

        // Twitch was asked (and refused) — but nothing was recorded, so the banned list stays empty.
        (await db.Records.CountAsync())
            .Should()
            .Be(0);
    }

    // ─── Unban follows the same law: Twitch first, record only what Twitch actually did ──

    [Fact]
    public async Task UnbanAsync_WhenTwitchClears_RecordsExactlyOneUnban()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .UnbanAsOperatorAsync(
                Operator,
                BroadcasterTwitchId,
                ViewerTwitchId,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .UnbanAsync(BroadcasterId, Operator, ViewerTwitchId);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        Record record = await db.Records.SingleAsync();
        record.RecordType.Should().Be(ActionRecordType);
        record.Data.Should().Contain("unban");
    }

    [Fact]
    public async Task UnbanAsync_WhenTwitchRefuses_SurfacesTheErrorAndWritesNoRecord()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .UnbanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("Twitch request failed (401).", "unauthorized"));

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .UnbanAsync(BroadcasterId, Operator, ViewerTwitchId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("unauthorized");
        // A refused unban is not an unban: the mod log must not say it happened.
        (await db.Records.CountAsync())
            .Should()
            .Be(0);
    }

    // ─── S012: a timeout with no usable duration must NEVER fall through to a ban ──

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-5)]
    public async Task TimeoutAsync_WithZeroOrNegativeDuration_IsRejectedAndNeitherCallsTwitchNorRecords(
        int durationSeconds
    )
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);
        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .TimeoutAsync(BroadcasterId, Operator, ViewerTwitchId, durationSeconds);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");

        // Pre-fix, this path called TimeoutAsOperatorAsync with the caller-supplied value as-is (no guard
        // existed), forwarding 0/negative straight to Twitch. Prove NO Helix call was made at all now.
        await moderation
            .Received(0)
            .TimeoutAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        (await db.Records.CountAsync()).Should().Be(0);
    }

    /// <summary>
    /// The dashboard's <c>actions/ban</c> endpoint (chat-client.md §3.5) dispatches to
    /// <see cref="ModerationService.BanAsync"/> when <c>DurationSeconds</c> is absent and to
    /// <see cref="ModerationService.TimeoutAsync"/> only when it is present — an omitted duration on THIS
    /// endpoint is the endpoint's own explicit "ban" contract (its XML doc says so), never a parse failure
    /// reinterpreted as permanent. Prove the explicit permanent-ban path still bans with no duration threaded
    /// through the guard added for S012.
    /// </summary>
    [Fact]
    public async Task BanAsync_WithNoDurationSupplied_StillIssuesAnExplicitPermanentBan()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);

        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(TwitchSuccess(ViewerTwitchId));

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .BanAsync(BroadcasterId, Operator, ViewerTwitchId, reason: "explicit ban");

        result.IsSuccess.Should().BeTrue();
        await moderation
            .Received(1)
            .BanAsOperatorAsync(
                Operator,
                BroadcasterTwitchId,
                ViewerTwitchId,
                "explicit ban",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TimeoutAsync_WithAReason_SendsItToTwitchAndWritesItToTheModLogRow()
    {
        await using ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        await SeedChannelAsync(db);

        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .TimeoutAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(TwitchSuccess(ViewerTwitchId));

        Result<ModerationActionResult> result = await NewService(db, moderation)
            .TimeoutAsync(BroadcasterId, Operator, ViewerTwitchId, 3600, reason: "Spam");

        result.IsSuccess.Should().BeTrue();
        await moderation
            .Received(1)
            .TimeoutAsOperatorAsync(
                Operator,
                BroadcasterTwitchId,
                ViewerTwitchId,
                3600,
                "Spam",
                Arg.Any<CancellationToken>()
            );

        Record record = (
            await db.Records.Where(r => r.RecordType == ActionRecordType).ToListAsync()
        ).Single();
        using System.Text.Json.JsonDocument data = System.Text.Json.JsonDocument.Parse(record.Data);
        data.RootElement.GetProperty("Reason").GetString().Should().Be("Spam");
        data.RootElement.GetProperty("DurationSeconds").GetInt32().Should().Be(3600);
        data.RootElement.GetProperty("Action").GetString().Should().Be("timeout");
    }
}
