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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// One safety setting of a streamer: how the dashboard reads and saves it, which rows it stores for a channel,
/// and what the bot itself does with it in a chat.
/// </summary>
internal sealed record SafetySetting(
    string Name,
    string Path,
    HttpMethod SaveMethod,
    object Body,
    string SavedMark,
    Func<AppDbContext, Guid, Task<int>> CountRows,
    Func<IServiceProvider, Guid, Task<bool>> BotApplies
)
{
    private const string RuleName = "shared rule";
    private const string BlockedWord = "sharedblockedword";
    private const int AgeGateDays = 12;
    private const int LadderTimeoutSeconds = 77;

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
    ];

    public static SafetySetting Named(string name) => All.Single(setting => setting.Name == name);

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
