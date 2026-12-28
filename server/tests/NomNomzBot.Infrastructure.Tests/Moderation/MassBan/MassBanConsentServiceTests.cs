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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// Proves the mass-ban rule (chat-client.md §3.5): the operator's own channel, the attacked channel and every
/// offline channel ban at once; only a live channel is held — its chat is told when the bot is there, and
/// <c>!allow massban</c> / <c>!disallow massban</c> decide its held batches. An excluded channel and a channel
/// whose owner opted out get no batch at all, and the preview shows the same verdicts the request acts on.
/// </summary>
public sealed class MassBanConsentServiceTests
{
    private static readonly MassBanTarget[] Targets =
    [
        new("1001", "follow-bot storm on qtkitte, followed 2026-10-05T19:02Z"),
        new("1002", "follow-bot storm on qtkitte, followed 2026-10-05T19:02Z"),
    ];

    private static MassBanScope Scope(
        IReadOnlyCollection<string>? attacked = null,
        IReadOnlyCollection<string>? excluded = null
    ) => new(attacked ?? [], excluded ?? []);

    [Fact]
    public async Task Own_attacked_and_offline_channels_ban_at_once_only_a_live_channel_is_held()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney", live: true);
        Guid attackedChannel = world.ServedChannel("k1", "qtkitte", live: true);
        world.OpenLockdown(attackedChannel);
        world.ServedChannel("o1", "offline_served");
        world.UnservedChannel("o2", "offline_unserved");
        world.ModeratorOptIn("o2", "offline_unserved");
        Guid liveServed = world.ServedChannel("l1", "live_served", live: true);
        world.UnservedChannel("l2", "live_unserved", live: true);
        world.ModeratorOptIn("l2", "live_unserved");

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await world.SendNoticesAsync();
        result
            .Value.Channels.ToDictionary(c => c.BroadcasterLogin, c => c.Status)
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["stoney"] = MassBanChannelStatus.Banning,
                    ["qtkitte"] = MassBanChannelStatus.Banning,
                    ["offline_served"] = MassBanChannelStatus.Banning,
                    ["offline_unserved"] = MassBanChannelStatus.Banning,
                    ["live_served"] = MassBanChannelStatus.AwaitingApproval,
                    ["live_unserved"] = MassBanChannelStatus.HeldUntilOffline,
                }
            );
        result.Value.Channels.Should().OnlyContain(c => c.Accounts == 2);

        List<MassBanBatch> batches = await world
            .Db.MassBanBatches.Include(b => b.Targets)
            .ToListAsync();
        batches.Should().HaveCount(6, "one batch per moderated channel");
        batches
            .Should()
            .OnlyContain(b => b.Targets.Count == 2 && b.OperatorDisplayName == "Stoney");
        batches
            .Where(b => b.ChannelLogin is "stoney" or "qtkitte")
            .Should()
            .OnlyContain(b => !b.HoldWhileLive, "the own and attacked channels never wait");
        batches
            .Where(b => b.ChannelLogin is not ("stoney" or "qtkitte"))
            .Should()
            .OnlyContain(b => b.HoldWhileLive, "every other channel waits while live");
        batches.Single(b => b.ChannelLogin == "live_served").NoticeSentAt.Should().NotBeNull();
        batches.Single(b => b.ChannelLogin == "live_served").ChannelId.Should().Be(liveServed);
        batches.Single(b => b.ChannelLogin == "live_unserved").ChannelId.Should().BeNull();
        batches
            .Where(b =>
                b.ChannelLogin is "stoney" or "qtkitte" or "offline_served" or "live_served"
            )
            .Should()
            .OnlyContain(
                b => b.NoticeSentAt != null,
                "every served channel is told, on every path"
            );
        batches
            .Where(b => b.ChannelLogin is "offline_unserved" or "live_unserved")
            .Should()
            .OnlyContain(
                b => b.NoticeSentAt == null,
                "a channel the bot does not serve has no chat"
            );

        await world
            .Chat.Received(1)
            .SendMessageAsync(liveServed, "line:request", Arg.Any<CancellationToken>());
        await world
            .Chat.Received(1)
            .SendMessageAsync(world.OwnChannelId, "line:started", Arg.Any<CancellationToken>());
        await world
            .Chat.Received(2)
            .SendMessageAsync(
                Arg.Is<Guid>(id => id != world.OwnChannelId),
                "line:startedrestrict",
                Arg.Any<CancellationToken>()
            );
        List<BuiltinResponseRequest> notices =
        [
            .. world
                .Composer.ReceivedCalls()
                .Select(c => (BuiltinResponseRequest)c.GetArguments()[0]!),
        ];
        notices.Should().HaveCount(4);
        notices.Should().OnlyContain(n => n.BuiltinKey == BuiltinResponseSlots.MassBan.Key);
        notices.Should().OnlyContain(n => n.Variables!["massban.moderator"] == "Stoney");
        notices.Should().OnlyContain(n => n.Variables!["massban.count"] == "2");
        notices
            .Single(n => n.Slot == BuiltinResponseSlots.MassBan.Request)
            .Variables!["massban.channel"]
            .Should()
            .Be("live_served");
    }

    [Fact]
    public async Task A_request_that_claims_a_quiet_live_channel_is_attacked_still_waits_for_the_streamer()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("q1", "quiet_live", live: true);

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                Targets,
                Scope(attacked: ["quiet_live"])
            );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "quiet_live")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval, "the body's claim is not a server signal");
        MassBanBatch batch = await world.Db.MassBanBatches.SingleAsync(b =>
            b.ChannelLogin == "quiet_live"
        );
        batch.HoldWhileLive.Should().BeTrue();
    }

    [Fact]
    public async Task The_streamer_lists_a_mods_batch_in_their_channel_and_a_mod_sees_no_other_channels_batch()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid streamerUserId = Guid.NewGuid();
        Guid theirChannel = world.ServedChannel("t1", "their_channel");
        world.SetOwner(theirChannel, streamerUserId);
        await world.Consent().RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        IReadOnlyList<MassBanBatchReport> streamerList = await world
            .Consent()
            .ListBatchesAsync(streamerUserId);
        Guid otherModerator = Guid.NewGuid();
        world.Db.MassBanBatches.Add(
            new()
            {
                OperatorUserId = otherModerator,
                OperatorDisplayName = "OtherMod",
                ChannelTwitchId = "z9",
                ChannelLogin = "elsewhere",
                ChannelId = Guid.NewGuid(),
                RequestedAt = world.Clock.GetUtcNow().UtcDateTime,
            }
        );
        await world.Db.SaveChangesAsync();
        IReadOnlyList<MassBanBatchReport> otherModList = await world
            .Consent()
            .ListBatchesAsync(otherModerator);

        streamerList.Should().ContainSingle();
        streamerList[0].ChannelLogin.Should().Be("their_channel");
        streamerList[0].RequestedBy.Should().Be("Stoney");
        // The page offers the take-back only on a list the reader started.
        streamerList[0].StartedByYou.Should().BeFalse();
        otherModList.Should().ContainSingle();
        otherModList[0].ChannelLogin.Should().Be("elsewhere");
        otherModList[0].RequestedBy.Should().Be("OtherMod");
        otherModList[0].StartedByYou.Should().BeTrue();
    }

    [Fact]
    public async Task Only_an_opted_in_channel_gets_a_batch_and_the_preview_says_who_opted_it_in()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("x1", "left_out");
        world.ServedChannel("n1", "said_no", accepts: false);
        world.ServedChannel("y1", "takes_part");
        world.UnservedChannel("u1", "never_asked");
        world.UnservedChannel("u2", "on_their_word");
        world.ModeratorOptIn("u2", "on_their_word");
        world.UnservedChannel("a1", "attacked");

        MassBanConsentService consent = world.Consent();
        MassBanScope scope = Scope(attacked: ["attacked"], excluded: ["LEFT_OUT"]);
        Result<IReadOnlyList<MassBanChannelPreview>> preview = await consent.PreviewAsync(
            MassBanTestWorld.Operator,
            scope
        );
        Result<MassBanSweepResult> result = await consent.RequestAsync(
            MassBanTestWorld.Operator,
            "Stoney",
            Targets,
            scope
        );

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        preview
            .Value.Select(p => (p.BroadcasterLogin, p.Status, p.OptIn))
            .Should()
            .Equal(
                ("stoney", MassBanChannelStatus.Banning, MassBanOptInSource.Own),
                ("left_out", MassBanChannelStatus.Excluded, MassBanOptInSource.Owner),
                ("said_no", MassBanChannelStatus.NotOptedIn, null),
                ("takes_part", MassBanChannelStatus.Banning, MassBanOptInSource.Owner),
                ("never_asked", MassBanChannelStatus.NotOptedIn, null),
                ("on_their_word", MassBanChannelStatus.Banning, MassBanOptInSource.Moderator),
                ("attacked", MassBanChannelStatus.NotOptedIn, null)
            );
        preview.Value.Single(p => p.BroadcasterLogin == "stoney").IsOwnChannel.Should().BeTrue();

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Channels.Select(c => (c.BroadcasterLogin, c.Status, c.Accounts))
            .Should()
            .Equal(
                ("stoney", MassBanChannelStatus.Banning, 2),
                ("left_out", MassBanChannelStatus.Excluded, 0),
                ("said_no", MassBanChannelStatus.NotOptedIn, 0),
                ("takes_part", MassBanChannelStatus.Banning, 2),
                ("never_asked", MassBanChannelStatus.NotOptedIn, 0),
                ("on_their_word", MassBanChannelStatus.Banning, 2),
                ("attacked", MassBanChannelStatus.NotOptedIn, 0)
            );
        (await world.Db.MassBanBatches.Select(b => b.ChannelLogin).ToListAsync())
            .Should()
            .BeEquivalentTo(["stoney", "takes_part", "on_their_word"]);
    }

    // WP-MOD-50: a wrong ban hurts a real person, so nothing but the streamer's own switch lets a signed-up channel in.
    [Fact]
    public async Task A_streamer_who_did_not_switch_it_on_is_never_in_a_mass_ban()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("y1", "switched_on");
        world.ServedChannel("n1", "never_switched", accepts: false);
        world.ServedChannel("n2", "spoken_for", accepts: false);
        world.ModeratorOptIn("n2", "spoken_for");
        Guid raided = world.ServedChannel("n3", "under_attack", live: true, accepts: false);
        world.OpenLockdown(raided);
        world.ModeratorOptIn("n3", "under_attack");
        world.ServedChannel("n4", "left_the_bot", accepts: false);
        world.ModeratorOptIn("n4", "left_the_bot");
        Channel left = await world.Db.Channels.SingleAsync(channel =>
            channel.Name == "left_the_bot"
        );
        left.DeletedAt = world.Clock.GetUtcNow().UtcDateTime;
        await world.Db.SaveChangesAsync();
        world.Db.ChangeTracker.Clear();
        MassBanConsentService consent = world.Consent();

        Result<ModeratorMassBanOptInRecord> onTheirBehalf = await consent.OptInChannelAsync(
            MassBanTestWorld.Operator,
            "never_switched",
            "they said yes"
        );
        Result<MassBanSweepResult> result = await consent.RequestAsync(
            MassBanTestWorld.Operator,
            "Stoney",
            Targets,
            Scope(attacked: ["under_attack"])
        );

        onTheirBehalf.ErrorCode.Should().Be("FORBIDDEN");
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Channels.Where(channel => channel.Status == MassBanChannelStatus.NotOptedIn)
            .Select(channel => channel.BroadcasterLogin)
            .Should()
            .BeEquivalentTo("never_switched", "spoken_for", "under_attack", "left_the_bot");
        (await world.Db.MassBanBatches.Select(batch => batch.ChannelLogin).ToListAsync())
            .Should()
            .BeEquivalentTo("stoney", "switched_on");
    }

    [Fact]
    public async Task A_moderator_records_the_streamers_word_only_for_a_channel_twitch_lists_them_on()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.UnservedChannel("u1", "Their_Channel");
        MassBanConsentService consent = world.Consent();

        Result<ModeratorMassBanOptInRecord> stranger = await consent.OptInChannelAsync(
            MassBanTestWorld.Operator,
            "not_moderated",
            "they said yes"
        );
        Result<ModeratorMassBanOptInRecord> unsaid = await consent.OptInChannelAsync(
            MassBanTestWorld.Operator,
            "their_channel",
            "   "
        );
        Result<ModeratorMassBanOptInRecord> recorded = await consent.OptInChannelAsync(
            MassBanTestWorld.Operator,
            "their_channel",
            " asked in Discord "
        );
        Result<ModeratorMassBanOptInRecord> again = await consent.OptInChannelAsync(
            MassBanTestWorld.Operator,
            "THEIR_CHANNEL",
            "asked again on stream"
        );

        stranger.IsFailure.Should().BeTrue();
        stranger.ErrorCode.Should().Be("NOT_FOUND");
        unsaid.ErrorCode.Should().Be("VALIDATION_FAILED");
        recorded.IsSuccess.Should().BeTrue(recorded.ErrorMessage);
        recorded
            .Value.Should()
            .Be(
                new ModeratorMassBanOptInRecord(
                    "u1",
                    "Their_Channel",
                    "asked in Discord",
                    world.Clock.GetUtcNow().UtcDateTime
                )
            );
        again.Value.Note.Should().Be("asked again on stream", "a second record replaces the note");
        (await world.Db.ModeratorMassBanOptIns.CountAsync())
            .Should()
            .Be(1, "one row per moderator and channel");

        IReadOnlyList<ModeratorMassBanOptInRecord> listed = await consent.ListOptInsAsync(
            MassBanTestWorld.Operator
        );
        listed.Should().Equal(again.Value);
        (await consent.ListOptInsAsync(Guid.NewGuid()))
            .Should()
            .BeEmpty("another moderator's word is their own");

        Result<IReadOnlyList<MassBanChannelPreview>> preview = await consent.PreviewAsync(
            MassBanTestWorld.Operator,
            Scope()
        );
        preview
            .Value.Single(p => p.BroadcasterLogin == "Their_Channel")
            .Should()
            .Match<MassBanChannelPreview>(p =>
                p.Status == MassBanChannelStatus.Banning && p.OptIn == MassBanOptInSource.Moderator
            );

        (await consent.RemoveOptInAsync(MassBanTestWorld.Operator, "their_channel"))
            .Should()
            .BeTrue();
        (await consent.RemoveOptInAsync(MassBanTestWorld.Operator, "their_channel"))
            .Should()
            .BeFalse("it is gone");
        preview = await consent.PreviewAsync(MassBanTestWorld.Operator, Scope());
        preview
            .Value.Single(p => p.BroadcasterLogin == "Their_Channel")
            .Status.Should()
            .Be(MassBanChannelStatus.NotOptedIn);
    }

    [Fact]
    public async Task A_channel_where_every_account_is_already_banned_gets_a_note_but_no_hold_or_notice_and_a_mixed_one_is_unchanged()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid allDone = world.ServedChannel("a1", "all_done", live: true);
        Guid halfDone = world.ServedChannel("b1", "half_done", live: true);
        world.AddBannedBatch(allDone, "all_done", ["1001", "1002"]);
        world.AddBannedBatch(halfDone, "half_done", ["1001"]);
        int batchesBefore = await world.Db.MassBanBatches.CountAsync();

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        MassBanChannelOutcome skipped = result.Value.Channels.Single(c =>
            c.BroadcasterLogin == "all_done"
        );
        skipped.Status.Should().Be(MassBanChannelStatus.AlreadyBanned);
        skipped.Accounts.Should().Be(0);
        await world.SendNoticesAsync();
        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "half_done")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval);
        (await world.Db.MassBanBatches.CountAsync())
            .Should()
            .Be(batchesBefore + 3, "own channel and half_done get a batch, all_done a note");
        MassBanBatch note = await world
            .Db.MassBanBatches.Include(batch => batch.Targets)
            .OrderByDescending(batch => batch.Id)
            .FirstAsync(batch => batch.ChannelId == allDone);
        note.CompletedAt.Should().NotBeNull("nothing waits or runs there");
        note.Targets.Should()
            .HaveCount(2)
            .And.OnlyContain(target => target.Error == MassBanTargetMark.HeldBefore);
        world
            .Composer.ReceivedCalls()
            .Select(c =>
                ((BuiltinResponseRequest)c.GetArguments()[0]!).Variables!["massban.channel"]
            )
            .Should()
            .Contain("half_done")
            .And.NotContain("all_done", "the skipped channel hears no notice");
    }

    [Fact]
    public async Task After_an_unban_the_banned_mark_is_cleared_and_the_channel_is_planned_again()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid channel = world.ServedChannel("a1", "all_done", live: true);
        world.AddBannedBatch(channel, "all_done", ["1001", "1002"]);

        await world
            .UnbanHandler()
            .HandleAsync(
                new UserUnbannedEvent
                {
                    BroadcasterId = channel,
                    TargetUserId = "1001",
                    ModeratorUserId = "mod-1",
                }
            );

        List<MassBanBatchTarget> marks = await world
            .Db.MassBanBatches.Where(b => b.ChannelId == channel)
            .SelectMany(b => b.Targets)
            .ToListAsync();
        marks.Single(t => t.TwitchUserId == "1001").Banned.Should().BeFalse("he was unbanned");
        marks.Single(t => t.TwitchUserId == "1002").Banned.Should().BeTrue("still banned");

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "all_done")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval, "the unbanned account must be banned again");
        await world.SendNoticesAsync();
        world
            .Composer.ReceivedCalls()
            .Select(c =>
                ((BuiltinResponseRequest)c.GetArguments()[0]!).Variables!["massban.channel"]
            )
            .Should()
            .Contain("all_done");
    }

    [Theory]
    [InlineData("kick")]
    [InlineData(null)]
    public async Task A_ban_of_another_or_unknown_platform_never_counts_as_a_ban_of_the_Twitch_account(
        string? platform
    )
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid served = world.ServedChannel("h1", "served", live: true);
        foreach (string id in new[] { "1001", "1002" })
            world.AddBanHistory(served, id, ModerationHistoryEntryKinds.Ban, 30, platform);

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Channels.Single(channel => channel.BroadcasterLogin == "served")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval);
    }

    [Fact]
    public async Task People_banned_another_way_count_as_banned_no_batch_hold_or_notice_until_unbanned()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid byHand = world.ServedChannel("h1", "by_hand", live: true);
        Guid unbanned = world.ServedChannel("u1", "unbanned_later", live: true);
        foreach (string id in new[] { "1001", "1002" })
        {
            world.AddBanHistory(byHand, id, ModerationHistoryEntryKinds.Ban, minutesAgo: 30);
            world.AddBanHistory(unbanned, id, ModerationHistoryEntryKinds.Ban, minutesAgo: 30);
        }
        world.AddBanHistory(unbanned, "1002", ModerationHistoryEntryKinds.Unban, minutesAgo: 5);

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "by_hand")
            .Status.Should()
            .Be(MassBanChannelStatus.AlreadyBanned);
        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "unbanned_later")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval, "1002 was unbanned after his ban");
        await world.SendNoticesAsync();
        (await world.Db.MassBanBatches.AnyAsync(b => b.ChannelId == byHand))
            .Should()
            .BeFalse("no batch, so no hold and no ban");
        world
            .Composer.ReceivedCalls()
            .Select(c =>
                ((BuiltinResponseRequest)c.GetArguments()[0]!).Variables!["massban.channel"]
            )
            .Should()
            .Contain("unbanned_later")
            .And.NotContain("by_hand", "a channel with nothing to ban hears no notice");
    }

    [Fact]
    public async Task A_live_served_channel_whose_chat_refuses_the_notice_stays_held_with_no_stamp()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("l1", "live_served", live: true);
        world
            .Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        await world.SendNoticesAsync();

        result
            .Value.Channels.Single(c => c.BroadcasterLogin == "live_served")
            .Status.Should()
            .Be(MassBanChannelStatus.AwaitingApproval);
        (await world.Db.MassBanBatches.SingleAsync(b => b.ChannelLogin == "live_served"))
            .NoticeSentAt.Should()
            .BeNull();
    }

    [Fact]
    public async Task Duplicates_are_dropped_and_a_bad_list_is_refused_before_any_batch_exists()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        MassBanConsentService consent = world.Consent();

        Result<MassBanSweepResult> deduped = await consent.RequestAsync(
            MassBanTestWorld.Operator,
            "Stoney",
            [new("1001", "a"), new("1001", "b"), new("1002", new string('r', 600))],
            Scope()
        );
        Result<MassBanSweepResult> empty = await consent.RequestAsync(
            MassBanTestWorld.Operator,
            "Stoney",
            [],
            Scope()
        );
        Result<MassBanSweepResult> notNumeric = await consent.RequestAsync(
            MassBanTestWorld.Operator,
            "Stoney",
            [new("qtkitte", "a login is not an id")],
            Scope()
        );

        deduped.IsSuccess.Should().BeTrue(deduped.ErrorMessage);
        deduped.Value.Channels.Single().Accounts.Should().Be(2);
        List<MassBanBatchTarget> stored = await world
            .Db.MassBanBatches.SelectMany(b => b.Targets)
            .OrderBy(t => t.TwitchUserId)
            .ToListAsync();
        stored.Select(t => t.TwitchUserId).Should().Equal("1001", "1002");
        stored[1].Reason.Should().HaveLength(500, "Twitch takes at most 500 characters");

        empty.IsFailure.Should().BeTrue();
        empty.ErrorCode.Should().Be("VALIDATION_FAILED");
        notNumeric.IsFailure.Should().BeTrue();
        notNumeric.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await world.Db.MassBanBatches.CountAsync())
            .Should()
            .Be(1, "a refused list creates nothing");
    }

    [Fact]
    public async Task When_Twitch_cannot_say_who_is_live_the_request_fails_and_nothing_is_queued()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("l1", "someone");
        world
            .Streams.GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPage<TwitchStream>>("Helix is down.", "UPSTREAM"));

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        result.IsFailure.Should().BeTrue("a guess about who is live could ban into a live stream");
        result.ErrorCode.Should().Be("UPSTREAM");
        (await world.Db.MassBanBatches.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Allow_approves_only_the_held_batches_of_that_channel_and_counts_what_is_left()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid live = world.ServedChannel("l1", "live_served", live: true);
        Guid other = world.ServedChannel("l2", "other_live", live: true);
        MassBanConsentService consent = world.Consent();
        await consent.RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());
        MassBanBatch held = await world
            .Db.MassBanBatches.Include(b => b.Targets)
            .SingleAsync(b => b.ChannelId == live);
        held.Targets[0].ProcessedAt = world.Clock.GetUtcNow().UtcDateTime;
        await world.Db.SaveChangesAsync();
        world.Db.ChangeTracker.Clear();

        MassBanDecision first = await consent.ApproveAsync(live, "live_served");
        MassBanDecision again = await consent.ApproveAsync(live, "live_served");
        MassBanDecision ownChannel = await consent.ApproveAsync(world.OwnChannelId, "stoney");

        first.Should().Be(new MassBanDecision(MassBanDecisionStatus.Approved, 1));
        again
            .Status.Should()
            .Be(MassBanDecisionStatus.NothingPending, "a decided batch is not open");
        ownChannel
            .Status.Should()
            .Be(MassBanDecisionStatus.NothingPending, "the own channel never held anything");
        MassBanBatch approved = await world.Db.MassBanBatches.SingleAsync(b => b.ChannelId == live);
        approved.ApprovedAt.Should().Be(world.Clock.GetUtcNow().UtcDateTime);
        approved.DecidedByDisplayName.Should().Be("live_served");
        (await world.Db.MassBanBatches.SingleAsync(b => b.ChannelId == other))
            .ApprovedAt.Should()
            .BeNull("another channel's answer is not this channel's answer");
    }

    [Fact]
    public async Task Disallow_declines_the_held_batch_so_the_executor_never_touches_it()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid live = world.ServedChannel("l1", "live_served", live: true);
        MassBanConsentService consent = world.Consent();
        await consent.RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, Scope());

        MassBanDecision decision = await consent.DeclineAsync(live, "live_served");
        world.GoOffline("l1");
        int banned = await world.Executor().RunAsync(maxBans: 50);

        decision.Should().Be(new MassBanDecision(MassBanDecisionStatus.Declined, 2));
        (await world.Db.MassBanBatches.SingleAsync(b => b.ChannelId == live))
            .DeclinedAt.Should()
            .NotBeNull();
        banned.Should().Be(2, "only the own channel's batch ran");
        await world
            .Moderation.DidNotReceive()
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                "l1",
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }
}
