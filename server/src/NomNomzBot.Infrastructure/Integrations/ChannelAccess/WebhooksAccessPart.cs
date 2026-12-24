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

using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>Switches off the webhooks in both directions. Their settings stay, so one can go on again.</summary>
public sealed class WebhooksAccessPart(
    IOutboundWebhookEndpointService outbound,
    IInboundWebhookEndpointService inbound
) : IChannelAccessPart
{
    public async Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct)
    {
        await ending.EndEachAsync(
            ChannelAccessParts.OutboundWebhooks,
            page => outbound.ListAsync(broadcasterId, page, ct),
            hook => hook.IsEnabled,
            async hook =>
                await outbound.UpdateAsync(broadcasterId, hook.Id, new() { IsEnabled = false }, ct)
        );
        await ending.EndEachAsync(
            ChannelAccessParts.InboundWebhooks,
            page => inbound.ListAsync(broadcasterId, page, ct),
            hook => hook.IsEnabled,
            async hook =>
                await inbound.UpdateAsync(broadcasterId, hook.Id, new() { IsEnabled = false }, ct)
        );
    }
}
