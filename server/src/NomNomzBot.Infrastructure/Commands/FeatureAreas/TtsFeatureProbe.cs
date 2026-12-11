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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>Text-to-speech is switched on in the channel TTS config.</summary>
public sealed class TtsFeatureProbe(ITtsConfigService tts) : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.Tts;

    public async Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    )
    {
        Result<TtsConfigDto> result = await tts.GetConfigAsync(broadcasterId, ct);
        return result switch
        {
            { IsSuccess: true, Value.IsEnabled: false } => FeatureAreaStatus.Inactive(
                "Text-to-speech is turned off."
            ),
            _ => FeatureAreaStatus.Active,
        };
    }
}
