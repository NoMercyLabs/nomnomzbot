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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Webhooks.PipelineActions;

/// <summary>
/// Pipeline action <c>send_webhook</c> (webhooks.md §6). The explicit outbound counterpart to event-subscription
/// fan-out: a pipeline POSTs the current variable bag to ONE of the channel's outbound endpoints on demand. The
/// endpoint renders its own body template + Standard-Webhooks signature and rides the SSRF-hardened egress client,
/// so this action only names the endpoint and hands over the variables — it never builds a raw URL or body itself.
/// Fails (with the enqueue reason) when the endpoint id is missing/invalid or the endpoint is disabled/unknown, so
/// the pipeline log tells the truth instead of silently dropping the send.
/// </summary>
public sealed class SendWebhookAction : ICommandAction
{
    private readonly IOutboundWebhookDispatcher _dispatcher;

    public SendWebhookAction(IOutboundWebhookDispatcher dispatcher) => _dispatcher = dispatcher;

    public string ActionType => "send_webhook";

    public LocalizedText Category => new("pipeline.category.webhooks");

    public LocalizedText Description => new("pipeline.send_webhook.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "endpoint",
                PipelineActionFieldKind.WebhookEndpoint,
                Required: true,
                Description: new("pipeline.send_webhook.endpoint.help")
            ),
            // Deliberately NOT templated (S-PIPE-TREE-d2b(b)): a receiving endpoint's subscription
            // matches this value verbatim, so a literal double-brace placeholder a channel owner types
            // here (an unusual but legal event-type string) must reach the dispatcher unchanged rather
            // than being silently run through the resolver.
            new(
                "event_type",
                PipelineActionFieldKind.WebhookEventType,
                Templated: false,
                Description: new("pipeline.send_webhook.event_type.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? endpointRaw = action.GetString("endpoint");
        if (
            string.IsNullOrWhiteSpace(endpointRaw)
            || !OwnedIdCodec.TryDecode(endpointRaw, out Guid endpointId)
        )
            return ActionResult.Failure(
                "send_webhook requires an 'endpoint' parameter (an outbound webhook endpoint id)."
            );

        // The event type is metadata the receiver sees + the endpoint's subscription can match; default it so a
        // bare send_webhook still carries a stable, self-describing type.
        string eventType =
            action.GetString("event_type") is { } et && !string.IsNullOrWhiteSpace(et)
                ? et
                : "pipeline.send_webhook";

        Result<OutboundEnqueueResult> result = await _dispatcher.EnqueueForEndpointAsync(
            ctx.BroadcasterId,
            endpointId,
            eventType,
            ctx.Variables,
            journalEventId: null,
            ctx.CancellationToken
        );

        return result.IsFailure switch
        {
            true => ActionResult.Failure(
                result.ErrorMessage ?? "send_webhook failed to enqueue delivery."
            ),
            false => ActionResult.Success($"send_webhook:{endpointId}"),
        };
    }
}
