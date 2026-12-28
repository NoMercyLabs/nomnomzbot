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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Engagement.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// One setting of a streamer: how the dashboard reads and saves it, which rows it stores for a channel,
/// and what the bot itself does with it in a chat. A path from the root names no channel.
/// </summary>
internal sealed record SafetySetting(
    string Name,
    string Path,
    HttpMethod SaveMethod,
    object? Body,
    string SavedMark,
    Func<AppDbContext, Guid, Task<int>> CountRows,
    Func<IServiceProvider, Guid, Task<bool>> BotApplies
)
{
    private const string RuleName = "shared rule";
    private const string BlockedWord = "sharedblockedword";
    private const int AgeGateDays = 12;
    private const int LadderTimeoutSeconds = 77;
    private const string QuoteText = "shared quote";
    private const int StreakMilestone = 41;
    private const string VoiceWord = "sharedword";
    private const string FeatureKey = "use_link_preview";
    private const string ApprovedHost = "hooks.example.com";

    public static IReadOnlyList<SafetySetting> All { get; } =
    [
        new(
            "spam protection",
            "spam-defense/policy",
            HttpMethod.Put,
            new SpamDefenseSettings { AccountAgeGateDays = AgeGateDays },
            "12",
            (db, channel) =>
                db
                    .SpamDefensePolicies.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            async (services, channel) =>
                (
                    await services
                        .GetRequiredService<ISpamDefenseService>()
                        .GetSettingsAsync(channel)
                ).AccountAgeGateDays == AgeGateDays
        ),
        new(
            "chat filters",
            "moderation/chat-filters",
            HttpMethod.Post,
            new
            {
                FilterType = "Blocklist",
                Name = "shared filter",
                Action = "Delete",
                Terms = new[] { BlockedWord },
            },
            "shared filter",
            (db, channel) =>
                db.ChatFilters.IgnoreQueryFilters().CountAsync(row => row.BroadcasterId == channel),
            RemovesBlockedWordAsync
        ),
        new(
            "moderation rules",
            "moderation/rules",
            HttpMethod.Post,
            new
            {
                Name = RuleName,
                Type = "banned_phrases",
                Action = "delete",
                Settings = new { phrases = new[] { BlockedWord } },
            },
            RuleName,
            CountRulesAsync,
            async (services, channel) =>
                (
                    await services
                        .GetRequiredService<IAutoModRuleCache>()
                        .GetAsync(channel, CancellationToken.None)
                ).Any(rule => rule.Name == RuleName)
        ),
        new(
            "automatic moderation",
            "moderation/automod",
            HttpMethod.Post,
            new
            {
                LinkFilter = new { Enabled = false, Whitelist = Array.Empty<string>() },
                CapsFilter = new { Enabled = true, Threshold = 61 },
                BannedPhrases = new { Enabled = false, Phrases = Array.Empty<string>() },
                EmoteSpam = new { Enabled = false, MaxEmotes = 10 },
            },
            "61",
            CountRulesAsync,
            async (services, channel) =>
                (
                    await services
                        .GetRequiredService<IAutoModRuleCache>()
                        .GetAsync(channel, CancellationToken.None)
                ).Any(rule => rule is { Type: "caps_filter", IsEnabled: true })
        ),
        new(
            "repeat offenses",
            "moderation/escalation",
            HttpMethod.Put,
            new
            {
                IsEnabled = true,
                Ladder = new[]
                {
                    new
                    {
                        AtOffense = 1,
                        Action = "timeout",
                        TimeoutSeconds = LadderTimeoutSeconds,
                    },
                },
                OffenseWindowHours = 24,
                CountAutoModViolations = true,
                DefaultTimeoutSeconds = 600,
            },
            "77",
            (db, channel) =>
                db
                    .ModerationEscalationPolicies.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            AppliesLadderAsync
        ),
        new(
            "content removal",
            "moderation/content-purge",
            HttpMethod.Put,
            new { PurgeOnTimeout = true },
            "true",
            (db, channel) =>
                db
                    .Configurations.IgnoreQueryFilters()
                    .CountAsync(row =>
                        row.BroadcasterId == channel
                        && row.Key == ViewerContentPurgeSettings.PurgeOnTimeoutKey
                    ),
            (services, channel) =>
                services
                    .GetRequiredService<ViewerContentPurgeSettings>()
                    .PurgeOnTimeoutAsync(channel)
        ),
        new(
            "quotes",
            "/api/v1/quotes",
            HttpMethod.Post,
            new { Text = QuoteText },
            QuoteText,
            (db, channel) =>
                db.Quotes.IgnoreQueryFilters().CountAsync(row => row.BroadcasterId == channel),
            async (services, channel) =>
                await services.GetRequiredService<IQuoteService>().GetAsync(channel, 1)
                    is { IsSuccess: true, Value.Text: QuoteText }
        ),
        new(
            "engagement",
            "/api/v1/engagement/config",
            HttpMethod.Put,
            new
            {
                FirstTimeChatterEnabled = true,
                ReturningChatterEnabled = false,
                WatchStreakEnabled = false,
                StreakMilestones = new[] { StreakMilestone },
                GreetCooldownSeconds = 0,
            },
            "[41]",
            (db, channel) =>
                db
                    .EngagementConfigs.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            GreetsFirstTimeChatterAsync
        ),
        new(
            "voice triggers",
            "voice-triggers",
            HttpMethod.Post,
            new { Word = VoiceWord, CooldownSeconds = 0 },
            VoiceWord,
            (db, channel) =>
                db
                    .VoiceTriggers.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            async (services, channel) =>
                await services
                    .GetRequiredService<IVoiceTriggerService>()
                    .ReportAsync(channel, VoiceWord)
                    is { IsSuccess: true, Value.Fired: true }
        ),
        new(
            "features",
            "features",
            HttpMethod.Post,
            null,
            // Only a switch that somebody turned on has a time of turning on.
            "\"enabledAt\":\"",
            (db, channel) =>
                db
                    .ChannelFeatures.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            (services, channel) =>
                services
                    .GetRequiredService<IFeatureService>()
                    .IsFeatureEnabledAsync(channel.ToString(), FeatureKey)
        )
        {
            SavePath = $"features/{FeatureKey}/toggle",
        },
        new(
            "approved hosts",
            "egress-allowlist",
            HttpMethod.Post,
            new { Host = ApprovedHost },
            ApprovedHost,
            (db, channel) =>
                db
                    .HttpEgressAllowlists.IgnoreQueryFilters()
                    .CountAsync(row => row.BroadcasterId == channel),
            (services, channel) =>
                EgressHostAllowlist.IsHostAllowedAsync(
                    services.GetRequiredService<AppDbContext>(),
                    channel,
                    ApprovedHost,
                    CancellationToken.None
                )
        ),
    ];

    /// <summary>Where a save goes, for a setting that is not saved where it is read.</summary>
    public string SavePath { get; init; } = Path;

    public static SafetySetting Named(string name) => All.Single(setting => setting.Name == name);

    private static async Task<bool> GreetsFirstTimeChatterAsync(
        IServiceProvider services,
        Guid channel
    )
    {
        await services
            .GetRequiredService<IEngagementService>()
            .OnChatActivityAsync(
                channel,
                new(
                    StreamerSettingsHost.Stranger,
                    "viewer-1",
                    "Viewer",
                    "session-1",
                    DateTime.UtcNow
                )
            );
        return await services
            .GetRequiredService<AppDbContext>()
            .ViewerEngagementStates.IgnoreQueryFilters()
            .AnyAsync(row =>
                row.BroadcasterId == channel && row.LastGreetedStreamSessionId == "session-1"
            );
    }

    private static Task<int> CountRulesAsync(AppDbContext db, Guid channel) =>
        db
            .Records.IgnoreQueryFilters()
            .CountAsync(row => row.BroadcasterId == channel && row.RecordType == "moderation_rule");

    private static async Task<bool> AppliesLadderAsync(IServiceProvider services, Guid channel)
    {
        Result<EscalationDecision> decision = await services
            .GetRequiredService<IModerationEscalationService>()
            .ResolveAndRecordAsync(channel, StreamerSettingsHost.Stranger, "0000001704");
        return decision is { IsSuccess: true, Value.TimeoutSeconds: LadderTimeoutSeconds };
    }

    private static async Task<bool> RemovesBlockedWordAsync(IServiceProvider services, Guid channel)
    {
        AppDbContext db = services.GetRequiredService<AppDbContext>();
        string provider = await db
            .Channels.Where(row => row.Id == channel)
            .Select(row => row.Provider)
            .SingleAsync();
        ChatMessageReceivedEvent message = new()
        {
            BroadcasterId = channel,
            Provider = provider,
            MessageId = "message-1",
            TwitchBroadcasterId = channel.ToString("N")[^10..],
            UserId = "viewer-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = $"look at {BlockedWord} now",
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };
        await ActivatorUtilities
            .CreateInstance<ChatFilterExecutionHandler>(services)
            .HandleAsync(message);
        return message.WasFiltered;
    }
}
