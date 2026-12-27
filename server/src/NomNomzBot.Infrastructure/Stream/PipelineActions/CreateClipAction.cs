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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pipeline action <c>create_clip</c>: clips the last moments of the streamer's Twitch stream.
/// <c>clip.url</c> is the page for viewers; <c>clip.edit_url</c> opens the editor and works only for the streamer.
/// </summary>
public sealed class CreateClipAction(ITwitchClipsApi clips, IApplicationDbContext db)
    : ICommandAction
{
    private const string ViewerPage = "https://clips.twitch.tv/";

    public string ActionType => "create_clip";

    public IReadOnlyList<string> OutputVariables => ["clip.id", "clip.url", "clip.edit_url"];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.create_clip.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid channelId = await ConfigOwner.ResolveAsync(
            db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        Result<TwitchClipStub> created = await clips.CreateClipAsync(
            channelId,
            hasDelay: false,
            ctx.CancellationToken
        );
        if (created.IsFailure)
            return TwitchStepFailure.From(created, "The clip was not made");

        string url = $"{ViewerPage}{created.Value.Id}";
        ctx.Variables["clip.id"] = created.Value.Id;
        ctx.Variables["clip.url"] = url;
        ctx.Variables["clip.edit_url"] = created.Value.EditUrl;
        return ActionResult.Success(url);
    }
}
