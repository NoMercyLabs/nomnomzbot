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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tts.PipelineActions;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Hot-path handler for every incoming chat message.
/// 1. Checks for command prefix (!commandname)
/// 2. Looks up command in the in-memory ChannelRegistry (no DB hit)
/// 3. If no custom command found, checks IBuiltinCommandCatalog (code-defined builtins)
/// 4. Validates permission level: broadcaster > mod > vip > sub > viewer
/// 5. Checks global and per-user cooldowns via ICooldownManager
/// 6. For response-type commands: resolves template variables, sends message
/// 7. For pipeline-type commands: delegates to IPipelineEngine
/// 8. For builtin commands: delegates to IBuiltinCommand.ExecuteAsync
/// </summary>
public sealed class ChatMessageHandler
    : IEventHandler<ChatMessageReceivedEvent>,
        IEventHandler<HeldChatLineReplayedEvent>,
        IOrderedEventHandler
{
    /// <summary>
    /// Runs after every other handler of the line (history, dashboard feed, moderation), which have order 0 or
    /// less: a command that waits (a raid countdown) then holds back no handler and no stored or shown line.
    /// </summary>
    public int Order => 100;

    private readonly IChannelRegistry _registry;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICooldownManager _cooldowns;
    private readonly IReplyDispatcher _replies;
    private readonly IPipelineEngine _pipeline;
    private readonly IBuiltinCommandCatalog _builtins;
    private readonly ITemplateResolver _templateResolver;
    private readonly IEventBus _eventBus;
    private readonly LiveGameSessionRegistry _gameSessions;
    private readonly TimeProvider _timeProvider;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IHeldTextService? _heldText;
    private readonly IBuiltinFeatureGate? _featureGate;
    private readonly HeldChatLineLedger? _heldLines;
    private const int MaxFirstChatChecked = 50_000;
    private const string DenialTtsCooldownKey = "tts:permission-denied";
    private static readonly TimeSpan DenialTtsCooldown = TimeSpan.FromSeconds(30);

    private readonly ILogger<ChatMessageHandler> _logger;

    public ChatMessageHandler(
        IChannelRegistry registry,
        IServiceScopeFactory scopeFactory,
        ICooldownManager cooldowns,
        IReplyDispatcher replies,
        IPipelineEngine pipeline,
        IBuiltinCommandCatalog builtins,
        ITemplateResolver templateResolver,
        IEventBus eventBus,
        LiveGameSessionRegistry gameSessions,
        TimeProvider timeProvider,
        IOutboundSanctionAccessor sanctions,
        IBuiltinResponseComposer composer,
        ILogger<ChatMessageHandler> logger,
        IHeldTextService? heldText = null,
        IBuiltinFeatureGate? featureGate = null,
        HeldChatLineLedger? heldLines = null
    )
    {
        _heldLines = heldLines;
        _featureGate = featureGate;
        _registry = registry;
        _scopeFactory = scopeFactory;
        _cooldowns = cooldowns;
        _replies = replies;
        _pipeline = pipeline;
        _builtins = builtins;
        _templateResolver = templateResolver;
        _eventBus = eventBus;
        _gameSessions = gameSessions;
        _timeProvider = timeProvider;
        _sanctions = sanctions;
        _composer = composer;
        _logger = logger;
        _heldText = heldText;
    }

    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken
    )
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        if (await IsHeldAsync(@event, cancellationToken))
        {
            await DropHeldLineAsync(@event, cancellationToken);
            return;
        }

        // The history handler read the hold first and dropped this line; an approval landed since. Hand the
        // line back through the replay, so it reaches the history and the command path once.
        ChatMessageReceivedEvent? released = _heldLines?.Claim(
            @event.BroadcasterId,
            @event.MessageId
        );
        if (released is not null)
        {
            await _eventBus.PublishAsync(HeldChatLineReplayedEvent.Of(released), cancellationToken);
            return;
        }

        if (_heldLines?.MayRun(@event) == false)
            return;

        await RunAsync(@event, cancellationToken);
    }

    /// <summary>An approved held line: whoever published it claimed it, so it runs here once.</summary>
    Task IEventHandler<HeldChatLineReplayedEvent>.HandleAsync(
        HeldChatLineReplayedEvent @event,
        CancellationToken cancellationToken
    ) => RunAsync(@event.Line, cancellationToken);

    private async Task<bool> IsHeldAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken
    ) => _heldText is not null && await _heldText.IsLineHeldAsync(@event, cancellationToken);

    private async Task DropHeldLineAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken
    )
    {
        _logger.LogInformation(
            "Chat line {MessageId} is held by moderation; it runs when a moderator approves it",
            @event.MessageId
        );
        if (_heldLines is null)
            return;

        _heldLines.RememberDropped(@event);
        // An approval that landed after the hold check found nothing to replay yet: look once more.
        if (await IsHeldAsync(@event, cancellationToken))
            return;

        ChatMessageReceivedEvent? line = _heldLines.Claim(@event.BroadcasterId, @event.MessageId);
        if (line is not null)
            await _eventBus.PublishAsync(HeldChatLineReplayedEvent.Of(line), cancellationToken);
    }

    private async Task RunAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken
    )
    {
        // Cooldown manager is keyed by a string channel id; use the tenant Guid's string form.
        string cooldownChannelKey = @event.BroadcasterId.ToString();

        // Registry/context bootstrap happens on the FIRST message of ANY kind on EVERY ingest — plain
        // chat or a command, Twitch/Kick/YouTube alike — never only when the message happens to parse as
        // a `!command`. A channel whose only live platform is non-Twitch (or a chatter who never types a
        // command) must still get welcome/triggers/timers wired up. EnsureChannelLoadedAsync only needs
        // the tenant Guid + the platform broadcaster id carried on the event, so this is provider-agnostic;
        // GetOrCreateAsync (called underneath) is idempotent, so a warm registry short-circuits here with
        // no re-load and no double-fire below.
        ChannelContext? channelCtx = _registry.Get(@event.BroadcasterId);
        if (channelCtx is null)
        {
            channelCtx = await EnsureChannelLoadedAsync(
                @event.BroadcasterId,
                @event.TwitchBroadcasterId,
                cancellationToken
            );
        }

        // Bot-side standing (J.12): a muted/shadowbanned user's chat still displays, persists, and counts
        // toward room activity/{chatters} (it IS visible chat) — but every bot feature ignores them:
        // no welcome, no commands, no triggers, no poll votes.
        // A line the chat filter removed is treated the same way: no command runs, so no echo of its text.
        bool featureIgnored =
            @event.WasFiltered
            || channelCtx?.ModerationStandingFor(@event.Provider, @event.UserId) is not null;

        if (channelCtx is not null)
        {
            channelCtx.MessageCount++;

            // Track EVERY chatter here (not just command users) so {chatters} reflects the real room —
            // and the first line a user types THIS stream fires the session-first-message trigger
            // (the "welcome them in" chain: sound / overlay / chat, whatever the operator bound).
            bool firstOfSession = channelCtx.SessionChatters.TryAdd(
                @event.UserId,
                new(@event.Provider, @event.UserDisplayName)
            );
            if (firstOfSession && channelCtx.IsLive && !featureIgnored)
                await FireSessionFirstMessageAsync(@event, cancellationToken);

            if (!featureIgnored)
                await RaiseUserFirstChatIfFirstEverAsync(@event, channelCtx, cancellationToken);
        }

        if (featureIgnored)
            return;

        string text = StripReplyMention(@event);
        if (string.IsNullOrEmpty(text))
            return;

        // The command prefix is per-channel (Channel.CommandPrefix, default "!"), read from the registry's
        // cached settings so this stays a no-DB hot path; a changed prefix applies once the registry reloads.
        string commandPrefix = channelCtx?.CommandPrefix ?? "!";

        bool defaultPrefixed = text.StartsWith(commandPrefix, StringComparison.Ordinal);

        // The context is already ensured above (bootstrap runs before the welcome/trigger checks now),
        // so no second lazy-load is needed here for a command's own PrefixMode/MatchMode resolution.
        ChannelContext? ctx = channelCtx;

        (string typedName, string typedArgs) = defaultPrefixed switch
        {
            true => ParseTypedCommand(text[commandPrefix.Length..]),
            false => (string.Empty, string.Empty),
        };
        // A line that types an always-on built-in is that built-in: no name, alias or pattern of a channel
        // command answers it.
        bool typesAlwaysOn = _builtins.Get(typedName) is { IsAlwaysOn: true };

        (CachedCommand? resolvedCommand, string resolvedArgs) = ctx switch
        {
            not null when !typesAlwaysOn => ResolveAuthoredCommand(ctx, text, commandPrefix),
            _ => (null, string.Empty),
        };

        if (resolvedCommand is null && !defaultPrefixed)
        {
            // Old-bot parity: only a non-command line counts as the streamer's first chat. The scheduler
            // dedupes per stream, so a streamer whose first line was a command still qualifies later.
            if (channelCtx is { IsLive: true })
                await QueueAutoShoutoutAsync(@event, cancellationToken);

            // Open chat poll: a bare option number is a VOTE and is consumed — it never doubles as a
            // trigger match while the poll runs.
            if (
                channelCtx?.ActiveChatPoll is { } poll
                && int.TryParse(text, out int optionIndex)
                && optionIndex >= 1
                && optionIndex <= poll.OptionCount
            )
            {
                await RecordPollVoteAsync(poll, @event, optionIndex, cancellationToken);
                return;
            }

            // Soundboard trigger surface: a bare, prefix-less word equal to a clip's TriggerWord plays that clip
            // (case-insensitive whole-message match). An exact match CLAIMS the line — a played, refused, or
            // cooling-down soundboard word never also fires a keyword chat trigger — so the two never double-react.
            if (
                channelCtx is not null
                && !channelCtx.SoundTriggers.IsEmpty
                && channelCtx.SoundTriggers.TryGetValue(text, out CachedSoundTrigger? soundTrigger)
            )
            {
                await FireSoundTriggerAsync(soundTrigger, @event, cancellationToken);
                return;
            }

            // Passive Twitch clip link (S-OBS-08, media-share.md): a bare clip URL posted without the
            // !media prefix goes through the exact same submit path the built-in uses, so it lands in the
            // same moderator approval queue under the identical config gates (enabled/approval/allowed
            // source/cooldown/queue length). A `!media <url>` message never reaches this branch — it is
            // dispatched as a command above, so the two paths are mutually exclusive by construction.
            if (channelCtx is not null)
            {
                string? clipUrl = ExtractTwitchClipUrl(text);
                if (clipUrl is not null)
                    await SubmitPassiveClipLinkAsync(@event, clipUrl, cancellationToken);
            }

            // Ordinary chat line — the keyword chat-trigger surface ("someone says X → the bot reacts").
            if (channelCtx is not null && !channelCtx.ChatTriggers.IsEmpty)
                await FireChatTriggersAsync(channelCtx, @event, text, cancellationToken);
            return;
        }

        // Live-game precedence (live-games.md D6): while a round is in its Lobby/Running phase, that game
        // OWNS its input keywords. If this message's first token IS an active session's keyword (e.g. !heist
        // typed mid-heist), it means JOIN the round — not run a same-named authored command. The event fans
        // out independently to LiveGameInputListener, which is the authoritative consumer for that message,
        // so the command path stands down here to avoid a double-fire. This is a read-only lookup against the
        // same singleton registry the listener uses (no cross-handler "handled" flag). The round of a linked
        // chat is the one of the main channel.
        if (IsClaimedByActiveGame(ctx?.ConfigBroadcasterId ?? @event.BroadcasterId, text))
            return;

        string commandName;
        string args;
        if (resolvedCommand is not null)
        {
            commandName = resolvedCommand.Name.TrimStart('!').ToLowerInvariant();
            args = resolvedArgs;
        }
        else
        {
            // No per-command trigger matched (Custom prefix / non-default MatchMode) — fall back to the
            // classic default-prefix parse so built-ins (which are always Default/StartsWith) still resolve.
            commandName = typedName;
            args = typedArgs;
        }

        if (string.IsNullOrEmpty(commandName))
            return;

        if (ctx is null)
            return;

        // The prefix this command is typed with, so a notice names it the way the viewer types it.
        string usedPrefix = resolvedCommand switch
        {
            null => commandPrefix,
            _ => EffectiveCommandPrefix.Of(
                resolvedCommand.PrefixMode,
                resolvedCommand.CustomPrefix,
                commandPrefix
            ),
        };

        EffectiveLevelLookup level = NewLevelLookup(@event, cancellationToken);

        ctx.LastActivityAt = _timeProvider.GetUtcNow();

        // Reserved built-ins (the data-subject rights floor, gdpr-crypto.md §9) resolve BEFORE any
        // authored command: a channel command can never shadow them and a channel toggle never
        // disables them — the rights floor is always-on.
        IBuiltinCommand? builtin = _builtins.Get(commandName);

        // Offline switch: with the channel not live and no opt-in to stay active, a viewer's command (built-in
        // or authored) does nothing. The rights floor stays on, like it does against every channel toggle.
        if (builtin is not { IsReserved: true } && OfflineCommandGate.Blocks(ctx, @event))
            return;

        // A system command (!permit, !unpermit) is always on and also wins over a same-named channel command,
        // but it keeps the channel's own cooldown and floor.
        bool isAlwaysOn = builtin is { IsAlwaysOn: true };

        // ResolveAuthoredCommand already evaluated EVERY command's own trigger model (including the
        // Default/StartsWith case), so its result is authoritative — a plain dictionary lookup by
        // parsed name here would bypass Exact/Contains/Regex/Custom-prefix rejections for a same-named
        // command whose match actually failed (e.g. an Exact-mode "!hi" command must NOT also answer to
        // "!hi there" just because "hi" is a key in the map).
        CachedCommand? command = isAlwaysOn ? null : resolvedCommand;
        if (isAlwaysOn || command is null)
        {
            // Fall back to built-in catalog (code-defined commands like !uptime).
            if (builtin is null)
                return;

            // A switched-off built-in is silently ignored, exactly like an unrecognized command.
            BuiltinChannelRules rules = BuiltinChannelRules.For(ctx, commandName, builtin);
            if (rules.IsDisabled)
                return;

            if (await IsFeatureInactiveAsync(builtin, ctx, cancellationToken))
                return;

            if (!await level.MeetsAsync(rules.MinPermissionLevel))
            {
                await SendPermissionDeniedNoticeAsync(
                    @event,
                    ctx,
                    usedPrefix,
                    commandName,
                    rules.MinPermissionLevel,
                    cancellationToken
                );
                return;
            }

            bool cooldownExemptForBuiltin = IsCooldownExempt(@event);
            if (
                (
                    rules.CooldownSeconds > 0
                    && _cooldowns.IsOnCooldown(
                        cooldownChannelKey,
                        commandName,
                        cooldownExemptForBuiltin
                    )
                )
                || (
                    rules.UserCooldownSeconds > 0
                    && _cooldowns.IsOnCooldown(
                        cooldownChannelKey,
                        commandName,
                        cooldownExemptForBuiltin,
                        @event.UserId
                    )
                )
            )
            {
                await SendCooldownNoticeAsync(
                    @event,
                    ctx,
                    usedPrefix,
                    commandName,
                    cancellationToken
                );
                return;
            }

            CommandCooldownStart builtinWaits = new(
                _cooldowns,
                cooldownChannelKey,
                commandName,
                @event.UserId,
                channelSeconds: rules.CooldownSeconds,
                userSeconds: rules.UserCooldownSeconds
            );

            BuiltinCommandContext builtinCtx = BuiltinContextOf(
                @event,
                ctx,
                commandName,
                args,
                await level.GetAsync(),
                cancellationToken
            );

            BuiltinOutcome builtinOutcome = await ExecuteBuiltinAndSendAsync(
                builtin,
                builtinCtx,
                @event,
                cancellationToken
            );
            if (builtinCtx.WasRefused)
                builtinWaits.Undo();

            if (builtinOutcome == BuiltinOutcome.SendFailed)
                await SendBuiltinFailureNoticeAsync(@event, ctx, cancellationToken);

            await PublishExecutedAsync(
                @event,
                commandName,
                args,
                CommandOutcomes.FromBuiltin(builtinCtx.SongRequest, FailureOf(builtinOutcome)),
                builtinOutcome == BuiltinOutcome.Success,
                cancellationToken
            );
            return;
        }

        // Permission check
        if (!await level.MeetsAsync(command.MinPermissionLevel))
        {
            _logger.LogDebug(
                "Command {Command} denied for {User} in {Channel}: insufficient permission",
                commandName,
                @event.UserDisplayName,
                @event.BroadcasterId
            );
            await SendPermissionDeniedNoticeAsync(
                @event,
                ctx,
                usedPrefix,
                commandName,
                command.MinPermissionLevel,
                cancellationToken
            );
            return;
        }

        // Global cooldown check — broadcaster/moderator are exempt (never held by a command cooldown).
        bool cooldownExempt = IsCooldownExempt(@event);
        if (
            command.GlobalCooldown > 0
            && _cooldowns.IsOnCooldown(cooldownChannelKey, commandName, cooldownExempt)
        )
        {
            _logger.LogDebug(
                "Command {Command} on global cooldown in {Channel}",
                commandName,
                @event.BroadcasterId
            );
            await SendCooldownNoticeAsync(@event, ctx, usedPrefix, commandName, cancellationToken);
            return;
        }

        // Per-user cooldown check
        if (
            command.UserCooldown > 0
            && _cooldowns.IsOnCooldown(
                cooldownChannelKey,
                commandName,
                cooldownExempt,
                @event.UserId
            )
        )
        {
            _logger.LogDebug(
                "Command {Command} on user cooldown for {User} in {Channel}",
                commandName,
                @event.UserDisplayName,
                @event.BroadcasterId
            );
            await SendCooldownNoticeAsync(@event, ctx, usedPrefix, commandName, cancellationToken);
            return;
        }

        CommandCooldownStart waits = new(
            _cooldowns,
            cooldownChannelKey,
            commandName,
            @event.UserId,
            channelSeconds: command.GlobalCooldown,
            userSeconds: command.UserCooldown
        );

        _logger.LogInformation(
            "Executing command {Command} for {User} in {Channel}",
            commandName,
            @event.UserDisplayName,
            @event.BroadcasterId
        );

        try
        {
            // A "code" command holds its script itself and runs it straight through the script runner; no pipeline
            // sits between. A code command not yet moved onto a script of its own (no CodeScriptId) still runs
            // its bound pipeline below.
            if (command is { Tier: "code", CodeScriptId: { } codeScriptId })
            {
                await RunCodeScriptAsync(
                    @event,
                    ctx,
                    command,
                    codeScriptId,
                    args,
                    level,
                    cancellationToken
                );
                return;
            }

            // A command bound straight to an action or to another command runs it through the one invoker, as
            // the sender. A command with a pipeline has no direct target and keeps the path below.
            if (command.Target is { } target)
            {
                bool targetRefused = await RunCommandTargetAsync(
                    @event,
                    ctx,
                    command,
                    target,
                    args,
                    level,
                    cancellationToken
                );
                if (targetRefused)
                    waits.Undo();
                return;
            }

            bool isPipelineBound = command.Tier is "pipeline" or "code";

            // A pipeline-bound command with no executable graph used to fall silently through to the template
            // branch and answer nothing — the command "ran" (CommandExecutedEvent and all) while the flow
            // behind it never executed, which is indistinguishable from a broken feature. Say it instead:
            // the pipeline is missing, disabled, or was never built.
            if (isPipelineBound && string.IsNullOrEmpty(command.PipelineGraphJson))
                _logger.LogWarning(
                    "Command !{Command} on channel {BroadcasterId} is a pipeline-bound command with no "
                        + "executable graph — its pipeline is missing, disabled, or has never been saved. "
                        + "Nothing ran.",
                    command.Name,
                    @event.BroadcasterId
                );

            if (isPipelineBound && !string.IsNullOrEmpty(command.PipelineGraphJson))
            {
                // Pipelines gate on `user.role` via SYNCHRONOUS conditions, so the variable must carry
                // the EFFECTIVE role up front — a badge-less Editor or a !permit elevation would
                // otherwise fail user_role conditions it rightfully clears (item 24c).
                Dictionary<string, string> variables = await BuildInterpretedVariablesAsync(
                    @event,
                    args,
                    cancellationToken
                );
                variables["user.role"] = await ResolveEffectiveRoleTokenAsync(level);

                PipelineRequest request = new()
                {
                    BroadcasterId = @event.BroadcasterId,
                    // PipelineId lets the engine load live PipelineStep rows and dispatch block-kind steps
                    // (if/switch/loop/random_branch/try/detached_step) through its tree walker — without it
                    // the engine falls back to its flat-only JSON path, which has no block-kind handling at
                    // all (the "fast path" vs. "tree engine" divergence).
                    PipelineId = command.PipelineId,
                    PipelineJson = command.PipelineGraphJson,
                    TriggeredByUserId = @event.UserId,
                    TriggeredByPlatform = @event.Provider,
                    TriggeredByDisplayName = @event.UserDisplayName,
                    MessageId = @event.MessageId,
                    RawMessage = @event.Message,
                    InitialVariables = variables,
                    SpeakWithTts = command.SpeakWithTts,
                    ReplyKind = command.ReplyKind,
                };

                PipelineExecutionResult pipelineResult = await _pipeline.ExecuteAsync(
                    request,
                    cancellationToken
                );

                // Stopped is a deliberate Stop action mid-pipeline — the command still did its work.
                // PartiallyFailed (a step broke the run early) is the one outcome the invoker was never
                // told about before — the pipeline may have sent nothing to chat before it broke, so send
                // exactly one failure notice here instead of leaving the caller guessing.
                bool pipelineSucceeded =
                    pipelineResult.Outcome is PipelineOutcome.Completed or PipelineOutcome.Stopped;
                if (!pipelineSucceeded && !pipelineResult.RepliedToChat)
                    await SendPipelineFailureNoticeAsync(
                        @event,
                        ctx,
                        cancellationToken,
                        pipelineResult.FailureReply
                    );

                await PublishExecutedAsync(
                    @event,
                    command.Name,
                    args,
                    CommandOutcomes.FromPipeline(
                        pipelineResult,
                        command.PipelineName,
                        pipelineSucceeded
                    ),
                    pipelineSucceeded,
                    cancellationToken
                );
            }
            else
            {
                // Simple response command — pick a response (round-robin or random).
                // If the command has no template responses (misconfigured or a builtin key that
                // lives in the Commands table for metadata purposes), fall through to the builtin
                // catalog so the code-defined handler still fires (e.g. !sr, !song, !uptime).
                string response = PickResponse(
                    command.TemplateResponses,
                    $"{ctx.BroadcasterId}:{command.Name}"
                );
                if (string.IsNullOrEmpty(response))
                {
                    // Reuses the catalog lookup done up front (reserved built-ins never reach here —
                    // they short-circuit before the authored-command path).
                    if (builtin is null)
                    {
                        // A pipeline command with no graph and no template has nothing to answer with —
                        // say so instead of leaving the caller guessing whether the bot saw the message.
                        if (isPipelineBound)
                        {
                            await SendNothingRanNoticeAsync(@event, ctx, cancellationToken);
                            await PublishExecutedAsync(
                                @event,
                                command.Name,
                                args,
                                CommandOutcomes.Failed(CommandFailures.NothingRan),
                                succeeded: false,
                                cancellationToken
                            );
                        }

                        return;
                    }

                    if (BuiltinChannelRules.For(ctx, commandName, builtin).IsDisabled)
                        return;

                    if (await IsFeatureInactiveAsync(builtin, ctx, cancellationToken))
                        return;

                    BuiltinCommandContext builtinFallbackCtx = BuiltinContextOf(
                        @event,
                        ctx,
                        commandName,
                        args,
                        await level.GetAsync(),
                        cancellationToken
                    );

                    BuiltinOutcome builtinFallbackOutcome = await ExecuteBuiltinAndSendAsync(
                        builtin,
                        builtinFallbackCtx,
                        @event,
                        cancellationToken
                    );
                    if (builtinFallbackCtx.WasRefused)
                        waits.Undo();

                    if (builtinFallbackOutcome == BuiltinOutcome.SendFailed)
                        await SendBuiltinFailureNoticeAsync(@event, ctx, cancellationToken);

                    await PublishExecutedAsync(
                        @event,
                        command.Name,
                        args,
                        CommandOutcomes.FromBuiltin(
                            builtinFallbackCtx.SongRequest,
                            FailureOf(builtinFallbackOutcome)
                        ),
                        builtinFallbackOutcome == BuiltinOutcome.Success,
                        cancellationToken
                    );
                    return;
                }

                // Build template context
                Dictionary<string, string> variables = await BuildInterpretedVariablesAsync(
                    @event,
                    args,
                    cancellationToken
                );
                // Only a reply that shows the role pays for the resolver; any other reply keeps the badge path.
                if (response.Contains("user.role", StringComparison.Ordinal))
                    variables["user.role"] = await ResolveEffectiveRoleTokenAsync(level);
                // The command says where its reply goes (chat, the chat overlay, both or neither); a command
                // that sets nothing answers in chat as it always did.
                ReplyDelivery delivery = command.ReplyDelivery ?? ReplyDelivery.ChatOnly;
                RenderedReply rendered = await ReplyTemplateRenderer.RenderAsync(
                    _templateResolver,
                    response,
                    variables,
                    @event.BroadcasterId,
                    delivery,
                    cancellationToken
                );

                // The outcome carries the REAL delivery result — a failed chat send, or an overlay nobody has
                // open, is never reported as delivered (the defect class S008 fixed for pipelines and S008c
                // for builtins). A missing overlay gets no chat fallback: the dispatcher hands it to the OBS
                // browser source recovery instead.
                ReplyOutcome outcome = await _replies.DispatchAsync(
                    new ReplyRequest
                    {
                        BroadcasterId = @event.BroadcasterId,
                        Text = rendered.ChatText,
                        OverlayText = rendered.OverlayText,
                        Delivery = delivery,
                        Origin = OriginOf(@event, threaded: true),
                        RequestedBy = @event.UserDisplayName,
                        Kind = command.ReplyKind,
                    },
                    cancellationToken
                );
                if (delivery.SendsToChat && !outcome.SentToChat)
                    await SendBuiltinFailureNoticeAsync(@event, ctx, cancellationToken);
                else if (
                    outcome.SentToChat
                    && command.SpeakWithTts
                    && !string.IsNullOrWhiteSpace(rendered.ChatText)
                )
                    await ReplyTtsPipeline.QueueAsync(
                        _pipeline,
                        @event.BroadcasterId,
                        @event.UserId,
                        @event.UserDisplayName,
                        @event.Provider,
                        ChatMentionName.ToSpoken(rendered.ChatText, variables),
                        cancellationToken
                    );

                bool replied = outcome.Succeeded(delivery);
                await PublishExecutedAsync(
                    @event,
                    command.Name,
                    args,
                    CommandOutcomes.FromReply(outcome, replied),
                    replied,
                    cancellationToken
                );
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error executing command {Command} for {User} in {Channel}",
                commandName,
                @event.UserDisplayName,
                @event.BroadcasterId
            );
            await PublishExecutedAsync(
                @event,
                command.Name,
                args,
                CommandOutcomes.Failed(CommandFailures.Error),
                succeeded: false,
                cancellationToken
            );
        }
    }

    /// <summary>
    /// Resolves the first authored command whose own trigger model (commands-pipelines.md §3.2.1:
    /// <c>PrefixMode</c>/<c>CustomPrefix</c>/<c>MatchMode</c>/<c>MatchPattern</c>) matches the raw message —
    /// evaluated against EACH command's own effective prefix, not just the channel default, so a Custom-prefix
    /// or non-StartsWith command fires from its own trigger and never from the channel's default prefix.
    /// </summary>
    private static (CachedCommand? Command, string Args) ResolveAuthoredCommand(
        ChannelContext ctx,
        string text,
        string channelPrefix
    )
    {
        // ctx.Commands stores the SAME CachedCommand instance under its name key AND every alias key, so
        // iterating .Values visits a multi-alias command more than once — deduplicate by reference and, for
        // each, test every name it answers to (canonical name + aliases) against its own trigger model.
        HashSet<CachedCommand> visited = new(ReferenceEqualityComparer.Instance);
        foreach (CachedCommand candidate in ctx.Commands.Values)
        {
            if (!visited.Add(candidate))
                continue;

            string effectivePrefix = EffectiveCommandPrefix.Of(
                candidate.PrefixMode,
                candidate.CustomPrefix,
                channelPrefix
            );

            foreach (string name in NamesOf(candidate))
            {
                string trigger = effectivePrefix + name;

                switch (candidate.MatchMode)
                {
                    case "Exact":
                        if (text.Equals(trigger, StringComparison.OrdinalIgnoreCase))
                            return (candidate, string.Empty);
                        break;

                    case "Contains":
                        if (ContainsWholeWord(text, trigger))
                            return (candidate, string.Empty);
                        break;

                    case "Regex":
                        if (candidate.CompiledRegex?.IsMatch(text) == true)
                            return (candidate, string.Empty);
                        break;

                    default: // StartsWith
                        if (
                            text.StartsWith(trigger, StringComparison.OrdinalIgnoreCase)
                            && (
                                text.Length == trigger.Length
                                || char.IsWhiteSpace(text[trigger.Length])
                            )
                        )
                        {
                            string args = (text.Length > trigger.Length) switch
                            {
                                true => text[(trigger.Length + 1)..].Trim(),
                                false => string.Empty,
                            };
                            return (candidate, args);
                        }
                        break;
                }

                // Regex has one fixed pattern — trying it once per alias would just re-run the same match.
                if (candidate.MatchMode == "Regex")
                    break;
            }
        }

        return (null, string.Empty);
    }

    private static IEnumerable<string> NamesOf(CachedCommand candidate)
    {
        yield return candidate.Name;
        foreach (string alias in candidate.Aliases)
            yield return alias;
    }

    /// <summary>
    /// The trimmed message text for command parsing. Twitch puts "@&lt;parent name&gt; " in front of a reply's
    /// text, so on a reply that one leading mention of the parent (login or display name) is dropped.
    /// </summary>
    private static string StripReplyMention(ChatMessageReceivedEvent @event)
    {
        string text = @event.Message.Trim();
        if (string.IsNullOrEmpty(@event.ReplyParentMessageId) || !text.StartsWith('@'))
            return text;

        int end = text.IndexOfAny([' ', '\t']);
        string mention = end < 0 ? text[1..] : text[1..end];
        bool isParent =
            mention.Equals(@event.ReplyParentUserLogin, StringComparison.OrdinalIgnoreCase)
            || mention.Equals(@event.ReplyParentUserName, StringComparison.OrdinalIgnoreCase);

        return isParent && end > 0 ? text[end..].TrimStart() : text;
    }

    /// <summary>Whole-word, case-insensitive substring match — used by <c>MatchMode=Contains</c> so a trigger
    /// embedded inside a longer word (e.g. "cat" inside "category") never fires.</summary>
    private static bool ContainsWholeWord(string text, string word)
    {
        if (word.Length == 0)
            return false;

        int idx = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        while (idx >= 0)
        {
            bool leftBoundary = idx == 0 || char.IsWhiteSpace(text[idx - 1]);
            bool rightBoundary =
                idx + word.Length == text.Length || char.IsWhiteSpace(text[idx + word.Length]);
            if (leftBoundary && rightBoundary)
                return true;

            idx = text.IndexOf(word, idx + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    /// <summary>
    /// True when an ACTIVE live-game round for this channel claims the message's first token as one of its
    /// input keywords — the guard that lets a live round shadow a same-named authored command (typing
    /// <c>!heist</c> mid-heist JOINS the heist rather than running a <c>!heist</c> command). Mirrors
    /// <c>LiveGameInputListener</c>'s hot-path gate exactly (non-terminal session, Lobby/Running phase,
    /// case-insensitive first-token keyword match) against the shared singleton
    /// <see cref="LiveGameSessionRegistry"/>, so the two handlers agree on ownership. Purely read-only: a
    /// lock-free registry lookup on the miss path, so chat stays cheap while no game runs.
    /// </summary>
    private bool IsClaimedByActiveGame(Guid broadcasterId, string text)
    {
        if (
            !_gameSessions.TryGet(broadcasterId, out LiveGameSessionRuntime? runtime)
            || runtime.Terminal
            || runtime.Phase is not (LiveGamePhase.Lobby or LiveGamePhase.Running)
        )
            return false;

        string first = text.Split(' ', 2)[0];
        return runtime.Game.Manifest.InputKeywords.Any(k =>
            string.Equals(k, first, StringComparison.OrdinalIgnoreCase)
        );
    }

    /// <summary>
    /// Sends a command / built-in RESPONSE back to the caller as a native reply threaded under their triggering
    /// message (Twitch reply), rather than a separate message that @-mentions them — the reply header already
    /// names the recipient, so built-ins no longer prefix "@user". Falls back to a plain send only when there is
    /// no parent message id to reply to (e.g. a non-Twitch source that doesn't carry one), OR when the reply
    /// form itself was rejected (e.g. a deleted/invalid parent message) — in that case the fallback still
    /// addresses the user via an inline mention, since the reply header is no longer there to do it. Returns the
    /// REAL send outcome — a failed transport send is never reported to the caller as delivered.
    /// </summary>
    private async Task<bool> SendResponseAsync(
        ChatMessageReceivedEvent @event,
        string text,
        CancellationToken ct,
        string kind = BotReplyKinds.NeedToKnow
    )
    {
        ReplyOutcome outcome = await _replies.DispatchAsync(
            new ReplyRequest
            {
                BroadcasterId = @event.BroadcasterId,
                Text = text,
                Delivery = ReplyDelivery.ChatOnly,
                Origin = OriginOf(@event, threaded: true),
                Kind = kind,
            },
            ct
        );
        return outcome.SentToChat;
    }

    /// <summary>
    /// Where a reply to <paramref name="event"/> goes. <paramref name="threaded"/> false drops the message id,
    /// so the chat leg sends a plain message on the same platform instead of a native reply.
    /// </summary>
    private static ReplyOrigin OriginOf(ChatMessageReceivedEvent @event, bool threaded) =>
        new(
            @event.Provider,
            threaded ? @event.MessageId : string.Empty,
            @event.UserDisplayName,
            @event.UserLogin
        );

    /// <summary>
    /// The single notice sent to the invoker when a gate silently blocked their command before —
    /// cooldown and permission-denied used to return with no chat line at all, leaving the caller guessing
    /// whether the bot even saw the message. Exactly ONE line per gated invocation, never zero, never both.
    /// Every notice is a slot of the <c>system</c> reply group, so the channel can re-word it.
    /// </summary>
    private Task SendCooldownNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string prefix,
        string commandName,
        CancellationToken ct
    ) =>
        SendSystemNoticeAsync(
            @event,
            ctx,
            BuiltinResponseSlots.SystemReplies.Cooldown,
            "That command is still on cooldown.",
            ct,
            CooldownRemainingText.Variables(
                prefix,
                commandName,
                LongestRemainingCooldown(@event, commandName)
            )
        );

    /// <summary>
    /// The time until the caller can run the command again: the longer of the channel-wide and the caller's own
    /// window, read from the live cooldown manager. A window that expired between the check and now counts as a
    /// second, so the line never says zero.
    /// </summary>
    private TimeSpan LongestRemainingCooldown(ChatMessageReceivedEvent @event, string commandName)
    {
        string channelKey = @event.BroadcasterId.ToString();
        TimeSpan global = _cooldowns.GetRemainingCooldown(channelKey, commandName) ?? TimeSpan.Zero;
        TimeSpan user =
            _cooldowns.GetRemainingCooldown(channelKey, commandName, @event.UserId)
            ?? TimeSpan.Zero;
        return global > user ? global : user;
    }

    /// <summary>
    /// The denial line goes to chat and is ALSO spoken with TTS in the broadcaster's voice — old-bot parity
    /// (TwitchCommandService.ExecuteCommand sent the same line to SendCachedTts for the broadcaster and to chat).
    /// The speech is best-effort and rate-limited per viewer, so a spammed denial never floods the TTS queue.
    /// </summary>
    private async Task SendPermissionDeniedNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string prefix,
        string commandName,
        int minPermissionLevel,
        CancellationToken ct
    )
    {
        IReadOnlyDictionary<string, string> variables = PermissionRoleText.Variables(
            prefix,
            commandName,
            minPermissionLevel,
            ctx.Language
        );
        string text = await ComposeSystemTextAsync(
            @event,
            ctx,
            BuiltinResponseSlots.SystemReplies.PermissionDeniedRole,
            "{prefix}{command} needs {role}.",
            ct,
            variables
        );
        await SendResponseAsync(@event, text, ct);
        await SpeakDenialAsync(@event, ctx, text, ct);
    }

    private async Task SpeakDenialAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string text,
        CancellationToken ct
    )
    {
        string cooldownChannelKey = @event.BroadcasterId.ToString();
        if (
            _cooldowns.IsOnCooldown(
                cooldownChannelKey,
                DenialTtsCooldownKey,
                IsCooldownExempt(@event),
                @event.UserId
            )
        )
            return;
        _cooldowns.SetCooldown(
            cooldownChannelKey,
            DenialTtsCooldownKey,
            DenialTtsCooldown,
            @event.UserId
        );

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            ITtsDispatchService? tts = scope.ServiceProvider.GetService<ITtsDispatchService>();
            IUserService? users = scope.ServiceProvider.GetService<IUserService>();
            if (tts is null || users is null)
                return;

            // The streamer is the owner of the main channel. Only without a Twitch channel is it the account of
            // the chat's own platform, so a Kick or YouTube id is never stored as a Twitch person.
            (string ownerId, string ownerLogin, string ownerPlatform) =
                ctx.Main.TwitchChannelId switch
                {
                    { } twitchId => (twitchId, ctx.Main.Login, AuthEnums.Platform.Twitch),
                    null => (ctx.TwitchChannelId, ctx.ChannelName, @event.Provider),
                };
            string ownerName = ctx.DisplayName ?? ownerLogin;
            Result<UserDto> owner = await users.GetOrCreateAsync(
                ownerId,
                ownerLogin,
                ownerName,
                ownerPlatform,
                ct
            );
            if (owner.IsFailure || !Guid.TryParse(owner.Value.Id, out Guid ownerUserId))
                return;

            Result<TtsDispatchOutcome> spoken = await tts.RequestSpeakAsync(
                new(
                    BroadcasterId: @event.BroadcasterId,
                    RequestedByUserId: ownerUserId,
                    RequestedByTwitchUserId: ownerId,
                    RequestedByDisplayName: ownerName,
                    Text: text,
                    VoiceIdOverride: null,
                    BitsAmount: 0,
                    CommunityStanding: "broadcaster",
                    SourceMessageId: @event.MessageId,
                    StreamId: null,
                    AlreadyPaid: true,
                    RequesterPlatform: ownerPlatform
                ),
                ct
            );
            if (spoken.IsFailure)
                _logger.LogDebug(
                    "Denial TTS not spoken in {Channel}: {Error}",
                    @event.BroadcasterId,
                    spoken.ErrorMessage
                );
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Denial TTS failed in {Channel}", @event.BroadcasterId);
        }
    }

    /// <summary>
    /// Runs the code script a <c>code</c> command holds. The script talks to chat itself (<c>chat.reply</c>), so a
    /// clean run sends nothing here; a run that does not complete gets the one failure notice.
    /// </summary>
    private async Task RunCodeScriptAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        CachedCommand command,
        Guid codeScriptId,
        string args,
        EffectiveLevelLookup level,
        CancellationToken ct
    )
    {
        Dictionary<string, string> variables = await BuildInterpretedVariablesAsync(
            @event,
            args,
            ct
        );
        variables["user.role"] = await ResolveEffectiveRoleTokenAsync(level);
        ScriptInvocation invocation = ScriptInvocationFactory.Create(
            Guid.NewGuid().ToString("N"),
            @event.UserId,
            @event.Provider,
            @event.UserDisplayName,
            ScriptInvocationFactory.ArgsOf(args),
            variables,
            @event.MessageId,
            ChatMentionName.For(@event.UserDisplayName, @event.UserLogin)
        );

        bool succeeded;
        using (IServiceScope scope = _scopeFactory.CreateScope())
        {
            IScriptRunner runner = scope.ServiceProvider.GetRequiredService<IScriptRunner>();
            Result<ScriptRunResult> run = await runner.RunAsync(
                codeScriptId,
                @event.BroadcasterId,
                invocation,
                ct
            );
            succeeded = run is { IsSuccess: true, Value.Outcome: ScriptExecutionOutcome.Success };
        }

        if (!succeeded)
            await SendPipelineFailureNoticeAsync(@event, ctx, ct);

        await PublishExecutedAsync(
            @event,
            command.Name,
            args,
            CommandOutcomes.Plain(succeeded),
            succeeded,
            ct
        );
    }

    /// <summary>
    /// Runs the action or command a chat command is bound to directly. The invoker sends the reply itself; a run
    /// that does not succeed gets the one failure notice. True when the target refused the sender for their role.
    /// </summary>
    private async Task<bool> RunCommandTargetAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        CachedCommand command,
        BindingTarget target,
        string args,
        EffectiveLevelLookup level,
        CancellationToken ct
    )
    {
        Dictionary<string, string> variables = await BuildInterpretedVariablesAsync(
            @event,
            args,
            ct
        );
        variables["user.role"] = await ResolveEffectiveRoleTokenAsync(level);

        bool succeeded;
        bool refused;
        string? failureReply;
        using (IServiceScope scope = _scopeFactory.CreateScope())
        {
            ICommandInvoker invoker = scope.ServiceProvider.GetRequiredService<ICommandInvoker>();
            Result<InvocationOutcome> run = await invoker.InvokeAsync(
                @event.BroadcasterId,
                target,
                new(
                    @event.UserId,
                    @event.UserDisplayName,
                    args,
                    "chat-command",
                    EffectiveRole: variables["user.role"],
                    Variables: variables
                ),
                ct
            );
            succeeded = run is { IsSuccess: true, Value.Succeeded: true };
            refused = run is { IsSuccess: true, Value.Refused: true };
            failureReply = run.IsSuccess ? run.Value.FailureReply : null;
            if (!succeeded)
                _logger.LogWarning(
                    "Command !{Command} in {Channel} could not run its {Kind} target: {Error}",
                    command.Name,
                    @event.BroadcasterId,
                    target.Kind,
                    run.IsFailure ? run.ErrorMessage : run.Value.Error
                );
        }

        if (!succeeded)
            await SendPipelineFailureNoticeAsync(@event, ctx, ct, failureReply);

        await PublishExecutedAsync(
            @event,
            command.Name,
            args,
            CommandOutcomes.Plain(succeeded),
            succeeded,
            ct
        );
        return refused;
    }

    /// <summary>
    /// The single notice sent to the invoker when a pipeline-backed command run PartiallyFailed
    /// (a step broke the run early) — without this the invoker has no way to know their command hit a snag,
    /// since a partially-run pipeline may have sent nothing to chat itself before failing. A run that named
    /// its reason (<paramref name="failureReply"/>) answers with that instead.
    /// </summary>
    private Task SendPipelineFailureNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        CancellationToken ct,
        string? failureReply = null
    ) =>
        failureReply switch
        {
            null => SendSystemNoticeAsync(
                @event,
                ctx,
                BuiltinResponseSlots.SystemReplies.Failed,
                "Sorry, that command hit a snag and didn't finish.",
                ct
            ),
            _ => SendResponseAsync(@event, failureReply, ct),
        };

    /// <summary>
    /// The single notice sent to the invoker when a builtin's reply never actually reached chat
    /// (<see cref="BuiltinOutcome.SendFailed"/>) — mirrors <see cref="SendPipelineFailureNoticeAsync"/> so a
    /// builtin whose transport send failed is never left silent even though its logic ran fine.
    /// </summary>
    private Task SendBuiltinFailureNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        CancellationToken ct
    ) => SendPipelineFailureNoticeAsync(@event, ctx, ct);

    /// <summary>The notice for a pipeline command that has no saved pipeline to run.</summary>
    private Task SendNothingRanNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        CancellationToken ct
    ) =>
        SendSystemNoticeAsync(
            @event,
            ctx,
            BuiltinResponseSlots.SystemReplies.NothingRan,
            "That command has nothing set up to run yet.",
            ct
        );

    /// <summary>Renders one <c>system</c> slot in the channel's voice (channel override, platform text, tone) and replies with it.</summary>
    private async Task<bool> SendSystemNoticeAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string slot,
        string neutralFallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string>? variables = null
    ) =>
        await SendResponseAsync(
            @event,
            await ComposeSystemTextAsync(@event, ctx, slot, neutralFallback, ct, variables),
            ct
        );

    private async Task<string> ComposeSystemTextAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string slot,
        string neutralFallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string>? variables = null
    )
    {
        return await _composer.ComposeAsync(
            new()
            {
                BroadcasterId = @event.BroadcasterId,
                Personality = ctx.Personality,
                BuiltinKey = BuiltinResponseSlots.SystemReplies.Key,
                Slot = slot,
                NeutralFallback = neutralFallback,
                Variables = variables,
            },
            ct
        );
    }

    /// <summary>A built-in whose feature is off or not connected stays silent in chat (no reply, no cooldown).</summary>
    private async Task<bool> IsFeatureInactiveAsync(
        IBuiltinCommand builtin,
        ChannelContext ctx,
        CancellationToken ct
    )
    {
        if (_featureGate is null)
            return false;

        Guid areaChannelId = BuiltinFeatureAreas.ChannelOf(
            builtin.FeatureArea,
            ctx.BroadcasterId,
            ctx.ConfigBroadcasterId
        );
        FeatureAreaStatus status = await _featureGate.CheckAsync(builtin, areaChannelId, ct);
        return !status.IsActive;
    }

    /// <summary>
    /// Runs a builtin and, when it produced a reply, sends it — returning the REAL outcome so the caller
    /// (direct dispatch or the template-response fallback) can record an honest <see cref="CommandExecutedEvent"/>
    /// and, on <see cref="BuiltinOutcome.SendFailed"/>, give the invoker exactly one failure line. Before this,
    /// both builtin call sites discarded the chat-send bool from <see cref="SendResponseAsync"/> and always
    /// recorded success as long as the builtin's own logic didn't fail — a reply that never reached chat was
    /// still reported as delivered.
    /// </summary>
    private async Task<BuiltinOutcome> ExecuteBuiltinAndSendAsync(
        IBuiltinCommand builtin,
        BuiltinCommandContext builtinCtx,
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        Result<string> result;
        try
        {
            // A built-in runs because the broadcaster left it enabled for their channel (or it is reserved
            // and always on) — the same basis IPipelineEngine already claims for a channel's own pipelines.
            // Naming the built-in key is what lets a broadcaster trace an outbound change (e.g. a song
            // landing in their Spotify queue) back to the feature they left switched on.
            using IDisposable sanction = _sanctions.Begin(
                OutboundSanction.ChannelConfiguration($"builtin:{builtin.BuiltinKey}")
            );
            result = await builtin.ExecuteAsync(builtinCtx, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // A throwing builtin used to take the whole chat handler down with it: the message was never
            // answered, nothing named the command, and the failure was indistinguishable from the command
            // not existing. One built-in failing must never silence the rest of chat.
            _logger.LogError(
                ex,
                "Built-in {Builtin} threw for {User} in {Channel}",
                builtin.BuiltinKey,
                @event.UserDisplayName,
                @event.BroadcasterId
            );
            return BuiltinOutcome.ExecutionFailed;
        }

        if (!result.IsSuccess)
        {
            // Previously returned in silence, so a built-in that refused left NO trace anywhere — which is
            // exactly why `!update` answering nothing could not be diagnosed from the box.
            _logger.LogWarning(
                "Built-in {Builtin} failed for {User} in {Channel}: {Error}",
                builtin.BuiltinKey,
                @event.UserDisplayName,
                @event.BroadcasterId,
                result.ErrorMessage
            );
            return BuiltinOutcome.ExecutionFailed;
        }

        if (string.IsNullOrEmpty(result.Value))
        {
            _logger.LogDebug(
                "Built-in {Builtin} ran for {User} in {Channel} and chose to say nothing",
                builtin.BuiltinKey,
                @event.UserDisplayName,
                @event.BroadcasterId
            );
            return BuiltinOutcome.Success;
        }

        string kind = BuiltinFeatureAreas.ReplyKindOf(builtin.FeatureArea);
        if (!await SendResponseAsync(@event, result.Value, ct, kind))
        {
            _logger.LogWarning(
                "Built-in {Builtin} answered but the reply never reached chat in {Channel}",
                builtin.BuiltinKey,
                @event.BroadcasterId
            );
            return BuiltinOutcome.SendFailed;
        }

        if (builtinCtx is { SpeakWithTts: true, HasSpoken: false })
            await ReadBuiltinReplyAloudAsync(builtin.BuiltinKey, @event, result.Value, ct);
        return BuiltinOutcome.Success;
    }

    // The reply is already in chat, so speech that fails never turns the command into a failed one.
    private async Task ReadBuiltinReplyAloudAsync(
        string builtinKey,
        ChatMessageReceivedEvent @event,
        string reply,
        CancellationToken ct
    )
    {
        try
        {
            await ReplyTtsPipeline.QueueAsync(
                _pipeline,
                @event.BroadcasterId,
                @event.UserId,
                @event.UserDisplayName,
                @event.Provider,
                ChatMentionName.ToSpoken(reply, @event.UserDisplayName, @event.UserLogin),
                ct
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Built-in {Builtin} answered in {Channel} but its reply was not read aloud",
                builtinKey,
                @event.BroadcasterId
            );
        }
    }

    /// <summary>
    /// Real outcome of a builtin invocation, distinguishing a builtin whose OWN logic failed
    /// (<see cref="ExecutionFailed"/>) from one that ran fine but whose reply never reached chat
    /// (<see cref="SendFailed"/>) — both must record as a failed <see cref="CommandExecutedEvent"/>, but only
    /// <see cref="SendFailed"/> needs a failure notice (an <see cref="ExecutionFailed"/> builtin already chose
    /// to say nothing).
    /// </summary>
    private enum BuiltinOutcome
    {
        Success,
        ExecutionFailed,
        SendFailed,
    }

    private static string? FailureOf(BuiltinOutcome outcome) =>
        outcome switch
        {
            BuiltinOutcome.ExecutionFailed => CommandFailures.Error,
            BuiltinOutcome.SendFailed => CommandFailures.ReplyNotSent,
            _ => null,
        };

    /// <summary>
    /// Publishes the single command-execution fact (<see cref="CommandExecutedEvent"/>) the hub broadcast,
    /// the use-count, and the analytics projections all fold from. A bus failure is logged and swallowed —
    /// bookkeeping must never break the chat hot path.
    /// </summary>
    private async Task PublishExecutedAsync(
        ChatMessageReceivedEvent @event,
        string commandName,
        string args,
        CommandOutcome outcome,
        bool succeeded,
        CancellationToken ct
    )
    {
        try
        {
            await _eventBus.PublishAsync(
                new CommandExecutedEvent
                {
                    BroadcasterId = @event.BroadcasterId,
                    CommandName = commandName,
                    UserId = @event.UserId,
                    Username = @event.UserLogin,
                    UserDisplayName = @event.UserDisplayName,
                    Succeeded = succeeded,
                    MessageId = @event.MessageId,
                    Arguments = args,
                    Outcome = outcome,
                },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to publish CommandExecutedEvent for {Command} in {Channel}",
                commandName,
                @event.BroadcasterId
            );
        }
    }

    /// <summary>The word typed after the channel prefix, lower case, and the text behind it.</summary>
    private static (string Name, string Args) ParseTypedCommand(string afterPrefix)
    {
        int spaceIdx = afterPrefix.IndexOf(' ');
        return (spaceIdx > 0) switch
        {
            true => (
                afterPrefix[..spaceIdx].ToLowerInvariant(),
                afterPrefix[(spaceIdx + 1)..].Trim()
            ),
            false => (afterPrefix.ToLowerInvariant(), string.Empty),
        };
    }

    /// <summary>What a built-in gets to know about the chat line that runs it.</summary>
    private static BuiltinCommandContext BuiltinContextOf(
        ChatMessageReceivedEvent @event,
        ChannelContext ctx,
        string commandName,
        string args,
        int roleLevel,
        CancellationToken ct
    ) =>
        new()
        {
            BroadcasterId = @event.BroadcasterId,
            ConfigBroadcasterId = ctx.ConfigBroadcasterId,
            TriggeringUserId = @event.UserId,
            TriggeringPlatform = @event.Provider,
            TriggeringUserDisplayName = @event.UserDisplayName,
            TriggeringUserLogin = @event.UserLogin,
            MessageId = @event.MessageId,
            RoleLevel = roleLevel,
            CommandPrefix = ctx.CommandPrefix,
            Args = args,
            // A reply carries the parent message + author so a built-in can capture it (e.g. !quote add).
            ReplyParentMessageBody = @event.ReplyParentMessageBody,
            ReplyParentUserName = @event.ReplyParentUserName,
            ReplyParentMessageId = @event.ReplyParentMessageId,
            ReplyParentUserLogin = @event.ReplyParentUserLogin,
            ReplyThreadUserName = @event.ReplyThreadUserName,
            // The personality tone drives the built-in's phrasing; the channel's own per-slot reply
            // overrides are applied by the response composer itself (commands-pipelines.md §11).
            Personality = ctx.Personality,
            Language = ctx.Language,
            SpeakWithTts = ctx.BuiltinTtsEnabled.ContainsKey(commandName),
            CancellationToken = ct,
        };

    /// <summary>
    /// The chat command gate on the unified ladder (roles-permissions §0): effective level =
    /// MAX(live Twitch-badge level, <see cref="IRoleResolver"/> resolved level — community standing,
    /// bot-granted <c>ChannelMemberships</c>, active <c>PermitGrants</c>). The live badge stays in the MAX
    /// because it is the freshest Twitch truth (stored standing rows can lag sync). Hot-path short-circuit:
    /// when the badge level alone meets the floor (always true for Everyone-floor commands and plain
    /// badge-qualified callers), the DB is never touched — the resolver runs only when the badge is
    /// insufficient, i.e. exactly the case where a badge-less Editor membership or a <c>!permit</c>
    /// elevation must be honored instead of silently ignored. The same lookup then hands a built-in its
    /// <c>RoleLevel</c>, so the gate and the built-in agree and the resolver runs at most once per message.
    /// </summary>
    private EffectiveLevelLookup NewLevelLookup(
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    ) => new(BadgeLevel(@event), () => TryResolveEffectiveLevelAsync(@event, ct));

    /// <summary>
    /// The resolver leg of the ladder (community standing, bot-granted memberships, active permits) —
    /// null when the chatter/resolver cannot resolve, so every caller fails CLOSED to the badge level
    /// (a resolver error must never elevate).
    /// </summary>
    private async Task<int?> TryResolveEffectiveLevelAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();

            // The event carries the platform user id; the resolver needs the internal User id. A chatter IS
            // a (possibly not-set-up) User row — the same get-or-create seam every chat-ingest handler uses.
            IUserService users = scope.ServiceProvider.GetRequiredService<IUserService>();
            Result<UserDto> user = await users.GetOrCreateAsync(
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Provider,
                ct
            );
            if (user.IsFailure || !Guid.TryParse(user.Value.Id, out Guid viewerUserId))
                return null;

            IRoleResolver roleResolver = scope.ServiceProvider.GetRequiredService<IRoleResolver>();
            Result<int> resolved = await roleResolver.ResolveEffectiveLevelAsync(
                viewerUserId,
                @event.BroadcasterId,
                ct
            );
            return resolved.IsSuccess ? resolved.Value : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Effective-level resolution failed for {User} in {Channel}; falling back to badge level",
                @event.UserLogin,
                @event.BroadcasterId
            );
            return null;
        }
    }

    /// <summary>
    /// The EFFECTIVE role token for the pipeline's <c>user.role</c> variable (item 24c): a badge-less
    /// Editor, a bot-granted membership, or an active <c>!permit</c> elevation must clear a
    /// <c>user_role</c> condition exactly like they clear the command gate — the badge alone lies about
    /// them. Short-circuits on a broadcaster badge (nothing outranks it); degrades to the badge role
    /// when the resolver cannot answer.
    /// </summary>
    private static async Task<string> ResolveEffectiveRoleTokenAsync(EffectiveLevelLookup level)
    {
        int effective = await level.GetAsync();
        return ChatRole.ToToken(AuthorizationLadder.FromLevelValue(effective));
    }

    /// <summary>
    /// The line a random-response command speaks, never the same one twice running (see
    /// <see cref="NoImmediateRepeatPicker"/>) — a uniform draw repeats back-to-back 1-in-N of the time, and in
    /// chat an immediately repeated "random" line reads as the bot being broken rather than as chance.
    /// <paramref name="commandKey"/> is keyed by channel+command, so unrelated commands never influence
    /// each other's memory.
    /// </summary>
    private static string PickResponse(string[] responses, string commandKey) =>
        responses.Length == 0 ? string.Empty : NoImmediateRepeatPicker.Pick(responses, commandKey);

    /// <summary>
    /// Matches the channel's cached keyword triggers against an ordinary chat line: the pattern first,
    /// then the role floor, then the per-trigger channel cooldown (the spam guard). One trigger answers, so
    /// one line never fires a barrage; <see cref="TriggerOrder"/> says which. The floor checks the EFFECTIVE role, exactly like the command gate:
    /// the badge first, and only when the badge is below the floor the resolver (bot-granted roles,
    /// permits), at most once per message. A matched trigger runs its bound pipeline (the full reaction
    /// chain) or sends its resolved template line. Failures never reach the chat hot path.
    /// </summary>
    private async Task FireChatTriggersAsync(
        ChannelContext ctx,
        ChatMessageReceivedEvent @event,
        string text,
        CancellationToken ct
    )
    {
        EffectiveLevelLookup level = NewLevelLookup(@event, ct);
        string cooldownChannelKey = @event.BroadcasterId.ToString();

        List<CachedChatTrigger> matches = [];
        foreach (CachedChatTrigger candidate in ctx.ChatTriggers.Values)
        {
            if (
                TriggerMatches(candidate, text)
                && await level.MeetsAsync(candidate.MinPermissionLevel)
            )
                matches.Add(candidate);
        }

        IReadOnlyList<CachedChatTrigger> sorted = TriggerOrder.Sort(
            matches,
            phrase: match => match.Pattern,
            createdAt: match => match.CreatedAt,
            id: match => match.Id
        );
        CachedChatTrigger? trigger = TriggerOrder.FirstReady(
            sorted,
            match =>
                _cooldowns.IsOnCooldown(
                    cooldownChannelKey,
                    TriggerCooldownKey(match),
                    IsCooldownExempt(@event)
                )
        );
        if (trigger is null)
            return;

        if (trigger.CooldownSeconds > 0)
            _cooldowns.SetCooldown(
                cooldownChannelKey,
                TriggerCooldownKey(trigger),
                TimeSpan.FromSeconds(trigger.CooldownSeconds)
            );

        try
        {
            string roleToken = await ResolveEffectiveRoleTokenAsync(level);
            await ExecuteChatTriggerAsync(trigger, @event, text, roleToken, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Chat trigger {TriggerId} failed in {Channel}",
                trigger.Id,
                @event.BroadcasterId
            );
        }
    }

    private static string TriggerCooldownKey(CachedChatTrigger trigger) =>
        $"trigger:{trigger.Id:N}";

    /// <summary>
    /// Plays a soundboard clip whose <see cref="CachedSoundTrigger.TriggerWord"/> the chatter typed: the
    /// community-standing floor first, then the per-clip cooldown (the spam guard), then resolve-and-push to the
    /// overlay audio bus (the same path <c>play_sound</c> and the dashboard preview use — resolved through a scope
    /// because the sound services are scoped). A below-floor speaker is silently refused; a clip that resolves as
    /// missing/disabled simply does not play. Failures never reach the chat hot path.
    /// </summary>
    private async Task FireSoundTriggerAsync(
        CachedSoundTrigger trigger,
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        if (!await NewLevelLookup(@event, ct).MeetsAsync(trigger.MinPermissionLevel))
            return;

        string cooldownChannelKey = @event.BroadcasterId.ToString();
        string cooldownKey = $"sound:{trigger.ClipId:N}";
        if (_cooldowns.IsOnCooldown(cooldownChannelKey, cooldownKey, IsCooldownExempt(@event)))
            return;

        if (trigger.CooldownSeconds > 0)
            _cooldowns.SetCooldown(
                cooldownChannelKey,
                cooldownKey,
                TimeSpan.FromSeconds(trigger.CooldownSeconds)
            );

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            ISoundClipService clips = scope.ServiceProvider.GetRequiredService<ISoundClipService>();
            ISoundClipOverlayNotifier overlay =
                scope.ServiceProvider.GetRequiredService<ISoundClipOverlayNotifier>();

            Result<SoundPlaybackDto> resolved = await clips.ResolveForPlaybackAsync(
                @event.BroadcasterId,
                trigger.ClipId.ToString(),
                volumeOverride: null,
                ct
            );
            if (!resolved.IsSuccess)
                return;

            await overlay.PlaySoundAsync(@event.BroadcasterId, resolved.Value, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Sound trigger {ClipId} failed in {Channel}",
                trigger.ClipId,
                @event.BroadcasterId
            );
        }
    }

    // A Twitch clip URL matched anywhere in the message — clips.twitch.tv/<slug>, or (m./www.)twitch.tv/
    // [<channel>/]clip/<slug> — mirroring TwitchClipLink (media-share.md D2) so the
    // passive scan recognizes exactly the same set of URLs !media itself accepts. Whole-URL capture (not
    // just the slug) so the submitted SourceUrl is a real, resolvable link rather than the raw chat line.
    private static readonly Regex TwitchClipUrlPattern = new(
        @"(?:https?://)?(?:clips\.twitch\.tv/[A-Za-z0-9_-]+|(?:m\.|www\.)?twitch\.tv/(?:\w+/)?clip/[A-Za-z0-9_-]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled
    );

    /// <summary>
    /// Extracts the first Twitch clip URL found anywhere in an ordinary chat line — not the whole message
    /// (a chatter saying "check this out https://clips.twitch.tv/xyz" still submits, matching how !media's
    /// own resolver already extracts a clip slug from anywhere within the string it's given). Null when no
    /// clip URL is present.
    /// </summary>
    private static string? ExtractTwitchClipUrl(string text)
    {
        Match m = TwitchClipUrlPattern.Match(text);
        return m.Success ? m.Value : null;
    }

    /// <summary>
    /// Passive clip-link auto-submit (S-OBS-08): routes a bare clip URL through the exact same
    /// <see cref="IMediaShareService.SubmitAsync"/> call the <c>!media</c> built-in uses, so it lands in the
    /// same moderator approval queue under the identical config gates. Unlike !media (an explicit ask that
    /// replies with the outcome), this is a silent background scan — a rejection (disabled, cooldown, queue
    /// full, disallowed source) never notices the chatter and never reaches the chat hot path.
    /// </summary>
    private async Task SubmitPassiveClipLinkAsync(
        ChatMessageReceivedEvent @event,
        string clipUrl,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IUserService users = scope.ServiceProvider.GetRequiredService<IUserService>();
            Result<UserDto> caller = await users.GetOrCreateAsync(
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Provider,
                ct
            );
            if (caller.IsFailure || !Guid.TryParse(caller.Value.Id, out Guid viewerUserId))
                return;

            IMediaShareService media =
                scope.ServiceProvider.GetRequiredService<IMediaShareService>();
            await media.SubmitAsync(
                @event.BroadcasterId,
                viewerUserId,
                new(clipUrl),
                ct,
                @event.Provider
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Passive clip-link submit failed for {User} in {Channel}",
                @event.UserDisplayName,
                @event.BroadcasterId
            );
        }
    }

    /// <summary>
    /// Records (or changes) the speaker's vote in the open chat poll — one CURRENT vote per viewer per
    /// poll, last vote wins. Failures never reach the chat hot path.
    /// </summary>
    private async Task RecordPollVoteAsync(
        CachedChatPoll poll,
        ChatMessageReceivedEvent @event,
        int optionIndex,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IChatPollService polls = scope.ServiceProvider.GetRequiredService<IChatPollService>();
            await polls.RecordVoteAsync(
                @event.BroadcasterId,
                poll.Id,
                @event.Provider,
                @event.UserId,
                optionIndex,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Chat poll vote failed for poll {PollId} in {Channel}",
                poll.Id,
                @event.BroadcasterId
            );
        }
    }

    private static bool TriggerMatches(CachedChatTrigger trigger, string text)
    {
        StringComparison comparison = trigger.CaseSensitive switch
        {
            true => StringComparison.Ordinal,
            false => StringComparison.OrdinalIgnoreCase,
        };
        try
        {
            return trigger.MatchType switch
            {
                Domain.Commands.Entities.ChatTriggerMatchType.Exact => text.Equals(
                    trigger.Pattern,
                    comparison
                ),
                Domain.Commands.Entities.ChatTriggerMatchType.StartsWith => text.StartsWith(
                    trigger.Pattern,
                    comparison
                ),
                Domain.Commands.Entities.ChatTriggerMatchType.Regex =>
                    trigger.CompiledRegex?.IsMatch(text) == true,
                _ => text.Contains(trigger.Pattern, comparison),
            };
        }
        catch (RegexMatchTimeoutException)
        {
            // A pathological pattern burned its 100ms budget — treat as no match, never stall chat.
            return false;
        }
    }

    private async Task ExecuteChatTriggerAsync(
        CachedChatTrigger trigger,
        ChatMessageReceivedEvent @event,
        string text,
        string effectiveRoleToken,
        CancellationToken ct
    )
    {
        Dictionary<string, string> variables = await BuildInterpretedVariablesAsync(
            @event,
            text,
            ct
        );
        variables["user.role"] = effectiveRoleToken;

        // A trigger bound straight to a command or an action runs it through the one invoker, as the sender.
        if (trigger.Target is { } target)
        {
            await RunChatTriggerTargetAsync(trigger, target, @event, text, variables, ct);
            return;
        }

        if (!string.IsNullOrWhiteSpace(trigger.PipelineGraphJson))
        {
            await _pipeline.ExecuteAsync(
                new()
                {
                    BroadcasterId = @event.BroadcasterId,
                    // See the command-execution PipelineRequest above: without PipelineId the engine can
                    // never dispatch this trigger's block-kind steps through its tree walker.
                    PipelineId = trigger.PipelineId,
                    PipelineJson = trigger.PipelineGraphJson,
                    TriggeredByUserId = @event.UserId,
                    TriggeredByPlatform = @event.Provider,
                    TriggeredByDisplayName = @event.UserDisplayName,
                    MessageId = @event.MessageId,
                    RawMessage = @event.Message,
                    InitialVariables = variables,
                },
                ct
            );
            return;
        }

        if (string.IsNullOrWhiteSpace(trigger.Response))
            return;

        // The trigger says where its reply goes (chat, the chat overlay, both or neither); a trigger
        // that sets nothing answers in chat as it always did.
        ReplyDelivery delivery = trigger.ReplyDelivery ?? ReplyDelivery.ChatOnly;
        RenderedReply rendered = await ReplyTemplateRenderer.RenderAsync(
            _templateResolver,
            trigger.Response,
            variables,
            @event.BroadcasterId,
            delivery,
            ct
        );
        if (delivery.Target == ReplyTarget.None)
            return;

        if (
            string.IsNullOrWhiteSpace(rendered.ChatText)
            && string.IsNullOrWhiteSpace(rendered.OverlayText)
        )
            return;

        await _replies.DispatchAsync(
            new ReplyRequest
            {
                BroadcasterId = @event.BroadcasterId,
                Text = rendered.ChatText,
                OverlayText = rendered.OverlayText,
                Delivery = delivery,
                Origin = OriginOf(@event, threaded: false),
                RequestedBy = @event.UserDisplayName,
            },
            ct
        );
    }

    private async Task RunChatTriggerTargetAsync(
        CachedChatTrigger trigger,
        BindingTarget target,
        ChatMessageReceivedEvent @event,
        string text,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ICommandInvoker invoker = scope.ServiceProvider.GetRequiredService<ICommandInvoker>();
        Result<InvocationOutcome> run = await invoker.InvokeAsync(
            @event.BroadcasterId,
            target,
            new(
                @event.UserId,
                @event.UserDisplayName,
                text,
                "chat-trigger",
                EffectiveRole: variables["user.role"],
                Variables: variables,
                MessageId: @event.MessageId
            ),
            ct
        );
        if (run.IsFailure || !run.Value.Succeeded)
            _logger.LogWarning(
                "Chat trigger {TriggerId} in {Channel} could not run its {Kind} target: {Error}",
                trigger.Id,
                @event.BroadcasterId,
                target.Kind,
                run.IsFailure ? run.ErrorMessage : run.Value.Error
            );
    }

    /// <summary>
    /// Raises <see cref="UserFirstChatEvent"/> when the viewer has no earlier stored message in this
    /// channel. The database is read once per viewer per process; a failed read releases the claim so
    /// the next message retries. Failures never reach the chat hot path.
    /// </summary>
    private async Task RaiseUserFirstChatIfFirstEverAsync(
        ChatMessageReceivedEvent @event,
        ChannelContext channelCtx,
        CancellationToken ct
    )
    {
        string key = $"{@event.Provider}:{@event.UserId}";
        if (channelCtx.FirstChatChecked.Count >= MaxFirstChatChecked)
            channelCtx.FirstChatChecked.Clear();
        if (!channelCtx.FirstChatChecked.TryAdd(key, 0))
            return;

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            // The current message may already be stored when this runs, so it is excluded.
            bool chattedBefore = await db
                .ChatMessages.IgnoreQueryFilters()
                .WrittenByPeople()
                .AnyAsync(
                    m =>
                        m.BroadcasterId == @event.BroadcasterId
                        && m.Provider == @event.Provider
                        && m.UserId == @event.UserId
                        && m.Id != @event.MessageId,
                    ct
                );
            if (chattedBefore)
                return;

            await _eventBus.PublishAsync(
                new UserFirstChatEvent
                {
                    BroadcasterId = @event.BroadcasterId,
                    ChannelId = @event.TwitchBroadcasterId,
                    UserId = @event.UserId,
                    Username = @event.UserDisplayName,
                },
                ct
            );
        }
        catch (Exception ex)
        {
            channelCtx.FirstChatChecked.TryRemove(key, out _);
            _logger.LogWarning(
                ex,
                "first-chat check failed for {Channel}, will retry on the next message",
                @event.BroadcasterId
            );
        }
    }

    /// <summary>
    /// The session-first-message trigger: dispatched through the shared executor the first time a user
    /// speaks during THIS stream (session-deduped via <c>ChannelContext.SessionChatters</c>, which
    /// <c>stream.online</c> clears). Failures never reach the chat hot path.
    /// </summary>
    private async Task FireSessionFirstMessageAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IEventResponseExecutor executor =
                scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
            await executor.ExecuteAsync(
                @event.BroadcasterId,
                "engagement.session_first_message",
                @event.UserId,
                @event.UserDisplayName,
                new(StringComparer.OrdinalIgnoreCase)
                {
                    ["user"] = @event.UserDisplayName,
                    ["user.id"] = @event.UserId,
                    ["user.provider"] = @event.Provider,
                    ["provider"] = @event.Provider,
                    ["viewer.name"] = @event.UserDisplayName,
                },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "session_first_message trigger failed for {Channel}",
                @event.BroadcasterId
            );
        }
    }

    /// <summary>
    /// Hands a Twitch chatter's non-command line to the auto-shoutout scheduler, which checks the
    /// channel setting and whether the chatter is a known streamer. Failures never reach the chat hot path.
    /// </summary>
    private async Task QueueAutoShoutoutAsync(ChatMessageReceivedEvent @event, CancellationToken ct)
    {
        if (@event.Provider is not (AuthEnums.Platform.Twitch or AuthEnums.Platform.YouTube))
            return;

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            if (@event.Provider == AuthEnums.Platform.YouTube)
            {
                await scope
                    .ServiceProvider.GetRequiredService<IYouTubeAutoShoutoutScheduler>()
                    .TryEnqueueAsync(
                        @event.BroadcasterId,
                        @event.UserId,
                        @event.UserDisplayName,
                        ct
                    );
                return;
            }

            IAutoShoutoutScheduler scheduler =
                scope.ServiceProvider.GetRequiredService<IAutoShoutoutScheduler>();
            await scheduler.TryEnqueueAsync(
                @event.BroadcasterId,
                @event.UserId,
                @event.UserDisplayName,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "auto shoutout check failed for {Channel}", @event.BroadcasterId);
        }
    }

    internal static Dictionary<string, string> BuildInitialVariables(
        ChatMessageReceivedEvent @event,
        string args
    )
    {
        Dictionary<string, string> vars = new(StringComparer.OrdinalIgnoreCase)
        {
            ["user"] = @event.UserDisplayName,
            ["user.id"] = @event.UserId,
            ["user.name"] = @event.UserLogin,
            // Which platform user.id belongs to — lets the template layer resolve the viewer
            // identity-correctly for non-Twitch chatters ({viewer.data.*}, {viewer.*} stats).
            ["user.provider"] = @event.Provider,
            ["provider"] = @event.Provider,
            ["user.role"] = GetUserRole(@event),
            // Bits carried by THIS message — the TTS bits gate (MinBitsToTts) and any cheer-conditioned
            // flow need the real number; without it every pipeline-dispatched utterance looked like 0 bits.
            ["user.bits"] = @event.Bits.ToString(),
            // The whole chat line, command word included ({chat.message}, {chat.message.noCommand}).
            ["message"] = @event.Message,
        };

        foreach (KeyValuePair<string, string> pair in BuildArgumentVariables(args))
            vars[pair.Key] = pair.Value;

        return vars;
    }

    /// <summary>
    /// The chat variables, with the text typed after the command interpreted once, here at input. Every action
    /// of the command then reads the same resolved <c>{args}</c>. A text with no brace skips the lookup.
    /// </summary>
    private async Task<Dictionary<string, string>> BuildInterpretedVariablesAsync(
        ChatMessageReceivedEvent @event,
        string args,
        CancellationToken cancellationToken
    )
    {
        Dictionary<string, string> variables = BuildInitialVariables(@event, args);
        if (args.IndexOf('{', StringComparison.Ordinal) < 0)
            return variables;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IViewerInputTemplateService? templates =
            scope.ServiceProvider.GetService<IViewerInputTemplateService>();
        if (templates is not null)
            await ViewerArgsInterpreter.InterpretAsync(
                templates,
                @event,
                variables,
                cancellationToken
            );

        return variables;
    }

    /// <summary>The variables a command's argument text seeds: <c>target</c>, <c>args</c>, <c>args.count</c>
    /// and one-based <c>args.N</c>. The live path and a test run both build them here.</summary>
    internal static Dictionary<string, string> BuildArgumentVariables(string args)
    {
        string[] argParts = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string target =
            argParts.Length > 0 ? MentionParser.ParseUserMention(argParts[0]) : string.Empty;

        Dictionary<string, string> vars = new(StringComparer.OrdinalIgnoreCase)
        {
            ["target"] = target,
            ["args"] = args,
            ["args.count"] = argParts.Length.ToString(),
        };

        // ONE-BASED: {args.1} is the first argument. The sub-pipeline path (run_pipeline) has always
        // seeded 1-based, and every action's documented example says {args.1}, but the chat path seeded
        // zero-based — so a command reading {args.1} silently got the SECOND word, and one written
        // against the zero index broke the moment the same pipeline was called as a sub-pipeline.
        // !permit @user and the raid flow's target both resolved to nothing. One convention, both paths.
        for (int i = 0; i < argParts.Length; i++)
            vars[$"args.{i + 1}"] = argParts[i];

        return vars;
    }

    private static string GetUserRole(ChatMessageReceivedEvent @event) =>
        ChatRole.ToToken(
            ChatRole.Resolve(
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber,
                @event.Badges
            )
        );

    /// <summary>
    /// Broadcaster and moderators are trusted operators and are NEVER held by a command cooldown —
    /// cooldowns exist to stop viewer spam. Every command-cooldown gate in this handler routes through
    /// this single predicate, so a new gate inherits the exemption for free instead of re-deriving role.
    /// </summary>
    private static bool IsCooldownExempt(ChatMessageReceivedEvent @event) =>
        @event.IsBroadcaster || @event.IsModerator;

    /// <summary>The caller's live badge level — the badge leg of the effective level.</summary>
    private static int BadgeLevel(ChatMessageReceivedEvent @event) =>
        ChatRole
            .Resolve(
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber,
                @event.Badges
            )
            .ToLevelValue();

    // Called at most once per channel per process lifetime (or after an eviction window).
    // Looks up the channel name from DB so the registry context is fully populated.
    private async Task<ChannelContext?> EnsureChannelLoadedAsync(
        Guid broadcasterId,
        string twitchBroadcasterId,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            Channel? channel = await db
                .Channels.IgnoreQueryFilters()
                .Where(c => c.Id == broadcasterId)
                .FirstOrDefaultAsync(ct);

            if (channel is null)
            {
                _logger.LogWarning(
                    "ChatMessageHandler: channel {BroadcasterId} not found in DB — dropping message",
                    broadcasterId
                );
                return null;
            }

            return await _registry.GetOrCreateAsync(
                broadcasterId,
                twitchBroadcasterId,
                channel.Name,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "ChatMessageHandler: failed to lazy-load channel {BroadcasterId}",
                broadcasterId
            );
            return null;
        }
    }
}
