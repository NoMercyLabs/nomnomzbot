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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-MOD-06 items 7 and 2: a restrict in another channel needs the moderator's
/// moderator:manage:suspicious_users grant. Without it no call is made and the moderator hears it once; with it the
/// accounts are restricted. Text shown in another channel says "restricted", never "banned".
/// </summary>
public sealed class MassBanRestrictScopeAndWordingTests
{
    private const string Restricted = "RESTRICTED";

    private static readonly MassBanTarget[] Targets = [new("1001", "storm"), new("1002", "storm")];

    private static readonly string[] Tones =
    [
        PersonalityTone.Informative,
        PersonalityTone.Friendly,
        PersonalityTone.Sassy,
        PersonalityTone.Hype,
        PersonalityTone.Chill,
    ];

    // Every line that is only ever posted in another channel's chat.
    private static readonly (string Key, string Slot)[] OtherChannelSlots =
    [
        (BuiltinResponseSlots.MassBan.Key, BuiltinResponseSlots.MassBan.Request),
        (BuiltinResponseSlots.MassBan.Key, BuiltinResponseSlots.MassBan.StartedRestrict),
        (BuiltinResponseSlots.MassBan.Key, BuiltinResponseSlots.MassBan.CompletedRestrict),
        (BuiltinResponseSlots.Allow.Key, BuiltinResponseSlots.Allow.Approved),
        (BuiltinResponseSlots.Disallow.Key, BuiltinResponseSlots.Disallow.Declined),
    ];

