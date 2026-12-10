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

using System.Text.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// The OBS canvas (obs-websocket v5 <c>GetVideoSettings</c>: <c>baseWidth</c> x <c>baseHeight</c>). Widget sizes
/// are declared for a 1920x1080 canvas; a browser source is made at the canvas resolution instead, so OBS draws
/// it at scale 1 and the page lays out its own text for that height. Nothing is ever stretched.
/// </summary>
public sealed record ObsCanvas(int Width, int Height)
{
    /// <summary>The canvas every declared size is written for.</summary>
    public static readonly ObsCanvas Design = new(1920, 1080);

    /// <summary>The source size on this canvas for a size declared on the 1920x1080 design canvas.</summary>
    public (int Width, int Height) SourceSizeFor(int designWidth, int designHeight)
    {
        if (designWidth == Design.Width && designHeight == Design.Height)
            return (Width, Height);

        return (Scaled(designWidth), Scaled(designHeight));
    }

    /// <summary>One declared length on this canvas, never below one pixel.</summary>
    public int Scaled(int designLength) =>
        Math.Max(1, (int)Math.Round(designLength * (double)Height / Design.Height));

    /// <summary>The canvas OBS reports, or null when OBS cannot answer.</summary>
    public static async Task<ObsCanvas?> ReadAsync(
        IObsControlService obs,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<ObsResponse> response = await obs.RequestAsync(
            broadcasterId,
            new("GetVideoSettings", null),
            ct
        );
        if (response is not { IsSuccess: true } || !response.Value.Ok)
            return null;

        IReadOnlyDictionary<string, object?>? data = response.Value.ResponseData;
        int width = (int)Math.Round(NumberOf(data?.GetValueOrDefault("baseWidth")));
        int height = (int)Math.Round(NumberOf(data?.GetValueOrDefault("baseHeight")));

        return (width > 0 && height > 0) switch
        {
            true => new(width, height),
            false => null,
        };
    }

    private static double NumberOf(object? value) =>
        value switch
        {
            double d => d,
            int i => i,
            long l => l,
            JsonElement { ValueKind: JsonValueKind.Number } el => el.GetDouble(),
            _ => 0,
        };
}
