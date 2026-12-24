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

using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Application.Obs;

/// <summary>
/// The one rule that says which OBS requests can start, stop or pause the stream or the recording, and so
/// need <see cref="ActionKey"/>.
/// </summary>
public static class ObsBroadcastRequests
{
    public const string ActionKey = "obs:control:broadcast";

    public static bool NeedsRight(ObsRequest request) => false;

    public static bool IsBroadcastHotkey(string hotkeyName) => false;
}
