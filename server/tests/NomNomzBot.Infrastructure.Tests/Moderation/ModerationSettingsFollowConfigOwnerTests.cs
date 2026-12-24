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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// A streamer sets up moderation once: every moderation setting saved on the Twitch channel also counts in the
/// streamer's YouTube chat. A YouTube channel without a linked Twitch channel keeps its own settings.
/// </summary>
public sealed class ModerationSettingsFollowConfigOwnerTests : IDisposable
{
    private static readonly Guid Viewer = Guid.Parse("0199c000-0000-7000-8000-0000000000d1");

    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task The_escalation_ladder_of_the_twitch_channel_counts_in_the_youtube_chat()
    {
        await SaveBanAtFirstOffenseAsync(LinkedChannelsDatabase.Twitch);

        (await FirstOffenseAsync(LinkedChannelsDatabase.YouTube)).Action.Should().Be("ban");
    }

    [Fact]
    public async Task Offenses_stay_with_the_chat_they_were_made_in()
    {
        await SaveBanAtFirstOffenseAsync(LinkedChannelsDatabase.Twitch);

        await FirstOffenseAsync(LinkedChannelsDatabase.Twitch);
        await FirstOffenseAsync(LinkedChannelsDatabase.Twitch);

        (await FirstOffenseAsync(LinkedChannelsDatabase.YouTube)).OffenseCount.Should().Be(1);
    }

    [Fact]
    public async Task The_escalation_ladder_does_not_reach_a_channel_of_another_streamer()
    {
        await SaveBanAtFirstOffenseAsync(LinkedChannelsDatabase.Twitch);

        Result<EscalationDecision> decision = await RecordOffenseAsync(
            LinkedChannelsDatabase.UnlinkedYouTube
        );
        decision.IsFailure.Should().BeTrue();
        decision.ErrorMessage.Should().Be("The escalation ladder is not enabled for this channel.");
    }

    [Fact]
    public async Task A_youtube_channel_without_a_linked_owner_uses_its_own_escalation_ladder()
    {
        await SaveBanAtFirstOffenseAsync(LinkedChannelsDatabase.UnlinkedYouTube);

        (await FirstOffenseAsync(LinkedChannelsDatabase.UnlinkedYouTube)).Action.Should().Be("ban");
    }

    [Fact]
    public async Task A_request_for_the_youtube_channel_reads_the_ladder_of_the_twitch_channel()
    {
        await SaveBanAtFirstOffenseAsync(LinkedChannelsDatabase.Twitch);

        await using AppDbContext request = _database.NewRequestContext(
            LinkedChannelsDatabase.YouTube
        );
        Result<ModerationEscalationPolicyDto> policy = await new ModerationEscalationService(
            request,
            TimeProvider.System
        ).GetPolicyAsync(LinkedChannelsDatabase.YouTube);

        policy.Value.IsEnabled.Should().BeTrue();
        policy.Value.Ladder.Should().ContainSingle().Which.Action.Should().Be("ban");
    }

    [Fact]
    public async Task The_purge_choice_of_the_twitch_channel_counts_in_the_youtube_chat()
    {
        await using AppDbContext db = _database.NewContext();
        ViewerContentPurgeSettings settings = new(db);
        bool untouched = await settings.PurgeOnTimeoutAsync(
            LinkedChannelsDatabase.UnlinkedYouTube,
            CancellationToken.None
        );

        await settings.SetPurgeOnTimeoutAsync(
            LinkedChannelsDatabase.Twitch,
            !untouched,
            CancellationToken.None
        );

        (await settings.PurgeOnTimeoutAsync(LinkedChannelsDatabase.YouTube, CancellationToken.None))
            .Should()
            .Be(!untouched);
        (
            await settings.PurgeOnTimeoutAsync(
                LinkedChannelsDatabase.UnlinkedYouTube,
                CancellationToken.None
            )
        )
            .Should()
            .Be(untouched);
    }

    [Fact]
    public async Task The_automod_config_of_the_twitch_channel_counts_in_the_youtube_chat()
    {
        await using AppDbContext db = _database.NewContext();
        db.Records.Add(
            Rule("""{"Type":"caps_filter","Settings":{"threshold":42},"IsEnabled":true}""")
        );
        await db.SaveChangesAsync();

        (await CapsThresholdAsync(LinkedChannelsDatabase.YouTube)).Should().Be(42);
        (await CapsThresholdAsync(LinkedChannelsDatabase.UnlinkedYouTube)).Should().NotBe(42);
    }

