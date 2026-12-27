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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands.PipelineOptions;

/// <summary>
/// Supplies the optional parts of the bot for the <c>feature</c> picker kind. The saved value is the feature key;
/// the secondary text says whether the asking channel has it on.
/// </summary>
internal sealed class FeatureOptionProvider : IPipelineOptionProvider
{
    private readonly IFeatureService _features;

    public FeatureOptionProvider(IFeatureService features)
    {
        _features = features;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.Feature;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<List<FeatureStatusDto>> read = await _features.GetFeaturesAsync(
            broadcasterId.ToString(),
            ct
        );
        if (read.IsFailure)
            return PipelineOptionPage.Unavailable(read.ErrorMessage!);

        return PipelineOptionPage.Of(
            read.Value.Select(feature =>
                PipelineOptionPage.Switchable(feature.FeatureKey, feature.Label, feature.IsEnabled)
            ),
            request
        );
    }
}
