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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Stream;

/// <inheritdoc cref="ILiveOpsService"/>
public sealed class LiveOpsService(
    ITwitchPollsApi polls,
    ITwitchPredictionsApi predictions,
    ITwitchStreamsApi streams,
    ITtsProfanityCensor censor
) : ILiveOpsService
{
    private const string FlaggedTextMessage =
        "The title or an option contains a word the text filter blocks. Change the wording and try again.";

    private const string FlaggedMarkerDescriptionMessage =
        "The marker description contains a word the text filter blocks. Change the wording and try again.";

    public async Task<Result<TwitchPoll>> CreatePollAsync(
        Guid broadcasterId,
        CreatePollRequest request,
        CancellationToken ct = default
    )
    {
        Result check = CheckText(
            [request.Title, .. request.Choices.Select(choice => choice.Title)],
            FlaggedTextMessage
        );
        if (check.IsFailure)
            return Result.Failure<TwitchPoll>(check.ErrorMessage, check.ErrorCode);

        return await polls.CreatePollAsync(broadcasterId, request, ct);
    }

    public async Task<Result<TwitchPrediction>> CreatePredictionAsync(
        Guid broadcasterId,
        CreatePredictionRequest request,
        CancellationToken ct = default
    )
    {
        Result check = CheckText(
            [request.Title, .. request.Outcomes.Select(outcome => outcome.Title)],
            FlaggedTextMessage
        );
        if (check.IsFailure)
            return Result.Failure<TwitchPrediction>(check.ErrorMessage, check.ErrorCode);

        return await predictions.CreatePredictionAsync(broadcasterId, request, ct);
    }

    public async Task<Result<TwitchStreamMarker>> CreateMarkerAsync(
        Guid broadcasterId,
        string? description,
        CancellationToken ct = default
    )
    {
        Result check = CheckText([description], FlaggedMarkerDescriptionMessage);
        if (check.IsFailure)
            return Result.Failure<TwitchStreamMarker>(check.ErrorMessage, check.ErrorCode);

        return await streams.CreateStreamMarkerAsync(broadcasterId, description, ct);
    }

    public Result CheckText(IEnumerable<string?> texts, string flaggedMessage)
    {
        bool isFlagged = texts.Any(text =>
            !string.IsNullOrWhiteSpace(text) && censor.Censor(text).WasCensored
        );
        return isFlagged switch
        {
            true => Result.Failure(flaggedMessage, TwitchErrorCodes.TextFlagged),
            false => Result.Success(),
        };
    }
}
