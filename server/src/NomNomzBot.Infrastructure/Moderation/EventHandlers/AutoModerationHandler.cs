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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Auto-moderation handler that runs on every incoming chat message.
///
/// Supported rule types (stored in Record.Data JSON via ModerationService):
///   - "caps"           — timeout if caps percentage exceeds threshold ("caps_filter" is the AutoMod page's name for it)
///   - "links"          — timeout/ban if message contains a URL ("link_filter" is the AutoMod page's name for it)
///   - "banned_phrases" — timeout/ban if message contains a banned phrase
///
/// Rules are loaded from the DB per-channel and cached for 5 minutes to avoid hot-path DB hits.
/// Exemptions: moderators and the broadcaster are never auto-moderated.
/// </summary>
public sealed class AutoModerationHandler
    : IEventHandler<ChatMessageReceivedEvent>,
        // Exempt from the onboarding gate on purpose: its deletes and timeouts already run as the acting
        // moderator, so a channel that never onboarded is still moderated by the moderator watching it.
        IOnboardingExemptHandler
{
    /// <summary>Used when a timeout rule carries no duration of its own.</summary>
    private const int DefaultTimeoutSeconds = 60;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAutoModRuleCache _rules;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly ILogger<AutoModerationHandler> _logger;

    public AutoModerationHandler(
        IServiceScopeFactory scopeFactory,
        IAutoModRuleCache rules,
        IOutboundSanctionAccessor sanctions,
        ILogger<AutoModerationHandler> logger
    )
    {
        _scopeFactory = scopeFactory;
        _rules = rules;
        _sanctions = sanctions;
        _logger = logger;
    }

    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken
    )
    {
        // Exempt moderators and broadcaster from auto-mod
        if (@event.IsModerator || @event.IsBroadcaster)
            return;

        Guid broadcasterId = @event.BroadcasterId;
        if (broadcasterId == Guid.Empty || string.IsNullOrEmpty(@event.Message))
            return;

        // The channel's own automod rules are what authorise the ban/timeout below.
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.ChannelConfiguration("automod_rule")
        );

        IReadOnlyList<AutoModRule> rules = await _rules.GetAsync(broadcasterId, cancellationToken);
        if (rules.Count == 0 || await OnlySureSpamMayActAsync(broadcasterId, cancellationToken))
            return;

        string message = @event.Message;

        foreach (AutoModRule rule in rules)
        {
            if (!rule.IsEnabled)
                continue;
            if (!ShouldApply(rule, @event))
                continue;

            bool triggered = rule.Type switch
            {
                "caps" or "caps_filter" => CheckCaps(message, rule),
                "links" or "link_filter" => CheckLinks(message, rule),
                "banned_phrases" => CheckBannedPhrases(message, rule),
                "emote_spam" => CheckEmoteSpam(@event.Fragments, rule),
                _ => false,
            };

            if (!triggered)
                continue;

            _logger.LogInformation(
                "AutoMod rule '{Rule}' ({Type}) triggered for user {User} in channel {Channel}: \"{Message}\"",
                rule.Name,
                rule.Type,
                @event.UserLogin,
                broadcasterId,
                message
            );

            // The moderation sub-client resolves the tenant Guid → Twitch id internally;
            // @event.UserId is already the Twitch user id.
            await ApplyActionAsync(
                rule,
                broadcasterId,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.MessageId,
                @event.Provider,
                cancellationToken
            );

            // Stop after first matching rule
            return;
        }
    }

    // Under a moderator's "remove spam in my name" no automod rule runs: a rule is not spam the bot is sure of.
    private async Task<bool> OnlySureSpamMayActAsync(Guid broadcasterId, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        return await scope
                .ServiceProvider.GetRequiredService<IActingModeratorResolverService>()
                .AuthorityAsync(broadcasterId, ct) == AutomaticRemovalAuthority.ModeratorSpamYes;
    }

    // ─── Rule checks ──────────────────────────────────────────────────────────

    private static bool CheckCaps(string message, AutoModRule rule)
    {
        // Only test alphabetic characters
        int letters = message.Count(char.IsLetter);
        if (letters < 5)
            return false; // Too short to enforce

        int upper = message.Count(char.IsUpper);
        double ratio = (double)upper / letters;

        // The AutoMod page saves the threshold as a percent (70); a rule written by hand may hold the ratio (0.7).
        double threshold =
            rule.Settings.TryGetValue("threshold", out object? t)
            && t is JsonElement { ValueKind: JsonValueKind.Number } te
                ? AsRatio(te.GetDouble())
                : 0.7; // Default: 70% caps

        int minLength =
            rule.Settings.TryGetValue("min_length", out object? ml)
            && ml is JsonElement { ValueKind: JsonValueKind.Number } mle
                ? mle.GetInt32()
                : 10;

        return message.Length >= minLength && ratio >= threshold;
    }

    private static double AsRatio(double threshold) => threshold > 1 ? threshold / 100 : threshold;

    /// <summary>
    /// Any link trips the rule, unless every link in the message is on the rule's allow-list.
    ///
    /// <para>The allow-list is what makes a links rule usable at all: a channel that wants "no links"
    /// almost always still wants its own Discord, its schedule, and its clips to pass. Without it the
    /// only options are moderating the streamer's own links or not filtering at all.</para>
    ///
    /// <para>ONE disallowed link is enough to trip, even when the others are allowed — otherwise a
    /// spammer pads a payload with a permitted domain and walks straight through.</para>
    /// </summary>
    private static bool CheckLinks(string message, AutoModRule rule)
    {
        IReadOnlyList<DetectedLink> links = LinkDetector.Find(message);
        if (links.Count == 0)
            return false;

        // "whitelist" is the key the AutoMod page saves; "allowed_domains" is the key a hand-written rule uses.
        // A list saved before addresses were stored as hosts still holds whole URLs.
        HashSet<string> allowed =
        [
            .. ReadStringSet(rule, "allowed_domains").Select(LinkPolicy.HostOf),
            .. ReadStringSet(rule, "whitelist").Select(LinkPolicy.HostOf),
        ];
        if (allowed.Count == 0)
            return true;

        return links.Any(link => link.Host.Length == 0 || !IsAllowedHost(link.Host, allowed));
    }

    /// <summary>
    /// Allowing "example.com" also allows its subdomains ("www.example.com"), but never a lookalike that
    /// merely ends with the same letters ("notexample.com").
    /// </summary>
    private static bool IsAllowedHost(string host, HashSet<string> allowed) =>
        allowed.Any(domain =>
            host.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>
    /// Banned phrases, literal by default and regex when the rule asks for it.
    ///
    /// <para>Regex is opt-in per rule because it is the difference between blocking "cash" and blocking
    /// every word containing it. A pattern that fails to compile falls back to a literal match rather
    /// than silently disarming the rule, and every match runs under a 100ms timeout so a catastrophic
    /// backtracker cannot stall the chat path.</para>
    /// </summary>
    private static bool CheckBannedPhrases(string message, AutoModRule rule)
    {
        if (!rule.Settings.TryGetValue("phrases", out object? phrasesObj))
            return false;
        if (
            phrasesObj is not JsonElement phrasesElem
            || phrasesElem.ValueKind != JsonValueKind.Array
        )
            return false;

        bool useRegex =
            rule.Settings.TryGetValue("use_regex", out object? r)
            && r is JsonElement { ValueKind: JsonValueKind.True };

        string lower = message.ToLowerInvariant();
        foreach (JsonElement phrase in phrasesElem.EnumerateArray())
        {
            string? p = phrase.GetString();
            if (string.IsNullOrEmpty(p))
                continue;

            bool hit = useRegex switch
            {
                true => IsRegexMatch(message, p),
                false => lower.Contains(p.ToLowerInvariant(), StringComparison.Ordinal),
            };

            if (hit)
                return true;
        }

        return false;
    }

    private static bool IsRegexMatch(string message, string pattern)
    {
        try
        {
            return Regex.IsMatch(
                message,
                pattern,
                RegexOptions.IgnoreCase,
                TimeSpan.FromMilliseconds(100)
            );
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            // An invalid pattern must not disarm the rule the operator wrote.
            return message.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static HashSet<string> ReadStringSet(AutoModRule rule, string key)
    {
        if (
            !rule.Settings.TryGetValue(key, out object? raw)
            || raw is not JsonElement { ValueKind: JsonValueKind.Array } element
        )
            return [];

        return
        [
            .. element
                .EnumerateArray()
                .Select(x => x.GetString()?.Trim().ToLowerInvariant())
                .Where(x => !string.IsNullOrEmpty(x))
                .Select(x => x!),
        ];
    }

    private static int? ReadInt(AutoModRule rule, string key) =>
        rule.Settings.TryGetValue(key, out object? raw)
        && raw is JsonElement { ValueKind: JsonValueKind.Number } element
            ? element.GetInt32()
            : null;

    private static bool CheckEmoteSpam(
        IReadOnlyList<Domain.Chat.ValueObjects.ChatMessageFragment> fragments,
        AutoModRule rule
    )
    {
        // "maxEmotes" is the key the AutoMod page saves; "max_emotes" is the key a hand-written rule uses.
        int maxEmotes = ReadInt(rule, "maxEmotes") ?? ReadInt(rule, "max_emotes") ?? 10; // Default: 10 emotes max

        int emoteCount = fragments.Count(f =>
            f.Type.Equals("emote", StringComparison.OrdinalIgnoreCase)
        );
        return emoteCount > maxEmotes;
    }

    private static bool ShouldApply(AutoModRule rule, ChatMessageReceivedEvent @event)
    {
        if (rule.ExemptRoles.Count == 0)
            return true;

        // Exempt the sender if they are at or above any listed role on the unified ladder — the same resolution the
        // chat command gate uses, so a Lead Moderator is exempt wherever a Moderator is, never silently missed.
        int senderLevel = ChatRole
            .Resolve(
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber,
                @event.Badges
            )
            .ToLevelValue();

        foreach (string role in rule.ExemptRoles)
            if (senderLevel >= ChatRole.Parse(role).ToLevelValue())
                return false;

        return true;
    }

    // ─── Action dispatch ──────────────────────────────────────────────────────

    private async Task ApplyActionAsync(
        AutoModRule rule,
        Guid broadcasterId,
        string userId,
        string userLogin,
        string userDisplayName,
        string messageId,
        string provider,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();

            switch (rule.Action.ToLowerInvariant())
            {
                case "timeout":
                case "ban":
                    if (provider == AuthEnums.Platform.Twitch)
                        await ApplyAccountActionAsync(
                            scope,
                            rule,
                            broadcasterId,
                            userId,
                            userLogin,
                            userDisplayName,
                            ct
                        );
                    else
                        await ApplyOriginAccountActionAsync(
                            scope,
                            rule,
                            broadcasterId,
                            userId,
                            provider,
                            ct
                        );
                    break;

                case "delete":
                    // Deleting a message is not an action against the account, so it goes straight to
                    // the platform it arrived on. Only timeouts and bans are offences the ladder needs to remember.
                    Result deleted = await DeleteMessageAsync(
                        scope,
                        broadcasterId,
                        messageId,
                        provider,
                        ct
                    );
                    if (deleted.IsFailure)
                        await ReportFailedDeleteAsync(
                            scope,
                            rule,
                            broadcasterId,
                            userId,
                            userLogin,
                            messageId,
                            deleted.ErrorMessage,
                            ct
                        );
                    break;

                default:
                    _logger.LogWarning("Unknown auto-mod action '{Action}'", rule.Action);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to apply auto-mod action '{Action}' for user {UserId}",
                rule.Action,
                userId
            );
        }
    }

    /// <summary>
    /// Twitch goes straight to Helix. Any other platform goes through <see cref="IInboundOriginModerator"/>
    /// with the message's own provider, never Helix; a platform that cannot act fails like a refused Twitch delete.
    /// </summary>
    private static async Task<Result> DeleteMessageAsync(
        IServiceScope scope,
        Guid broadcasterId,
        string messageId,
        string provider,
        CancellationToken ct
    )
    {
        if (provider == AuthEnums.Platform.Twitch)
        {
            // Signed as the channel owner when the channel is onboarded, otherwise as whichever signed-in
            // moderator is live on the channel right now (Stoney 2026-11-05: a non-onboarded channel's
            // automated actions act in the present moderator's own name, never silently nothing).
            Result<ActingModerator> actor = await scope
                .ServiceProvider.GetRequiredService<IActingModeratorResolverService>()
                .ResolveAsync(broadcasterId, ct);
            if (actor.IsFailure)
                return Result.Failure(
                    actor.ErrorMessage ?? "No acting identity is available for this channel."
                );

            return await scope
                .ServiceProvider.GetRequiredService<ITwitchModerationApi>()
                .DeleteChatMessageAsOperatorAsync(
                    actor.Value.OperatorUserId,
                    actor.Value.BroadcasterTwitchId,
                    messageId,
                    ct
                );
        }

        InboundModerationOutcome outcome = await scope
            .ServiceProvider.GetRequiredService<IInboundOriginModerator>()
            .DeleteMessageAsync(broadcasterId, provider, messageId, ct);
        return (outcome.Status == InboundModerationStatus.Done) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                outcome.Reason ?? "The platform could not carry out the action."
            ),
        };
    }

    /// <summary>
    /// Twitch refused the deletion (typically the bot is not a moderator), so the message is still on
    /// screen. The failure is published as an event: the journal keeps it and the attention inbox shows it to
    /// the streamer. A log line alone would never reach anyone.
    /// </summary>
    private async Task ReportFailedDeleteAsync(
        IServiceScope scope,
        AutoModRule rule,
        Guid broadcasterId,
        string userId,
        string userLogin,
        string messageId,
        string? error,
        CancellationToken ct
    )
    {
        _logger.LogWarning(
            "Auto-mod could not delete message {MessageId} from {UserId} in {BroadcasterId}: {Error}",
            messageId,
            userId,
            broadcasterId,
            error
        );

        await scope
            .ServiceProvider.GetRequiredService<IEventBus>()
            .PublishAsync(
                new AutoModDeleteFailedEvent
                {
                    BroadcasterId = broadcasterId,
                    MessageId = messageId,
                    UserId = userId,
                    UserLogin = userLogin,
                    RuleName = rule.Name,
                    Error = error ?? "unknown error",
                },
                ct
            );
    }

    /// <summary>
    /// A timeout or ban for a Kick or YouTube message goes through <see cref="IInboundOriginModerator"/> with
    /// the message's provider. <see cref="IModerationService"/> and the escalation ladder are keyed to Twitch
    /// ids and Helix, so neither is consulted; a refusal is logged like a failed Twitch action.
    /// </summary>
    private async Task ApplyOriginAccountActionAsync(
        IServiceScope scope,
        AutoModRule rule,
        Guid broadcasterId,
        string userId,
        string provider,
        CancellationToken ct
    )
    {
        IInboundOriginModerator origin =
            scope.ServiceProvider.GetRequiredService<IInboundOriginModerator>();
        string reason = rule.Reason ?? rule.Name;

        InboundModerationOutcome outcome = (rule.Action.ToLowerInvariant() == "ban") switch
        {
            true => await origin.BanUserAsync(broadcasterId, provider, userId, reason, ct),
            false => await origin.TimeoutUserAsync(
                broadcasterId,
                provider,
                userId,
                rule.DurationSeconds ?? DefaultTimeoutSeconds,
                reason,
                ct
            ),
        };

        if (outcome.Status != InboundModerationStatus.Done)
            _logger.LogWarning(
                "Auto-mod '{Action}' failed for user {UserId} in {BroadcasterId}: {Error}",
                rule.Action,
                userId,
                broadcasterId,
                outcome.Reason
            );
    }

    /// <summary>
    /// Timeouts and bans go through <see cref="IModerationService"/>, never straight to Helix.
    ///
    /// <para>The direct-to-Helix path used to be the whole of this method, and it silently cost the
    /// channel every offence automod caught: <c>IModerationService</c> is what emits
    /// <c>UserTimedOut</c>/<c>UserBanned</c>, and those events are what <c>ModerationProjectionService</c>
    /// turns into heat. Acting outside it meant the escalation ladder never saw the very offences the
    /// bot had just acted on, so a repeat offender kept arriving at the ladder as a first-timer.</para>
    ///
    /// <para>Issued as the channel owner, matching the spam executor: this is the channel's own
    /// automation, and no dashboard user is in the loop to attribute it to.</para>
    /// </summary>
    private async Task ApplyAccountActionAsync(
        IServiceScope scope,
        AutoModRule rule,
        Guid broadcasterId,
        string userId,
        string userLogin,
        string userDisplayName,
        CancellationToken ct
    )
    {
        // When the channel counts AutoMod violations as ladder offenses, the ladder's step REPLACES this
        // rule's own timeout or ban, so one message is never punished twice.
        ViolationEscalationOutcome escalated = await scope
            .ServiceProvider.GetRequiredService<IViolationEscalationService>()
            .TryEscalateAsync(
                broadcasterId,
                userId,
                userLogin,
                userDisplayName,
                rule.Reason ?? rule.Name,
                ct
            );
        if (escalated.Handled)
            return;

        // Signed as the channel owner when the channel is onboarded, otherwise as whichever signed-in
        // moderator is live on the channel right now — this is the channel's own automation, so no
        // dashboard user needs to be in the loop, but it must never silently do nothing when the owner
        // has no token on file (Stoney 2026-11-05).
        Result<ActingModerator> actor = await scope
            .ServiceProvider.GetRequiredService<IActingModeratorResolverService>()
            .ResolveAsync(broadcasterId, ct);

        if (actor.IsFailure)
        {
            _logger.LogWarning(
                "Auto-mod could not resolve an acting identity for channel {BroadcasterId}; '{Action}' not applied: {Error}",
                broadcasterId,
                rule.Action,
                actor.ErrorMessage
            );
            return;
        }

        IModerationService moderation =
            scope.ServiceProvider.GetRequiredService<IModerationService>();

        string reason = rule.Reason ?? rule.Name;

        Result<ModerationActionResult> result = (rule.Action.ToLowerInvariant() == "ban") switch
        {
            true => await moderation.BanAsync(
                broadcasterId.ToString(),
                actor.Value.OperatorUserId,
                userId,
                reason,
                null,
                ct
            ),
            false => await moderation.TimeoutAsync(
                broadcasterId.ToString(),
                actor.Value.OperatorUserId,
                userId,
                rule.DurationSeconds ?? DefaultTimeoutSeconds,
                reason,
                null,
                ct
            ),
        };

        if (result.IsFailure)
            _logger.LogWarning(
                "Auto-mod '{Action}' failed for user {UserId} in {BroadcasterId}: {Error}",
                rule.Action,
                userId,
                broadcasterId,
                result.ErrorMessage
            );
    }
}
