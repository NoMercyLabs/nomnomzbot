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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Tts;
using NomNomzBot.Infrastructure.Tts.PipelineActions;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// <see cref="IEventResponseExecutor"/> over the tenant's <see cref="EventResponse"/> rows:
/// <c>chat_message</c> resolves the operator's template against the trigger's variables and sends it via
/// the chat provider — and, when the response opts in (<c>SpeakWithTts</c>), hands the same resolved text
/// to the channel's TTS, whose failure never holds back the chat message; <c>overlay</c> resolves the same template and pushes it (plus the operator's metadata)
/// to the broadcaster's overlay clients — it never also posts to chat; <c>pipeline</c> runs the bound
/// pipeline's cached graph with the variables seeded; <c>none</c> (or a disabled/absent row) does nothing.
/// Scoped — trigger sources resolve it from their own scope (hosted-service handlers) or take it by
/// constructor (already-scoped handlers).
/// </summary>
public sealed class EventResponseExecutor : IEventResponseExecutor
{
    private readonly IApplicationDbContext _db;
    private readonly IPipelineEngine _pipeline;
    private readonly ITemplateResolver _templateResolver;
    private readonly IReplyDispatcher _replies;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly IEventResponseOverlayNotifier _overlayNotifier;
    private readonly ITtsDispatchService _tts;
    private readonly ICommandInvoker _invoker;
    private readonly ILogger<EventResponseExecutor> _logger;
    private readonly IHeldTextService? _heldText;
    private readonly ITtsConfigService? _ttsConfig;
    private readonly ITwitchBotIdentity? _botIdentity;

    public EventResponseExecutor(
        IApplicationDbContext db,
        IPipelineEngine pipeline,
        ITemplateResolver templateResolver,
        IReplyDispatcher replies,
        IOutboundSanctionAccessor sanctions,
        IEventResponseOverlayNotifier overlayNotifier,
        ITtsDispatchService tts,
        ICommandInvoker invoker,
        ILogger<EventResponseExecutor> logger,
        IHeldTextService? heldText = null,
        ITtsConfigService? ttsConfig = null,
        ITwitchBotIdentity? botIdentity = null
    )
    {
        _ttsConfig = ttsConfig;
        _botIdentity = botIdentity;
        _heldText = heldText;
        _invoker = invoker;
        _db = db;
        _pipeline = pipeline;
        _templateResolver = templateResolver;
        _replies = replies;
        _sanctions = sanctions;
        _overlayNotifier = overlayNotifier;
        _tts = tts;
        _logger = logger;
    }

