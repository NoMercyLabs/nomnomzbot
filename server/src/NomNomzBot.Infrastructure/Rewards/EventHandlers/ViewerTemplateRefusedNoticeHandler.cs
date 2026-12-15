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

using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>
/// S-VIEWER-TEMPLATE-REFUSAL-NOTICE: a viewer's reward text that held template syntax was left as typed, because
/// the viewer lacked the permission or the text broke a limit. The streamer must see that, so each refusal writes
/// one durable notice naming the viewer, the reason and the first characters of the text. The action-required
/// inbox then shows it.
/// </summary>
public sealed class ViewerTemplateRefusedNoticeHandler(ISecurityNoticeService notices)
    : IEventHandler<ViewerTemplateRefusedEvent>
{
    public const string NoticeType = "viewer_template_refused";

    public Task HandleAsync(
        ViewerTemplateRefusedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        notices.RecordAsync(
            new RecordSecurityNoticeRequest(
                @event.BroadcasterId,
                NoticeType,
                $"{@event.ViewerDisplayName}'s reward text was left as typed ({@event.Reason}).",
                ActorPrincipalId: null,
                TargetUserId: @event.CallerUserId == Guid.Empty ? null : @event.CallerUserId,
                AccessGrantId: null,
                Reason: $"{@event.ViewerDisplayName}: \"{@event.InputPreview}\" ({@event.Reason})",
                Scope: @event.ActionKey,
                ExpiresAt: null
            ),
            cancellationToken
        );
}
