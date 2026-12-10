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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>
/// Pipeline action <c>submit_media</c> (media-share.md §4): submits a clip/video for the TRIGGERING viewer,
/// so a channel-point redemption can require a clip URL and enqueue it. Params: <c>url</c> (template).
/// </summary>
public sealed class SubmitMediaAction(
    IMediaShareService media,
    IUserService users,
    ITemplateResolver templates
) : ICommandAction
{
    public string ActionType => "submit_media";

    public LocalizedText Category => new("pipeline.category.media");

    public LocalizedText Description => new("pipeline.submit_media.description");
    public bool ResolvesOwnTemplates => true;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "url",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.submit_media.url.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string url = await templates.ResolveAsync(
            action.GetString("url") ?? string.Empty,
            ctx.Variables,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (string.IsNullOrWhiteSpace(url))
            return ActionResult.Failure("submit_media requires a 'url'.");

        // Redemption paths carry the platform user Guid; chat paths carry the provider's external id.
        Guid viewerUserId;
        if (!Guid.TryParse(ctx.TriggeredByUserId, out viewerUserId))
        {
            Result<UserDto> user = await users.GetOrCreateAsync(
                ctx.TriggeredByUserId,
                ctx.Variables.GetValueOrDefault("user.name") ?? ctx.TriggeredByDisplayName,
                ctx.TriggeredByDisplayName,
                cancellationToken: ctx.CancellationToken
            );
            if (user.IsFailure || !Guid.TryParse(user.Value.Id, out viewerUserId))
                return ActionResult.Failure("submit_media: the viewer could not be resolved.");
        }

        Result<MediaShareRequestDto> result = await media.SubmitAsync(
            ctx.BroadcasterId,
            viewerUserId,
            new(url),
            ctx.CancellationToken
        );
        return result.IsSuccess switch
        {
            true => ActionResult.Success(result.Value.Title ?? result.Value.MediaRef),
            false => ActionResult.Failure(result.ErrorMessage ?? "submit_media failed."),
        };
    }
}
