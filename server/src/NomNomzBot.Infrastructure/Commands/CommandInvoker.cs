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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Commands;

/// <inheritdoc cref="ICommandInvoker"/>
public sealed class CommandInvoker(
    IApplicationDbContext db,
    IPipelineEngine pipelineEngine,
    IOwnerActionService ownerActions,
    IChannelTwitchBotResolver bots,
    ITemplateResolver templateResolver,
    IReplyDispatcher replies,
    IBuiltinCommandCatalog builtins,
    IOutboundSanctionAccessor sanctions,
    IScriptRunner scripts,
    IBuiltinFeatureGate? featureGate = null,
    IChannelRegistry? channels = null,
    IRoleResolver? roles = null,
    ICurrentTenantService? tenant = null
) : ICommandInvoker
{
    // With no dedicated bot account the streamer's own account speaks (IChannelTwitchBotResolver), so the
    // system invoker then carries the channel id and this display name.
    private const string FallbackBotName = "NomNomzBot";
    private readonly IBuiltinFeatureGate? _featureGate = featureGate;

    public Task<Result<InvocationOutcome>> InvokeAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        CancellationToken cancellationToken = default
    ) =>
        LinkedChannelRun.RunAsync(
            tenant,
            db,
            broadcasterId,
            () => RunTargetAsync(broadcasterId, target, context, cancellationToken),
            cancellationToken
        );

    private Task<Result<InvocationOutcome>> RunTargetAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        CancellationToken cancellationToken
    ) =>
        target.Kind switch
        {
            BindingTargetKind.Pipeline => RunPipelineAsync(
                broadcasterId,
                target,
                context,
                cancellationToken
            ),
            BindingTargetKind.Action => RunActionAsync(
                broadcasterId,
                target,
                context,
                cancellationToken
            ),
            BindingTargetKind.Command => RunCommandAsync(
                broadcasterId,
                target,
                context,
                [],
                cancellationToken
            ),
            _ => Task.FromResult(
                Result.Failure<InvocationOutcome>(
                    $"A '{target.Kind}' target cannot be run directly yet.",
                    "NOT_SUPPORTED"
                )
            ),
        };

    private async Task<Result<InvocationOutcome>> RunPipelineAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        if (!Guid.TryParse(target.Id, out Guid pipelineId))
            return Result.Failure<InvocationOutcome>(
                "A pipeline target needs a pipeline id.",
                "VALIDATION_FAILED"
            );

        PipelineEntity? pipeline = await FindPipelineAsync(
            broadcasterId,
            pipelineId,
            cancellationToken
        );
        if (pipeline is null)
            return Errors.NotFound<InvocationOutcome>("Pipeline", target.Id!);

        return await ExecutePipelineAsync(
            broadcasterId,
            pipeline.Id,
            pipeline.GraphJsonCache,
            BotReplyKinds.NeedToKnow,
            context,
            cancellationToken
        );
    }

    // Pipelines and commands are the streamer's, kept on the config owner (D1); they run in the calling chat.
    private async Task<PipelineEntity?> FindPipelineAsync(
        Guid broadcasterId,
        Guid pipelineId,
        CancellationToken cancellationToken
    )
    {
        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            channels,
            db,
            broadcasterId,
            cancellationToken
        );
        // The tenant filter of a linked chat's request would hide the owner's row; the owner check stands in for it.
        return await db
            .Pipelines.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                pipeline =>
                    pipeline.Id == pipelineId
                    && pipeline.BroadcasterId == ownerChannelId
                    && pipeline.DeletedAt == null
                    && pipeline.IsEnabled,
                cancellationToken
            );
    }

    // Direct runs skip the cooldown and permission gates (Stoney 2026-10-19, Q1): nothing here consults them.
    private async Task<Result<InvocationOutcome>> RunCommandAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        HashSet<Guid> visited,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(target.Id))
            return Result.Failure<InvocationOutcome>(
                "A command target needs a command id.",
                "VALIDATION_FAILED"
            );

        // A built-in has no command row (it lives in code), so its target id is its catalogue key, not a guid.
        if (!Guid.TryParse(target.Id, out Guid commandId))
            return context.IsReplay switch
            {
                true => SkippedOnReplay(),
                false => await RunBuiltinAsync(
                    broadcasterId,
                    target.Id,
                    context,
                    cancellationToken
                ),
            };

        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            channels,
            db,
            broadcasterId,
            cancellationToken
        );
        Command? command = await db
            .Commands.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate =>
                    candidate.Id == commandId
                    && candidate.BroadcasterId == ownerChannelId
                    && candidate.DeletedAt == null
                    && candidate.IsEnabled,
                cancellationToken
            );
        if (command is null)
            return Errors.NotFound<InvocationOutcome>("Command", target.Id!);

        InvocationContext spoken = context with
        {
            SpeakAloud = context.SpeakAloud || command.SpeakWithTts,
        };

        // A command bound straight to an action or another command runs that, whatever its tier says. The chain
        // remembers each command it passed, so a loop fails once instead of running forever.
        if (command.GetBindingTarget() is { Kind: not BindingTargetKind.Pipeline } bound)
        {
            if (!visited.Add(command.Id))
                return Result.Failure<InvocationOutcome>(
                    $"The command '{command.Name}' runs itself through a chain of commands.",
                    "VALIDATION_FAILED"
                );

            return (bound.Kind == BindingTargetKind.Command) switch
            {
                true => await RunCommandAsync(
                    broadcasterId,
                    bound,
                    spoken,
                    visited,
                    cancellationToken
                ),
                false => await RunActionAsync(broadcasterId, bound, spoken, cancellationToken),
            };
        }

        return command.Tier switch
        {
            "template" => await RunTemplateAsync(broadcasterId, command, spoken, cancellationToken),
            // A script can pay or ban through the SDK, so a replay never starts one.
            "code" when command.CodeScriptId is not null && context.IsReplay => SkippedOnReplay(),
            "code" when command.CodeScriptId is not null => await RunCodeScriptAsync(
                broadcasterId,
                command.CodeScriptId.Value,
                context,
                cancellationToken
            ),
            "pipeline" or "code" => await RunBoundPipelineAsync(
                broadcasterId,
                command,
                spoken,
                cancellationToken
            ),
            _ => Result.Failure<InvocationOutcome>(
                $"A '{command.Tier}' command cannot be run directly yet.",
                "NOT_SUPPORTED"
            ),
        };
    }

    // The channel's enabled switch, floor and cooldown are skipped like the other tiers: the binding is the choice.
    private async Task<Result<InvocationOutcome>> RunBuiltinAsync(
        Guid broadcasterId,
        string builtinKey,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        IBuiltinCommand? builtin = builtins.Get(builtinKey);
        if (builtin is null)
            return Errors.NotFound<InvocationOutcome>("Built-in command", builtinKey);

        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            channels,
            db,
            broadcasterId,
            cancellationToken
        );
        // The reason goes back to the dashboard or Deck caller, never to chat.
        if (_featureGate is not null)
        {
            FeatureAreaStatus area = await _featureGate.CheckAsync(
                builtin,
                BuiltinFeatureAreas.ChannelOf(builtin.FeatureArea, broadcasterId, ownerChannelId),
                cancellationToken
            );
            if (!area.IsActive)
                return Result.Success(new InvocationOutcome(false, null, area.Reason));
        }

        Invoker invoker = await ResolveInvokerAsync(broadcasterId, context, cancellationToken);
        ChannelContext? channel = channels?.Get(broadcasterId);
        BuiltinCommandContext builtinContext = new()
        {
            BroadcasterId = broadcasterId,
            ConfigBroadcasterId = ownerChannelId,
            TriggeringUserId = invoker.UserId,
            TriggeringUserDisplayName = invoker.DisplayName,
            // The login the caller supplied; a built-in that has none keeps the lowercased display name it always got.
            TriggeringUserLogin = invoker.Login ?? invoker.DisplayName.ToLowerInvariant(),
            RoleLevel = ChatRole.Parse(invoker.Role).ToLevelValue(),
            CommandPrefix = channel?.CommandPrefix ?? "!",
            Personality = channel?.Personality ?? PersonalityTone.Informative,
            Language = channel?.Language,
            Args = context.Args,
            SpeakWithTts =
                context.SpeakAloud
                || channel?.BuiltinTtsEnabled.ContainsKey(builtin.BuiltinKey) == true,
            CancellationToken = cancellationToken,
        };

        Result<string> run;
        using (
            sanctions.Begin(OutboundSanction.ChannelConfiguration($"builtin:{builtin.BuiltinKey}"))
        )
            run = await builtin.ExecuteAsync(builtinContext, cancellationToken);
        if (run.IsFailure)
            return Result.Failure<InvocationOutcome>(
                run.ErrorMessage!,
                run.ErrorCode!,
                run.ErrorDetail
            );

        string reply = run.Value;
        if (reply.Length == 0)
            return Result.Success(
                new InvocationOutcome(true, null, null, Refused: builtinContext.WasRefused)
            );

        ReplyOutcome delivered = await replies.DispatchAsync(
            new ReplyRequest
            {
                BroadcasterId = broadcasterId,
                Text = reply,
                Delivery = ReplyDelivery.ChatOnly,
                KeepsBotVoice = true,
                Kind = BuiltinFeatureAreas.ReplyKindOf(builtin.FeatureArea),
            },
            cancellationToken
        );
        bool sent = delivered.SentToChat;
        if (sent && builtinContext is { SpeakWithTts: true, HasSpoken: false })
            await ReadAloudAsync(
                broadcasterId,
                ChatMentionName.ToSpoken(
                    reply,
                    builtinContext.TriggeringUserDisplayName,
                    builtinContext.TriggeringUserLogin
                ),
                cancellationToken
            );

        return Result.Success(
            sent switch
            {
                true => new InvocationOutcome(
                    true,
                    reply,
                    null,
                    Refused: builtinContext.WasRefused
                ),
                false => new InvocationOutcome(
                    false,
                    null,
                    "The reply could not be sent to chat.",
                    Refused: builtinContext.WasRefused
                ),
            }
        );
    }

    // A "code" command holds its script: it runs straight through the runner, with no pipeline in between. Only a
    // code command not yet moved onto a script of its own (no CodeScriptId) still runs its bound pipeline.
    private async Task<Result<InvocationOutcome>> RunCodeScriptAsync(
        Guid broadcasterId,
        Guid codeScriptId,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        Invoker invoker = await ResolveInvokerAsync(broadcasterId, context, cancellationToken);
        ScriptInvocation invocation = ScriptInvocationFactory.Create(
            Guid.NewGuid().ToString("N"),
            invoker.UserId,
            context.Variables?.GetValueOrDefault("user.provider") ?? AuthEnums.Platform.Twitch,
            invoker.DisplayName,
            ScriptInvocationFactory.ArgsOf(context.Args),
            BuildVariables(context, invoker),
            context.MessageId,
            ChatMentionName.For(invoker.DisplayName, invoker.Login)
        );

        Result<ScriptRunResult> run = await scripts.RunAsync(
            codeScriptId,
            broadcasterId,
            invocation,
            cancellationToken
        );
        if (run.IsFailure)
            return Result.Failure<InvocationOutcome>(
                run.ErrorMessage!,
                run.ErrorCode!,
                run.ErrorDetail
            );

        ScriptRunResult result = run.Value;
        bool succeeded = result.Outcome == ScriptExecutionOutcome.Success;
        return Result.Success(
            new InvocationOutcome(
                succeeded,
                succeeded ? result.Output : null,
                succeeded ? null : result.ErrorMessage ?? result.Outcome.ToString()
            )
        );
    }

    private async Task<Result<InvocationOutcome>> RunBoundPipelineAsync(
        Guid broadcasterId,
        Command command,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        PipelineEntity? pipeline = command.PipelineId switch
        {
            null => null,
            Guid pipelineId => await FindPipelineAsync(
                broadcasterId,
                pipelineId,
                cancellationToken
            ),
        };
        if (pipeline is null || string.IsNullOrEmpty(pipeline.GraphJsonCache))
            return Errors.NotFound<InvocationOutcome>(
                "Pipeline",
                command.PipelineId?.ToString() ?? command.Name
            );

        return await ExecutePipelineAsync(
            broadcasterId,
            pipeline.Id,
            pipeline.GraphJsonCache,
            command.ReplyKind,
            context,
            cancellationToken
        );
    }

    // Outside chat there is no message to reply to, so the reply goes out as a plain message in the one bot voice.
    private async Task<Result<InvocationOutcome>> RunTemplateAsync(
        Guid broadcasterId,
        Command command,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        string[] responses =
            command.TemplateResponses is { Count: > 0 } ? [.. command.TemplateResponses]
            : string.IsNullOrWhiteSpace(command.TemplateResponse) ? []
            : [command.TemplateResponse];
        if (responses.Length == 0)
            return Result.Failure<InvocationOutcome>(
                "The command has no reply text.",
                "VALIDATION_FAILED"
            );

        Invoker invoker = await ResolveInvokerAsync(broadcasterId, context, cancellationToken);
        ReplyDelivery delivery = command.ReplyDelivery ?? ReplyDelivery.ChatOnly;
        Dictionary<string, string> variables = BuildVariables(context, invoker);
        RenderedReply rendered = await ReplyTemplateRenderer.RenderAsync(
            templateResolver,
            NoImmediateRepeatPicker.Pick(responses, $"{broadcasterId}:{command.Name}"),
            variables,
            broadcasterId,
            delivery,
            cancellationToken
        );
        string resolved = rendered.ChatText;

        ReplyOutcome outcome = await replies.DispatchAsync(
            new ReplyRequest
            {
                BroadcasterId = broadcasterId,
                Text = resolved,
                OverlayText = rendered.OverlayText,
                Delivery = delivery,
                RequestedBy = context.DisplayName,
                Kind = command.ReplyKind,
            },
            cancellationToken
        );
        if (delivery.SendsToChat && !outcome.SentToChat)
            return Result.Success(
                new InvocationOutcome(false, null, "The reply could not be sent to chat.")
            );
        if (!outcome.Succeeded(delivery))
            return Result.Success(new InvocationOutcome(false, null, "No chat overlay is open."));

        bool readAloud =
            outcome.SentToChat && context.SpeakAloud && !string.IsNullOrWhiteSpace(resolved);
        if (readAloud)
            await ReadAloudAsync(
                broadcasterId,
                ChatMentionName.ToSpoken(resolved, variables),
                cancellationToken
            );

        EventResponseOutcome shown = new(
            outcome.SentToChat ? 1 : 0,
            readAloud ? 1 : 0,
            outcome.SentToOverlay ? 1 : 0
        );
        return Result.Success(
            new InvocationOutcome(
                true,
                resolved.Length > 0 ? resolved : rendered.OverlayText,
                null,
                Shown: shown
            )
        );
    }

    private static Result<InvocationOutcome> SkippedOnReplay() =>
        Result.Success(
            new InvocationOutcome(
                true,
                null,
                null,
                Shown: EventResponseOutcome.None with
                {
                    StepsSkipped = 1,
                }
            )
        );

    // Bot-authored speech: the bot identity is the speaker, never the human who triggered the run.
    private async Task ReadAloudAsync(
        Guid broadcasterId,
        string reply,
        CancellationToken cancellationToken
    )
    {
        Invoker bot = await ResolveBotAsync(broadcasterId, cancellationToken);
        await ReplyTtsPipeline.QueueAsync(
            pipelineEngine,
            broadcasterId,
            bot.UserId,
            bot.DisplayName,
            null,
            reply,
            cancellationToken
        );
    }

    private async Task<Result<InvocationOutcome>> ExecutePipelineAsync(
        Guid broadcasterId,
        Guid pipelineId,
        string? graphJson,
        string replyKind,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        Invoker invoker = await ResolveInvokerAsync(broadcasterId, context, cancellationToken);
        PipelineRequest request = new()
        {
            BroadcasterId = broadcasterId,
            PipelineId = pipelineId,
            PipelineJson = graphJson ?? "{}",
            SpeakWithTts = context.SpeakAloud,
            ReplyKind = replyKind,
            TriggeredByUserId = invoker.UserId,
            TriggeredByDisplayName = invoker.DisplayName,
            RawMessage = context.Args,
            MessageId = context.MessageId,
            InitialVariables = BuildVariables(context, invoker),
            IsReplay = context.IsReplay,
        };

        PipelineExecutionResult result = await pipelineEngine.ExecuteAsync(
            request,
            cancellationToken
        );

        bool succeeded =
            result.Outcome
            is PipelineOutcome.Completed
                or PipelineOutcome.Stopped
                or PipelineOutcome.Suspended;
        return Result.Success(
            new InvocationOutcome(
                succeeded,
                result.Outcome.ToString(),
                succeeded ? null : result.ErrorMessage ?? result.Outcome.ToString(),
                FailureReply: result.FailureReply,
                Shown: ReplaySteps.Tally(result)
            )
        );
    }

    // The action runner gates on the channel owner's IAM looked up from the channel, not on a signed-in owner
    // session, so a timer or schedule with no human reaches it the same as a widget does.
    private async Task<Result<InvocationOutcome>> RunActionAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(target.ActionType))
            return Result.Failure<InvocationOutcome>(
                "An action target needs an action type.",
                "VALIDATION_FAILED"
            );
        if (context.IsReplay && !ReplaySteps.Runs(target.ActionType))
            return SkippedOnReplay();

        Invoker invoker = await ResolveInvokerAsync(broadcasterId, context, cancellationToken);

        // A timer, schedule, reward or event binding reaches here with no endpoint to have opened a sanction.
        // Running the action is what the broadcaster configured, so it names that; an outer sanction wins.
        using IDisposable? claimed = (sanctions.Current is null) switch
        {
            true => sanctions.Begin(
                OutboundSanction.ChannelConfiguration($"action:{target.ActionType}")
            ),
            false => null,
        };
        // Only a real person is acted for: a timer has nobody, and an API key is not a person.
        bool hasViewer =
            !string.IsNullOrWhiteSpace(context.UserId) && context.TriggerSource != "automation";
        string viewerPlatform =
            context.Variables?.GetValueOrDefault("user.provider") ?? AuthEnums.Platform.Twitch;
        Dictionary<string, string> variables = BuildVariables(context, invoker);
        Result<WidgetActionOutcome> run = await ownerActions.RunAsync(
            new OwnerActionRequest(
                broadcasterId,
                target.ActionType,
                target.Params,
                variables,
                context.TriggerSource,
                $"binding-action:{broadcasterId}",
                context.TriggerSource == "automation" ? "automation" : "binding",
                ActorUserId: hasViewer ? invoker.UserId : null,
                ActorDisplayName: hasViewer ? invoker.DisplayName : null,
                ActorPlatform: hasViewer ? viewerPlatform : null,
                Words: context.Args,
                MessageId: context.MessageId
            ),
            cancellationToken
        );
        if (run.IsFailure)
            return Result.Failure<InvocationOutcome>(
                run.ErrorMessage!,
                run.ErrorCode!,
                run.ErrorDetail
            );

        WidgetActionOutcome outcome = run.Value;
        EventResponseOutcome shown = outcome.Succeeded switch
        {
            true => ReplaySteps.Tally(target.ActionType),
            false => EventResponseOutcome.None,
        };
        if (
            context.SpeakAloud
            && outcome.Succeeded
            && ReplyTtsPipeline.PostsChatReply(target.ActionType)
            && !string.IsNullOrWhiteSpace(outcome.Output)
        )
        {
            await ReadAloudAsync(
                broadcasterId,
                ChatMentionName.ToSpoken(outcome.Output, variables),
                cancellationToken
            );
            shown = shown.Plus(new(0, 1, 0));
        }

        return Result.Success(
            new InvocationOutcome(outcome.Succeeded, outcome.Output, outcome.Error, Shown: shown)
        );
    }

    private async Task<Invoker> ResolveInvokerAsync(
        Guid broadcasterId,
        InvocationContext context,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(context.UserId))
            return await ResolveBotAsync(broadcasterId, cancellationToken);

        // Chat and the automation API name the role; a reward, event or giveaway only knows the person.
        string? role = context.EffectiveRole;
        if (role is null && roles is not null)
            role = await TriggerRole.TokenOfAsync(
                db,
                roles,
                broadcasterId,
                context.Variables?.GetValueOrDefault("user.provider") ?? AuthEnums.Platform.Twitch,
                context.UserId,
                cancellationToken
            );

        return new Invoker(
            context.UserId,
            context.DisplayName ?? context.UserId,
            ChatRole.ToToken(ChatRole.Parse(role)),
            context.Variables?.GetValueOrDefault("user.name")
        );
    }

    private async Task<Invoker> ResolveBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        ChannelTwitchBot? bot = await bots.ResolveAsync(broadcasterId, cancellationToken);
        return new Invoker(
            bot?.TwitchUserId ?? broadcasterId.ToString(),
            bot?.Username ?? FallbackBotName,
            ChatRole.ToToken(PermissionLevel.Broadcaster),
            bot?.Username.ToLowerInvariant()
        );
    }

    private static Dictionary<string, string> BuildVariables(
        InvocationContext context,
        Invoker invoker
    )
    {
        Dictionary<string, string> variables = ChatMessageHandler.BuildArgumentVariables(
            context.Args
        );
        if (context.Variables is not null)
            foreach (KeyValuePair<string, string> supplied in context.Variables)
                variables[supplied.Key] = supplied.Value;

        // The identity the caller supplied (an event's viewer, a chat line's sender) wins; the invoker fills only what is absent.
        TemplateSubject.SeedUser(variables, invoker.UserId, invoker.Login, invoker.DisplayName);
        variables["user.role"] = invoker.Role;
        variables["trigger.source"] = context.TriggerSource;
        return variables;
    }

    private sealed record Invoker(string UserId, string DisplayName, string Role, string? Login);
}
