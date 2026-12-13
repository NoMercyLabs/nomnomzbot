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

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>
/// media_pop_show: one picture or clip for the media pop widget to show. <c>Kind</c> is <c>image</c> or
/// <c>video</c>. <c>X</c>, <c>Y</c>, <c>Width</c> and <c>Height</c> are pixels of the browser source, counted from its
/// top left corner; a null value means the widget's own setting decides. <c>Fit</c> is <c>contain</c>, <c>cover</c> or
/// <c>fill</c>. <c>Animation</c> is <c>pop</c>, <c>fade</c>, <c>slide_up</c> or <c>none</c>. <c>Volume</c> is 0 to 100 and
/// only a video uses it.
/// </summary>
public sealed record MediaPopPayload(
    string Url,
    string Kind,
    int DurationMs,
    int? X,
    int? Y,
    int? Width,
    int? Height,
    string? Fit,
    string? Animation,
    int Volume
);