    private static async Task QueueAndRunAsync(MassBanTestWorld world)
    {
        (
            await world
                .Consent()
                .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, new([], []))
        )
            .IsSuccess.Should()
            .BeTrue();
        await world.SendNoticesAsync();
        for (int pass = 0; pass < 6; pass++)
            await world.Executor().RunAsync(maxBans: 50);
    }

    [Fact]
    public async Task A_token_without_the_restrict_grant_makes_no_restrict_call_and_tells_the_moderator_once()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("o1", "opted_in_one", accepts: true);
        world.ServedChannel("o2", "opted_in_two", accepts: true);
        world.WithoutRestrictGrant();

        await QueueAndRunAsync(world);

        await world
            .Moderation.DidNotReceive()
            .AddSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.Received(Targets.Length)
            .BanAsOperatorAsync(
                MassBanTestWorld.Operator,
                "own1",
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );

        List<MassBanBatch> restricts = await world
            .Db.MassBanBatches.Include(b => b.Targets)
            .Where(b => b.Action == MassBanAction.Restrict)
            .ToListAsync();
        restricts.Select(b => b.ChannelTwitchId).Should().BeEquivalentTo(["o1", "o2"]);
        restricts.Should().OnlyContain(b => b.CompletedAt != null, "nothing is left to retry");
        restricts
            .SelectMany(b => b.Targets)
            .Should()
            .OnlyContain(t =>
                t.ProcessedAt != null
                && !t.Banned
                && t.Error != null
                && t.Error.Contains(TwitchScopes.ModeratorManageSuspiciousUsers)
            );

        await world
            .Chat.Received(1)
            .SendMessageAsync(
                world.OwnChannelId,
                "line:" + BuiltinResponseSlots.MassBan.RestrictGrantMissing,
                Arg.Any<CancellationToken>()
            );
        await world
            .ScopeNotices.Received(1)
            .RecordMissingScopeAsync(
                world.OwnChannelId,
                TwitchScopes.ModeratorManageSuspiciousUsers,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Chat.DidNotReceive()
            .SendMessageAsync(
                Arg.Is<Guid>(id => id != world.OwnChannelId),
                "line:" + BuiltinResponseSlots.MassBan.CompletedRestrict,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_token_with_the_restrict_grant_restricts_and_says_nothing_about_a_grant()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("o1", "opted_in_one", accepts: true);

        await QueueAndRunAsync(world);

        foreach (MassBanTarget target in Targets)
            await world
                .Moderation.Received(1)
                .AddSuspiciousStatusAsOperatorAsync(
                    MassBanTestWorld.Operator,
                    "o1",
                    target.TwitchUserId,
                    Restricted,
                    Arg.Any<CancellationToken>()
                );
        MassBanBatch batch = await world
            .Db.MassBanBatches.Include(b => b.Targets)
            .SingleAsync(b => b.ChannelTwitchId == "o1");
        batch.Targets.Should().OnlyContain(t => t.Banned && t.Error == null);
        await world
            .Chat.DidNotReceive()
            .SendMessageAsync(
                Arg.Any<Guid>(),
                "line:" + BuiltinResponseSlots.MassBan.RestrictGrantMissing,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Another_channel_hears_the_restrict_lines_and_the_own_channel_the_ban_lines()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid other = world.ServedChannel("o1", "opted_in_one", accepts: true);

        await QueueAndRunAsync(world);

        await world
            .Chat.Received(1)
            .SendMessageAsync(
                other,
                "line:" + BuiltinResponseSlots.MassBan.StartedRestrict,
                Arg.Any<CancellationToken>()
            );
        await world
            .Chat.Received(1)
            .SendMessageAsync(
                other,
                "line:" + BuiltinResponseSlots.MassBan.CompletedRestrict,
                Arg.Any<CancellationToken>()
            );
        await world
            .Chat.DidNotReceive()
            .SendMessageAsync(
                other,
                "line:" + BuiltinResponseSlots.MassBan.Started,
                Arg.Any<CancellationToken>()
            );
        await world
            .Chat.Received(1)
            .SendMessageAsync(
                world.OwnChannelId,
                "line:" + BuiltinResponseSlots.MassBan.Started,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Every_other_channel_line_says_restricted_not_banned_in_one_formal_text_per_language()
    {
        foreach ((string key, string slot) in OtherChannelSlots)
        {
            string english = ToneTemplateCatalog.Pick(PersonalityTone.Informative, key, slot)!;
            string shownEnglish = WithoutVariables(english);
            shownEnglish.Should().Contain("restrict", $"{key}.{slot} goes to another channel");
            shownEnglish.Should().NotContain("banned", $"{key}.{slot} goes to another channel");
            shownEnglish.Should().NotContain("ban of", $"{key}.{slot} goes to another channel");

            string dutch = ToneTemplateCatalog.Pick(PersonalityTone.Informative, key, slot, "nl")!;
            string shownDutch = WithoutVariables(dutch);
            shownDutch.Should().Contain("beperk", $"{key}.{slot} goes to another channel");
            shownDutch.Should().NotContain("gebanned", $"{key}.{slot} goes to another channel");
            shownDutch.Should().NotContain("bannen", $"{key}.{slot} goes to another channel");

            foreach (string tone in Tones)
            {
                ToneTemplateCatalog.Pick(tone, key, slot).Should().Be(english);
                ToneTemplateCatalog.Pick(tone, key, slot, "nl").Should().Be(dutch);
            }
        }
    }

    // A variable name never reaches chat: only the words around it are what the channel reads.
    private static string WithoutVariables(string template) =>
        Regex.Replace(template, @"\{[^}]+\}", "#", RegexOptions.None, TimeSpan.FromSeconds(1));

    [Fact]
    public void The_missing_grant_line_names_the_permission_and_where_to_grant_it()
    {
        string english = ToneTemplateCatalog.Pick(
            PersonalityTone.Informative,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.RestrictGrantMissing
        )!;
        english.Should().Contain("Twitch permission").And.Contain("dashboard");
        string dutch = ToneTemplateCatalog.Pick(
            PersonalityTone.Informative,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.RestrictGrantMissing,
            "nl"
        )!;
        dutch.Should().Contain("Twitch-toestemming").And.Contain("dashboard");
    }
}
