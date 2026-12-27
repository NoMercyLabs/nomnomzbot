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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pipeline action <c>run_ad</c>: starts a commercial on the streamer's Twitch channel. <c>length_seconds</c> is
/// required and has no default, so an unfinished step never shows viewers an ad.
/// </summary>
public sealed class RunAdAction(ITwitchAdsApi ads, IApplicationDbContext db) : ICommandAction
{
    // The lengths Twitch takes for Start Commercial.
    private static readonly string[] Lengths = ["30", "60", "90", "120", "150", "180"];

    public string ActionType => "run_ad";

    public IReadOnlyList<string> OutputVariables => ["ad.length", "ad.retry_after"];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.run_ad.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "length_seconds",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Lengths,
                Description: new("pipeline.run_ad.length_seconds.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string length = (action.GetString("length_seconds") ?? string.Empty).Trim();
        if (!Lengths.Contains(length))
            return ActionResult.Failure(
                $"The ad did not start: choose a length of {string.Join(", ", Lengths)} seconds in this step."
            );

        Guid channelId = await ConfigOwner.ResolveAsync(
            db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        Result<TwitchCommercial> started = await ads.StartCommercialAsync(
            channelId,
            int.Parse(length, CultureInfo.InvariantCulture),
            ctx.CancellationToken
        );
        if (started.IsFailure)
            return TwitchStepFailure.From(started, "The ad did not start");

        // Twitch may run a shorter ad than asked, so the next step gets the real length.
        ctx.Variables["ad.length"] = started.Value.Length.ToString(CultureInfo.InvariantCulture);
        ctx.Variables["ad.retry_after"] = started.Value.RetryAfter.ToString(
            CultureInfo.InvariantCulture
        );
        return ActionResult.Success($"ad of {started.Value.Length} seconds started");
    }
}