    public async Task ExecuteAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables,
        CancellationToken cancellationToken = default
    )
    {
        await WakeWaitsAsync(broadcasterId, eventTypeKey, variables, cancellationToken);
        using IDisposable sanction = BeginChannelSanction(eventTypeKey);
        await RespondAsync(
            broadcasterId,
            eventTypeKey,
            userId,
            userDisplayName,
            variables,
            replay: false,
            cancellationToken
        );
    }

    public async Task WakeWaitsAsync(
        Guid broadcasterId,
        string eventTypeKey,
        Dictionary<string, string> variables,
        CancellationToken cancellationToken = default
    )
    {
        using IDisposable sanction = BeginChannelSanction(eventTypeKey);
        await SeedPlatformAsync(broadcasterId, variables, cancellationToken);
        await ResumeWaitingRunsAsync(broadcasterId, eventTypeKey, variables, cancellationToken);
    }

    // The response to a live event is the channel's own setup, whoever caused the event. A test or a replay
    // is a person's act, so RunByHandAsync leaves that person in force.
    private IDisposable BeginChannelSanction(string eventTypeKey) =>
        _sanctions.Begin(OutboundSanction.ChannelConfiguration($"event_response:{eventTypeKey}"));

    // By hand is the same response, minus waking parked runs. Only a replay also skips every step that pays,
    // takes or bans: that event happened once already.
    public async Task<EventResponseOutcome> RunByHandAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables,
        EventResponseRun run,
        CancellationToken cancellationToken = default
    )
    {
        await SeedPlatformAsync(broadcasterId, variables, cancellationToken);
        return await RespondAsync(
            broadcasterId,
            eventTypeKey,
            userId,
            userDisplayName,
            variables,
            replay: run == EventResponseRun.Replay,
            cancellationToken
        );
    }

    /// <summary>
    /// Fills <c>{provider}</c> for an event that does not name its platform (going live, a reward, a tip, OBS):
    /// the platform of the channel it happened in. An event that names its own platform keeps it.
    /// </summary>
    private async Task SeedPlatformAsync(
        Guid broadcasterId,
        Dictionary<string, string> variables,
        CancellationToken cancellationToken
    )
    {
        if (variables.ContainsKey("provider"))
            return;

        string? platform = await _db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.Provider)
            .FirstOrDefaultAsync(cancellationToken);
        variables["provider"] = platform ?? AuthEnums.Platform.Twitch;
    }

    // S-PIPE-TREE-d3c: this is THE single choke point every trigger source (74 EventSub
    // translators, timers, rewards, supporters, …) already dispatches through with a real,
    // bus-delivered domain event behind it — so it is also the one place a `wait_for_event`
    // pipeline step can be resumed without inventing a second event-fan-out mechanism. Runs
    // UNCONDITIONALLY, before the EventResponse lookup, because a channel can have a run
    // parked on this event name with no EventResponse row configured for it at all. Failures
    // here must never block the configured response or escape into the event bus.
    private async Task ResumeWaitingRunsAsync(
        Guid broadcasterId,
        string eventTypeKey,
        Dictionary<string, string> variables,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _pipeline.ResumeSuspendedRunsForEventAsync(
                broadcasterId,
                eventTypeKey,
                variables,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to resume wait_for_event runs for {EventType} in {Channel}",
                eventTypeKey,
                broadcasterId
            );
        }
    }

    private async Task<EventResponseOutcome> RespondAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken cancellationToken
    )
    {
        // The response is configured on the main channel (D1); it still runs in the channel that saw the event.
        Guid configId = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
        EventResponse? row = await ResponseRowAsync(
            configId,
            eventTypeKey,
            variables,
            cancellationToken
        );
        EffectiveResponse? config = row switch
        {
            null => null,
            { FollowsPlatformDefault: true } => await PlatformDefaultAsync(
                configId,
                row.EventType,
                cancellationToken
            ),
            _ => new(
                row.IsEnabled,
                row.ResponseType,
                await OwnMessageAsync(row, cancellationToken),
                row.PipelineId,
                row.MetadataJson,
                row.SpeakWithTts,
                row.GetBindingTarget(),
                row.ReplyDelivery
            ),
        };
        if (config is not { IsEnabled: true })
            return EventResponseOutcome.None;

        variables = await WithoutHeldWordsAsync(
            broadcasterId,
            userId,
            variables,
            cancellationToken
        );

        _logger.LogDebug(
            "Executing event response {EventType} ({ResponseType}) for channel {Channel}",
            eventTypeKey,
            config.ResponseType,
            broadcasterId
        );

        try
        {
            return config.ResponseType switch
            {
                "chat_message" => await SendChatMessageAsync(
                    broadcasterId,
                    eventTypeKey,
                    config.Message,
                    config.SpeakWithTts,
                    config.Delivery ?? ReplyDelivery.ChatOnly,
                    variables,
                    userId,
                    cancellationToken
                ),
                "pipeline" when config.Target is { Kind: not BindingTargetKind.Pipeline } =>
                    await RunTargetAsync(
                        broadcasterId,
                        eventTypeKey,
                        config.Target,
                        userId,
                        userDisplayName,
                        variables,
                        replay,
                        cancellationToken
                    ),
                "pipeline" => await RunPipelineAsync(
                    broadcasterId,
                    eventTypeKey,
                    config.PipelineId,
                    userId,
                    userDisplayName,
                    variables,
                    replay,
                    cancellationToken
                ),
                "overlay" => await SendOverlayAsync(
                    broadcasterId,
                    eventTypeKey,
                    config.Message,
                    config.Metadata,
                    variables,
                    cancellationToken
                ),
                // "none" or any unknown type: no action.
                _ => EventResponseOutcome.None,
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to execute event response {EventType} ({ResponseType}) in {Channel}",
                eventTypeKey,
                config.ResponseType,
                broadcasterId
            );
            return EventResponseOutcome.None;
        }
    }

    /// <summary>The ready-made clause that quotes the viewer's words, so it goes when they go.</summary>
    private const string QuoteClauseKey = "also_said";

    /// <summary>
    /// The variables with every viewer word that moderation still holds emptied, so no response type (chat,
    /// overlay, speech, a pipeline or a bound command) can say it. A failed check empties the words too: fail
    /// closed. The caller's bag is shared, so a held word empties a copy. The alert base already waited for a
    /// late hold row, so this reads once.
    /// </summary>
    private async Task<Dictionary<string, string>> WithoutHeldWordsAsync(
        Guid broadcasterId,
        string? viewerUserId,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        if (_heldText is not { } heldText || string.IsNullOrEmpty(viewerUserId))
            return variables;

        string platform = variables.GetValueOrDefault("user.provider") ?? AuthEnums.Platform.Twitch;
        List<string> held = [];
        foreach (string words in TtsViewerWords.Words(variables))
            if (await IsHeldAsync(heldText, broadcasterId, platform, viewerUserId, words, ct))
                held.Add(words);
        if (held.Count == 0)
            return variables;

        Dictionary<string, string> cleaned = new(variables, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in variables)
            if (held.Contains(pair.Value.Trim(), StringComparer.Ordinal))
                cleaned[pair.Key] = string.Empty;
        if (cleaned.ContainsKey(QuoteClauseKey))
            cleaned[QuoteClauseKey] = string.Empty;
        return cleaned;
    }

    private async Task<bool> IsHeldAsync(
        IHeldTextService heldText,
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        string words,
        CancellationToken ct
    )
    {
        try
        {
            return await heldText.IsChatLineHeldAsync(
                broadcasterId,
                viewerUserId,
                words,
                DateTimeOffset.UtcNow,
                ct,
                platform
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "The held-text check failed in {Channel}; the viewer's words are left out",
                broadcasterId
            );
            return true;
        }
    }

    private const string AnonymousKeySuffix = ".anonymous";

    /// <summary>
    /// The row that answers one event key. An anonymous event (<c>{anonymous}</c> = true) keeps the regular key so
    /// a channel pipeline bound to it (its own anonymous branch) runs; only when that key carries no pipeline does
    /// the event fall back to the key's <c>.anonymous</c> row, whose wording names no gifter.
    /// </summary>
    private async Task<EventResponse?> ResponseRowAsync(
        Guid configId,
        string eventTypeKey,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        EventResponse? row = await _db.EventResponses.FirstOrDefaultAsync(
            r => r.BroadcasterId == configId && r.EventType == eventTypeKey,
            ct
        );
        bool hasPipeline = row is { FollowsPlatformDefault: false, ResponseType: "pipeline" };
        bool anonymous =
            variables.TryGetValue("anonymous", out string? flag)
            && string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase);
        if (hasPipeline || !anonymous || eventTypeKey.EndsWith(AnonymousKeySuffix))
            return row;

        string anonymousKey = eventTypeKey + AnonymousKeySuffix;
        return await _db.EventResponses.FirstOrDefaultAsync(
                r => r.BroadcasterId == configId && r.EventType == anonymousKey,
                ct
            ) ?? row;
    }

    /// <summary>
    /// The response a channel that never chose its own gets: the platform default for the event type, as a
    /// chat message. The platform admin's text wins; without one the line is a random pick from the tone
    /// catalogue in the channel's personality tone. Null when no platform default exists for the type
    /// (nothing happens, as before).
    /// </summary>
    private async Task<EffectiveResponse?> PlatformDefaultAsync(
        Guid broadcasterId,
        string eventType,
        CancellationToken ct
    )
    {
        PlatformEventResponseDefault? platform =
            await _db.PlatformEventResponseDefaults.FirstOrDefaultAsync(
                d => d.EventType == eventType,
                ct
            );
        if (platform is null)
            return null;

        string? message =
            EventResponseToneCatalog.OwnText(eventType, platform.Message)
            ?? EventResponseToneCatalog.Pick(await PersonalityAsync(broadcasterId, ct), eventType);
        return new(platform.IsEnabled, "chat_message", message, null, [], platform.SpeakWithTts);
    }

    /// <summary>A chat row of its own with no text speaks a line in the channel's tone; any other row, its own text.</summary>
    private async Task<string?> OwnMessageAsync(EventResponse row, CancellationToken ct) =>
        (
            row.ResponseType == "chat_message"
            && EventResponseToneCatalog.OwnText(row.EventType, row.Message) is null
        ) switch
        {
            true => EventResponseToneCatalog.Pick(
                await PersonalityAsync(row.BroadcasterId, ct),
                row.EventType
            ),
            false => row.Message,
        };

    private async Task<string?> PersonalityAsync(Guid broadcasterId, CancellationToken ct) =>
        await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => c.Personality)
            .FirstOrDefaultAsync(ct);

    /// <summary>The response the runtime actually performs — the channel's own row or the platform default.</summary>
    private sealed record EffectiveResponse(
        bool IsEnabled,
        string ResponseType,
        string? Message,
        Guid? PipelineId,
        Dictionary<string, string> Metadata,
        bool SpeakWithTts,
        BindingTarget? Target = null,
        ReplyDelivery? Delivery = null
    );

    private async Task<EventResponseOutcome> SendChatMessageAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string? messageTemplate,
        bool speakWithTts,
        ReplyDelivery delivery,
        Dictionary<string, string> variables,
        string? viewerUserId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(messageTemplate) || delivery.Target == ReplyTarget.None)
            return EventResponseOutcome.None;

        // The response says where its line goes (chat, the chat overlay, both or neither); one that sets
        // nothing answers in chat as it always did.
        RenderedReply rendered = await ReplyTemplateRenderer.RenderAsync(
            _templateResolver,
            messageTemplate,
            variables,
            broadcasterId,
            delivery,
            ct
        );
        if (
            string.IsNullOrWhiteSpace(rendered.ChatText)
            && string.IsNullOrWhiteSpace(rendered.OverlayText)
        )
            return EventResponseOutcome.None;

        // An event response is background work with no viewer behind it: the channel's own event response
        // configuration sanctions the write.
        ReplyOutcome outcome;
        using (
            _sanctions.Begin(
                OutboundSanction.ChannelConfiguration($"event_response:{eventTypeKey}")
            )
        )
            outcome = await _replies.DispatchAsync(
                new ReplyRequest
                {
                    BroadcasterId = broadcasterId,
                    Text = rendered.ChatText,
                    OverlayText = rendered.OverlayText,
                    Delivery = delivery,
                    // The streamer needs to see these lines, a raid's above all, so the fun switch never hides one.
                    Kind = BotReplyKinds.NeedToKnow,
                },
                ct
            );

        bool spoken =
            speakWithTts
            && outcome.SentToChat
            && await SpeakAsync(
                broadcasterId,
                eventTypeKey,
                rendered.ChatText,
                await ViewerPartsAsync(
                    messageTemplate,
                    variables,
                    broadcasterId,
                    delivery,
                    viewerUserId,
                    ct
                ),
                variables,
                await ViewerTtsStanding.OfAsync(
                    _db,
                    broadcasterId,
                    variables.GetValueOrDefault("user.provider") ?? AuthEnums.Platform.Twitch,
                    viewerUserId,
                    ct
                ),
                viewerUserId,
                ct
            );
        return EventResponseOutcome.None with
        {
            ChatMessagesSent = outcome.SentToChat ? 1 : 0,
            TtsQueued = spoken ? 1 : 0,
        };
    }

    /// <summary>
    /// The spoken line cut into the bot's announcement and what the viewer wrote (a resub or cheer message), the
    /// template rendered once more with the viewer's words marked. Null when the viewer wrote nothing.
    /// </summary>
    private async Task<List<TtsSpeakSegment>?> ViewerPartsAsync(
        string messageTemplate,
        Dictionary<string, string> variables,
        Guid broadcasterId,
        ReplyDelivery delivery,
        string? viewerUserId,
        CancellationToken ct
    )
    {
        if (TtsViewerWords.Words(variables).Count == 0)
            return null;

        RenderedReply marked = await ReplyTemplateRenderer.RenderAsync(
            _templateResolver,
            messageTemplate,
            TtsViewerWords.Mark(variables),
            broadcasterId,
            delivery,
            ct
        );

        return TtsViewerWords.Split(marked.ChatText, viewerUserId ?? string.Empty);
    }

    private static int BitsOf(Dictionary<string, string> variables)
    {
        string? bits =
            variables.GetValueOrDefault("user.bits") ?? variables.GetValueOrDefault("bits");
        return int.TryParse(bits, out int amount) ? amount : 0;
    }

    /// <summary>
    /// Hands the resolved chat line to the channel's TTS. The announcement reads in the channel's default voice
    /// with the viewer's standing, and what the viewer wrote reads in the viewer's own saved voice, in the same
    /// clip. Every other gate (TTS enabled, bits, character cap, censor, moderator approval) belongs to the
    /// dispatch service, exactly as for a pipeline's play_tts step. A rejection or an exception is logged and
    /// never escapes; whether anything could PLAY the line is reported by the tts_speak broadcaster, so nothing
    /// here claims it was heard.
    /// </summary>
    private async Task<bool> SpeakAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string text,
        List<TtsSpeakSegment>? parts,
        Dictionary<string, string> variables,
        string standing,
        string? viewerUserId,
        CancellationToken ct
    )
    {
        try
        {
            if (
                await TtsReadingRules.SkipsBotAccountAsync(
                    _ttsConfig,
                    _botIdentity,
                    broadcasterId,
                    viewerUserId,
                    ct
                )
            )
                return false;

            // Chat mentions a viewer by login; speech says the display name.
            (text, parts) = RewriteAnnouncement(
                text,
                parts,
                line => ChatMentionName.ToSpoken(line, variables)
            );
            if (await TtsReadingRules.HidesUsernamesAsync(_ttsConfig, broadcasterId, ct))
            {
                List<string> names = SpokenNameVariables.From(variables);
                (text, parts) = RewriteAnnouncement(
                    text,
                    parts,
                    line => TtsReadingRules.WithoutNames(line, names)
                );
            }

            Result<TtsDispatchOutcome> result = await _tts.RequestSpeakAsync(
                new(
                    BroadcasterId: broadcasterId,
                    RequestedByUserId: Guid.Empty,
                    RequestedByTwitchUserId: string.Empty,
                    RequestedByDisplayName: string.Empty,
                    Text: text,
                    VoiceIdOverride: null,
                    Segments: parts,
                    BitsAmount: BitsOf(variables),
                    PaidInMoney: ViewerStandingClaims.PaidInMoney(
                        BitsOf(variables),
                        variables.GetValueOrDefault("provider")
                    ),
                    CommunityStanding: standing,
                    SourceMessageId: null,
                    StreamId: null,
                    SpokenNames: SpokenNameVariables.From(variables),
                    Emotes: TtsViewerWords.EmotesIn(
                        variables,
                        variables.GetValueOrDefault("viewer.name")
                    ),
                    RequesterPlatform: variables.GetValueOrDefault("user.provider")
                        ?? AuthEnums.Platform.Twitch
                ),
                ct
            );
            if (result.IsSuccess)
                return true;
            _logger.LogWarning(
                "Event response {EventType} in {Channel} went to chat but was not spoken: {Reason}",
                eventTypeKey,
                broadcasterId,
                result.ErrorMessage
            );
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Event response {EventType} in {Channel} failed to reach TTS after its chat message",
                eventTypeKey,
                broadcasterId
            );
            return false;
        }
    }

    /// <summary>Rewrites the bot's announcement; the words the viewer wrote stay as written.</summary>
    private static (string Text, List<TtsSpeakSegment>? Parts) RewriteAnnouncement(
        string text,
        List<TtsSpeakSegment>? parts,
        Func<string, string> rewrite
    )
    {
        List<TtsSpeakSegment>? announcement = parts
            ?.Select(part =>
                part.Speaker switch
                {
                    TtsSpeaker.Viewer => part,
                    _ => part with { Text = rewrite(part.Text) },
                }
            )
            .Where(part => part.Text.Length > 0)
            .ToList();
        return (rewrite(text), announcement is { Count: > 0 } ? announcement : null);
    }

    private async Task<EventResponseOutcome> SendOverlayAsync(
        Guid broadcasterId,
        string eventTypeKey,
        string? messageTemplate,
        Dictionary<string, string> metadata,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        string resolvedMessage = string.IsNullOrWhiteSpace(messageTemplate) switch
        {
            true => string.Empty,
            false => await _templateResolver.ResolveAsync(
                messageTemplate,
                variables,
                broadcasterId,
                ct
            ),
        };

        await _overlayNotifier.NotifyAsync(
            broadcasterId,
            eventTypeKey,
            resolvedMessage,
            metadata,
            ct
        );
        return EventResponseOutcome.None with { OverlaysShown = 1 };
    }

    /// <summary>
    /// Runs a command or action the row binds directly through the one invoker, with no wrapper pipeline.
    /// A failed run counts as nothing shown; the outcome carries what ran and why it failed.
    /// </summary>
    private async Task<EventResponseOutcome> RunTargetAsync(
        Guid broadcasterId,
        string eventTypeKey,
        BindingTarget target,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken ct
    )
    {
        Dictionary<string, string> targetVariables = new(
            variables,
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["event.name"] = eventTypeKey,
        };
        Result<InvocationOutcome> result = await _invoker.InvokeAsync(
            broadcasterId,
            target,
            new(
                UserId: userId,
                DisplayName: userDisplayName,
                Args: string.Empty,
                TriggerSource: "event",
                Variables: targetVariables,
                IsReplay: replay
            ),
            ct
        );
        if (result.IsFailure)
            _logger.LogWarning(
                "Event response {EventType} in {Channel} could not run its bound {Kind}: {Reason}",
                eventTypeKey,
                broadcasterId,
                target.Kind,
                result.ErrorMessage
            );

        string ran = target.ActionType ?? target.Kind.ToString().ToLowerInvariant();
        EventResponseOutcome shown = result.IsSuccess switch
        {
            true => result.Value.Shown ?? EventResponseOutcome.None,
            false => EventResponseOutcome.None,
        };
        return shown with
        {
            BoundRun = result.IsSuccess switch
            {
                true => new(ran, result.Value.Succeeded, result.Value.Error),
                false => new(ran, false, result.ErrorMessage),
            },
        };
    }

    private async Task<EventResponseOutcome> RunPipelineAsync(
        Guid broadcasterId,
        string eventTypeKey,
        Guid? pipelineId,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken ct
    )
    {
        if (!pipelineId.HasValue)
            return EventResponseOutcome.None;

        Domain.Commands.Entities.Pipeline? pipeline = await _db.Pipelines.FirstOrDefaultAsync(
            p => p.Id == pipelineId.Value,
            ct
        );
        if (pipeline is null || !pipeline.IsEnabled)
            return EventResponseOutcome.None;

        // The run's steps can see which event started it (event.name, the same key a wait_for_event resume
        // uses), so a shoutout step can tell a raid from any other trigger. A copy: the caller's bag is shared.
        Dictionary<string, string> pipelineVariables = new(
            variables,
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["event.name"] = eventTypeKey,
        };

        PipelineExecutionResult result = await _pipeline.ExecuteAsync(
            new()
            {
                BroadcasterId = broadcasterId,
                PipelineId = pipelineId,
                PipelineJson = pipeline.GraphJsonCache ?? "{}",
                TriggeredByUserId = userId ?? string.Empty,
                TriggeredByDisplayName = userDisplayName ?? string.Empty,
                RawMessage = string.Empty,
                InitialVariables = pipelineVariables,
                IsReplay = replay,
            },
            ct
        );

        // Counted so a replay can say what the stream saw and heard.
        return ReplaySteps.Tally(result);
    }
}
