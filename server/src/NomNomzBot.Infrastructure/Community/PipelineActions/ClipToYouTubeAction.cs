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
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Stream.Clips;

namespace NomNomzBot.Infrastructure.Community.PipelineActions;

/// <summary>
/// Pipeline action <c>clip_to_youtube</c>: puts one Twitch clip on the streamer's own YouTube channel, once per
/// trigger. The video is private when the step names no visibility.
/// </summary>
public sealed class ClipToYouTubeAction(
    IYouTubeClipUploadService uploads,
    IApplicationDbContext db,
    TimeProvider clock
) : ICommandAction
{
    private const string ClaimScope = "clip-to-youtube";
    private static readonly TimeSpan ClaimKept = TimeSpan.FromDays(1);

    public string ActionType => "clip_to_youtube";

    public IReadOnlyList<string> OutputVariables => ["youtube.video.id", "youtube.video.url"];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.clip_to_youtube.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "clip",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.clip_to_youtube.clip.help")
            ),
            new(
                "title",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.clip_to_youtube.title.help")
            ),
            new(
                "video_description",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.clip_to_youtube.video_description.help")
            ),
            new(
                "privacy",
                PipelineActionFieldKind.Enum,
                Options: YouTubeVideoPrivacy.All,
                Description: new("pipeline.clip_to_youtube.privacy.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string typedClip = action.GetString("clip")?.Trim() ?? string.Empty;
        if (TwitchClipLink.FindIdOrBareId(typedClip) is not { } clipId)
            return Refused("fill in the link or the id of a Twitch clip", "VALIDATION_FAILED");

        Guid channel = await ConfigOwner.ResolveAsync(db, ctx.BroadcasterId, ctx.CancellationToken);
        IdempotencyKey claim = Claim(channel, $"{ctx.TriggerId}:{clipId}");
        if (!await db.TryClaimAsync(claim, ctx.CancellationToken))
            return Refused("this trigger already sent this clip to YouTube", "ALREADY_RECORDED");

        Result<YouTubeClipUploadDto> upload = await uploads.UploadAsync(
            channel,
            clipId,
            RequestOf(action),
            ctx.CancellationToken
        );
        if (upload.IsSuccess && upload.Value.Outcome == YouTubeClipUploadOutcome.Uploaded)
        {
            string url = upload.Value.Url ?? string.Empty;
            ctx.Variables["youtube.video.id"] = upload.Value.VideoId ?? string.Empty;
            ctx.Variables["youtube.video.url"] = url;
            return ActionResult.Success(url);
        }

        // An outage can hide a video that did arrive, so only a sure refusal lets this trigger try again.
        if (upload.IsSuccess || upload.ErrorCode == "VALIDATION_FAILED")
            await db.ReleaseClaimAsync(claim, ctx.CancellationToken);
        return upload.IsSuccess switch
        {
            true => Refused(
                ReasonFor(upload.Value.Outcome),
                upload.Value.Outcome.ToUpperInvariant()
            ),
            false => Refused(upload.ErrorMessage, upload.ErrorCode),
        };
    }

    private static YouTubeClipUploadRequest RequestOf(ActionDefinition action)
    {
        string? privacy = action.GetString("privacy");
        return new(
            action.GetString("title") ?? string.Empty,
            action.GetString("video_description"),
            string.IsNullOrWhiteSpace(privacy) ? YouTubeVideoPrivacy.Private : privacy.Trim()
        );
    }

    private IdempotencyKey Claim(Guid channel, string key)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return new()
        {
            Scope = ClaimScope,
            Key = key,
            BroadcasterId = channel,
            CreatedAt = now,
            ExpiresAt = now + ClaimKept,
        };
    }

    private static string ReasonFor(string outcome) =>
        outcome switch
        {
            YouTubeClipUploadOutcome.NotConnected =>
                "YouTube is not connected. Connect it under Integrations",
            YouTubeClipUploadOutcome.NotAllowed =>
                "YouTube did not accept the upload permission. Connect YouTube again under Integrations",
            YouTubeClipUploadOutcome.ClipUnavailable =>
                "Twitch gave no video for this clip. A new clip needs a moment, and it must be a clip of your own channel",
            YouTubeClipUploadOutcome.LimitReached =>
                "the YouTube uploads for today are used up. Try again tomorrow",
            _ => $"YouTube answered {outcome}",
        };

    private ActionResult Refused(string? reason, string? code) =>
        ActionResult.Failure($"{ActionType}: {reason}", code);
}