    [Fact]
    public async Task The_links_allowed_on_the_twitch_channel_are_allowed_in_the_youtube_chat()
    {
        await using AppDbContext db = _database.NewContext();
        db.ChatFilters.Add(
            new()
            {
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                Name = "Links",
                IsEnabled = true,
                FilterType = ChatFilterType.LinkPolicy,
                LinkPolicyJson = new LinkPolicy
                {
                    AllowedDomains = ["clips.example"],
                }.ToStoredJson(),
            }
        );
        await db.SaveChangesAsync();
        ChatLinkAllowlist allowlist = new(db);

        (await allowlist.GetAsync(LinkedChannelsDatabase.YouTube))
            .Value.AllowedDomains.Should()
            .Equal("clips.example");
        (await allowlist.GetAsync(LinkedChannelsDatabase.UnlinkedYouTube))
            .Value.AllowedDomains.Should()
            .BeEmpty();
    }

    [Fact]
    public async Task A_rule_changed_on_the_twitch_channel_counts_at_the_next_youtube_message()
    {
        await using AppDbContext db = _database.NewContext();
        Domain.Platform.Entities.Record rule = Rule(LinkRule("first"));
        db.Records.Add(rule);
        await db.SaveChangesAsync();
        AutoModRuleCache cache = NewRuleCache(db);

        IReadOnlyList<AutoModRule> before = await cache.GetAsync(
            LinkedChannelsDatabase.YouTube,
            CancellationToken.None
        );
        rule.Data = LinkRule("second");
        await db.SaveChangesAsync();
        cache.Invalidate(LinkedChannelsDatabase.Twitch);
        IReadOnlyList<AutoModRule> after = await cache.GetAsync(
            LinkedChannelsDatabase.YouTube,
            CancellationToken.None
        );

        before.Should().ContainSingle().Which.Name.Should().Be("first");
        after.Should().ContainSingle().Which.Name.Should().Be("second");
        (await cache.GetAsync(LinkedChannelsDatabase.UnlinkedYouTube, CancellationToken.None))
            .Should()
            .BeEmpty();
    }

    private async Task SaveBanAtFirstOffenseAsync(Guid channelId)
    {
        await using AppDbContext db = _database.NewContext();
        Result<ModerationEscalationPolicyDto> saved = await new ModerationEscalationService(
            db,
            TimeProvider.System
        ).UpsertPolicyAsync(
            channelId,
            new(
                IsEnabled: true,
                Ladder: [new(1, "ban", null)],
                OffenseWindowHours: 168,
                CountAutoModViolations: false
            )
        );
        saved.IsSuccess.Should().BeTrue();
    }

    private async Task<EscalationDecision> FirstOffenseAsync(Guid channelId) =>
        (await RecordOffenseAsync(channelId)).Value;

    private async Task<Result<EscalationDecision>> RecordOffenseAsync(Guid channelId)
    {
        await using AppDbContext db = _database.NewContext();
        return await new ModerationEscalationService(db, TimeProvider.System).ResolveAndRecordAsync(
            channelId,
            Viewer,
            "viewer-1"
        );
    }

    private async Task<int> CapsThresholdAsync(Guid channelId)
    {
        await using AppDbContext request = _database.NewRequestContext(channelId);
        ModerationService moderation = new(
            request,
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<ITwitchModeratorsApi>(),
            Substitute.For<IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<IEventBus>(),
            Substitute.For<IChannelPlatformModerator>(),
            Substitute.For<ILowTrustStatusService>()
        );
        Result<AutomodConfigDto> config = await moderation.GetAutomodConfigAsync(
            channelId.ToString()
        );
        return config.Value.CapsFilter.Threshold;
    }

    private static AutoModRuleCache NewRuleCache(AppDbContext db)
    {
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        return new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<AutoModRuleCache>.Instance
        );
    }

    private static string LinkRule(string name) =>
        $$"""{ "Name": "{{name}}", "Type": "links", "Action": "timeout", "IsEnabled": true }""";

    private static Domain.Platform.Entities.Record Rule(string data) =>
        new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            UserId = LinkedChannelsDatabase.Twitch.ToString(),
            RecordType = "moderation_rule",
            Data = data,
        };
}
