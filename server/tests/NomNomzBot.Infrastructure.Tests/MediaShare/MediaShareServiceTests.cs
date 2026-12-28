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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

/// <summary>
/// Proves the media-share queue's behavior (media-share.md §6): a resolved clip enqueues pending (or
/// approved when approval is off) with its real metadata, the duration cap and disallowed sources are
/// rejected, the entry cost is debited on submit and refunded on reject/skip, per-user cooldown +
/// max-queue are enforced, the eligibility gate rejects an ineligible viewer, and GetNext/MarkPlayed
/// walk the FIFO play order.
/// </summary>
public sealed class MediaShareServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000c001");
    private static readonly Guid ChannelB = Guid.Parse("0192d000-0000-7000-8000-00000000c002");
    private static readonly Guid Viewer = Guid.Parse("0192d000-0000-7000-8000-00000000a001");
    private static readonly Guid Mod = Guid.Parse("0192d000-0000-7000-8000-00000000a0f0");

    private sealed class RecordingBus : IEventBus
    {
        public List<IDomainEvent> Published { get; } = [];

        public Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default)
            where TEvent : class, IDomainEvent
        {
            Published.Add(@event);
            return Task.CompletedTask;
        }

        public void PublishFireAndForget<TEvent>(TEvent @event)
            where TEvent : class, IDomainEvent => Published.Add(@event);
    }

    private sealed record Harness(
        MediaShareService Sut,
        MediaShareTestDbContext Db,
        IMediaSourceResolver Resolver,
        ICurrencyAccountService Accounts,
        RecordingBus Bus,
        FakeTimeProvider Clock
    );

    private static Harness Build(ResolvedMedia? resolves = null)
    {
        MediaShareTestDbContext db = MediaShareTestDbContext.New();
        db.Users.Add(
            new()
            {
                Id = Viewer,
                TwitchUserId = "111",
                Username = "alice",
                UsernameNormalized = "alice",
                DisplayName = "Alice",
            }
        );
        db.SaveChanges();

        IMediaSourceResolver resolver = Substitute.For<IMediaSourceResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    resolves
                        ?? new ResolvedMedia(
                            MediaShareSourceType.TwitchClip,
                            "CleverClipSlug",
                            "A funny moment",
                            30,
                            "https://thumb"
                        )
                )
            );

        ICurrencyAccountService accounts = Substitute
            .For<ICurrencyAccountService>()
            .RunningSteps<MediaShareRequest>();
        accounts
            .PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Ledger()));

        RecordingBus bus = new();
        FakeTimeProvider clock = new(new(2026, 7, 11, 12, 0, 0, TimeSpan.Zero));
        MediaShareService sut = new(db, resolver, accounts, bus, clock);
        return new(sut, db, resolver, accounts, bus, clock);
    }

    private static CurrencyLedgerEntryDto Ledger() =>
        new(
            42,
            1,
            Guid.NewGuid(),
            Viewer,
            0,
            0,
            "SpendMedia",
            null,
            null,
            null,
            null,
            null,
            null,
            default
        );

    private static void SeedConfig(
        MediaShareTestDbContext db,
        bool enabled = true,
        bool requireApproval = true,
        int maxDuration = 180,
        long? entryCost = null,
        int maxQueue = 20,
        int cooldown = 0,
        string? eligibilityJson = null,
        Guid? broadcasterId = null
    )
    {
        db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = broadcasterId ?? Channel,
                IsEnabled = enabled,
                RequireApproval = requireApproval,
                MaxDurationSeconds = maxDuration,
                EntryCost = entryCost,
                MaxQueueLength = maxQueue,
                PerUserCooldownSeconds = cooldown,
                EligibilityJson = eligibilityJson,
            }
        );
        db.SaveChanges();
    }

    private static SubmitMediaRequest Req(string url = "https://clips.twitch.tv/CleverClipSlug") =>
        new(url);

    [Fact]
    public async Task Submit_ValidClip_ApprovalOn_EnqueuesPending_WithMetadata()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(MediaShareStatus.Pending);
        result.Value.SourceType.Should().Be(MediaShareSourceType.TwitchClip);
        result.Value.MediaRef.Should().Be("CleverClipSlug");
        result.Value.Title.Should().Be("A funny moment");
        result.Value.DurationSeconds.Should().Be(30);
        result.Value.QueuePosition.Should().BeNull(); // not in the play order until approved
        h.Bus.Published.OfType<MediaShareSubmittedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Submit_ReturnsTheRequestersLiveDisplayNameAndAvatar_NotJustTheirId()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.IsSuccess.Should().BeTrue();
        result.Value.RequesterUserId.Should().Be(Viewer);
        result.Value.RequesterDisplayName.Should().Be("Alice");
    }

    [Fact]
    public async Task GetQueue_EnrichesEveryRowWithItsRequestersDisplayNameInOneBatch()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false);
        (await h.Sut.SubmitAsync(Channel, Viewer, Req())).IsSuccess.Should().BeTrue();

        Result<PagedList<MediaShareRequestDto>> queue = await h.Sut.GetQueueAsync(
            Channel,
            new(null),
            new()
        );

        queue.IsSuccess.Should().BeTrue();
        queue.Value.Items.Should().ContainSingle(r => r.RequesterDisplayName == "Alice");
    }

    [Fact]
    public async Task GetQueue_PutsUnfinishedItemsFirst_ThenTheHistoryNewestFirst_AcrossPages()
    {
        Harness h = Build();
        DateTime start = h.Clock.GetUtcNow().UtcDateTime;
        List<MediaShareRequest> history =
        [
            .. Enumerable
                .Range(0, 100)
                .Select(i => Row(MediaShareStatus.Played, start.AddMinutes(i))),
        ];
        MediaShareRequest playing = Row(MediaShareStatus.Playing, start.AddMinutes(200), 1);
        MediaShareRequest second = Row(MediaShareStatus.Approved, start.AddMinutes(201), 3);
        MediaShareRequest first = Row(MediaShareStatus.Approved, start.AddMinutes(202), 2);
        MediaShareRequest olderPending = Row(MediaShareStatus.Pending, start.AddMinutes(203));
        MediaShareRequest newPending = Row(MediaShareStatus.Pending, start.AddMinutes(204));
        h.Db.MediaShareRequests.AddRange(history);
        h.Db.MediaShareRequests.AddRange(newPending, second, playing, olderPending, first);
        await h.Db.SaveChangesAsync();

        Result<PagedList<MediaShareRequestDto>> pageOne = await h.Sut.GetQueueAsync(
            Channel,
            new(null),
            new(1, 100)
        );
        Result<PagedList<MediaShareRequestDto>> pageTwo = await h.Sut.GetQueueAsync(
            Channel,
            new(null),
            new(2, 100)
        );

        Guid[] newestFirst = [.. history.AsEnumerable().Reverse().Select(row => row.Id)];
        pageOne
            .Value.Items.Take(5)
            .Select(row => row.Id)
            .Should()
            .Equal(playing.Id, first.Id, second.Id, olderPending.Id, newPending.Id);
        pageOne.Value.Items.Skip(5).Select(row => row.Id).Should().Equal(newestFirst.Take(95));
        pageTwo.Value.Items.Select(row => row.Id).Should().Equal(newestFirst.Skip(95));
        pageTwo.Value.TotalCount.Should().Be(105);
    }

    private static MediaShareRequest Row(
        string status,
        DateTime requestedAt,
        int? position = null
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            RequesterUserId = Viewer,
            RequesterTwitchUserId = "hash",
            SourceType = MediaShareSourceType.TwitchClip,
            SourceUrl = "https://clips.twitch.tv/CleverClipSlug",
            MediaRef = "CleverClipSlug",
            DurationSeconds = 30,
            Status = status,
            QueuePosition = position,
            RequestedAt = requestedAt,
        };

    [Fact]
    public async Task Submit_ARequesterWithNoUserRow_FallsBackToAPlaceholderName_NotACrash()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);
        Guid ghostViewer = Guid.Parse("0192d000-0000-7000-8000-00000000dead");

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, ghostViewer, Req());

        result.IsSuccess.Should().BeTrue();
        result.Value.RequesterDisplayName.Should().Be("Unknown viewer");
        result.Value.RequesterAvatarUrl.Should().BeNull();
    }

    [Fact]
    public async Task Submit_ApprovalOff_EnqueuesApproved_WithQueuePosition()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.Value.Status.Should().Be(MediaShareStatus.Approved);
        result.Value.QueuePosition.Should().Be(1);
        h.Bus.Published.OfType<MediaShareSubmittedEvent>().Should().ContainSingle();
        h.Bus.Published.OfType<MediaSharePlaybackChangedEvent>()
            .Should()
            .ContainSingle(e => e.Status == MediaShareStatus.Approved);
    }

    [Fact]
    public async Task Submit_ApproveWithoutReview_EnqueuesApproved_EvenWhenTheChannelRequiresApproval()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(
            Channel,
            Mod,
            new(Req().Url) { ApproveWithoutReview = true }
        );

        result.Value.Status.Should().Be(MediaShareStatus.Approved);
        result.Value.QueuePosition.Should().Be(1);
        h.Bus.Published.OfType<MediaSharePlaybackChangedEvent>()
            .Should()
            .ContainSingle(e => e.Status == MediaShareStatus.Approved);
    }

    [Fact]
    public async Task Submit_WithoutTheFlag_StillWaitsForReview_WhenTheChannelRequiresApproval()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.Value.Status.Should().Be(MediaShareStatus.Pending);
        result.Value.QueuePosition.Should().BeNull();
    }

    [Fact]
    public async Task Submit_OverCap_RejectsDurationExceeded_NoWrite()
    {
        Harness h = Build(new(MediaShareSourceType.TwitchClip, "long", "Long", 240, null));
        SeedConfig(h.Db, maxDuration: 180);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("DURATION_EXCEEDED");
        (await h.Db.MediaShareRequests.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Submit_DisallowedSource_PropagatesSourceNotAllowed()
    {
        Harness h = Build();
        h.Resolver.ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<ResolvedMedia>("nope", "SOURCE_NOT_ALLOWED"));
        SeedConfig(h.Db);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(
            Channel,
            Viewer,
            Req("https://evil.example/video")
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SOURCE_NOT_ALLOWED");
    }

    [Fact]
    public async Task Submit_Disabled_Fails()
    {
        Harness h = Build();
        SeedConfig(h.Db, enabled: false);

        Result<MediaShareRequestDto> result = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("DISABLED");
    }

    [Fact]
    public async Task EntryCost_DebitedOnSubmit_RefundedOnReject()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true, entryCost: 100);

        Result<MediaShareRequestDto> submit = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        submit.IsSuccess.Should().BeTrue();
        await SeedChargeAsync(h, paid: 100);

        // Debited: a SpendMedia entry of -100.
        await h
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Channel,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.EntryType == nameof(CurrencyEntryType.SpendMedia) && c.Amount == -100
                ),
                Arg.Any<CancellationToken>()
            );

        Result<MediaShareRequestDto> rejected = await h.Sut.RejectAsync(
            Channel,
            submit.Value.Id,
            Mod
        );
        rejected.IsSuccess.Should().BeTrue();
        rejected.Value.Id.Should().Be(submit.Value.Id);
        rejected.Value.Status.Should().Be(MediaShareStatus.Rejected);

        // Refunded: a RefundMedia entry of +100.
        await h
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Channel,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.EntryType == nameof(CurrencyEntryType.RefundMedia) && c.Amount == 100
                ),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.MediaShareRequests.SingleAsync()).Status.Should().Be(MediaShareStatus.Rejected);
    }

    [Fact]
    public async Task EntryCost_RefundedOnSkip()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, entryCost: 50);
        Result<MediaShareRequestDto> submit = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        await SeedChargeAsync(h, paid: 50);

        Result<MediaShareRequestDto> skipped = await h.Sut.SkipAsync(Channel, submit.Value.Id);
        skipped.IsSuccess.Should().BeTrue();
        skipped.Value.Id.Should().Be(submit.Value.Id);
        skipped.Value.Status.Should().Be(MediaShareStatus.Skipped);

        await h
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Channel,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.EntryType == nameof(CurrencyEntryType.RefundMedia) && c.Amount == 50
                ),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.MediaShareRequests.SingleAsync()).Status.Should().Be(MediaShareStatus.Skipped);
    }

    [Fact]
    public async Task Submit_WithinCooldown_Rejected()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, cooldown: 60);

        (await h.Sut.SubmitAsync(Channel, Viewer, Req())).IsSuccess.Should().BeTrue();
        h.Clock.Advance(TimeSpan.FromSeconds(10));
        Result<MediaShareRequestDto> second = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        second.IsFailure.Should().BeTrue();
        second.ErrorCode.Should().Be("COOLDOWN");

        // After the cooldown elapses, a submit is accepted again.
        h.Clock.Advance(TimeSpan.FromSeconds(60));
        (await h.Sut.SubmitAsync(Channel, Viewer, Req())).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Submit_QueueFull_Rejected()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, maxQueue: 2, cooldown: 0);

        (await h.Sut.SubmitAsync(Channel, Viewer, Req())).IsSuccess.Should().BeTrue();
        (await h.Sut.SubmitAsync(Channel, Viewer, Req())).IsSuccess.Should().BeTrue();
        Result<MediaShareRequestDto> third = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        third.IsFailure.Should().BeTrue();
        third.ErrorCode.Should().Be("QUEUE_FULL");
    }

    [Fact]
    public async Task GetNext_ReturnsApprovedInFifoOrder_FlipsToPlaying_MarkPlayedAdvances()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, cooldown: 0);
        Result<MediaShareRequestDto> first = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        Result<MediaShareRequestDto> second = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        Result<MediaShareRequestDto?> next = await h.Sut.GetNextAsync(Channel);
        next.Value!.Id.Should().Be(first.Value.Id);
        next.Value.Status.Should().Be(MediaShareStatus.Playing);

        // While one plays, GetNext returns that same playing item (doesn't skip ahead).
        (await h.Sut.GetNextAsync(Channel))
            .Value!.Id.Should()
            .Be(first.Value.Id);

        Result<MediaShareRequestDto> played = await h.Sut.MarkPlayedAsync(Channel, first.Value.Id);
        // Regression: the dashboard deserializes this response as the updated request object — a bare
        // Result (data: true) fails client-side deserialization instead of advancing the UI.
        played.IsSuccess.Should().BeTrue();
        played.Value.Id.Should().Be(first.Value.Id);
        played.Value.Status.Should().Be(MediaShareStatus.Played);

        Result<MediaShareRequestDto?> afterPlayed = await h.Sut.GetNextAsync(Channel);
        afterPlayed.Value!.Id.Should().Be(second.Value.Id);
    }

    [Fact]
    public async Task Play_RemovesItemFromTheApprovedLane_LeavesOtherTenantsQueueUntouched_EmitsPlaybackChangedEvent()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, cooldown: 0);
        SeedConfig(h.Db, requireApproval: false, cooldown: 0, broadcasterId: ChannelB);

        Result<MediaShareRequestDto> itemA = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        Result<MediaShareRequestDto> itemB = await h.Sut.SubmitAsync(ChannelB, Viewer, Req());

        // The overlay/player dequeues the next approved item for tenant A — it flips to Playing.
        Result<MediaShareRequestDto?> dequeued = await h.Sut.GetNextAsync(Channel);
        dequeued.Value!.Id.Should().Be(itemA.Value.Id);
        dequeued.Value.Status.Should().Be(MediaShareStatus.Playing);

        // Playback finishes — the item is marked played.
        Result<MediaShareRequestDto> played = await h.Sut.MarkPlayedAsync(Channel, itemA.Value.Id);
        played.IsSuccess.Should().BeTrue();
        played.Value.Status.Should().Be(MediaShareStatus.Played);
        played.Value.QueuePosition.Should().BeNull();

        // Tenant A's approved lane (the moderation/approval queue) no longer carries the played item.
        Result<PagedList<MediaShareRequestDto>> approvedLaneA = await h.Sut.GetQueueAsync(
            Channel,
            new("approved"),
            new()
        );
        approvedLaneA.Value.Items.Should().NotContain(r => r.Id == itemA.Value.Id);

        // Tenant B's queue never saw tenant A's write.
        Result<PagedList<MediaShareRequestDto>> approvedLaneB = await h.Sut.GetQueueAsync(
            ChannelB,
            new("approved"),
            new()
        );
        approvedLaneB.Value.Items.Should().ContainSingle(r => r.Id == itemB.Value.Id);

        // The played item survives in the "played" history lane rather than being hard-deleted.
        Result<PagedList<MediaShareRequestDto>> playedLaneA = await h.Sut.GetQueueAsync(
            Channel,
            new("played"),
            new()
        );
        playedLaneA.Value.Items.Should().ContainSingle(r => r.Id == itemA.Value.Id);

        h.Bus.Published.OfType<MediaSharePlaybackChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.BroadcasterId == Channel
                && e.RequestId == itemA.Value.Id
                && e.Status == MediaShareStatus.Played
            );
    }

    [Fact]
    public async Task GetNext_EmptyQueue_ReturnsNull()
    {
        Harness h = Build();
        SeedConfig(h.Db);

        (await h.Sut.GetNextAsync(Channel)).Value.Should().BeNull();
    }

    [Fact]
    public async Task Approve_AppendsToPlayOrder()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: true);
        Result<MediaShareRequestDto> submit = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        Result<MediaShareRequestDto> approved = await h.Sut.ApproveAsync(
            Channel,
            submit.Value.Id,
            Mod
        );

        approved.Value.Status.Should().Be(MediaShareStatus.Approved);
        approved.Value.QueuePosition.Should().Be(1);
    }

    [Fact]
    public async Task Reorder_MovesApprovedItemToNewPosition()
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, cooldown: 0);
        Result<MediaShareRequestDto> a = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        Result<MediaShareRequestDto> b = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        Result<MediaShareRequestDto> c = await h.Sut.SubmitAsync(Channel, Viewer, Req());

        // Move c (pos 3) to the front.
        Result<MediaShareRequestDto> reordered = await h.Sut.ReorderAsync(Channel, c.Value.Id, 1);
        reordered.IsSuccess.Should().BeTrue();
        reordered.Value.Id.Should().Be(c.Value.Id);
        reordered.Value.QueuePosition.Should().Be(1);

        MediaShareRequest cRow = await h.Db.MediaShareRequests.SingleAsync(r => r.Id == c.Value.Id);
        MediaShareRequest aRow = await h.Db.MediaShareRequests.SingleAsync(r => r.Id == a.Value.Id);
        cRow.QueuePosition.Should().Be(1);
        aRow.QueuePosition.Should().Be(2);
    }

    [Theory]
    [InlineData(CommunityStanding.Subscriber, "1000")]
    [InlineData(CommunityStanding.Subscriber, null)]
    [InlineData(CommunityStanding.Vip, "1000")]
    public async Task Eligibility_SubOnly_RejectsNonSub_AllowsSub(
        CommunityStanding standing,
        string? subTier
    )
    {
        Harness h = Build();
        SeedConfig(h.Db, requireApproval: false, eligibilityJson: "{\"subOnly\":true}");

        // Non-sub Alice is rejected.
        Result<MediaShareRequestDto> nonSub = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        nonSub.IsFailure.Should().BeTrue();
        nonSub.ErrorCode.Should().Be("NOT_ELIGIBLE");

        // Grant Alice a sub standing → accepted.
        h.Db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = Viewer,
                Standing = standing,
                SubTier = subTier,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<MediaShareRequestDto> asSub = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        asSub.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task GetConfig_WhenNeverSet_ReturnsSafeDefaults()
    {
        Harness h = Build();

        MediaShareConfigDto dto = (await h.Sut.GetConfigAsync(Channel)).Value;

        dto.IsEnabled.Should().BeFalse();
        dto.RequireApproval.Should().BeTrue();
        dto.MaxDurationSeconds.Should().Be(180);
        dto.MaxQueueLength.Should().Be(20);
    }

    [Fact]
    public async Task UpdateConfig_PersistsAndRoundTrips()
    {
        Harness h = Build();
        SeedCurrency(h.Db, enabled: true);

        await h.Sut.UpdateConfigAsync(
            Channel,
            new(true, false, true, false, 90, 250, 10, 30, null)
        );

        MediaShareConfigDto dto = (await h.Sut.GetConfigAsync(Channel)).Value;
        dto.IsEnabled.Should().BeTrue();
        dto.RequireApproval.Should().BeFalse();
        dto.AllowYouTube.Should().BeFalse();
        dto.MaxDurationSeconds.Should().Be(90);
        dto.EntryCost.Should().Be(250);
        dto.MaxQueueLength.Should().Be(10);
        dto.PerUserCooldownSeconds.Should().Be(30);
    }

    // ─── Entry cost and the channel currency ──────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task UpdateConfig_ANewCostWhileCurrencyIsOff_IsRefused_AndNothingIsSaved(
        bool? currencyEnabled
    )
    {
        Harness h = Build();
        if (currencyEnabled is { } enabled)
            SeedCurrency(h.Db, enabled);

        Result<MediaShareConfigDto> saved = await h.Sut.UpdateConfigAsync(
            Channel,
            new(true, false, true, false, 90, 250, 10, 30, null)
        );

        saved.ErrorCode.Should().Be("CURRENCY_DISABLED");
        saved
            .ErrorMessage.Should()
            .Be("Switch the channel's currency on before you set a price for sharing media.");
        (await h.Db.MediaShareConfigs.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task UpdateConfig_AnUnchangedCostWhileCurrencyIsOff_StillSavesTheOtherSettings()
    {
        Harness h = Build();
        SeedConfig(h.Db, entryCost: 250);

        Result<MediaShareConfigDto> saved = await h.Sut.UpdateConfigAsync(
            Channel,
            new(true, false, true, false, 90, 250, 10, 30, null)
        );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        saved.Value.MaxDurationSeconds.Should().Be(90);
        saved.Value.EntryCost.Should().Be(250);
    }

    // ─── Refunds ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Refund_PaysWhatTheViewerPaid_NotTodaysPrice_AndClearsTheReference()
    {
        Harness h = Build();
        Guid request = await SubmitPaidAsync(h, paid: 100);
        MediaShareConfig config = await h.Db.MediaShareConfigs.SingleAsync();
        config.EntryCost = 250;
        await h.Db.SaveChangesAsync();

        (await h.Sut.RejectAsync(Channel, request, Mod)).IsSuccess.Should().BeTrue();

        Refunds(h).Should().ContainSingle().Which.Amount.Should().Be(100);
        (await h.Db.MediaShareRequests.SingleAsync()).EntryCostLedgerEntryId.Should().BeNull();
        h.Bus.Published.OfType<MediaRefundFailedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Refund_ThatFails_KeepsTheReference_IsReported_AndARemovePaysItOnce()
    {
        Harness h = Build();
        Guid request = await SubmitPaidAsync(h, paid: 100);
        h.Accounts.PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.EntryType == nameof(CurrencyEntryType.RefundMedia)
                ),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<CurrencyLedgerEntryDto>(
                    "Currency is disabled.",
                    "CURRENCY_DISABLED"
                ),
                Result.Success(Ledger())
            );

        (await h.Sut.ApproveAsync(Channel, request, Mod)).IsSuccess.Should().BeTrue();
        (await h.Sut.SkipAsync(Channel, request)).IsSuccess.Should().BeTrue();

        MediaShareRequest skipped = await h.Db.MediaShareRequests.SingleAsync();
        skipped.Status.Should().Be(MediaShareStatus.Skipped);
        skipped.EntryCostLedgerEntryId.Should().Be(42);
        MediaRefundFailedEvent failed = h
            .Bus.Published.OfType<MediaRefundFailedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        failed.BroadcasterId.Should().Be(Channel);
        failed.RequestId.Should().Be(request);
        failed.Amount.Should().Be(100);

        (await h.Sut.RejectAsync(Channel, request, Mod)).IsSuccess.Should().BeTrue();
        (await h.Sut.RejectAsync(Channel, request, Mod)).IsSuccess.Should().BeFalse();

        Refunds(h).Should().HaveCount(2);
        (await h.Db.MediaShareRequests.SingleAsync()).EntryCostLedgerEntryId.Should().BeNull();
    }

    [Fact]
    public async Task Removing_APlayedItem_PaysNothingBack()
    {
        Harness h = Build();
        Guid request = await SubmitPaidAsync(h, paid: 100);
        (await h.Db.MediaShareRequests.SingleAsync()).Status = MediaShareStatus.Played;
        await h.Db.SaveChangesAsync();

        (await h.Sut.RejectAsync(Channel, request, Mod)).IsSuccess.Should().BeTrue();

        Refunds(h).Should().BeEmpty();
    }

    /// <summary>A request whose entry cost really sits in the ledger, as entry 42.</summary>
    private static async Task<Guid> SubmitPaidAsync(Harness h, long paid)
    {
        SeedConfig(h.Db, requireApproval: true, entryCost: paid);
        SeedCurrency(h.Db, enabled: true);
        Result<MediaShareRequestDto> submitted = await h.Sut.SubmitAsync(Channel, Viewer, Req());
        await SeedChargeAsync(h, paid);
        return submitted.Value.Id;
    }

    /// <summary>The entry cost as it sits in the ledger: entry 42, the one the mocked ledger answers.</summary>
    private static async Task SeedChargeAsync(Harness h, long paid)
    {
        h.Db.CurrencyLedgerEntries.Add(
            new()
            {
                Id = 42,
                BroadcasterId = Channel,
                TenantPosition = 1,
                AccountId = Guid.NewGuid(),
                ViewerUserId = Viewer,
                ViewerTwitchUserId = "111",
                Amount = -paid,
                EntryType = CurrencyEntryType.SpendMedia,
            }
        );
        await h.Db.SaveChangesAsync();
    }

    private static void SeedCurrency(MediaShareTestDbContext db, bool enabled)
    {
        db.CurrencyConfigs.Add(new() { BroadcasterId = Channel, IsEnabled = enabled });
        db.SaveChanges();
    }

    private static List<PostLedgerEntryCommand> Refunds(Harness h) =>
        [
            .. h
                .Accounts.ReceivedCalls()
                .Select(call => call.GetArguments()[1])
                .OfType<PostLedgerEntryCommand>()
                .Where(c => c.EntryType == nameof(CurrencyEntryType.RefundMedia)),
        ];
}
