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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>What the steps that act on one media item share: which item, and what they tell afterwards.</summary>
internal static class MediaItemStep
{
    public const string ItemField = "media_item";
    private const string TitleVariable = "media.title";

    public static readonly string[] Outputs = [TitleVariable];

    public static PipelineActionFieldDescriptor Item(LocalizedText help, bool required) =>
        new(
            ItemField,
            PipelineActionFieldKind.Text,
            Required: required,
            Templated: true,
            Description: help
        );

    /// <summary>
    /// The item typed as its id, or as its place in the list of <paramref name="status"/> items. Nothing typed
    /// means the first of that list.
    /// </summary>
    public static async Task<Result<Guid>> FindAsync(
        IMediaShareService media,
        PipelineExecutionContext run,
        string typed,
        string status
    )
    {
        if (OwnedIdCodec.TryDecode(typed, out Guid id))
            return Result.Success(id);

        int place = 1;
        bool readsAsPlace = int.TryParse(
            typed.TrimStart('#'),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number
        );
        if (typed.Length > 0)
            place = readsAsPlace ? number : 0;
        if (place < 1)
            return Result.Failure<Guid>(
                $"give the id of the item or its place in the list, such as 1, not '{typed}'",
                "VALIDATION_FAILED"
            );

        Result<PagedList<MediaShareRequestDto>> page = await media.GetQueueAsync(
            run.BroadcasterId,
            new(status),
            new(place, 1),
            run.CancellationToken
        );
        if (page.IsFailure)
            return Result.Failure<Guid>(page.ErrorMessage, page.ErrorCode);

        return page.Value.Items.Count switch
        {
            0 => Result.Failure<Guid>(
                $"there is no {status} media item at place {place}",
                "NOT_FOUND"
            ),
            _ => Result.Success(page.Value.Items[0].Id),
        };
    }

    public static ActionResult Failed(string step, Result refused) =>
        ActionResult.Failure($"{step}: {refused.ErrorMessage}", refused.ErrorCode);

    /// <summary>Keeps the title for later steps and ends the step.</summary>
    public static ActionResult Done(
        PipelineExecutionContext run,
        string what,
        MediaShareRequestDto item
    )
    {
        string title = item.Title ?? item.MediaRef;
        run.Variables[TitleVariable] = title;
        return ActionResult.Success($"{what} {title}");
    }
}
