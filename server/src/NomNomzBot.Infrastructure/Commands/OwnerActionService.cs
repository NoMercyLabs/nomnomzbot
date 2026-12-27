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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Events;

namespace NomNomzBot.Infrastructure.Commands;

/// <inheritdoc cref="IOwnerActionService"/>
public sealed class OwnerActionService(
    IApplicationDbContext db,
    IServiceProvider services,
    IActionAuthorizationService authorization,
    IRateLimiterPartitionStore rateLimiter,
    IEventBus eventBus,
    IOutboundSanctionAccessor sanctions,
    ILogger<OwnerActionService> logger
) : IOwnerActionService
{
    // Running an arbitrary action is what the dashboard's pipeline test-run does, so it needs the same permission.
    internal const string RequiredActionKey = "pipelines:write";

    // A caller runs a handful of actions per alert (synthesize, pause, resume, reply). The cap only stops a
    // looping widget or script from flooding chat or the music provider.
    internal const int InvocationsPerMinute = 60;

    // One action never runs longer than the longest single step a pipeline allows (wait caps at 30 s).
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(45);

    public async Task<Result<WidgetActionOutcome>> RunAsync(
        OwnerActionRequest request,
        CancellationToken cancellationToken = default
    )
    {
        // Resolved per call, not injected: run_code is itself an action and the script bridge reaches this
        // service, so an IEnumerable<ICommandAction> dependency is a DI cycle (as in RunPipelineAction).
        ICommandAction? action = services
            .GetServices<ICommandAction>()
            .FirstOrDefault(a =>
                string.Equals(a.ActionType, request.ActionType, StringComparison.OrdinalIgnoreCase)
            );
        if (action is null)
            return Errors.NotFound<WidgetActionOutcome>("Action", request.ActionType);

        Guid? ownerUserId = await db
            .Channels.AsNoTracking()
            .Where(c => c.Id == request.BroadcasterId)
            .Select(c => (Guid?)c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (ownerUserId is null)
            return Errors.NotFound<WidgetActionOutcome>(
                "Channel",
                request.BroadcasterId.ToString()
            );

        Result<bool> allowed = await authorization.AuthorizeActionAsync(
            ownerUserId.Value,
            request.BroadcasterId,
            RequiredActionKey,
            cancellationToken
        );
        if (allowed is not { IsSuccess: true, Value: true })
            return Result.Failure<WidgetActionOutcome>(
                $"The channel owner may not run '{RequiredActionKey}' actions.",
                "FORBIDDEN"
            );

        RateLimitLease lease = await rateLimiter.AcquireAsync(
            request.RateLimitPartition,
            InvocationsPerMinute,
            TimeSpan.FromMinutes(1),
            cancellationToken
        );
        if (!lease.IsAcquired)
            return Result.Failure<WidgetActionOutcome>(
                "Too many actions were run. Try again in a minute.",
                "RATE_LIMITED"
            );

        // A widget or script calls from outside any endpoint, so no sanction is open and the platform guard would
        // refuse the write. The streamer put that widget or script on the channel; an outer sanction wins.
        using IDisposable? claimed = (sanctions.Current is null) switch
        {
            true => sanctions.Begin(
                OutboundSanction.ChannelConfiguration(
                    $"{request.RateLimitPartition}:{action.ActionType}"
                )
            ),
            false => null,
        };
        WidgetActionOutcome outcome = await ExecuteAsync(
            action,
            request,
            ownerUserId.Value,
            cancellationToken
        );
        if (!outcome.Succeeded)
            await PublishFailureAsync(action, request, outcome);

        return Result.Success(outcome);
    }

    // A run that started and failed is the streamer's own overlay or script not doing its job, so it reaches the inbox.
    // It is published even when the caller has already given up, so no token is passed on.
    private Task PublishFailureAsync(
        ICommandAction action,
        OwnerActionRequest request,
        WidgetActionOutcome outcome
    )
    {
        // The notice shows a plain cause only, so the raw text has to be findable here.
        logger.LogWarning(
            "Action {Action} run by {Caller} failed for channel {Channel}: {ErrorCode} {Error}",
            action.ActionType,
            request.Caller,
            request.BroadcasterId,
            outcome.ErrorCode,
            outcome.Error
        );
        return eventBus.PublishAsync(
            new OwnerActionFailedEvent
            {
                BroadcasterId = request.BroadcasterId,
                ActionType = action.ActionType,
                Caller = request.Caller,
                Source = request.Source,
                CallerId = request.CallerId,
                Error = outcome.Error ?? "The action failed.",
                ErrorCode = outcome.ErrorCode,
            },
            CancellationToken.None
        );
    }

    private async Task<WidgetActionOutcome> ExecuteAsync(
        ICommandAction action,
        OwnerActionRequest request,
        Guid ownerUserId,
        CancellationToken cancellationToken
    )
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        timeout.CancelAfter(RunTimeout);

        PipelineExecutionContext context = new()
        {
            BroadcasterId = request.BroadcasterId,
            TriggeredByUserId = request.ActorUserId ?? ownerUserId.ToString(),
            TriggeredByPlatform = request.ActorPlatform,
            TriggeredByDisplayName = request.ActorDisplayName ?? request.Caller,
            MessageId = request.MessageId ?? string.Empty,
            RawMessage = request.Words ?? string.Empty,
            CancellationToken = timeout.Token,
        };
        foreach (
            (string key, string value) in request.Variables ?? new Dictionary<string, string>()
        )
            context.Variables[key] = value;

        ActionDefinition definition = new()
        {
            Type = action.ActionType,
            Parameters = request.Parameters?.ToDictionary(p => p.Key, p => p.Value),
        };

        try
        {
            ActionResult result = await action.ExecuteAsync(context, definition);
            if (result.Suspended)
                return Outcome(
                    false,
                    null,
                    $"'{action.ActionType}' can only run inside a pipeline.",
                    context,
                    "PIPELINE_ONLY"
                );
            return Outcome(
                result.Succeeded,
                result.Output,
                result.ErrorMessage,
                context,
                result.ErrorCode
            );
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Outcome(
                false,
                null,
                $"'{action.ActionType}' took too long.",
                context,
                "TIMED_OUT"
            );
        }
        catch (OperationCanceledException)
        {
            // The caller's own deadline ran out. Nothing reads this result, so the streamer learns it here.
            string late = $"'{action.ActionType}' did not finish in time.";
            await PublishFailureAsync(
                action,
                request,
                Outcome(false, null, late, context, "TIMED_OUT")
            );
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Action {Action} run by {Caller} failed for channel {Channel}",
                action.ActionType,
                request.Caller,
                request.BroadcasterId
            );
            return Outcome(false, null, ex.Message, context);
        }
    }

    private static WidgetActionOutcome Outcome(
        bool succeeded,
        string? output,
        string? error,
        PipelineExecutionContext context,
        string? errorCode = null
    ) =>
        new(succeeded, output, error, new Dictionary<string, string>(context.Variables))
        {
            ErrorCode = errorCode,
        };
}
